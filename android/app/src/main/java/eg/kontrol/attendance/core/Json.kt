package eg.kontrol.attendance.core

/**
 * قارئ JSON صغير بلا أي مكتبة خارجية ولا اعتماد على Android،
 * حتى تعمل اختبارات الوحدة على الحاسوب ويُقرأ ملف الكنترول كما هو.
 * الناتج: Map<String, Any?> و List<Any?> و String و Double و Boolean و null.
 */
object Json {
    fun parse(text: String): Map<String, Any?> {
        val value = Parser(text).value()
        return value as? Map<String, Any?>
            ?: throw IllegalArgumentException("الملف ليس لقطة كنترول صالحة")
    }

    private class Parser(private val s: String) {
        private var i = 0

        fun value(): Any? {
            skipSpaces()
            if (i >= s.length) throw error("نهاية الملف غير متوقعة")
            return when (s[i]) {
                '{' -> obj()
                '[' -> arr()
                '"' -> str()
                't' -> { word("true"); true }
                'f' -> { word("false"); false }
                'n' -> { word("null"); null }
                else -> num()
            }
        }

        private fun obj(): Map<String, Any?> {
            i++ // {
            val out = LinkedHashMap<String, Any?>()
            skipSpaces()
            if (i < s.length && s[i] == '}') { i++; return out }
            while (i < s.length) {
                skipSpaces()
                if (i >= s.length || s[i] != '"') throw error("اسم حقل متوقع")
                val key = str()
                skipSpaces()
                if (i >= s.length || s[i] != ':') throw error("نقطتان متوقعتان")
                i++
                out[key] = value()
                skipSpaces()
                if (i >= s.length) throw error("قوس مفقود")
                when (s[i]) {
                    ',' -> i++
                    '}' -> { i++; return out }
                    else -> throw error("فاصلة أو قوس متوقع")
                }
            }
            throw error("قوس مفقود")
        }

        private fun arr(): List<Any?> {
            i++ // [
            val out = ArrayList<Any?>()
            skipSpaces()
            if (i < s.length && s[i] == ']') { i++; return out }
            while (i < s.length) {
                out.add(value())
                skipSpaces()
                if (i >= s.length) throw error("قوس مربع مفقود")
                when (s[i]) {
                    ',' -> i++
                    ']' -> { i++; return out }
                    else -> throw error("فاصلة أو قوس مربع متوقع")
                }
            }
            throw error("قوس مربع مفقود")
        }

        private fun str(): String {
            i++ // "
            val out = StringBuilder()
            while (i < s.length) {
                val c = s[i++]
                when {
                    c == '"' -> return out.toString()
                    c != '\\' -> out.append(c)
                    i >= s.length -> throw error("هروب ناقص")
                    else -> {
                        val e = s[i++]
                        when (e) {
                            '"' -> out.append('"')
                            '\\' -> out.append('\\')
                            '/' -> out.append('/')
                            'b' -> out.append('\b')
                            'f' -> out.append('\u000C')
                            'n' -> out.append('\n')
                            'r' -> out.append('\r')
                            't' -> out.append('\t')
                            'u' -> {
                                if (i + 4 > s.length) throw error("رمز يونيكود ناقص")
                                val hex = s.substring(i, i + 4)
                                i += 4
                                out.append(hex.toInt(16).toChar())
                            }
                            else -> throw error("هروب غير معروف")
                        }
                    }
                }
            }
            throw error("علامة تنصيص مفقودة")
        }

        private fun num(): Double {
            val start = i
            while (i < s.length && (s[i].isDigit() || s[i] == '-' || s[i] == '+' || s[i] == '.' || s[i] == 'e' || s[i] == 'E')) i++
            val raw = s.substring(start, i)
            return raw.toDoubleOrNull() ?: throw error("رقم غير صالح: $raw")
        }

        private fun word(w: String) {
            if (!s.startsWith(w, i)) throw error("كلمة غير صالحة")
            i += w.length
        }

        private fun skipSpaces() {
            while (i < s.length && s[i].isWhitespace()) i++
        }

        private fun error(why: String) = IllegalArgumentException("خطأ في النسخة عند $i: $why")
    }
}

@Suppress("UNCHECKED_CAST")
fun Map<String, Any?>.obj(key: String): Map<String, Any?> =
    this[key] as? Map<String, Any?> ?: emptyMap()

@Suppress("UNCHECKED_CAST")
fun Map<String, Any?>.arr(key: String): List<Any?> =
    this[key] as? List<Any?> ?: emptyList()

fun Map<String, Any?>.str(key: String, default: String = ""): String =
    this[key] as? String ?: default

fun Map<String, Any?>.num(key: String, default: Double = 0.0): Double =
    (this[key] as? Number)?.toDouble() ?: (this[key] as? String)?.toDoubleOrNull() ?: default

fun Map<String, Any?>.int(key: String, default: Int = 0): Int = num(key, default.toDouble()).toInt()

fun Map<String, Any?>.bool(key: String): Boolean = this[key] as? Boolean ?: false

@Suppress("UNCHECKED_CAST")
fun List<Any?>.objects(): List<Map<String, Any?>> = mapNotNull { it as? Map<String, Any?> }

fun List<Any?>.strings(): List<String> = mapNotNull { it as? String }
