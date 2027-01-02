package eg.kontrol.attendance.data

/** إحصاءات التلاميذ: كم تلميذاً اكتمل رصده، وكم تلميذاً لم يُرصد بعد. */
data class StudentStats(
    val total: Int = 0,
    val complete: Int = 0,
    val partial: Int = 0,
    val none: Int = 0,
    /** عدد الدرجات التي لم تُكتب بعد (لكل التلاميذ). */
    val missingGrades: Int = 0,
    /** عدد الدرجات المكتوبة فعلاً. */
    val recordedGrades: Int = 0
) {
    val percent: Int get() = if (total == 0) 100 else complete * 100 / total
}

/** إحصاءات المواد: كم مادةً اكتمل رصدها لكل تلاميذها. */
data class SubjectStats(val total: Int = 0, val complete: Int = 0, val partial: Int = 0) {
    val percent: Int get() = if (total == 0) 100 else complete * 100 / total
}

data class Overview(
    val students: StudentStats,
    val subjects: SubjectStats,
    val committees: Int,
    val outcomes: List<OutcomeStat>,
    val grades: List<GradeOverview>
)

data class GradeOverview(
    val grade: Int,
    val name: String,
    val students: StudentStats,
    val subjects: SubjectStats,
    val committees: Int
)

/** تلميذ «مكتمل الرصد» = كل درجاته المتوقعة مكتوبة؛ «جزئي» = كتبت بعضها. */
fun GradeData.studentStats(): StudentStats {
    val second = secondRoundIds()
    var complete = 0
    var partial = 0
    var none = 0
    var missing = 0
    var recorded = 0
    for (student in students) {
        var expected = 0
        var done = 0
        for (subject in subjects) {
            for (c in subject.components) {
                if (c.term == 3 && student.id !in second) continue
                expected++
                if (score(student.id, subject.key, c.term, c.key).isNotEmpty()) done++ else missing++
            }
        }
        recorded += done
        when {
            expected > 0 && done == expected -> complete++
            done > 0 -> partial++
            else -> none++
        }
    }
    return StudentStats(students.size, complete, partial, none, missing, recorded)
}

/** مادة «مكتملة الرصد» = كل درجاتها مكتوبة لكل تلاميذ الصف. */
fun GradeData.subjectStats(): SubjectStats {
    val second = secondRoundIds()
    var complete = 0
    var partial = 0
    for (subject in subjects) {
        var expected = 0
        var done = 0
        for (c in subject.components) {
            for (student in students) {
                if (c.term == 3 && student.id !in second) continue
                expected++
                if (score(student.id, subject.key, c.term, c.key).isNotEmpty()) done++
            }
        }
        if (expected > 0 && done == expected) complete++
        else if (done > 0) partial++
    }
    return SubjectStats(subjects.size, complete, partial)
}

fun GradeData.overview(): GradeOverview = GradeOverview(
    grade = grade, name = name, students = studentStats(),
    subjects = subjectStats(), committees = committees.size
)

/** إحصاءات شاملة خاصة بالتلاميذ والمواد على مستوى المدرسة كلها. */
fun Snapshot.overview(): Overview {
    val gradeOverviews = grades.map { it.overview() }
    val students = gradeOverviews.fold(StudentStats()) { acc, g ->
        StudentStats(
            total = acc.total + g.students.total,
            complete = acc.complete + g.students.complete,
            partial = acc.partial + g.students.partial,
            none = acc.none + g.students.none,
            missingGrades = acc.missingGrades + g.students.missingGrades,
            recordedGrades = acc.recordedGrades + g.students.recordedGrades
        )
    }
    val subjects = gradeOverviews.fold(SubjectStats()) { acc, g ->
        SubjectStats(acc.total + g.subjects.total, acc.complete + g.subjects.complete, acc.partial + g.subjects.partial)
    }
    val outcomes = grades.flatMap { it.resultsOf("annual") }
        .groupBy { it.outcome.ifBlank { "غير مكتمل" } }
        .map { (label, rows) -> OutcomeStat(label, rows.size) }
        .sortedByDescending { it.count }
    return Overview(students, subjects, committeeCount, outcomes, gradeOverviews)
}
