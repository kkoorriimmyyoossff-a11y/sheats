package eg.kontrol.attendance.ui

import androidx.compose.foundation.background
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
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Share
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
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
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.core.AbsenceStats
import eg.kontrol.attendance.core.Dates
import eg.kontrol.attendance.data.AbsenceRecord
import eg.kontrol.attendance.data.Day
import eg.kontrol.attendance.data.Db
import eg.kontrol.attendance.data.Student
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

private data class AbsenceData(
    val day: Day? = null,
    val students: List<Student> = emptyList(),
    val records: List<AbsenceRecord> = emptyList()
)

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AbsenceScreen(
    db: Db,
    date: String,
    onBack: () -> Unit,
    onDataChanged: () -> Unit,
    onOpenLog: () -> Unit,
    onOpenStats: () -> Unit
) {
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    val today = remember { Dates.todayKey() }

    var day by remember { mutableStateOf<Day?>(null) }
    var students by remember { mutableStateOf(emptyList<Student>()) }
    var absentIds by remember { mutableStateOf(setOf<Long>()) }
    var markedTimes by remember { mutableStateOf(mapOf<Long, String>()) }
    var observers by remember { mutableStateOf("") }
    var loading by remember { mutableStateOf(true) }
    var observersReady by remember { mutableStateOf(false) }
    var query by remember { mutableStateOf("") }
    var menuOpen by remember { mutableStateOf(false) }
    var confirmClear by remember { mutableStateOf(false) }

    LaunchedEffect(date) {
        loading = true
        val data = withContext(Dispatchers.IO) {
            val loadedDay = db.dayOf(date)
            AbsenceData(
                day = loadedDay,
                students = db.students(),
                records = if (loadedDay != null) db.recordsOfDay(loadedDay.id) else emptyList()
            )
        }
        day = data.day
        students = data.students
        absentIds = data.records.map { it.studentId }.toSet()
        markedTimes = data.records.associate { it.studentId to it.markedAt }
        observers = data.day?.observers ?: ""
        observersReady = data.day != null
        loading = false
    }

    // حفظ الملاحظين تلقائياً بعد توقف الكتابة
    LaunchedEffect(observers, observersReady) {
        val currentDay = day
        if (!observersReady || currentDay == null) return@LaunchedEffect
        delay(600)
        withContext(Dispatchers.IO) { db.setObservers(currentDay.id, observers) }
        onDataChanged()
    }

    fun openNewDay() {
        scope.launch {
            val created = withContext(Dispatchers.IO) { db.openDay(date, Dates.nowStamp()) }
            day = created
            observers = created.observers
            observersReady = true
            onDataChanged()
        }
    }

    fun toggle(student: Student) {
        val currentDay = day ?: return
        scope.launch {
            val time = Dates.nowTime()
            val becameAbsent = withContext(Dispatchers.IO) { db.toggleAbsence(currentDay.id, student, time) }
            absentIds = if (becameAbsent) absentIds + student.id else absentIds - student.id
            markedTimes = if (becameAbsent) markedTimes + (student.id to time) else markedTimes - student.id
            onDataChanged()
        }
    }

    val visible = remember(students, query) {
        if (query.trim().isEmpty()) students else students.filter { studentMatches(it, query) }
    }

    ScreenScaffold(
        title = if (date == today) "غياب النهاردة" else "غياب ${Dates.short(date)}",
        subtitle = Dates.full(date),
        onBack = onBack,
        actions = {
            IconButton(onClick = onOpenStats) {
                Icon(Icons.Filled.DateRange, contentDescription = "الإحصائية")
            }
            IconButton(onClick = onOpenLog) {
                Icon(Icons.Filled.Search, contentDescription = "سجل الغياب")
            }
            if (day != null) {
                IconButton(onClick = { menuOpen = true }) {
                    Icon(Icons.Filled.MoreVert, contentDescription = "المزيد")
                }
                DropdownMenu(expanded = menuOpen, onDismissRequest = { menuOpen = false }) {
                    DropdownMenuItem(
                        text = { Text("مسح غياب اليوم بالكامل") },
                        onClick = {
                            menuOpen = false
                            confirmClear = true
                        }
                    )
                }
            }
        }
    ) { padding ->
        if (loading) {
            Column(
                Modifier
                    .fillMaxSize()
                    .padding(padding),
                verticalArrangement = Arrangement.Center,
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Text("جارٍ التحميل…")
            }
            return@ScreenScaffold
        }

        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            item {
                if (day == null) {
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        shape = RoundedCornerShape(16.dp),
                        colors = CardDefaults.cardColors(containerColor = Color.White)
                    ) {
                        Column(Modifier.padding(16.dp)) {
                            Text(
                                text = if (date == today) "يوم جديد" else "يوم غير مسجّل",
                                style = MaterialTheme.typography.titleLarge,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.height(6.dp))
                            Text(
                                text = if (date == today) {
                                    "اضغط «يوم جديد» لفتح يوم ${Dates.short(date)} وتسجيل غياب التلاميذ فيه. " +
                                        "التاريخ والوقت يُؤخذان من ساعة الموبايل."
                                } else {
                                    "لا توجد أيام مسجّلة بهذا التاريخ — لا يمكن تسجيل غياب في يوم قديم لم يُفتح."
                                },
                                style = MaterialTheme.typography.bodyMedium,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                            if (date == today) {
                                Spacer(Modifier.height(12.dp))
                                Button(
                                    onClick = { openNewDay() },
                                    colors = ButtonDefaults.buttonColors(containerColor = BrandDark)
                                ) {
                                    Icon(Icons.Filled.Add, contentDescription = null)
                                    Spacer(Modifier.width(6.dp))
                                    Text("يوم جديد", fontWeight = FontWeight.Bold)
                                }
                            }
                        }
                    }
                    Spacer(Modifier.height(12.dp))
                } else {
                    // ملخص اليوم
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                        DayTile("غائبون", absentIds.size.toString(), Modifier.weight(1f), DangerRed)
                        DayTile("التلاميذ", students.size.toString(), Modifier.weight(1f), BrandDark)
                        DayTile("حضر", (students.size - absentIds.size).coerceAtLeast(0).toString(), Modifier.weight(1f), SuccessGreen)
                    }
                    Spacer(Modifier.height(8.dp))
                    Text(
                        text = "افتُتح الساعة ${day?.openedAt ?: ""}",
                        style = MaterialTheme.typography.labelMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(10.dp))

                    OutlinedTextField(
                        value = observers,
                        onValueChange = { observers = it },
                        label = { Text("الملاحظون في هذا اليوم") },
                        placeholder = { Text("اكتب أسماء الملاحظين، كل اسم في سطر") },
                        modifier = Modifier.fillMaxWidth(),
                        minLines = 2,
                        maxLines = 4,
                        shape = RoundedCornerShape(12.dp)
                    )
                    Spacer(Modifier.height(10.dp))

                    OutlinedTextField(
                        value = query,
                        onValueChange = { query = it },
                        placeholder = { Text("بحث سريع: اسم أو رقم جلوس") },
                        leadingIcon = { Icon(Icons.Filled.Search, contentDescription = null) },
                        modifier = Modifier.fillMaxWidth(),
                        singleLine = true,
                        shape = RoundedCornerShape(12.dp)
                    )
                    Spacer(Modifier.height(10.dp))
                    InfoBanner(
                        text = "اضغط على التلميذ ليُسجَّل غائباً، واضغط مرة أخرى لإلغاء الغياب. التسجيل بوقت الموبايل.",
                        tone = BannerTone.INFO
                    )
                    Spacer(Modifier.height(6.dp))
                }
            }

            if (day != null) {
                if (visible.isEmpty()) {
                    item { EmptyHint("لا يوجد تلميذ مطابق للبحث.") }
                }
                items(visible, key = { it.id }) { student ->
                    val isAbsent = student.id in absentIds
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(
                            containerColor = if (isAbsent) DangerLight else Color.White
                        ),
                        shape = RoundedCornerShape(12.dp),
                        onClick = { toggle(student) }
                    ) {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(horizontal = 12.dp, vertical = 10.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            NumberBadge(
                                text = if (student.seat > 0) student.seat.toString() else "—",
                                color = if (isAbsent) DangerRed else BrandDark
                            )
                            Spacer(Modifier.width(10.dp))
                            Column(Modifier.weight(1f)) {
                                Text(
                                    text = student.name,
                                    style = MaterialTheme.typography.titleMedium,
                                    fontWeight = FontWeight.SemiBold,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Text(
                                    text = committeeLabel(student.committee) +
                                        (student.className.takeIf { it.isNotBlank() }?.let { " • فصل $it" } ?: ""),
                                    style = MaterialTheme.typography.labelMedium,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                            if (isAbsent) {
                                Column(horizontalAlignment = Alignment.End) {
                                    Text(
                                        text = "غائب",
                                        color = DangerRed,
                                        style = MaterialTheme.typography.labelLarge,
                                        fontWeight = FontWeight.Bold
                                    )
                                    Text(
                                        text = markedTimes[student.id] ?: "",
                                        color = DangerRed,
                                        style = MaterialTheme.typography.labelSmall
                                    )
                                }
                            } else {
                                Text(
                                    text = "حاضر",
                                    color = SuccessGreen,
                                    style = MaterialTheme.typography.labelLarge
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
            title = { Text("مسح غياب اليوم") },
            text = { Text("سيتم حذف كل تسجيلات الغياب في ${Dates.full(date)}. هل أنت متأكد؟") },
            confirmButton = {
                TextButton(onClick = {
                    confirmClear = false
                    val currentDay = day ?: return@TextButton
                    scope.launch {
                        withContext(Dispatchers.IO) { db.clearDayAbsences(currentDay.id) }
                        absentIds = emptySet()
                        markedTimes = emptyMap()
                        onDataChanged()
                    }
                }) { Text("مسح", color = DangerRed) }
            },
            dismissButton = {
                TextButton(onClick = { confirmClear = false }) { Text("إلغاء") }
            }
        )
    }
}

@Composable
private fun DayTile(title: String, value: String, modifier: Modifier = Modifier, tint: Color) {
    Card(
        modifier = modifier,
        colors = CardDefaults.cardColors(containerColor = Color.White),
        shape = RoundedCornerShape(14.dp)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 10.dp),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            Text(value, style = MaterialTheme.typography.titleLarge, color = tint, fontWeight = FontWeight.Bold)
            Text(
                title,
                style = MaterialTheme.typography.labelSmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun LogScreen(
    db: Db,
    version: Int,
    onBack: () -> Unit,
    onOpenDay: (String) -> Unit,
    onDataChanged: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var days by remember { mutableStateOf(emptyList<Day>()) }
    var counts by remember { mutableStateOf(mapOf<Long, Int>()) }
    var pendingDelete by remember { mutableStateOf<Day?>(null) }
    var reload by remember { mutableStateOf(0) }

    LaunchedEffect(version, reload) {
        val loaded = withContext(Dispatchers.IO) { db.days() to db.absenceCountsByDay() }
        days = loaded.first
        counts = loaded.second
    }

    val today = remember { Dates.todayKey() }

    ScreenScaffold(
        title = "سجل الغياب",
        subtitle = "${days.size} يوم مسجّل",
        onBack = onBack,
        actions = {
            IconButton(onClick = {
                scope.launch {
                    withContext(Dispatchers.IO) { db.openDay(today, Dates.nowStamp()) }
                    reload += 1
                    onDataChanged()
                    onOpenDay(today)
                }
            }) {
                Icon(Icons.Filled.Add, contentDescription = "يوم جديد")
            }
        }
    ) { padding ->
        if (days.isEmpty()) {
            Column(Modifier.fillMaxSize().padding(padding)) {
                EmptyHint("لا توجد أيام مسجّلة بعد. اضغط + بالأعلى لفتح يوم جديد بتاريخ النهاردة.")
            }
        } else {
            LazyColumn(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(padding),
                contentPadding = PaddingValues(start = 16.dp, end = 16.dp, top = 12.dp, bottom = 28.dp),
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                items(days, key = { it.id }) { day ->
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = Color.White),
                        shape = RoundedCornerShape(12.dp),
                        onClick = { onOpenDay(day.date) }
                    ) {
                        Row(
                            modifier = Modifier
                                .fillMaxWidth()
                                .padding(horizontal = 12.dp, vertical = 12.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Column(Modifier.weight(1f)) {
                                Text(
                                    text = Dates.relative(day.date),
                                    style = MaterialTheme.typography.titleMedium,
                                    fontWeight = FontWeight.SemiBold
                                )
                                Text(
                                    text = "${Dates.full(day.date)} • افتُتح ${day.openedAt}",
                                    style = MaterialTheme.typography.labelMedium,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                                if (day.observers.isNotBlank()) {
                                    Text(
                                        text = "الملاحظون: " + day.observers.replace('\n', '،'),
                                        style = MaterialTheme.typography.labelMedium,
                                        color = Brand,
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }
                            }
                            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                Text(
                                    text = (counts[day.id] ?: 0).toString(),
                                    style = MaterialTheme.typography.titleLarge,
                                    color = DangerRed,
                                    fontWeight = FontWeight.Bold
                                )
                                Text(
                                    text = "غائب",
                                    style = MaterialTheme.typography.labelSmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                            IconButton(onClick = { pendingDelete = day }) {
                                Icon(Icons.Filled.Delete, contentDescription = "حذف اليوم", tint = DangerRed)
                            }
                        }
                    }
                }
            }
        }
    }

    pendingDelete?.let { day ->
        AlertDialog(
            onDismissRequest = { pendingDelete = null },
            title = { Text("حذف يوم ${Dates.short(day.date)}") },
            text = { Text("سيتم حذف اليوم وكل تسجيلات الغياب والملاحظين فيه. لا يمكن الرجوع بعد الحذف.") },
            confirmButton = {
                TextButton(onClick = {
                    val id = day.id
                    pendingDelete = null
                    scope.launch {
                        withContext(Dispatchers.IO) { db.deleteDay(id) }
                        reload += 1
                        onDataChanged()
                    }
                }) { Text("حذف", color = DangerRed) }
            },
            dismissButton = { TextButton(onClick = { pendingDelete = null }) { Text("إلغاء") } }
        )
    }
}
