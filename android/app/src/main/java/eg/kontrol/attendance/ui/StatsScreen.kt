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
import eg.kontrol.attendance.data.AbsenceRecord
import eg.kontrol.attendance.data.AbsenceSummary
import eg.kontrol.attendance.data.Day
import eg.kontrol.attendance.data.Db
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun StatsScreen(db: Db, version: Int, onBack: () -> Unit) {
    val context = LocalContext.current
    var specificDay by remember { mutableStateOf(false) }
    var selectedDate by remember { mutableStateOf<String?>(null) }

    var days by remember { mutableStateOf(emptyList<Day>()) }
    var allRecords by remember { mutableStateOf(emptyList<AbsenceRecord>()) }
    var dayRecords by remember { mutableStateOf(emptyList<AbsenceRecord>()) }
    var loading by remember { mutableStateOf(true) }

    LaunchedEffect(version) {
        val loaded = withContext(Dispatchers.IO) { db.days() to db.allRecords() }
        days = loaded.first
        allRecords = loaded.second
        if (selectedDate == null) selectedDate = days.firstOrNull()?.date
        loading = false
    }

    LaunchedEffect(selectedDate, specificDay, version) {
        val date = selectedDate
        if (!specificDay || date == null) {
            dayRecords = emptyList()
            return@LaunchedEffect
        }
        dayRecords = withContext(Dispatchers.IO) { db.recordsOfDate(date) }
    }

    val summaries: List<AbsenceSummary> = remember(allRecords) { AbsenceStats.summarize(allRecords) }
    val dayGroup = remember(dayRecords, selectedDate, days) {
        val date = selectedDate ?: ""
        val observers = days.firstOrNull { it.date == date }?.observers ?: ""
        Triple(date, dayRecords, observers)
    }

    fun shareText() {
        val text = if (specificDay) {
            val date = selectedDate ?: return
            val observers = days.firstOrNull { it.date == date }?.observers ?: ""
            val title = "إحصائية غياب ${Dates.full(date)}"
            val builder = StringBuilder(title).append('\n')
            if (observers.isNotBlank()) builder.append("الملاحظون: ").append(observers).append('\n')
            builder.append("عدد الغائبين: ").append(dayRecords.size).append("\n------------------------------\n")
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
                    val (date, records, observers) = dayGroup
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = Color.White),
                        shape = RoundedCornerShape(14.dp)
                    ) {
                        Column(Modifier.padding(14.dp)) {
                            Text(
                                text = if (date.isEmpty()) "اختر يوماً" else Dates.full(date),
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = "عدد الغائبين: ${records.size}",
                                style = MaterialTheme.typography.bodyMedium,
                                color = DangerRed,
                                fontWeight = FontWeight.SemiBold
                            )
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = if (observers.isBlank()) "لم تُكتب أسماء الملاحظين لهذا اليوم." else "الملاحظون: $observers",
                                style = MaterialTheme.typography.bodyMedium,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                        }
                    }
                    Spacer(Modifier.height(6.dp))
                }

                if (dayRecords.isEmpty()) {
                    item { EmptyHint("لا يوجد غياب مسجّل في هذا اليوم.") }
                } else {
                    items(dayRecords, key = { it.absenceId }) { record ->
                        RecordCard(record = record, showDate = false)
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
                    Text("الملاحظون يوماً بيوم", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(6.dp))
                }

                items(days, key = { "obs" + it.id }) { day ->
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = Color.White),
                        shape = RoundedCornerShape(12.dp)
                    ) {
                        Column(Modifier.padding(12.dp)) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Text(
                                    text = Dates.full(day.date),
                                    style = MaterialTheme.typography.bodyMedium,
                                    fontWeight = FontWeight.SemiBold,
                                    modifier = Modifier.weight(1f)
                                )
                                Text(
                                    text = (allRecords.count { it.date == day.date }).toString() + " غائب",
                                    style = MaterialTheme.typography.labelMedium,
                                    color = DangerRed
                                )
                            }
                            if (day.observers.isNotBlank()) {
                                Spacer(Modifier.height(2.dp))
                                Text(
                                    text = "الملاحظون: " + day.observers.replace('\n', '،'),
                                    style = MaterialTheme.typography.labelMedium,
                                    color = Brand
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun RecordCard(record: AbsenceRecord, showDate: Boolean) {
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
                if (showDate) {
                    Text(
                        text = Dates.full(record.date),
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
            }
        }
    }
}
