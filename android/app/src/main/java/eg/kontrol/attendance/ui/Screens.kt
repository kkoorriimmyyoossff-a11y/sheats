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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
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
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.data.ComponentDef
import eg.kontrol.attendance.data.Counter
import eg.kontrol.attendance.data.GradeData
import eg.kontrol.attendance.data.Snapshot
import eg.kontrol.attendance.data.Student
import eg.kontrol.attendance.data.committeeLabel
import eg.kontrol.attendance.data.gradeShort
import eg.kontrol.attendance.data.levelStats
import eg.kontrol.attendance.data.maxText
import eg.kontrol.attendance.data.outcomeStats
import eg.kontrol.attendance.data.percentText
import eg.kontrol.attendance.data.periodLabel
import eg.kontrol.attendance.data.progress
import eg.kontrol.attendance.data.termLabel

private val Periods = listOf("mid", "annual", "second")
private val ScreenModifier: Modifier = Modifier.fillMaxSize().padding(horizontal = 12.dp)

/** الرئيسية: أرقام موسومة وشرح واضح، وتقدّم الرصد داخل قوائم قابلة للطي. */
@Composable
fun HomeScreen(snap: Snapshot, onImport: () -> Unit) {
    val allProgress = remember(snap) { snap.grades.map { it to it.progress() } }
    val totalDone = allProgress.sumOf { it.second.total.done }
    val totalExpected = allProgress.sumOf { it.second.total.expected }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item { InfoBanner("MYcontrol — عرض فقط: لا تعديل ولا إضافة ولا رصد ولا طباعة سجلات من الهاتف.") }
        item {
            SectionCard("ملخص المدرسة", "الأرقام التالية من النسخة المحمّلة على الهاتف") {
                Column {
                    LabeledNumber("عدد التلاميذ", snap.studentCount.toString(), "إجمالي التلاميذ في كل الصفوف الستة")
                    LabeledNumber("عدد اللجان", snap.committeeCount.toString(), "لجان الجلوس الموزّعة فعلياً")
                    LabeledNumber("عدد الصفوف", snap.grades.size.toString())
                    LabeledNumber("الدرجات المرصودة", snap.scoreCount.toString(), "عدد خانات الرصد الخام المملوءة في النسخة")
                    KeyValue("المدرسة", snap.school.school)
                    KeyValue("تاريخ النسخة", snap.generatedAt)
                }
            }
        }
        item {
            SectionCard("ما اترصد وما لسه", "كل خانة رصد متوقعة = تلميذ × مكوّن مادة × فصل") {
                ProgressBlock("إجمالي المدرسة", totalDone, totalExpected,
                    "النسبة تقيس استكمال رصد الدرجات، وليست نسبة نجاح التلاميذ")
            }
        }
        item {
            SectionCard("تقدّم الصفوف", "افتح أي صف لرؤية تفصيل الفصول والمواد") {
                Column {
                    allProgress.forEach { (g, p) ->
                        ExpandableSection(
                            title = g.name,
                            subtitle = "استكمال الرصد ${p.total.percent}٪ • ${g.students.size} تلميذ"
                        ) {
                            Column {
                                ProgressBlock("إجمالي ${gradeShort(g.grade)}", p.total.done, p.total.expected)
                                Text("الفصول", fontWeight = FontWeight.Bold, color = BrandDark)
                                listOf(1, 2, 3).forEach { t ->
                                    val c = p.byTerm[t] ?: Counter()
                                    KeyValue(termLabel(t), "مرصود ${c.done} من ${c.expected} • ${c.percent}٪")
                                }
                            }
                        }
                    }
                }
            }
        }
        item {
            SectionCard("تقدّم الفترات", "مجموع خانات كل فصل في كل الصفوف") {
                Column {
                    listOf(1, 2, 3).forEach { t ->
                        val c = allProgress.fold(Counter()) { acc, pair ->
                            val part = pair.second.byTerm[t] ?: Counter()
                            acc.done += part.done; acc.expected += part.expected; acc
                        }
                        ProgressBlock(termLabel(t), c.done, c.expected)
                    }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** التلاميذ: قائمة منسدلة للجان + بحث + مجموعات قابلة للطي، واختيار التلميذ يفتح جدول درجاته. */
@Composable
fun StudentsScreen(snap: Snapshot, grade: Int, onOpenStudent: (Long) -> Unit) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في النسخة"); return }
    var query by remember { mutableStateOf("") }
    var committee by remember { mutableStateOf(0) } // 0 = كل اللجان
    val committeeLabels = listOf("كل اللجان") + g.committees.map { committeeLabel(it.number) } + listOf("بدون لجنة")
    val withoutCommitteeIndex = committeeLabels.size - 1
    val filtered = g.students.filter { st ->
        val wanted = when {
            committee == 0 -> true
            committee == withoutCommitteeIndex -> st.committee <= 0
            else -> st.committee == g.committees.getOrNull(committee - 1)?.number
        }
        wanted && (query.isBlank() || st.name.contains(query) || st.seat.toString().contains(query))
    }
    val groups = filtered.groupBy { it.committee }.toList().sortedBy { it.first }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item {
            Row(verticalAlignment = Alignment.CenterVertically) {
                DropdownSelector("اللجنة", committeeLabels, committee) { committee = it }
            }
        }
        item {
            OutlinedTextField(
                value = query, onValueChange = { query = it },
                label = { Text("بحث بالاسم أو رقم الجلوس") },
                singleLine = true, modifier = Modifier.fillMaxWidth().padding(vertical = 6.dp)
            )
        }
        item { InfoBanner("${g.name}: ${g.students.size} تلميذ • ظاهر الآن ${filtered.size} تلميذ • اضغط على التلميذ لعرض جدول درجاته") }
        groups.forEach { (committeeNumber, students) ->
            item {
                ExpandableSection(committeeLabel(committeeNumber), "${students.size} تلميذ", startExpanded = true) {
                    Column { students.sortedBy { it.seat }.forEach { StudentLine(it, onOpenStudent) } }
                }
            }
        }
        if (filtered.isEmpty()) item { EmptyHint("لا يوجد تلاميذ مطابقون للاختيار") }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

@Composable
private fun StudentLine(student: Student, onOpen: (Long) -> Unit) {
    Row(
        Modifier.fillMaxWidth().clickable { onOpen(student.id) }.padding(vertical = 9.dp, horizontal = 4.dp),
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
        Text("الدرجات ◂", style = MaterialTheme.typography.labelMedium, color = Brand)
    }
}

/** رصد الدرجات: قوائم منسدلة للفصل والمادة واللجنة، وملخص واضح بدل قوائم فوق بعضها. */
@Composable
fun MarksScreen(snap: Snapshot, grade: Int, onOpenStudent: (Long) -> Unit) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في النسخة"); return }
    var term by remember { mutableStateOf(1) }
    var subjectIndex by remember { mutableStateOf(0) }
    val subject = g.subjects.getOrNull(subjectIndex)
    val components = subject?.components?.filter { it.term == term } ?: emptyList()
    val secondRoundIds = (g.resultsOf("annual").filter { it.outcome == "دور ثان" }.map { it.student } +
        g.scores.filter { it.term == 3 }.map { it.student }).toSet()
    val shown = if (term == 3) g.students.filter { it.id in secondRoundIds } else g.students
    val done = shown.sumOf { st -> components.count { c -> g.score(st.id, subject?.key ?: "", c.term, c.key).isNotEmpty() } }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item { InfoBanner("رصد الدرجات كما في النسخة — عرض فقط. اختر تلميذاً لعرض جدول درجاته الكامل.") }
        item { DropdownSelector("الفصل", listOf(termLabel(1), termLabel(2), termLabel(3)), term - 1) { term = it + 1 } }
        item { DropdownSelector("المادة", g.subjects.map { it.name }, subjectIndex) { subjectIndex = it } }
        item {
            SectionCard(subject?.name ?: "لا توجد مواد", "النهاية العظمى ${subject?.let { maxText(it.maxTotal) } ?: "—"} • حد النجاح ${subject?.let { maxText(it.passMark) } ?: "—"}") {
                Column {
                    ProgressBlock("رصد ${subject?.name ?: ""} في ${termLabel(term)}", done, shown.size * components.size)
                    components.forEach { c -> KeyValue(c.name, "من ${maxText(c.max)}") }
                }
            }
        }
        item {
            ExpandableSection("تلاميذ ${termLabel(term)}", "${shown.size} تلميذ", startExpanded = false) {
                Column {
                    shown.sortedBy { it.seat }.forEach { StudentLine(it, onOpenStudent) }
                    if (shown.isEmpty()) EmptyHint("لا يوجد تلاميذ في هذا الفصل")
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** جدول درجات تلميذ واحد: صفوف = المواد، أعمدة = مكوّنات الفصل المختار. */
@Composable
fun StudentDetailScreen(snap: Snapshot, grade: Int, studentId: Long, onBack: () -> Unit) {
    val g = snap.grade(grade)
    val st = g?.student(studentId)
    if (g == null || st == null) { EmptyHint("لا توجد بيانات لهذا التلميذ"); return }
    var term by remember { mutableStateOf(1) }
    val columns: List<ComponentDef> = g.subjects.flatMap { it.components.filter { c -> c.term == term } }
        .distinctBy { it.key }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item {
            SectionCard(st.displayName, "${g.name} • ${committeeLabel(st.committee)} • رقم الجلوس ${st.seat}") {
                Column {
                    KeyValue("الفصل", st.className)
                    KeyValue("النوع", st.gender)
                    KeyValue("الديانة", st.religion)
                    KeyValue("حالة القيد", st.status)
                    Button(onClick = onBack, modifier = Modifier.fillMaxWidth().padding(top = 8.dp)) {
                        Text("رجوع إلى التلاميذ")
                    }
                }
            }
        }
        item { ChoiceRow(listOf(termLabel(1), termLabel(2), termLabel(3)), term - 1) { term = it + 1 } }
        item { InfoBanner("جدول درجات ${st.name} في ${termLabel(term)} — القيمة كما رُصدت، والشرطة تعني «لم يُرصد».") }
        item {
            SectionCard("جدول الدرجات", "اسحب الجدول أفقياً لرؤية كل المكوّنات") {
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
                                    val value = g.score(st.id, subject.key, term, c.key)
                                    TableCell(if (value.isEmpty()) "—" else number(value), 78.dp)
                                }
                            }
                        }
                    }
                }
            }
        }
        item {
            SectionCard("النتيجة", "كما حسبها برنامج الكمبيوتر") {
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

@Composable
private fun TableCell(text: String, width: androidx.compose.ui.unit.Dp, header: Boolean = false) {
    Box(
        Modifier.width(width).padding(1.dp)
            .background(if (header) BrandLight else Color.White, RoundedCornerShape(4.dp))
            .padding(horizontal = 6.dp, vertical = 8.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(text, style = if (header) MaterialTheme.typography.labelMedium else MaterialTheme.typography.bodyMedium,
            fontWeight = if (header) FontWeight.Bold else FontWeight.Normal, color = if (header) BrandDark else Color(0xFF14202B))
    }
}

/** الطباعة: إحصاءات موسومة ومفسّرة، بلا أرقام كبيرة مبهمة ولا أي طباعة. */
@Composable
fun PrintScreen(snap: Snapshot, grade: Int) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في النسخة"); return }
    var periodIndex by remember { mutableStateOf(1) }
    val period = Periods[periodIndex]
    val outcomes = g.outcomeStats(period)
    val levels = g.levelStats(period)
    val p = remember(snap, grade) { g.progress() }
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item { DropdownSelector("الفترة", Periods.map { periodLabel(it) }, periodIndex) { periodIndex = it } }
        item { InfoBanner("الإحصاءات والنتائج للعرض فقط — لا طباعة سجلات من الهاتف.") }
        item {
            SectionCard("شرح الأرقام", "${g.name} • ${periodLabel(period)}") {
                Column {
                    Text("عدد التلاميذ الذين ظهرت لهم نتيجة في هذه الفترة، موزّعين حسب النتيجة والتقدير.", color = MutedInk)
                    LabeledNumber("عدد النتائج المعروضة", g.resultsOf(period).size.toString())
                    LabeledNumber("عدد المواد", g.subjects.size.toString())
                    LabeledNumber("استكمال الرصد", "${p.total.percent}٪", "نسبة خانات الرصد المملوءة إلى المتوقع")
                }
            }
        }
        item {
            SectionCard("توزيع النتائج", "كم تلميذاً في كل نتيجة") {
                Column {
                    if (outcomes.isEmpty()) Text("لا توجد نتائج بعد", color = MutedInk)
                    outcomes.forEach { LabeledNumber(it.label, it.count.toString(), "تلميذ") }
                }
            }
        }
        item {
            SectionCard("توزيع التقديرات", "التقدير العام للمجموع") {
                Column {
                    if (levels.isEmpty()) Text("لا توجد تقديرات بعد", color = MutedInk)
                    levels.forEach { LabeledNumber(it.label, it.count.toString(), "تلميذ") }
                }
            }
        }
        item {
            SectionCard("استكمال رصد كل مادة", "الخانات المرصودة ÷ الخانات المتوقعة") {
                Column {
                    g.subjects.forEach { s ->
                        val c = p.bySubject[s.key] ?: Counter()
                        ExpandableSection(s.name, "استكمال ${c.percent}٪") {
                            ProgressBlock(s.name, c.done, c.expected)
                        }
                    }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** الجلوس واللجان: قائمة منسدلة للجنة المطلوبة، وكل لجنة مجموعة قابلة للطي. */
@Composable
fun CommitteesScreen(snap: Snapshot, grade: Int, onOpenStudent: (Long) -> Unit) {
    val g = snap.grade(grade)
    if (g == null) { EmptyHint("لا توجد بيانات لهذا الصف في النسخة"); return }
    var committee by remember { mutableStateOf(0) } // 0 = كل اللجان
    val labels = listOf("كل اللجان") + g.committees.map { committeeLabel(it.number) }
    val chosen = if (committee > 0) g.committees.getOrNull(committee - 1) else null
    val shown = if (chosen == null) g.committees else listOf(chosen)
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item { DropdownSelector("اللجنة", labels, committee) { committee = it } }
        item { InfoBanner("${g.name}: ${g.committees.size} لجنة • ${g.students.size} تلميذ — العرض فقط") }
        if (g.committees.isEmpty()) item { EmptyHint("لم تُوزَّع اللجان بعد في هذه النسخة") }
        shown.forEach { c ->
            item {
                val members = g.students.filter { it.committee == c.number }.sortedBy { it.seat }
                ExpandableSection(committeeLabel(c.number), "${c.count} تلميذ • ${c.desks} درج", startExpanded = chosen != null) {
                    Column { members.forEach { StudentLine(it, onOpenStudent) } }
                }
            }
        }
        val without = g.students.filter { it.committee <= 0 }
        if (without.isNotEmpty() && chosen == null) {
            item {
                ExpandableSection("بدون لجنة", "${without.size} تلميذ") {
                    Column { without.forEach { StudentLine(it, onOpenStudent) } }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** النسخ والبيانات: تحميل النسخة مع بيان حالتها بلا أي كلمة تقنية في الواجهة. */
@Composable
fun BackupScreen(snap: Snapshot?, onImport: () -> Unit, message: String, modifier: Modifier = Modifier) {
    LazyColumn(modifier = modifier.then(ScreenModifier), verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item {
            SectionCard("النسخ والبيانات", "نسخة واحدة فيها كل بيانات المدرسة والدرجات") {
                Column {
                    if (snap == null) Text("لا توجد نسخة محمّلة على الهاتف.", color = MutedInk)
                    else {
                        KeyValue("المدرسة", snap.school.school)
                        KeyValue("العام الدراسي", snap.school.year)
                        KeyValue("تاريخ النسخة", snap.generatedAt)
                        LabeledNumber("عدد التلاميذ", snap.studentCount.toString())
                        LabeledNumber("الدرجات المرصودة", snap.scoreCount.toString(), "خانات الرصد الخام المملوءة")
                    }
                }
            }
        }
        item {
            Button(onClick = onImport, modifier = Modifier.fillMaxWidth()) {
                Text(if (snap == null) "تحميل نسخة لتطبيق الهاتف" else "تحديث النسخة بنسخة أحدث")
            }
        }
        item {
            InfoBanner(
                "من الكمبيوتر: تاب «النسخ والبيانات» ← «نسخة لتطبيق الهاتف» ← انقل الملف للموبايل واختره هنا. " +
                    "التطبيق للعرض فقط: لا تعديل ولا إضافة ولا رصد ولا طباعة سجلات."
            )
        }
        if (message.isNotBlank()) item { InfoBanner(message, SuccessLight, Color(0xFF1E5121)) }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** الإعدادات: مجموعات قابلة للطي بدل قائمة طويلة فوق بعضها. */
@Composable
fun SettingsScreen(snap: Snapshot) {
    val s = snap.school
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item {
            ExpandableSection("بيانات المدرسة", "تظهر في رأس كل مطبوعة على الكمبيوتر", startExpanded = true) {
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
            ExpandableSection("المواد والنهايات العظمى", "${snap.grades.size} صفوف") {
                Column {
                    snap.grades.forEach { g ->
                        ExpandableSection(g.name, "${g.subjects.size} مادة") {
                            Column { g.subjects.forEach { sub -> KeyValue(sub.name, "النهاية ${maxText(sub.maxTotal)} • النجاح ${maxText(sub.passMark)}") } }
                        }
                    }
                }
            }
        }
        item {
            ExpandableSection("فريق الكنترول", "أسماء محفوظة في النسخة") {
                Column {
                    Text("أعضاء لجنة الكنترول", fontWeight = FontWeight.Bold); s.controlMembers.forEach { KeyValue("•", it) }
                    Text("الملاحظون", fontWeight = FontWeight.Bold); s.observers.forEach { KeyValue("•", it) }
                    Text("مراقبو الأدوار", fontWeight = FontWeight.Bold); s.floorSupervisors.forEach { KeyValue("•", it) }
                }
            }
        }
        item { Spacer(Modifier.height(12.dp)) }
    }
}

/** التفعيل والدعم: هوية MYcontrol. */
@Composable
fun SupportScreen(snap: Snapshot) {
    LazyColumn(modifier = ScreenModifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        item {
            SectionCard("MYcontrol — التفعيل والدعم", snap.app) {
                Column {
                    KeyValue("المطور", snap.developer)
                    KeyValue("رقم التواصل", snap.phone)
                    KeyValue("المدرسة", snap.school.school)
                    Text(snap.school.credit, style = MaterialTheme.typography.bodySmall, color = MutedInk)
                }
            }
        }
        item { InfoBanner("MYcontrol شبيه ببرنامج الكمبيوتر في الأسماء والتبويبات، لكنه للعرض فقط.") }
        item { Spacer(Modifier.height(12.dp)) }
    }
}
