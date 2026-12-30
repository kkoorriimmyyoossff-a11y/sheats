package eg.kontrol.attendance.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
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
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.core.ArabicText
import eg.kontrol.attendance.core.Dates
import eg.kontrol.attendance.core.ObserversText
import eg.kontrol.attendance.data.Day
import eg.kontrol.attendance.data.Db
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ObserversScreen(
    db: Db,
    date: String,
    onBack: () -> Unit,
    onDataChanged: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var day by remember { mutableStateOf<Day?>(null) }
    var committees by remember { mutableStateOf(emptyList<Int>()) }
    var assignments by remember { mutableStateOf(mapOf<Int, List<String>>()) }
    var history by remember { mutableStateOf(emptyList<String>()) }
    var hasPreviousDay by remember { mutableStateOf(false) }
    var query by remember { mutableStateOf("") }
    var message by remember { mutableStateOf<String?>(null) }
    var confirmClear by remember { mutableStateOf(false) }
    var loading by remember { mutableStateOf(true) }

    LaunchedEffect(date) {
        val loaded = withContext(Dispatchers.IO) {
            val loadedDay = db.dayOf(date)
            val studentCommittees = db.students().map { it.committee }
            val saved = loadedDay?.let { db.observersOfDay(it.id) } ?: emptyMap()
            LoadedObservers(
                day = loadedDay,
                // نضيف لجان الملاحظين المحفوظة أيضاً حتى تظهر الأسماء القديمة أو «بدون لجنة»
                committees = (studentCommittees + saved.keys).distinct().sorted(),
                assignments = saved,
                history = db.observerNameHistory(),
                previousDayName = db.days().firstOrNull { it.date < date }?.date
            )
        }
        day = loaded.day
        committees = loaded.committees
        assignments = loaded.assignments
        history = loaded.history
        hasPreviousDay = loaded.previousDayName != null
        loading = false
    }

    fun update(committee: Int, slot: Int, value: String) {
        val current = (assignments[committee] ?: listOf("", "")).toMutableList()
        while (current.size < ObserversText.PER_COMMITTEE) current.add("")
        current[slot] = value
        assignments = assignments + (committee to current)
        val currentDay = day ?: return
        scope.launch {
            withContext(Dispatchers.IO) { db.setObserver(currentDay.id, committee, slot + 1, value) }
        }
    }

    fun copyPrevious() {
        val currentDay = day ?: return
        scope.launch {
            val copied = withContext(Dispatchers.IO) { db.copyObserversFromPreviousDay(currentDay.id, date) }
            assignments = withContext(Dispatchers.IO) { db.observersOfDay(currentDay.id) }
            message = if (copied == 0) "لا توجد أسماء جديدة تُنسخ من اليوم السابق." else "تم نسخ $copied اسماً من اليوم السابق في الخانات الفارغة."
            onDataChanged()
        }
    }

    val visible = remember(committees, assignments, query) {
        if (query.trim().isEmpty()) committees
        else committees.filter { committee ->
            committee.toString().contains(query.trim()) ||
                (assignments[committee] ?: emptyList()).any { ArabicText.searchKey(it).contains(ArabicText.searchKey(query)) }
        }
    }

    val completed = ObserversText.completed(assignments, committees)
    val assigned = ObserversText.assigned(assignments, committees)

    ScreenScaffold(
        title = "الملاحظون",
        subtitle = "${Dates.full(date)} — $completed لجنة مكتملة من ${committees.size}",
        onBack = onBack,
        actions = {
            if (day != null) {
                IconButton(onClick = { copyPrevious() }, enabled = hasPreviousDay) {
                    Icon(Icons.Filled.Refresh, contentDescription = "نسخ من اليوم السابق")
                }
                IconButton(onClick = { confirmClear = true }) {
                    Icon(Icons.Filled.Delete, contentDescription = "مسح ملاحظين اليوم")
                }
            }
        }
    ) { padding ->
        if (loading) {
            Box(Modifier.fillMaxSize().padding(padding), contentAlignment = Alignment.Center) {
                Text("جارٍ التحميل…")
            }
            return@ScreenScaffold
        }

        if (day == null) {
            Column(Modifier.fillMaxSize().padding(padding).padding(16.dp)) {
                InfoBanner(
                    text = "لا يوجد يوم مفتوح بتاريخ ${Dates.short(date)}. افتح «يوم جديد» أولاً من شاشة الغياب ثم اكتب الملاحظين.",
                    tone = BannerTone.WARNING
                )
            }
            return@ScreenScaffold
        }

        LazyColumn(
            modifier = Modifier.fillMaxSize().padding(padding),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            item {
                Card(
                    modifier = Modifier.fillMaxWidth(),
                    colors = CardDefaults.cardColors(containerColor = BrandLight),
                    shape = RoundedCornerShape(14.dp)
                ) {
                    Column(Modifier.padding(14.dp)) {
                        Text(
                            text = "ملاحظان لكل لجنة",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold
                        )
                        Spacer(Modifier.height(2.dp))
                        Text(
                            text = "مكتمل: $completed لجنة • بدأ التسجيل في: $assigned لجنة • الباقي بلا ملاحظين.",
                            style = MaterialTheme.typography.bodyMedium
                        )
                        Spacer(Modifier.height(6.dp))
                        Text(
                            text = "اكتب الاسم في الخانة، ولو سبق كتابته هيظهر كاقتراح تكدر تختاره. الحفظ تلقائي.",
                            style = MaterialTheme.typography.labelMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        if (hasPreviousDay) {
                            Spacer(Modifier.height(8.dp))
                            Button(
                                onClick = { copyPrevious() },
                                colors = ButtonDefaults.buttonColors(containerColor = Brand)
                            ) {
                                Icon(Icons.Filled.Refresh, contentDescription = null)
                                Spacer(Modifier.width(6.dp))
                                Text("نسخ من اليوم السابق")
                            }
                        }
                    }
                }
                Spacer(Modifier.height(8.dp))
            }

            message?.let { text ->
                item { InfoBanner(text = text, tone = BannerTone.SUCCESS) }
            }

            item {
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it },
                    modifier = Modifier.fillMaxWidth(),
                    placeholder = { Text("بحث برقم اللجنة أو اسم الملاحظ") },
                    leadingIcon = { Icon(Icons.Filled.Search, contentDescription = null) },
                    singleLine = true,
                    shape = RoundedCornerShape(12.dp)
                )
                Spacer(Modifier.height(6.dp))
            }

            if (committees.isEmpty()) {
                item { EmptyHint("لا توجد لجان — استورد ملف التلاميذ أولاً.") }
            } else if (visible.isEmpty()) {
                item { EmptyHint("لا توجد لجنة مطابقة للبحث.") }
            }

            items(visible, key = { it }) { committee ->
                val values = assignments[committee] ?: listOf("", "")
                Card(
                    modifier = Modifier.fillMaxWidth(),
                    colors = CardDefaults.cardColors(containerColor = Color.White),
                    shape = RoundedCornerShape(12.dp)
                ) {
                    Column(Modifier.padding(horizontal = 12.dp, vertical = 10.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            NumberBadge(
                                text = if (committee > 0) committee.toString() else "—",
                                color = if (values.any { it.isNotBlank() }) BrandDark else Color(0xFF9AA7AE)
                            )
                            Spacer(Modifier.width(8.dp))
                            Text(
                                text = ObserversText.label(committee),
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.SemiBold,
                                modifier = Modifier.weight(1f)
                            )
                            if (values.count { it.isNotBlank() } >= ObserversText.PER_COMMITTEE) {
                                Text(
                                    text = "مكتمل",
                                    color = SuccessGreen,
                                    style = MaterialTheme.typography.labelMedium
                                )
                            }
                        }
                        Spacer(Modifier.height(6.dp))
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            for (slot in 0 until ObserversText.PER_COMMITTEE) {
                                ObserverField(
                                    value = values.getOrElse(slot) { "" },
                                    label = if (slot == 0) "الملاحظ الأول" else "الملاحظ الثاني",
                                    history = history,
                                    modifier = Modifier.weight(1f),
                                    onValueChange = { update(committee, slot, it) }
                                )
                            }
                        }
                    }
                }
            }
        }
    }

    if (confirmClear) {
        AlertDialog(
            onDismissRequest = { confirmClear = false },
            title = { Text("مسح ملاحظين اليوم") },
            text = { Text("سيتم حذف كل أسماء الملاحظين المسجّلة في ${Dates.full(date)}. الغياب نفسه لا يتأثر.") },
            confirmButton = {
                TextButton(onClick = {
                    confirmClear = false
                    val currentDay = day ?: return@TextButton
                    scope.launch {
                        withContext(Dispatchers.IO) { db.clearDayObservers(currentDay.id) }
                        assignments = emptyMap()
                        message = "تم مسح أسماء الملاحظين لهذا اليوم."
                        onDataChanged()
                    }
                }) { Text("مسح", color = DangerRed) }
            },
            dismissButton = { TextButton(onClick = { confirmClear = false }) { Text("إلغاء") } }
        )
    }
}

private data class LoadedObservers(
    val day: Day?,
    val committees: List<Int>,
    val assignments: Map<Int, List<String>>,
    val history: List<String>,
    val previousDayName: String?
)

/** خانة اسم ملاحظ واحدة مع اقتراحات من الأسماء السابقة. */
@Composable
private fun ObserverField(
    value: String,
    label: String,
    history: List<String>,
    modifier: Modifier = Modifier,
    onValueChange: (String) -> Unit
) {
    var focused by remember { mutableStateOf(false) }
    val suggestions = remember(history, value) {
        val key = ArabicText.searchKey(value)
        if (key.length < 2) emptyList()
        else history
            .filter { ArabicText.searchKey(it).contains(key) && ArabicText.searchKey(it) != key }
            .take(4)
    }

    Box(modifier) {
        OutlinedTextField(
            value = value,
            onValueChange = onValueChange,
            modifier = Modifier
                .fillMaxWidth()
                .onFocusChanged { focused = it.isFocused },
            label = { Text(label, style = MaterialTheme.typography.labelSmall) },
            singleLine = true,
            shape = RoundedCornerShape(10.dp)
        )
        DropdownMenu(
            expanded = focused && suggestions.isNotEmpty(),
            onDismissRequest = { focused = false }
        ) {
            suggestions.forEach { name ->
                DropdownMenuItem(
                    text = { Text(name) },
                    onClick = {
                        onValueChange(name)
                        focused = false
                    }
                )
            }
        }
    }
}
