package eg.kontrol.attendance.data

/** عدّاد «ما رُصد / ما لم يُرصد» لخانات الرصد الخام. */
data class Counter(var done: Int = 0, var expected: Int = 0) {
    val remaining: Int get() = (expected - done).coerceAtLeast(0)
    val percent: Int get() = if (expected == 0) 100 else (done * 100 / expected)
}

data class Progress(
    val total: Counter,
    val byTerm: Map<Int, Counter>,
    val bySubject: Map<String, Counter>,
    val byComponent: Map<String, Counter>
)

/**
 * لوحة تقدّم الرصد: لكل تلميذ × كل مكوّن متوقع (مادة/فصل/مكوّن) نبحث في الرصد الخام،
 * والخانة غير المرصودة تُحسب «لم يُرصد». لا تعديل ولا حساب نتائج هنا — عرض فقط.
 */
fun GradeData.progress(): Progress {
    val total = Counter()
    val terms = linkedMapOf<Int, Counter>()
    val subjectCounts = linkedMapOf<String, Counter>()
    val componentCounts = linkedMapOf<String, Counter>()
    // خانات الدور الثاني متوقعة لتلاميذ الدور الثاني فقط، لا لكل التلاميذ،
    // حتى لا يظهر «ما لم يُرصد» مضخّماً في الداش بورد.
    val secondRound = secondRoundIds()
    for (subject in subjects) {
        for (component in subject.components) {
            val byTerm = terms.getOrPut(component.term) { Counter() }
            val bySubject = subjectCounts.getOrPut(subject.key) { Counter() }
            val byComponent = componentCounts.getOrPut(component.key) { Counter() }
            for (student in students) {
                if (component.term == 3 && student.id !in secondRound) continue
                total.expected++
                byTerm.expected++
                bySubject.expected++
                byComponent.expected++
                if (score(student.id, subject.key, component.term, component.key).isNotEmpty()) {
                    total.done++
                    byTerm.done++
                    bySubject.done++
                    byComponent.done++
                }
            }
        }
    }
    return Progress(total, terms, subjectCounts, componentCounts)
}

/** تلاميذ الدور الثاني: من نتيجة آخر العام أو من درجات الترم ٣ المرصودة. */
fun GradeData.secondRoundIds(): Set<Long> =
    (resultsOf("annual").filter { it.outcome == "دور ثان" }.map { it.student } +
        scores.filter { it.term == 3 }.map { it.student }).toSet()

/** إحصاءات النتائج للعرض فقط (بدون أي طباعة). */
data class OutcomeStat(val label: String, val count: Int)

fun GradeData.outcomeStats(period: String): List<OutcomeStat> =
    resultsOf(period).groupBy { it.outcome.ifBlank { "غير مكتمل" } }
        .map { (label, rows) -> OutcomeStat(label, rows.size) }
        .sortedByDescending { it.count }

fun GradeData.levelStats(period: String): List<OutcomeStat> =
    resultsOf(period).groupBy { it.level.ifBlank { "—" } }
        .map { (label, rows) -> OutcomeStat(label, rows.size) }
        .sortedByDescending { it.count }

fun termLabel(term: Int): String = when (term) {
    1 -> "الفصل الأول"
    2 -> "الفصل الثاني"
    3 -> "الدور الثاني"
    else -> "فصل $term"
}

fun periodLabel(period: String): String = when (period) {
    "mid" -> "نصف العام"
    "annual" -> "آخر العام"
    "second" -> "الدور الثاني"
    else -> period
}

fun gradeShort(grade: Int): String {
    val names = listOf("الأول", "الثاني", "الثالث", "الرابع", "الخامس", "السادس")
    return if (grade in 1..6) "الصف ${names[grade - 1]}" else "صف $grade"
}

fun committeeLabel(number: Int): String = if (number > 0) "لجنة $number" else "بدون لجنة"

/** تنسيق بلا اعتماد على لغة الجهاز حتى لا تختلف الأرقام بين هاتف وآخر. */
private fun fixed(value: Double, digits: Int): String {
    val factor = if (digits == 2) 100.0 else 10.0
    val rounded = kotlin.math.round(value * factor) / factor
    return rounded.toString()
}

fun percentText(value: Double): String = if (value < 0) "—" else "٪ " + fixed(value, 1)

fun maxText(value: Double): String = if (value % 1.0 == 0.0) value.toInt().toString() else fixed(value, 2)
