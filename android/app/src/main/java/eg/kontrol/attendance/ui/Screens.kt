package eg.kontrol.attendance.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.List
import androidx.compose.material.icons.filled.Person
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Share
import androidx.compose.material3.Button
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.data.ComponentDef
import eg.kontrol.attendance.data.GradeData
import eg.kontrol.attendance.data.Overview
import eg.kontrol.attendance.data.Snapshot
import eg.kontrol.attendance.data.Student
import eg.kontrol.attendance.data.committeeLabel
import eg.kontrol.attendance.data.gradeShort
import eg.kontrol.attendance.data.levelStats
import eg.kontrol.attendance.data.maxText
import eg.kontrol.attendance.data.outcomeStats
import eg.kontrol.attendance.data.overview
import eg.kontrol.attendance.data.percentText
import eg.kontrol.attendance.data.periodLabel
import eg.kontrol.attendance.data.studentStats
import eg.kontrol.attendance.data.subjectStats
import eg.kontrol.attendance.data.termLabel

private val Periods = listOf("mid", "annual", "second")
private val ScreenModifier: Modifier = Modifier.fillMaxSize().padding(horizontal = 12.dp)

/** الرئيسية: كرت ملخص شامل + كروت تفتح كل شاشات البرنامج. */
@Composable
fun HomeScreen(snap: Snapshot, onOpen: (String) -> Unit) {
    val o: Overview = remember(snap) { snap.overview() }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(2.dp)) {
        item {
            SectionCard("ملخص المدرسة", snap.school.school) {
                Column {
                    StatPair("التلاميذ", o.students.total.toString(), "اكتمل رصدهم", o.students.complete.toString())
                    StatPair("نسبة اكتمال التلاميذ", "${o.students.percent}٪", "رصد جزئي", o.students.partial.toString())
                    StatPair("لم يُرصد بعد", o.students.none.toString(), "درجات لم تُرصد", o.students.missingGrades.toString())
                    StatPair("المواد", o.subjects.total.toString(), "اكتمل رصدها", o.subjects.complete.toString())
                    StatPair("نسبة اكتمال المواد", "${o.subjects.percent}٪", "رصد جزئي للمواد", o.subjects.partial.toString())
                    StatPair("اللجان", o.committees.toString(), "الصفوف", o.grades.size.toString())
                }
            }
        }
        item { VerticalGap(6) }
        item { Text("الشاشات", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, color = BrandDark) }
        item {
            Row(Modifier.fillMaxWidth()) {
                Box(Modifier.weight(1f)) { NavCard(Icons.Filled.Person, "التلاميذ", "${o.students.total} تلميذ") { onOpen("students") } }
                Box(Modifier.weight(1f)) { NavCard(Icons.Filled.List, "رصد الدرجات", "${o.students.complete} مكتمل") { onOpen("marks") } }
            }
        }
        item {
            Row(Modifier.fillMaxWidth()) {
                Box(Modifier.weight(1f)) { NavCard(Icons.Filled.DateRange, "الطباعة", "${o.outcomes.sumOf { it.count }} نتيجة") { onOpen("print") } }
                Box(Modifier.weight(1f)) { NavCard(Icons.Filled.Search, "الجلوس واللجان", "${o.committees} لجنة") { onOpen("committees") } }
            }
        }
        item {
            Row(Modifier.fillMaxWidth()) {
                Box(Modifier.weight(1f)) { NavCard(Icons.Filled.Share, "النسخ والبيانات", snap.generatedAt) { onOpen("backup") } }
                Box(Modifier.weight(1f)) { NavCard(Icons.Filled.List, "الإعدادات والدعم", snap.school.year) { onOpen("settings") } }
            }
        }
        item {
            SectionCard("الصفوف") {
                Column {
                    Row(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
                        HeaderCell("الصف", 96.dp); HeaderCell("تلاميذ", 62.dp)
                        HeaderCell("اكتمل", 62.dp); HeaderCell("مواد", 62.dp)
                    }
                    o.grades.forEach { g ->
                        Row(Modifier.fillMaxWidth().padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
                            Text(gradeShort(g.grade), style = MaterialTheme.typography.bodySmall, modifier = Modifier.width(96.dp))
                            PlainCell(g.students.total.toString(), 62.dp)
                            PlainCell(g.students.complete.toString(), 62.dp)
                            PlainCell("${g.subjects.complete} / ${g.subjects.total}", 62.dp)
                        }
                    }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

@Composable
private fun HeaderCell(text: String, width: Dp) {
    Text(text, style = MaterialTheme.typography.labelMedium, fontWeight = FontWeight.Bold, color = BrandDark, modifier = Modifier.width(width))
}

@Composable
private fun PlainCell(text: String, width: Dp) {
    Text(number(text), style = MaterialTheme.typography.bodySmall, modifier = Modifier.width(width))
}

@Composable
private fun GradeDropdown(grade: Int, onGrade: (Int) -> Unit) {
    DropdownSelector("الصف", (1..6).map { gradeShort(it) }, grade - 1) { onGrade(it + 1) }
}

/** التلاميذ: قائمة منسدلة للجنة والصف + بحث + صفوف مرتبة، والضغط يفتح جدول التلميذ. */
@Composable
fun StudentsScreen(snap: Snapshot, grade: Int, onGrade: (Int) -> Unit, onBack: () -> Unit, onOpenStudent: (Long) -> Unit) {
    val g = snap.grade(grade)
    Column(Modifier.fillMaxSize()) {
        ScreenHeader("التلاميذ", g?.name, onBack)
        if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف"); return@Column }
        var query by remember { mutableStateOf("") }
        var committee by remember { mutableStateOf(0) }
        val labels = listOf("كل اللجان") + g.committees.map { committeeLabel(it.number) } + listOf("بدون لجنة")
        val withoutIndex = labels.size - 1
        val filtered = g.students.filter { st ->
            val wanted = when {
                committee == 0 -> true
                committee == withoutIndex -> st.committee <= 0
                else -> st.committee == g.committees.getOrNull(committee - 1)?.number
            }
            wanted && (query.isBlank() || st.name.contains(query) || st.seat.toString().contains(query))
        }.sortedBy { it.seat }
        Column(Modifier.padding(horizontal = 12.dp)) {
            Row { GradeDropdown(grade, onGrade); DropdownSelector("اللجنة", labels, committee) { committee = it } }
            OutlinedTextField(
                value = query, onValueChange = { query = it },
                label = { Text("بحث بالاسم أو رقم الجلوس") }, singleLine = true,
                modifier = Modifier.fillMaxWidth().padding(vertical = 6.dp)
            )
            Text("ظاهر ${filtered.size} من ${g.students.size} تلميذ", style = MaterialTheme.typography.labelMedium, color = MutedInk)
        }
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(2.dp)) {
            items(filtered) { StudentLine(it, onOpenStudent) }
            if (filtered.isEmpty()) item { EmptyHint("لا يوجد تلاميذ مطابقون") }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

@Composable
private fun StudentLine(student: Student, onOpen: (Long) -> Unit) {
    Row(
        Modifier.fillMaxWidth().clickable { onOpen(student.id) }.padding(vertical = 10.dp, horizontal = 4.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        if (student.seat > 0) NumberBadge(student.seat.toString())
        Spacer(Modifier.width(8.dp))
        Column(Modifier.weight(1f)) {
            Text(student.displayName, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
            Text(
                listOfNotNull(student.className.takeIf { it.isNotBlank() }, student.gender.takeIf { it.isNotBlank() },
                    committeeLabel(student.committee)).joinToString(" • "),
                style = MaterialTheme.typography.labelSmall, color = MutedInk
            )
        }
        Text("◂", color = Brand, style = MaterialTheme.typography.titleMedium)
    }
}

/** رصد الدرجات: جدول التلاميذ × مكوّنات المادة في الفصل المختار. */
@Composable
fun MarksScreen(snap: Snapshot, grade: Int, onGrade: (Int) -> Unit, onBack: () -> Unit, onOpenStudent: (Long) -> Unit) {
    val g = snap.grade(grade)
    Column(Modifier.fillMaxSize()) {
        ScreenHeader("رصد الدرجات", g?.name, onBack)
        if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف"); return@Column }
        var term by remember { mutableStateOf(1) }
        var subjectIndex by remember { mutableStateOf(0) }
        var committee by remember { mutableStateOf(0) }
        val subject = g.subjects.getOrNull(subjectIndex)
        val columns: List<ComponentDef> = subject?.components?.filter { it.term == term } ?: emptyList()
        val committeeLabels = listOf("كل اللجان") + g.committees.map { committeeLabel(it.number) }
        val chosen = if (committee > 0) g.committees.getOrNull(committee - 1)?.number else null
        val students = g.students.filter { chosen == null || it.committee == chosen }.sortedBy { it.seat }
        Column(Modifier.padding(horizontal = 12.dp)) {
            Row { GradeDropdown(grade, onGrade); DropdownSelector("اللجنة", committeeLabels, committee) { committee = it } }
            Row {
                DropdownSelector("الفصل", listOf(termLabel(1), termLabel(2), termLabel(3)), term - 1) { term = it + 1 }
                DropdownSelector("المادة", g.subjects.map { it.name }, subjectIndex) { subjectIndex = it }
            }
        }
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            item {
                SectionCard(subject?.name ?: "لا توجد مواد", termLabel(term)) {
                    Box(Modifier.horizontalScroll(rememberScrollState())) {
                        Column {
                            Row {
                                TableCell("التلميذ", 130.dp, header = true)
                                columns.forEach { TableCell(it.name, 78.dp, header = true) }
                            }
                            students.forEach { st ->
                                Row(Modifier.clickable { onOpenStudent(st.id) }) {
                                    TableCell(st.name, 130.dp)
                                    columns.forEach { c ->
                                        val v = g.score(st.id, subject?.key ?: "", term, c.key)
                                        TableCell(if (v.isEmpty()) "—" else number(v), 78.dp)
                                    }
                                }
                            }
                        }
                    }
                }
            }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

/** جدول درجات تلميذ واحد: صفوف = المواد، أعمدة = مكوّنات الفصل. */
@Composable
fun StudentDetailScreen(snap: Snapshot, grade: Int, studentId: Long, onBack: () -> Unit) {
    val g = snap.grade(grade)
    val st = g?.student(studentId)
    Column(Modifier.fillMaxSize()) {
        ScreenHeader(st?.displayName ?: "التلميذ", g?.name, onBack)
        if (g == null || st == null) { EmptyHint("لا توجد بيانات لهذا التلميذ"); return@Column }
        var term by remember { mutableStateOf(1) }
        val columns: List<ComponentDef> = g.subjects.flatMap { it.components.filter { c -> c.term == term } }.distinctBy { it.key }
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            item {
                SectionCard("بيانات التلميذ", "${g.name} • ${committeeLabel(st.committee)} • جلوس ${st.seat}") {
                    Column {
                        KeyValue("الفصل", st.className); KeyValue("النوع", st.gender)
                        KeyValue("الديانة", st.religion); KeyValue("حالة القيد", st.status)
                    }
                }
            }
            item { DropdownSelector("الفصل", listOf(termLabel(1), termLabel(2), termLabel(3)), term - 1) { term = it + 1 } }
            item {
                SectionCard("جدول الدرجات", termLabel(term)) {
                    Box(Modifier.horizontalScroll(rememberScrollState())) {
                        Column {
                            Row {
                                TableCell("المادة", 120.dp, header = true)
                                columns.forEach { TableCell(it.name, 78.dp, header = true) }
                            }
                            g.subjects.forEach { subject ->
                                Row {
                                    TableCell(subject.name, 120.dp)
                                    columns.forEach { c ->
                                        val v = g.score(st.id, subject.key, term, c.key)
                                        TableCell(if (v.isEmpty()) "—" else number(v), 78.dp)
                                    }
                                }
                            }
                        }
                    }
                }
            }
            item {
                SectionCard("النتيجة") {
                    Column {
                        Periods.forEach { period ->
                            val r = g.resultsOf(period).firstOrNull { it.student == st.id }
                            if (r != null) {
                                Text(periodLabel(period), fontWeight = FontWeight.Bold, color = BrandDark)
                                KeyValue("المجموع", "${r.total.ifBlank { "—" }} من ${maxText(r.totalMax)}")
                                KeyValue("التقدير العام", r.level.ifBlank { "—" })
                                KeyValue("النتيجة", r.outcome.ifBlank { "غير مكتمل" })
                                KeyValue("الترتيب", if (r.rank > 0) r.rank.toString() else "—")
                                KeyValue("نسبة الحضور", percentText(r.attendance))
                                if (r.finalDecision.isNotBlank()) KeyValue("القرار النهائي", r.finalDecision)
                                Spacer(Modifier.height(8.dp))
                            }
                        }
                    }
                }
            }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

@Composable
private fun TableCell(text: String, width: Dp, header: Boolean = false) {
    Box(
        Modifier.width(width).padding(1.dp)
            .background(if (header) BrandLight else Color.White, RoundedCornerShape(4.dp))
            .padding(horizontal = 6.dp, vertical = 8.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(text, style = if (header) MaterialTheme.typography.labelMedium else MaterialTheme.typography.bodyMedium,
            fontWeight = if (header) FontWeight.Bold else FontWeight.Normal,
            color = if (header) BrandDark else Color(0xFF14202B))
    }
}

/** الطباعة: إحصاءات التلاميذ والمواد والنتائج، موسومة بلا شرح زائد. */
@Composable
fun PrintScreen(snap: Snapshot, grade: Int, onGrade: (Int) -> Unit, onBack: () -> Unit) {
    val g = snap.grade(grade)
    Column(Modifier.fillMaxSize()) {
        ScreenHeader("الطباعة", "الإحصاءات والنتائج", onBack)
        if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف"); return@Column }
        var periodIndex by remember { mutableStateOf(1) }
        val period = Periods[periodIndex]
        val s = remember(snap, grade) { g.studentStats() }
        val sub = remember(snap, grade) { g.subjectStats() }
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            item {
                Row {
                    GradeDropdown(grade, onGrade)
                    DropdownSelector("الفترة", Periods.map { periodLabel(it) }, periodIndex) { periodIndex = it }
                }
            }
            item {
                SectionCard("تلاميذ ${g.name}") {
                    Column {
                        StatPair("التلاميذ", s.total.toString(), "اكتمل رصدهم", s.complete.toString())
                        StatPair("النسبة", "${s.percent}٪", "رصد جزئي", s.partial.toString())
                        StatPair("لم يُرصد", s.none.toString(), "درجات لم تُرصد", s.missingGrades.toString())
                        StatPair("المواد", sub.total.toString(), "اكتمل رصدها", sub.complete.toString())
                    }
                }
            }
            item {
                SectionCard("توزيع النتائج", periodLabel(period)) {
                    Column {
                        val outcomes = g.outcomeStats(period)
                        if (outcomes.isEmpty()) Text("لا توجد نتائج", color = MutedInk)
                        outcomes.forEach { LabeledNumber(it.label, it.count.toString()) }
                    }
                }
            }
            item {
                SectionCard("توزيع التقديرات", periodLabel(period)) {
                    Column {
                        val levels = g.levelStats(period)
                        if (levels.isEmpty()) Text("لا توجد تقديرات", color = MutedInk)
                        levels.forEach { LabeledNumber(it.label, it.count.toString()) }
                    }
                }
            }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

/** الجلوس واللجان: لجنة واحدة من قائمة منسدلة وتلاميذها مرتبين. */
@Composable
fun CommitteesScreen(snap: Snapshot, grade: Int, onGrade: (Int) -> Unit, onBack: () -> Unit, onOpenStudent: (Long) -> Unit) {
    val g = snap.grade(grade)
    Column(Modifier.fillMaxSize()) {
        ScreenHeader("الجلوس واللجان", g?.name, onBack)
        if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف"); return@Column }
        var committee by remember { mutableStateOf(0) }
        val labels = listOf("كل اللجان") + g.committees.map { committeeLabel(it.number) }
        val chosen = if (committee > 0) g.committees.getOrNull(committee - 1) else null
        val shown = if (chosen == null) g.committees else listOf(chosen)
        Column(Modifier.padding(horizontal = 12.dp)) {
            Row { GradeDropdown(grade, onGrade); DropdownSelector("اللجنة", labels, committee) { committee = it } }
        }
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            shown.forEach { c ->
                item {
                    SectionCard(committeeLabel(c.number), "${c.count} تلميذ • ${c.desks} درج") {
                        Column {
                            g.students.filter { it.committee == c.number }.sortedBy { it.seat }
                                .forEach { StudentLine(it, onOpenStudent) }
                        }
                    }
                }
            }
            if (shown.isEmpty()) item { EmptyHint("لم تُوزَّع اللجان") }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

/** النسخ والبيانات: تحميل النسخة أو تحديثها. */
@Composable
fun BackupScreen(snap: Snapshot?, onImport: () -> Unit, message: String, onBack: (() -> Unit)?) {
    Column(Modifier.fillMaxSize()) {
        ScreenHeader("النسخ والبيانات", snap?.school?.school, onBack)
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            item {
                SectionCard("النسخة الحالية") {
                    Column {
                        if (snap == null) Text("لا توجد نسخة محمّلة", color = MutedInk)
                        else {
                            KeyValue("المدرسة", snap.school.school)
                            KeyValue("العام الدراسي", snap.school.year)
                            KeyValue("تاريخ النسخة", snap.generatedAt)
                            StatPair("التلاميذ", snap.studentCount.toString(), "اللجان", snap.committeeCount.toString())
                        }
                        Spacer(Modifier.height(8.dp))
                        Button(onClick = onImport, modifier = Modifier.fillMaxWidth()) {
                            Text(if (snap == null) "تحميل نسخة لتطبيق الهاتف" else "تحديث النسخة")
                        }
                        if (snap == null) Text("من الكمبيوتر: «النسخ والبيانات» ← «نسخة لتطبيق الهاتف»",
                            style = MaterialTheme.typography.labelSmall, color = MutedInk)
                    }
                }
            }
            if (message.isNotBlank()) item { InfoBanner(message, SuccessLight, Color(0xFF1E5121)) }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}

/** الإعدادات والدعم: بيانات المدرسة والمواد في شاشة واحدة مرتبة. */
@Composable
fun SettingsScreen(snap: Snapshot, onBack: () -> Unit) {
    val s = snap.school
    Column(Modifier.fillMaxSize()) {
        ScreenHeader("الإعدادات والدعم", snap.app, onBack)
        LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
            item {
                SectionCard("بيانات المدرسة") {
                    Column {
                        KeyValue("المحافظة", s.governorate); KeyValue("المديرية", s.directorate)
                        KeyValue("الإدارة", s.administration); KeyValue("المدرسة", s.school)
                        KeyValue("العام الدراسي", s.year); KeyValue("مدير المدرسة", s.manager)
                        KeyValue("رئيس الكنترول", s.controlHead); KeyValue("مسئول الحاسب الآلي", s.computerTeacher)
                        KeyValue("رئيس لجان الامتحانات", s.committeesHead); KeyValue("مقر اللجنة", s.committeeLocation)
                    }
                }
            }
            item {
                SectionCard("المواد والنهايات العظمى") {
                    Column {
                        snap.grades.forEach { g ->
                            Text(g.name, fontWeight = FontWeight.Bold, color = BrandDark)
                            g.subjects.forEach { sub -> KeyValue(sub.name, "النهاية ${maxText(sub.maxTotal)} • النجاح ${maxText(sub.passMark)}") }
                            Spacer(Modifier.height(6.dp))
                        }
                    }
                }
            }
            item {
                SectionCard("MYcontrol") {
                    Column {
                        KeyValue("المطور", snap.developer)
                        KeyValue("رقم التواصل", snap.phone)
                        Text(s.school.credit, style = MaterialTheme.typography.bodySmall, color = MutedInk)
                    }
                }
            }
            item { Spacer(Modifier.height(12.dp)) }
        }
    }
}
