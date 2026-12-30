package eg.kontrol.attendance

import eg.kontrol.attendance.core.AbsenceStats
import eg.kontrol.attendance.core.Dates
import eg.kontrol.attendance.data.AbsenceRecord
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class DatesAndStatsTest {

    @Test
    fun `اليوم والتاريخ بالعربية`() {
        assertEquals("الاثنين", Dates.weekday("2026-12-28"))
        assertEquals("الأحد", Dates.weekday("2026-12-27"))
        assertEquals("28-12-2026", Dates.short("2026-12-28"))
        assertEquals("الاثنين 28-12-2026", Dates.full("2026-12-28"))
    }

    @Test
    fun `إضافة يوم تعبر نهاية الشهر والسنة`() {
        assertEquals("2027-01-01", Dates.addDays("2026-12-31", 1))
        assertEquals("2026-12-30", Dates.addDays("2026-12-31", -1))
    }

    @Test
    fun `مفتاح التاريخ بصيغة ثابتة`() {
        val key = Dates.todayKey()
        assertTrue(Regex("""\d{4}-\d{2}-\d{2}""").matches(key))
        assertEquals(key, Dates.todayKey(Dates.parseKey(key)!!))
    }

    private fun record(name: String, seat: Int, committee: Int, date: String, id: Long) = AbsenceRecord(
        absenceId = id,
        dayId = 1,
        date = date,
        studentId = id,
        studentName = name,
        seat = seat,
        committee = committee,
        grade = 4,
        markedAt = "08:30"
    )

    @Test
    fun `الإجمالي يجمع أيام كل تلميذ ويرتب الأكثر غياباً أولاً`() {
        val records = listOf(
            record("احمد محمد", 101, 1, "2026-12-27", 1),
            record("احمد محمد", 101, 1, "2026-12-28", 1),
            record("سعيد علي", 102, 1, "2026-12-28", 2)
        )
        val summaries = AbsenceStats.summarize(records)
        assertEquals(2, summaries.size)
        assertEquals("احمد محمد", summaries.first().studentName)
        assertEquals(2, summaries.first().dayCount)
        assertEquals(listOf("2026-12-28", "2026-12-27"), summaries.first().days)
        assertEquals(101, summaries.first().seat)
        assertEquals(1, summaries.first().committee)
        assertEquals(1, summaries[1].dayCount)
    }

    @Test
    fun `التجميع يوماً بيوم الأحدث أولاً`() {
        val records = listOf(
            record("احمد محمد", 101, 2, "2026-12-27", 1),
            record("سعيد علي", 102, 1, "2026-12-28", 2)
        )
        val groups = AbsenceStats.byDay(records) { date -> if (date == "2026-12-28") "أ. محمود" else "" }
        assertEquals(2, groups.size)
        assertEquals("2026-12-28", groups.first().date)
        assertEquals("أ. محمود", groups.first().observers)
        assertEquals("سعيد علي", groups.first().records.first().studentName)
    }

    @Test
    fun `التقرير النصي يحتوي الاسم والجلوس واللجنة والأيام`() {
        val summaries = AbsenceStats.summarize(
            listOf(record("احمد محمد", 101, 3, "2026-12-28", 1))
        )
        val report = AbsenceStats.report("إحصائية", summaries, observers = "أ. محمود\nأ. سامي")
        assertTrue(report.contains("احمد محمد"))
        assertTrue(report.contains("جلوس 101"))
        assertTrue(report.contains("لجنة 3"))
        assertTrue(report.contains("28-12-2026"))
        assertTrue(report.contains("أ. محمود"))
    }
}
