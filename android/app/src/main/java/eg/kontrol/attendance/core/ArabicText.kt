package eg.kontrol.attendance.core

/**
 * أدوات توحيد النصوص العربية:
 * المستخدم يكتب الاسم بأي شكل (أ/ا، ة/ه، ى/ي، تشكيل، مسافات)، والبحث لازم يلقاه.
 * وتُستخدم أيضاً لمطابقة عناوين أعمدة ملف الإكسل حتى لو اختلف رسم الكلمة.
 */
object ArabicText {

    /** يحوّل التشكيل والتطويل والأرقام العربية إلى صيغة موحّدة. */
    fun normalize(raw: String?): String {
        if (raw.isNullOrEmpty()) return ""
        val out = StringBuilder(raw.length)
        var lastSpace = false
        for (rawChar in raw) {
            val ch = unifyChar(rawChar)
            if (ch == null) continue
            if (ch.isWhitespace()) {
                if (!lastSpace) out.append(' ')
                lastSpace = true
            } else {
                out.append(ch)
                lastSpace = false
            }
        }
        return out.toString().trim()
    }

    /**
     * مفتاح البحث: بدون مسافات ولا علامات ترقيم، حتى يجد «عبد الله» عند كتابة «عبدالله».
     */
    fun searchKey(raw: String?): String {
        val normalized = normalize(raw)
        val out = StringBuilder(normalized.length)
        for (ch in normalized) {
            if (ch.isLetterOrDigit()) out.append(ch)
        }
        return out.toString()
    }

    private fun unifyChar(ch: Char): Char? = when {
        // تشكيل وعلامات لا تُلفظ
        ch in '\u064B'..'\u065F' -> null
        ch == '\u0670' || ch == '\u0640' -> null
        ch == '\u200C' || ch == '\u200D' || ch == '\u200E' || ch == '\u200F' || ch == '\uFEFF' -> null
        // أرقام عربية-هندية وفارسية
        ch in '\u0660'..'\u0669' -> ('0' + (ch - '\u0660'))
        ch in '\u06F0'..'\u06F9' -> ('0' + (ch - '\u06F0'))
        // توحيد الحروف
        ch == '\u0623' || ch == '\u0625' || ch == '\u0622' || ch == '\u0671' -> '\u0627' // أ إ آ ٱ ← ا
        ch == '\u0649' -> '\u064A' // ى ← ي
        ch == '\u0629' -> '\u0647' // ة ← ه
        ch == '\u0624' -> '\u0648' // ؤ ← و
        ch == '\u0626' -> '\u064A' // ئ ← ي
        ch == '\u06A9' -> '\u0643' // ك فارسية ← ك
        ch == '\u06CC' -> '\u064A'
        else -> ch
    }

    /** يحوّل الأرقام العربية إلى إنجليزية ثم يرجع أول رقم صحيح داخل النص (مثل «لجنة ٣» ← 3). */
    fun firstInt(raw: String?): Int? {
        if (raw == null) return null
        val normalized = normalize(raw)
        val out = StringBuilder()
        var started = false
        for (ch in normalized) {
            if (ch.isDigit()) {
                out.append(ch)
                started = true
            } else if (started) {
                break
            }
        }
        if (out.isEmpty()) return null
        return out.toString().toIntOrNull()
    }

    /** تحديد الصف الدراسي من نص مثل «الصف الأول الإبتدائى» أو «الصف الاول». */
    fun gradeFromText(raw: String?): Int? {
        val text = normalize(raw)
        if (text.isEmpty()) return null
        val hasGradeWord = text.contains("الصف") || text.contains("صف") || text.contains("ابتدائ")
        if (!hasGradeWord) return null
        return gradeFromOrdinal(text)
    }

    /** ترتيب الصف من كلمة الترتيب فقط، بغض النظر عن وجود كلمة «الصف». */
    fun gradeFromOrdinal(text: String): Int? {
        val words = listOf(
            1 to listOf("الاول", "اول", "الاولى", "اولى"),
            2 to listOf("الثانى", "الثاني", "ثانى", "ثاني", "الثانيه", "الثانية", "تانيه", "تانية"),
            3 to listOf("الثالث", "ثالث", "الثالثه", "الثالثة", "ثالثه", "ثالثة", "تالته", "تالتة"),
            4 to listOf("الرابع", "رابع", "الرابعه", "الرابعة", "رابعه", "رابعة"),
            5 to listOf("الخامس", "خامس", "الخامسه", "الخامسة", "خامسه", "خامسة"),
            6 to listOf("السادس", "سادس", "السادسه", "السادسة", "سادسه", "سادسة")
        )
        // الأطول أولاً حتى لا تُطابق «الثاني» داخل «الثانية» بشكل خاطئ
        val ordered = words.sortedByDescending { entry -> entry.second.maxOf { it.length } }
        for ((grade, forms) in ordered) {
            for (form in forms) {
                if (containsWord(text, normalize(form))) return grade
            }
        }
        return null
    }

    private fun containsWord(text: String, word: String): Boolean {
        var index = text.indexOf(word)
        while (index >= 0) {
            val before = if (index == 0) ' ' else text[index - 1]
            val afterIndex = index + word.length
            val after = if (afterIndex >= text.length) ' ' else text[afterIndex]
            if (!before.isLetterOrDigit() && !after.isLetterOrDigit()) return true
            index = text.indexOf(word, index + 1)
        }
        return false
    }

    /** هل النص عنوان قسم (منقولون/محولون/مستجدون) وليس اسم تلميذ؟ */
    fun isSectionTitle(raw: String?): Boolean {
        val t = normalize(raw)
        if (t.isEmpty() || t.length > 45) return false
        val starts = listOf(
            "منقول", "محول", "مستجد", "باق",
            "المنقول", "المحول", "المستجد", "الباق",
            "الطلاب", "طلبه", "التلاميذ", "اسماء", "بيانات", "كشف", "ادخال"
        )
        return starts.any { t.startsWith(it) }
    }
}
