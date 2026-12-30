package eg.kontrol.attendance.data

/** تلميذ كما يُقرأ من ملف الكنترول. */
data class Student(
    val id: Long = 0,
    val name: String,
    val seat: Int = 0,
    val committee: Int = 0,
    val grade: Int = 0,
    val className: String = "",
    val nationalId: String = "",
    val code: String = "",
    val gender: String = "",
    val religion: String = "",
    val status: String = ""
)

/** يوم غياب مفتوح (تاريخ من ساعة الموبايل + وقت الفتح + الملاحظون). */
data class Day(
    val id: Long = 0,
    val date: String,
    val openedAt: String = "",
    val observers: String = ""
)

/** سجل غياب واحد: تلميذ + يوم + وقت التسجيل. */
data class AbsenceRecord(
    val absenceId: Long = 0,
    val dayId: Long = 0,
    val date: String = "",
    val studentId: Long = 0,
    val studentName: String = "",
    val seat: Int = 0,
    val committee: Int = 0,
    val grade: Int = 0,
    val markedAt: String = ""
)

/** إحصائية تلميذ في فترة: عدد أيام الغياب وأيامها. */
data class AbsenceSummary(
    val studentName: String,
    val seat: Int,
    val committee: Int,
    val grade: Int,
    val days: List<String>
) {
    val dayCount: Int get() = days.size
}
