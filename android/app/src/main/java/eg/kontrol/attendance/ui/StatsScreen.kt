package eg.kontrol.attendance.ui

import android.content.Intent
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.Share
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.core.AbsenceStats
import eg.kontrol.attendance.core.Dates
import eg.kontrol.attendance.core.ObserversText
import eg.kontrol.attendance.data.AbsenceRecord
import eg.kontrol.attendance.data.AbsenceSummary
import eg.kontrol.attendance.data.Day
import eg.kontrol.attendance.data.Db
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun StatsScreen(
    db: Db,
    version: Int,
    onBack: () -> Unit,
    onOpenDay: (String) -> Unit
) {
    val context = LocalContext.current
    var specificDay by remember { mutableStateOf(false) }
    var selectedDate by remember { mutableStateOf<String?>(null) }

    var days by remember { mutableStateOf(emptyList<Day>()) }
    var observerCounts by remember { mutableStateOf(mapOf<Long, Int>()) }
    var allRecords by remember { mutableStateOf(emptyList<AbsenceRecord>()) }
    var dayRecords by remember { mutableStateOf(emptyList<AbsenceRecord>()) }
    var dayObservers by remember { mutableStateOf(mapOf<Int, List<String>>()) }
    var loading by remember { mutableStateOf(true) }

    LaunchedEffect(version) {
        val loaded = withContext(Dispatchers.IO) {
            StatsData(db.days(), db.observerCommitteeCounts(), db.allRecords())
        }
        days = loaded.days
        observerCounts = loaded.observerCounts
        allRecords = loaded.records
        if (selectedDate == null) selectedDate = days.firstOrNull()?.date
        loading = false
    }

    LaunchedEffect(selectedDate, specificDay, version) {
        val date = selectedDate
        if (!specificDay || date == null) {
            dayRecords = emptyList()
            dayObservers = emptyMap()
            return@LaunchedEffect
        }
        val loaded = withContext(Dispatchers.IO) {
            val day = db.dayOf(date)
            DayDetails(
                records = db.recordsOfDate(date),
                observers = if (day != null) db.observersOfDay(day.id) else emptyMap()
            )
        }
        dayRecords = loaded.records
        dayObservers = loaded.observers
    }

    val summaries: List<AbsenceSummary> = remember(allRecords) { AbsenceStats.summarize(allRecords) }
    val observerLines = remember(dayObservers) { ObserversText.lines(dayObservers) }

    fun shareText() {
        val text = if (specificDay) {
            val date = selectedDate ?: return
            val builder = StringBuilder("إحصائية غياب ${Dates.full(date)}\n")
            builder.append("عدد الغائبين: ").append(dayRecords.size).append('\n')
            if (observerLines.isNotEmpty()) {
                builder.append("الملاحظون:\n")
                observerLines.forEach { (committee, names) -> builder.append("  $committee: $names\n") }
            }
            builder.append("------------------------------\n")
            dayRecords.forEachIndexed { index, record ->
                builder.append(index + 1).append(". ").append(record.studentName)
                    .append(" — جلوس ").append(record.seat)
                    .append(" — لجنة ").append(record.committee)
                    .append(" — ").append(record.markedAt).append('\n')
            }
            builder.toString()
        } else {
            AbsenceStats.report("إجمالي الغياب (${summaries.size} تلميذاً)", summaries)
        }
        val intent = Intent(Intent.ACTION_SEND).apply {
            type = "text/plain"
            putExtra(Intent.EXTRA_TEXT, text)
        }
        context.startActivity(Intent.createChooser(intent, "مشاركة الإحصائية"))
    }

    ScreenScaffold(
        title = "إحصائية الغياب",
        subtitle = if (specificDay) (selectedDate?.let { Dates.full(it) } ?: "اختر يوماً") else "إجمالي كل الأيام",
        onBack = onBack,
        actions = {
            IconButton(onClick = { shareText() }) {
                Icon(Icons.Filled.Share, contentDescription = "مشاركة")
            }
        }
    ) { padding ->
        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            item {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    FilterChip(
                        selected = !specificDay,
                        onClick = { specificDay = false },
                        label = { Text("إجمالي") }
                    )
                    FilterChip(
                        selected = specificDay,
                        onClick = { specificDay = true },
                        label = { Text("يوم معيّن") }
                    )
                }
                Spacer(Modifier.height(8.dp))
            }

            if (loading) {
                item { EmptyHint("جارٍ التحميل…") }
                return@LazyColumn
            }

            if (days.isEmpty()) {
                item { EmptyHint("لا توجد أيام غياب مسجّلة بعد.") }
                return@LazyColumn
            }

            if (specificDay) {
                item {
                    LazyRow(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        items(days, key = { it.id }) { day ->
                            FilterChip(
                                selected = selectedDate == day.date,
                                onClick = { selectedDate = day.date },
                                label = { Text(Dates.short(day.date)) },
                                leadingIcon = {
                                    Icon(
                                        Icons.Filled.DateRange,
                                        contentDescription = null,
                                        modifier = Modifier.width(16.dp)
                                    )
                                }
                            )
                        }
                    }
                    Spacer(Modifier.height(10.dp))
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = Color.White),
                        shape = RoundedCornerShape(14.dp)
                    ) {
                        Column(Modifier.padding(14.dp)) {
                            Text(
                                text = selectedDate?.let { Dates.full(it) } ?: "اختر يوماً",
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = "عدد الغائبين: ${dayRecords.size}",
                                style = MaterialTheme.typography.bodyMedium,
                                color = DangerRed,
                                fontWeight = FontWeight.SemiBold
                            )
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = "لجان بها ملاحظون: ${observerLines.size}",
                                style = MaterialTheme.typography.labelMedium,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                    }
                    Spacer(Modifier.height(8.dp))
                    Text("الملاحظون", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                }

                if (observerLines.isEmpty()) {
                    item { EmptyHint("لم تُكتب أسماء الملاحظين لهذا اليوم — اضغط على اليوم من «سجل الغياب» واكتبها.") }
                } else {
                    items(observerLines, key = { it.first }) { (committee, names) ->
                        Card(
                            modifier = Modifier.fillMaxWidth(),
                            colors = CardDefaults.cardColors(containerColor = Color.White),
                            shape = RoundedCornerShape(10.dp)
                        ) {
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(horizontal = 12.dp, vertical = 8.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Text(
                                    text = committee,
                                    style = MaterialTheme.typography.labelLarge,
                                    color = Brand,
                                    fontWeight = FontWeight.Bold,
                                    modifier = Modifier.width(80.dp)
                                )
                                Text(
                                    text = names,
                                    style = MaterialTheme.typography.bodyMedium,
                                    maxLines = 2,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                    }
                }

                item {
                    Spacer(Modifier.height(10.dp))
                    Text("الغائبون", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(4.dp))
                }

                if (dayRecords.isEmpty()) {
                    item { EmptyHint("لا يوجد غياب مسجّل في هذا اليوم.") }
                } else {
                    items(dayRecords, key = { it.absenceId }) { record ->
                        RecordCard(record = record)
                    }
                }
            } else {
                item {
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = BrandLight),
                        shape = RoundedCornerShape(14.dp)
                    ) {
                        Column(Modifier.padding(14.dp)) {
                            Text(
                                text = "إجمالي الغياب",
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Bold
                            )
                            Text(
                                text = "${summaries.size} تلميذاً غابوا خلال ${days.size} يوم مسجّل",
                                style = MaterialTheme.typography.bodyMedium
                            )
                        }
                    }
                    Spacer(Modifier.height(6.dp))
                }

                if (summaries.isEmpty()) {
                    item { EmptyHint("لا يوجد غياب مسجّل حتى الآن.") }
                } else {
                    items(summaries, key = { it.studentName + it.seat + it.committee }) { summary ->
                        Card(
                            modifier = Modifier.fillMaxWidth(),
                            colors = CardDefaults.cardColors(containerColor = Color.White),
                            shape = RoundedCornerShape(12.dp)
                        ) {
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .padding(horizontal = 12.dp, vertical = 10.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                NumberBadge(
                                    text = if (summary.seat > 0) summary.seat.toString() else "—",
                                    color = DangerRed
                                )
                                Spacer(Modifier.width(10.dp))
                                Column(Modifier.weight(1f)) {
                                    Text(
                                        text = summary.studentName,
                                        style = MaterialTheme.typography.titleMedium,
                                        fontWeight = FontWeight.SemiBold,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                    Text(
                                        text = committeeLabel(summary.committee),
                                        style = MaterialTheme.typography.labelMedium,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant
                                    )
                                    Text(
                                        text = "أيام: " + summary.days.joinToString("، ") { Dates.short(it) },
                                        style = MaterialTheme.typography.labelSmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                                        maxLines = 2,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                    Text(
                                        text = summary.dayCount.toString(),
                                        style = MaterialTheme.typography.titleLarge,
                                        color = DangerRed,
                                        fontWeight = FontWeight.Bold
                                    )
                                    Text(
                                        text = "يوم",
                                        style = MaterialTheme.typography.labelSmall,
                                        color = MaterialTheme.colorScheme.onSurfaceVariant
                                    )
                                }
                            }
                        }
                    }
                }

                item {
                    Spacer(Modifier.height(14.dp))
                    Text("أيام الغياب والملاحظون", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                    Text(
                        text = "اضغط على اليوم لعرض غيابه وملاحظيه",
                        style = MaterialTheme.typography.labelMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(6.dp))
                }

                items(days, key = { "day" + it.id }) { day ->
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = Color.White),
                        shape = RoundedCornerShape(12.dp),
                        onClick = { onOpenDay(day.date) }
                    ) {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(12.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(Modifier.weight(1f)) {
                                Text(
                                    text = Dates.full(day.date),
                                    style = MaterialTheme.typography.bodyMedium,
                                    fontWeight = FontWeight.SemiBold
                                )
                                val committeesWithObservers = observerCounts[day.id] ?: 0
                                Text(
                                    text = if (committeesWithObservers == 0) {
                                        "لم تُكتب أسماء الملاحظين"
                                    } else {
                                        "ملاحظون في $committeesWithObservers لجنة"
                                    },
                                    style = MaterialTheme.typography.labelMedium,
                                    color = if (committeesWithObservers == 0) {
                                        MaterialTheme.colorScheme.onSurfaceVariant
                                    } else {
                                        Brand
                                    }
                                )
                            }
                            Text(
                                text = (allRecords.count { it.date == day.date }).toString() + " غائب",
                                style = MaterialTheme.typography.labelMedium,
                                color = DangerRed
                            )
                        }
                    }
                }
            }
        }
    }
}

private data class StatsData(
    val days: List<Day>,
    val observerCounts: Map<Long, Int>,
    val records: List<AbsenceRecord>
)

private data class DayDetails(
    val records: List<AbsenceRecord>,
    val observers: Map<Int, List<String>>
)

@Composable
private fun RecordCard(record: AbsenceRecord) {
    Card(
        modifier = Modifier.fillMaxWidth(),
        colors = CardDefaults.cardColors(containerColor = Color.White),
        shape = RoundedCornerShape(12.dp)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 12.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            NumberBadge(text = if (record.seat > 0) record.seat.toString() else "—", color = DangerRed)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(
                    text = record.studentName,
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Text(
                    text = committeeLabel(record.committee) + " • سجّل ${record.markedAt}",
                    style = MaterialTheme.typography.labelMedium,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
        }
    }
}
