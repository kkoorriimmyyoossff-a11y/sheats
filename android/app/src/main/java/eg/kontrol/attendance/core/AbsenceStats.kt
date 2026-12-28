package eg.kontrol.attendance.core

import eg.kontrol.attendance.data.AbsenceRecord
import eg.kontrol.attendance.data.AbsenceSummary

/** تجميع سجلات الغياب في إحصاءات (إجمالي كل الأيام أو يوم معيّن). */
object AbsenceStats {

    /** إجمالي الغياب لكل تلميذ، الأكثر غياباً أولاً. */
    fun summarize(records: List<AbsenceRecord>): List<AbsenceSummary> =
        records.groupBy { it.studentId }
            .map { (_, rows) ->
                val first = rows.first()
                AbsenceSummary(
                    studentName = first.studentName,
                    seat = first.seat,
                    committee = first.committee,
                    grade = first.grade,
                    days = rows.map { it.date }.distinct().sortedDescending()
                )
            }
            .sortedWith(compareByDescending<AbsenceSummary> { it.dayCount }.thenBy { it.committee }.thenBy { it.seat })

    data class DayGroup(val date: String, val records: List<AbsenceRecord>, val observers: String)

    /** سجلات الغياب مجمّعة يوماً بيوم، الأحدث أولاً. */
    fun byDay(records: List<AbsenceRecord>, observersOf: (String) -> String = { "" }): List<DayGroup> =
        records.groupBy { it.date }
            .toSortedMap(compareByDescending<String> { it })
            .map { (date, rows) ->
                DayGroup(
                    date = date,
                    records = rows.sortedWith(compareBy({ it.committee }, { it.seat }, { it.studentName })),
                    observers = observersOf(date)
                )
            }

    /** أسطر تقرير نصي جاهز للمشاركة. */
    fun report(title: String, summaries: List<AbsenceSummary>, observers: String = ""): String {
        val builder = StringBuilder(title).append('\n')
        if (observers.isNotBlank()) builder.append("الملاحظون: ").append(observers).append('\n')
        builder.append("عدد التلاميذ الغائبين: ").append(summaries.size).append('\n')
        builder.append("------------------------------\n")
        summaries.forEachIndexed { index, row ->
            builder.append(index + 1).append(". ")
                .append(row.studentName)
                .append(" — جلوس ").append(row.seat)
                .append(" — لجنة ").append(row.committee)
                .append(" — ").append(row.dayCount).append(" يوم")
                .append('\n')
            builder.append("   الأيام: ").append(row.days.joinToString("، ") { Dates.short(it) }).append('\n')
        }
        builder.append("------------------------------\n")
        return builder.toString()
    }
}
