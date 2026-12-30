package eg.kontrol.attendance.core

import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale

/**
 * التواريخ كلها من ساعة الموبايل نفسها، وتُحفظ كنص ثابت بصيغة yyyy-MM-dd
 * حتى تُقارن وتُرتّب بسهولة، وتظهر للمستخدم بالعربية.
 */
object Dates {

    private val weekdayNames = arrayOf(
        "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"
    )

    fun todayKey(now: Date = Date()): String = SimpleDateFormat("yyyy-MM-dd", Locale.US).format(now)

    fun nowTime(now: Date = Date()): String = SimpleDateFormat("HH:mm", Locale.US).format(now)

    fun nowStamp(now: Date = Date()): String = SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.US).format(now)

    fun parseKey(key: String): Date? = try {
        SimpleDateFormat("yyyy-MM-dd", Locale.US).apply { isLenient = false }.parse(key)
    } catch (e: Exception) {
        null
    }

    fun weekday(dateKey: String): String {
        val date = parseKey(dateKey) ?: return ""
        val calendar = Calendar.getInstance().apply { time = date }
        return weekdayNames[(calendar.get(Calendar.DAY_OF_WEEK) - 1).coerceIn(0, 6)]
    }

    /** 28-12-2026 */
    fun short(dateKey: String): String {
        val parts = dateKey.split('-')
        return if (parts.size == 3) "${parts[2]}-${parts[1]}-${parts[0]}" else dateKey
    }

    /** الأحد 28-12-2026 */
    fun full(dateKey: String): String {
        val day = weekday(dateKey)
        return if (day.isEmpty()) short(dateKey) else "$day ${short(dateKey)}"
    }

    fun isToday(dateKey: String): Boolean = dateKey == todayKey()

    fun isYesterday(dateKey: String, now: Date = Date()): Boolean {
        val calendar = Calendar.getInstance().apply { time = now }
        calendar.add(Calendar.DAY_OF_YEAR, -1)
        return dateKey == SimpleDateFormat("yyyy-MM-dd", Locale.US).format(calendar.time)
    }

    /** «النهاردة» / «أمس» / التاريخ الكامل */
    fun relative(dateKey: String, now: Date = Date()): String = when {
        isToday(dateKey) -> "النهاردة"
        isYesterday(dateKey, now) -> "أمس"
        else -> full(dateKey)
    }

    fun addDays(dateKey: String, days: Int): String {
        val calendar = Calendar.getInstance()
        val date = parseKey(dateKey) ?: return dateKey
        calendar.time = date
        calendar.add(Calendar.DAY_OF_YEAR, days)
        return SimpleDateFormat("yyyy-MM-dd", Locale.US).format(calendar.time)
    }
}
