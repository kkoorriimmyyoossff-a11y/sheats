package eg.kontrol.attendance.core

import org.xml.sax.Attributes
import org.xml.sax.InputSource
import org.xml.sax.helpers.DefaultHandler
import java.io.ByteArrayInputStream
import java.io.File
import java.util.zip.ZipFile
import javax.xml.parsers.SAXParser
import javax.xml.parsers.SAXParserFactory

/**
 * قارئ ملفات Excel (xlsx) بدون أي مكتبات خارجية:
 * يقرأ محتوى ملف الـ zip ويستخرج الخلايا النصية من كل ورقة عمل.
 * يعمل مع الملفات التي يصدّرها برنامج الكنترول (ClosedXML) ومع ملفات Excel العادية.
 */
object XlsxReader {

    class ExcelFormatException(message: String) : Exception(message)

    data class Sheet(val name: String, val rows: List<List<String>>) {
        val rowCount: Int get() = rows.size
        val colCount: Int get() = rows.maxOfOrNull { it.size } ?: 0

        fun cell(row: Int, col: Int): String {
            val line = rows.getOrNull(row) ?: return ""
            return line.getOrNull(col)?.trim() ?: ""
        }

        fun isEmptyCell(row: Int, col: Int): Boolean = cell(row, col).isEmpty()
    }

    fun read(file: File): List<Sheet> {
        val lower = file.name.lowercase()
        if (lower.endsWith(".xls") || lower.endsWith(".xlsb")) {
            throw ExcelFormatException(
                "الملف بصيغة قديمة (.xls/.xlsb). افتحه في Excel واحفظه بصيغة xlsx ثم أعد الاستيراد."
            )
        }
        return try {
            ZipFile(file).use { zip -> readZip(zip) }
        } catch (e: ExcelFormatException) {
            throw e
        } catch (e: Exception) {
            throw ExcelFormatException(
                "تعذّر فتح الملف. تأكد أنه ملف Excel بصيغة xlsx صادر من برنامج الكنترول."
            )
        }
    }

    private fun readZip(zip: ZipFile): List<Sheet> {
        val entries = HashMap<String, java.util.zip.ZipEntry>()
        val enumeration = zip.entries()
        while (enumeration.hasMoreElements()) {
            val entry = enumeration.nextElement()
            entries[entry.name.lowercase()] = entry
        }

        fun bytes(path: String): ByteArray? {
            val entry = entries[path.lowercase().removePrefix("/")] ?: return null
            return zip.getInputStream(entry).use { it.readBytes() }
        }

        val workbookBytes = bytes("xl/workbook.xml")
            ?: throw ExcelFormatException("الملف لا يحتوي على بيانات Excel صحيحة (ورقة العمل غير موجودة).")
        val sheetRefs = parseWorkbook(workbookBytes)
        val relations = bytes("xl/_rels/workbook.xml.rels")?.let { parseRelations(it) } ?: emptyMap()
        val sharedStrings = bytes("xl/sharedStrings.xml")?.let { parseSharedStrings(it) } ?: emptyList()

        val sheets = ArrayList<Sheet>()
        sheetRefs.forEachIndexed { index, ref ->
            val target = relations[ref.relationshipId] ?: "worksheets/sheet${index + 1}.xml"
            val data = bytes(resolveTarget(target))
                ?: bytes("xl/worksheets/sheet${index + 1}.xml")
                ?: return@forEachIndexed
            sheets.add(Sheet(ref.name, parseSheet(data, sharedStrings)))
        }
        if (sheets.isEmpty()) throw ExcelFormatException("لا توجد أوراق عمل يمكن قراءتها في الملف.")
        return sheets
    }

    private fun resolveTarget(target: String): String {
        var path = target.replace('\\', '/')
        if (path.startsWith("/")) return path.trimStart('/')
        path = path.removePrefix("./")
        while (path.startsWith("../")) path = path.substring(3)
        return if (path.startsWith("xl/")) path else "xl/$path"
    }

    // ---------- أجزاء ملف xlsx ----------

    private data class SheetRef(val name: String, val relationshipId: String?)

    private fun parseWorkbook(bytes: ByteArray): List<SheetRef> {
        val handler = object : DefaultHandler() {
            val refs = ArrayList<SheetRef>()
            override fun startElement(uri: String?, localName: String?, qName: String?, attributes: Attributes?) {
                if (elementName(localName, qName) != "sheet") return
                val name = attribute(attributes, "name") ?: return
                refs.add(SheetRef(name, relationshipId(attributes)))
            }
        }
        parse(bytes, handler)
        return handler.refs
    }

    private fun parseRelations(bytes: ByteArray): Map<String, String> {
        val handler = object : DefaultHandler() {
            val map = HashMap<String, String>()
            override fun startElement(uri: String?, localName: String?, qName: String?, attributes: Attributes?) {
                if (elementName(localName, qName) != "Relationship") return
                val id = attribute(attributes, "Id") ?: return
                val target = attribute(attributes, "Target") ?: return
                map[id] = target
            }
        }
        parse(bytes, handler)
        return handler.map
    }

    private fun parseSharedStrings(bytes: ByteArray): List<String> {
        val handler = SharedStringsHandler()
        parse(bytes, handler)
        return handler.values
    }

    private fun parseSheet(bytes: ByteArray, shared: List<String>): List<List<String>> {
        val handler = SheetHandler(shared)
        parse(bytes, handler)
        return handler.result()
    }

    private fun parse(bytes: ByteArray, handler: DefaultHandler) {
        val parser: SAXParser = try {
            val factory = SAXParserFactory.newInstance()
            factory.isNamespaceAware = false
            factory.isValidating = false
            try {
                factory.setFeature("http://apache.org/xml/features/nonvalidating/load-external-dtd", false)
            } catch (_: Exception) {
                // غير مدعومة في كل التنفيذات — لا مشكلة
            }
            factory.newSAXParser()
        } catch (e: Exception) {
            throw ExcelFormatException("تعذّر تهيئة قارئ ملفات Excel على هذا الجهاز.")
        }
        val source = InputSource(ByteArrayInputStream(bytes))
        source.encoding = "UTF-8"
        parser.parse(source, handler)
    }

    private class SharedStringsHandler : DefaultHandler() {
        val values = ArrayList<String>()
        private val current = StringBuilder()
        private var inItem = false
        private var inText = false
        private var phoneticDepth = 0

        override fun startElement(uri: String?, localName: String?, qName: String?, attributes: Attributes?) {
            when (elementName(localName, qName)) {
                "si" -> {
                    inItem = true
                    current.setLength(0)
                }
                "rPh" -> phoneticDepth++
                "t" -> if (phoneticDepth == 0) inText = true
            }
        }

        override fun characters(ch: CharArray, start: Int, length: Int) {
            if (inItem && inText) current.append(ch, start, length)
        }

        override fun endElement(uri: String?, localName: String?, qName: String?) {
            when (elementName(localName, qName)) {
                "t" -> inText = false
                "rPh" -> if (phoneticDepth > 0) phoneticDepth--
                "si" -> {
                    values.add(current.toString())
                    inItem = false
                }
            }
        }
    }

    private class SheetHandler(private val shared: List<String>) : DefaultHandler() {
        private val rows = HashMap<Int, HashMap<Int, String>>()
        private var rowIndex = -1
        private var columnIndex = -1
        private var cellType: String? = null
        private var lastRow = -1
        private val value = StringBuilder()
        private val inlineText = StringBuilder()
        private var inValue = false
        private var inInlineText = false
        private var inInlineString = false

        override fun startElement(uri: String?, localName: String?, qName: String?, attributes: Attributes?) {
            when (elementName(localName, qName)) {
                "row" -> {
                    rowIndex = attribute(attributes, "r")?.toIntOrNull()?.minus(1) ?: (rowIndex + 1)
                    lastRow = maxOf(lastRow, rowIndex)
                }
                "c" -> {
                    val reference = attribute(attributes, "r")
                    columnIndex = reference?.let { columnOf(it) } ?: (columnIndex + 1)
                    cellType = attribute(attributes, "t")
                    value.setLength(0)
                    inlineText.setLength(0)
                }
                "v" -> inValue = true
                "is" -> inInlineString = true
                "t" -> if (inInlineString) inInlineText = true
            }
        }

        override fun characters(ch: CharArray, start: Int, length: Int) {
            if (inValue) value.append(ch, start, length)
            if (inInlineText) inlineText.append(ch, start, length)
        }

        override fun endElement(uri: String?, localName: String?, qName: String?) {
            when (elementName(localName, qName)) {
                "v" -> inValue = false
                "t" -> inInlineText = false
                "is" -> inInlineString = false
                "c" -> {
                    val text = when (cellType) {
                        "s" -> shared.getOrNull(value.toString().trim().toIntOrNull() ?: -1) ?: ""
                        "inlineStr" -> inlineText.toString()
                        "b" -> if (value.toString().trim() == "1") "1" else "0"
                        "str", "e" -> value.toString()
                        else -> numberText(value.toString())
                    }
                    if (text.isNotBlank() && rowIndex >= 0 && columnIndex >= 0) {
                        rows.getOrPut(rowIndex) { HashMap() }[columnIndex] = text.trim()
                    }
                    cellType = null
                }
            }
        }

        fun result(): List<List<String>> {
            if (lastRow < 0) return emptyList()
            val table = ArrayList<List<String>>(lastRow + 1)
            for (row in 0..lastRow) {
                val cells = rows[row]
                if (cells.isNullOrEmpty()) {
                    table.add(emptyList())
                    continue
                }
                val width = cells.keys.max() + 1
                val line = ArrayList<String>(width)
                for (column in 0 until width) line.add(cells[column] ?: "")
                table.add(line)
            }
            while (table.isNotEmpty() && table.last().all { it.isBlank() }) table.removeAt(table.size - 1)
            return table
        }
    }

    // ---------- أدوات مساعدة ----------

    private fun elementName(localName: String?, qName: String?): String {
        if (!localName.isNullOrEmpty()) return localName
        if (qName.isNullOrEmpty()) return ""
        val colon = qName.indexOf(':')
        return if (colon >= 0) qName.substring(colon + 1) else qName
    }

    private fun attribute(attributes: Attributes?, name: String): String? {
        if (attributes == null) return null
        for (i in 0 until attributes.length) {
            val qName = attributes.getQName(i) ?: ""
            val local = attributes.getLocalName(i) ?: ""
            if (qName.equals(name, true) || local.equals(name, true)) return attributes.getValue(i)
            if (qName.substringAfter(':', qName).equals(name, true)) return attributes.getValue(i)
        }
        return null
    }

    private fun relationshipId(attributes: Attributes?): String? {
        if (attributes == null) return null
        for (i in 0 until attributes.length) {
            val qName = attributes.getQName(i) ?: ""
            if (qName.equals("r:id", true) || qName.equals("id", true)) return attributes.getValue(i)
            val local = attributes.getLocalName(i) ?: ""
            if (local.equals("id", true) && (attributes.getURI(i) ?: "").isNotEmpty()) return attributes.getValue(i)
        }
        return null
    }

    private fun columnOf(reference: String): Int {
        var column = 0
        var seen = false
        for (ch in reference) {
            when {
                ch in 'A'..'Z' -> {
                    column = column * 26 + (ch - 'A' + 1)
                    seen = true
                }
                ch in 'a'..'z' -> {
                    column = column * 26 + (ch - 'a' + 1)
                    seen = true
                }
                ch == '$' -> continue
                else -> break
            }
        }
        return if (seen) column - 1 else -1
    }

    private fun numberText(raw: String): String {
        val text = raw.trim()
        if (text.isEmpty()) return ""
        val number = text.toDoubleOrNull() ?: return text
        if (number.isNaN() || number.isInfinite()) return text
        return if (number == Math.floor(number) && Math.abs(number) < 1e15) {
            number.toLong().toString()
        } else {
            text
        }
    }
}
