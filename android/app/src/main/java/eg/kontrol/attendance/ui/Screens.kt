package eg.kontrol.attendance.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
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
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.data.Counter
import eg.kontrol.attendance.data.GradeData
import eg.kontrol.attendance.data.Snapshot
import eg.kontrol.attendance.data.Student
import eg.kontrol.attendance.data.committeeLabel
import eg.kontrol.attendance.data.gradeShort
import eg.kontrol.attendance.data.maxText
import eg.kontrol.attendance.data.outcomeStats
import eg.kontrol.attendance.data.percentText
import eg.kontrol.attendance.data.periodLabel
import eg.kontrol.attendance.data.progress
import eg.kontrol.attendance.data.levelStats
import eg.kontrol.attendance.data.termLabel

private val Periods = listOf("mid", "annual", "second")

private val ScreenModifier: Modifier = Modifier.fillMaxSize().padding(horizontal = 12.dp)

/** الرئيسية: داش بورد «إيه اللي اترصد وإيه اللي لسه» + أعداد التلاميذ واللجان. */
@Composable
fun HomeScreen(snap: Snapshot, onImport: () -> Unit) {
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item {
            Row(Modifier.fillMaxWidth()) {
                StatTile("التلاميذ", snap.studentCount.toString(), Modifier.weight(1f))
                StatTile("اللجان", snap.committeeCount.toString(), Modifier.weight(1f))
                StatTile("خانات الرصد", snap.scoreCount.toString(), Modifier.weight(1f))
            }
        }
        item { InfoBanner("عرض فقط: لا تعديل ولا إضافة ولا رصد ولا طباعة سجلات من الهاتف.") }
        item {
            SectionCard("ما اترصد وما لسه", "تقدّم رصد الدرجات الخام لكل صف") {
                Column {
                    snap.grades.forEach { g ->
                        val p = g.progress()
                        Text(g.name, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Bold)
                        Text("تم رصد ${p.total.done} من ${p.total.expected} • المتبقي ${p.total.remaining} • ${p.total.percent}٪",
                            style = MaterialTheme.typography.labelMedium, color = MutedInk)
                        ProgressLine(p.total.done, p.total.expected)
                        Spacer(Modifier.height(8.dp))
                    }
                }
            }
        }
        item {
            val terms = listOf(1, 2, 3)
            SectionCard("تقدّم الفترات", "الفصل الأول والفصل الثاني والدور الثاني") {
                Column {
                    terms.forEach { term ->
                        val c = snap.grades.fold(Counter()) { acc, g ->
                            val part = g.progress().byTerm[term] ?: Counter()
                            acc.done += part.done
                            acc.expected += part.expected
                            acc
                        }
                        Text(termLabel(term), style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Bold)
                        ProgressLine(c.done, c.expected)
                        Spacer(Modifier.height(6.dp))
                    }
                }
            }
        }
        item {
            SectionCard("أعداد التلاميذ واللجان", "لكل صف على حدة، افتح التاب المطلوب للتفاصيل") {
                Column {
                    snap.grades.forEach { g ->
                        KeyValue(g.name, "${g.students.size} تلميذ • ${g.committees.size} لجنة")
                    }
                }
            }
        }
        item {
            SectionCard("بيانات اللقطة", "الملف الذي صُدِّر من برنامج الكمبيوتر") {
                Column {
                    KeyValue("تاريخ الإنشاء", snap.generatedAt)
                    KeyValue("المدرسة", snap.school.school)
                    KeyValue("العام الدراسي", snap.school.year)
                    KeyValue("الإدارة", snap.school.administration)
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** التلاميذ: تجميع بلجنة وصف، مع بحث سريع — عرض فقط. */
@Composable
fun StudentsScreen(snap: Snapshot, grade: Int) {
    val g = snap.grade(grade)
    var query by remember { mutableStateOf("") }
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في اللقطة"); return }
    val filtered = g.students.filter {
        query.isBlank() || it.name.contains(query) || it.displayName.contains(query) ||
            it.seat.toString().contains(query) || it.committee.toString().contains(query)
    }
    val groups = filtered.groupBy { it.committee }.toList().sortedBy { it.first }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item {
            OutlinedTextField(
                value = query, onValueChange = { query = it },
                label = { Text("بحث بالاسم أو رقم الجلوس أو اللجنة") },
                singleLine = true, modifier = Modifier.fillMaxWidth().padding(vertical = 6.dp)
            )
        }
        item { InfoBanner("${g.name}: ${g.students.size} تلميذ • ${g.committees.size} لجنة • ${filtered.size} ظاهر") }
        groups.forEach { (committee, students) ->
            item {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    NumberBadge(committeeLabel(committee))
                    Spacer(Modifier.width(8.dp))
                    Text("${students.size} تلميذ", style = MaterialTheme.typography.labelLarge, color = MutedInk)
                }
            }
            items(students) { StudentLine(it) }
        }
        if (filtered.isEmpty()) item { EmptyHint("لا يوجد تلاميذ مطابقون للبحث") }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

@Composable
private fun StudentLine(student: Student) {
    Card(
        modifier = Modifier.fillMaxWidth(),
        colors = CardDefaults.cardColors(containerColor = Color.White)
    ) {
        Row(Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 9.dp), verticalAlignment = Alignment.CenterVertically) {
            if (student.seat > 0) NumberBadge(student.seat.toString())
            Spacer(Modifier.width(8.dp))
            Column(Modifier.weight(1f)) {
                Text(student.displayName, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.SemiBold)
                Text(
                    listOfNotNull(
                        student.className.takeIf { it.isNotBlank() },
                        student.gender.takeIf { it.isNotBlank() },
                        student.status.takeIf { it.isNotBlank() },
                        committeeLabel(student.committee)
                    ).joinToString(" • "),
                    style = MaterialTheme.typography.labelMedium, color = MutedInk
                )
            }
        }
    }
}

/** رصد الدرجات: الرصد الخام بمكوناته لكل مادة وفصل، بلا أي إدخال. */
@Composable
fun MarksScreen(snap: Snapshot, grade: Int) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في اللقطة"); return }
    var term by remember { mutableStateOf(1) }
    var subjectIndex by remember { mutableStateOf(0) }
    val subject = g.subjects.getOrNull(subjectIndex)
    val components = subject?.components?.filter { it.term == term } ?: emptyList()
    // الدور الثاني يخص تلاميذ الدور الثاني فقط
    val secondRoundIds = (g.resultsOf("annual").filter { it.outcome == "دور ثان" }.map { it.student } +
        g.scores.filter { it.term == 3 }.map { it.student }).toSet()
    val shownStudents = if (term == 3) g.students.filter { it.id in secondRoundIds } else g.students
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item { InfoBanner("رصد الدرجات كما صُدِّر من الكمبيوتر — عرض فقط بلا تعديل أو رصد.") }
        item { ChoiceRow(listOf(termLabel(1), termLabel(2), termLabel(3)), term - 1) { term = it + 1 } }
        item { ChoiceRow(g.subjects.map { it.name }, subjectIndex) { subjectIndex = it } }
        item {
            SectionCard(subject?.name ?: "لا توجد مواد", "النهاية العظمى ${subject?.let { maxText(it.maxTotal) } ?: "—"} • النجاح ${subject?.let { maxText(it.passMark) } ?: "—"}") {
                Column {
                    val done = shownStudents.sumOf { st ->
                        components.count { c -> g.score(st.id, subject?.key ?: "", c.term, c.key).isNotEmpty() }
                    }
                    ProgressLine(done, shownStudents.size * components.size)
                    components.forEach { c -> KeyValue(c.name, "من ${maxText(c.max)}") }
                }
            }
        }
        items(shownStudents) { st ->
            Card(modifier = Modifier.fillMaxWidth(), colors = CardDefaults.cardColors(containerColor = Color.White)) {
                Column(Modifier.padding(12.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        if (st.seat > 0) NumberBadge(st.seat.toString())
                        Spacer(Modifier.width(8.dp))
                        Text(st.displayName, fontWeight = FontWeight.Bold, modifier = Modifier.weight(1f))
                        Text(committeeLabel(st.committee), style = MaterialTheme.typography.labelSmall, color = MutedInk)
                    }
                    components.forEach { c ->
                        val value = g.score(st.id, subject?.key ?: "", c.term, c.key)
                        KeyValue(c.name, if (value.isEmpty()) "لم يُرصد" else "$value / ${maxText(c.max)}")
                    }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** الشيت: نتائج الفترات الثلاث كما حسبها الكمبيوتر، للقراءة فقط. */
@Composable
fun SheetScreen(snap: Snapshot, grade: Int) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في اللقطة"); return }
    var periodIndex by remember { mutableStateOf(1) }
    val period = Periods[periodIndex]
    val rows = g.resultsOf(period)
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item { ChoiceRow(Periods.map { periodLabel(it) }, periodIndex) { periodIndex = it } }
        item { InfoBanner("${g.name} • ${periodLabel(period)} • ${rows.size} تلميذ — جدول نتائج للعرض فقط") }
        items(rows) { r ->
            val st = g.student(r.student)
            Card(modifier = Modifier.fillMaxWidth(), colors = CardDefaults.cardColors(containerColor = Color.White)) {
                Column(Modifier.padding(12.dp)) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        if (r.rank > 0) NumberBadge(r.rank.toString(), Brand)
                        Spacer(Modifier.width(8.dp))
                        Text(st?.displayName ?: "تلميذ", fontWeight = FontWeight.Bold, modifier = Modifier.weight(1f))
                        Text(r.outcome, color = if (r.outcome == "ناجح") SuccessGreen else DangerRed, fontWeight = FontWeight.Bold)
                    }
                    KeyValue("المجموع", "${r.total.ifBlank { "—" }} / ${maxText(r.totalMax)}")
                    KeyValue("التقدير العام", r.level.ifBlank { "—" })
                    KeyValue("نسبة الحضور", percentText(r.attendance))
                    if (r.finalDecision.isNotBlank()) KeyValue("القرار النهائي", r.finalDecision)
                    if (r.subjects.isNotEmpty()) {
                        Spacer(Modifier.height(6.dp))
                        Text("درجات المواد", style = MaterialTheme.typography.labelLarge, color = BrandDark, fontWeight = FontWeight.Bold)
                        r.subjects.forEach { sr ->
                            KeyValue(g.subject(sr.key)?.name ?: sr.key,
                                "${sr.score.ifBlank { "—" }} • ${sr.level.ifBlank { "—" }}")
                        }
                    }
                }
            }
        }
        if (rows.isEmpty()) item { EmptyHint("لا توجد نتائج لهذه الفترة") }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** الطباعة: «الإحصاءات والنتائج» للعرض فقط، بلا أي زر طباعة أو سجلات. */
@Composable
fun PrintScreen(snap: Snapshot, grade: Int) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في اللقطة"); return }
    var periodIndex by remember { mutableStateOf(1) }
    val period = Periods[periodIndex]
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item { ChoiceRow(Periods.map { periodLabel(it) }, periodIndex) { periodIndex = it } }
        item { InfoBanner("الإحصاءات والنتائج — عرض فقط، لا طباعة سجلات من تطبيق الهاتف.") }
        item {
            SectionCard("إحصاءات النتائج", "${g.name} • ${periodLabel(period)}") {
                Column {
                    g.outcomeStats(period).forEach { KeyValue(it.label, it.count.toString()) }
                    if (g.outcomeStats(period).isEmpty()) Text("لا توجد نتائج بعد", color = MutedInk)
                }
            }
        }
        item {
            SectionCard("التقديرات", "توزيع التقدير العام") {
                Column {
                    g.levelStats(period).forEach { KeyValue(it.label, it.count.toString()) }
                    if (g.levelStats(period).isEmpty()) Text("لا توجد تقديرات بعد", color = MutedInk)
                }
            }
        }
        item {
            SectionCard("ما اترصد من الدرجات", "نسبة استكمال الرصد الخام لكل مادة") {
                Column {
                    val p = g.progress()
                    g.subjects.forEach { s ->
                        val c = p.bySubject[s.key] ?: Counter()
                        Text(s.name, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Bold)
                        ProgressLine(c.done, c.expected)
                        Spacer(Modifier.height(6.dp))
                    }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** الجلوس واللجان: اللجان بأعدادها وأدراجها وتلاميذها. */
@Composable
fun CommitteesScreen(snap: Snapshot, grade: Int) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في اللقطة"); return }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item { InfoBanner("${g.name}: ${g.committees.size} لجنة • ${g.students.size} تلميذ — عرض فقط") }
        if (g.committees.isEmpty()) item { EmptyHint("لم تُوزَّع اللجان بعد في هذه اللقطة") }
        g.committees.forEach { c ->
            item {
                SectionCard(committeeLabel(c.number), "${c.count} تلميذ • ${c.desks} درج") {
                    Column {
                        g.students.filter { it.committee == c.number }
                            .sortedBy { it.seat }
                            .forEach { st ->
                                KeyValue(if (st.seat > 0) "رقم الجلوس ${st.seat}" else "بدون رقم جلوس", st.displayName)
                            }
                    }
                }
            }
        }
        val without = g.students.filter { it.committee <= 0 }
        if (without.isNotEmpty()) {
            item {
                SectionCard("بدون لجنة", "${without.size} تلميذ") {
                    Column { without.forEach { KeyValue(it.displayName, it.seat.toString()) } }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** النسخ والبيانات: استيراد لقطة JSON فقط مع بيان حالة الملف. */
@Composable
fun BackupScreen(snap: Snapshot?, onImport: () -> Unit, message: String, modifier: Modifier = Modifier) {
    LazyColumn(modifier = modifier.then(ScreenModifier), verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item {
            SectionCard("النسخ والبيانات", "ملف JSON واحد فيه كل بيانات المدرسة والدرجات") {
                Column {
                    if (snap == null) {
                        Text("لا توجد لقطة محمّلة على الهاتف.", color = MutedInk)
                    } else {
                        KeyValue("المدرسة", snap.school.school)
                        KeyValue("العام الدراسي", snap.school.year)
                        KeyValue("تاريخ اللقطة", snap.generatedAt)
                        KeyValue("التلاميذ", snap.studentCount.toString())
                        KeyValue("خانات الرصد الخام", snap.scoreCount.toString())
                        KeyValue("إصدار اللقطة", snap.version.toString())
                    }
                }
            }
        }
        item {
            Button(onClick = onImport, modifier = Modifier.fillMaxWidth()) {
                Text(if (snap == null) "استيراد ملف JSON" else "استبدال اللقطة بملف JSON أحدث")
            }
        }
        item {
            InfoBanner(
                "من الكمبيوتر: تاب «النسخ والبيانات» ← «ملف JSON لتطبيق الهاتف» ← انقل الملف للموبايل واختياره هنا. " +
                    "التطبيق للعرض فقط: لا تعديل ولا إضافة ولا رصد ولا طباعة سجلات."
            )
        }
        if (message.isNotBlank()) item { InfoBanner(message, SuccessLight, Color(0xFF1E5121)) }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** الإعدادات: بيانات المدرسة والمواد كما في إعدادات الكمبيوتر، للقراءة فقط. */
@Composable
fun SettingsScreen(snap: Snapshot) {
    val s = snap.school
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item {
            SectionCard("بيانات المدرسة", "تظهر هذه البيانات في رأس كل مطبوعة على الكمبيوتر") {
                Column {
                    KeyValue("المحافظة", s.governorate)
                    KeyValue("المديرية", s.directorate)
                    KeyValue("الإدارة", s.administration)
                    KeyValue("المدرسة", s.school)
                    KeyValue("العام الدراسي", s.year)
                    KeyValue("مدير المدرسة", s.manager)
                    KeyValue("رئيس الكنترول", s.controlHead)
                    KeyValue("مسئول الحاسب الآلي", s.computerTeacher)
                    KeyValue("رئيس لجان الامتحانات", s.committeesHead)
                    KeyValue("مقر اللجنة", s.committeeLocation)
                }
            }
        }
        item {
            SectionCard("المواد والنهايات العظمى", snap.grades.joinToString(" • ") { "${gradeShort(it.grade)}: ${it.subjects.size} مادة" }) {
                Column {
                    snap.grades.forEach { g ->
                        Text(g.name, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Bold, color = BrandDark)
                        g.subjects.forEach { sub -> KeyValue(sub.name, "النهاية ${maxText(sub.maxTotal)} • النجاح ${maxText(sub.passMark)}") }
                    }
                }
            }
        }
        item {
            SectionCard("فريق الكنترول", "أسماء محفوظة في اللقطة") {
                Column {
                    Text("أعضاء لجنة الكنترول", fontWeight = FontWeight.Bold)
                    s.controlMembers.forEach { KeyValue("•", it) }
                    Text("الملاحظون", fontWeight = FontWeight.Bold)
                    s.observers.forEach { KeyValue("•", it) }
                    Text("مراقبو الأدوار", fontWeight = FontWeight.Bold)
                    s.floorSupervisors.forEach { KeyValue("•", it) }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** التفعيل والدعم: هوية البرنامج وتنبيه «عرض فقط». */
@Composable
fun SupportScreen(snap: Snapshot) {
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(6.dp)) {
        item {
            SectionCard("التفعيل والدعم", snap.app) {
                Column {
                    KeyValue("المطور", snap.developer)
                    KeyValue("رقم التواصل", snap.phone)
                    KeyValue("إصدار اللقطة", snap.version.toString())
                    KeyValue("المدرسة", snap.school.school)
                    Text(snap.school.credit, style = MaterialTheme.typography.bodySmall, color = MutedInk)
                }
            }
        }
        item { InfoBanner("هذا التطبيق شبيه ببرنامج الكمبيوتر في الأسماء والتبويبات، لكنه للعرض فقط.") }
        item { Spacer(Modifier.height(12.dp)) }
    }
}
