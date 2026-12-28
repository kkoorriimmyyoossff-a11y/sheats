package eg.kontrol.attendance.core

import eg.kontrol.attendance.data.Student
import java.io.File

/**
 * تحليل ملف Excel الصادر من برنامج الكنترول وتحويله إلى قائمة تلاميذ.
 * يتعرّف على أعمدة: الاسم، رقم الجلوس، اللجنة، الفصل، الرقم القومي، الكود، النوع، الديانة، حالة القيد.
 * ويدعم أيضاً ملفاً عريضاً فيه عدة صفوف (أو عدة أقسام) في نفس الورقة.
 */
object ExcelImport {

    data class Outcome(
        val students: List<Student>,
        val grades: List<Int>,
        val sheetNames: List<String>,
        val warnings: List<String>
    ) {
        val hasStudents: Boolean get() = students.isNotEmpty()
        val grade: Int? get() = grades.singleOrNull()
        val gradeUnknown: Boolean get() = grades.any { it == 0 }

        /** يعطي الصف المختار يدوياً للتلاميذ الذين لم يُعرف صفهم من الملف. */
        fun withGrade(chosen: Int): Outcome = copy(
            students = students.map { if (it.grade == 0) it.copy(grade = chosen) else it },
            grades = grades.map { if (it == 0) chosen else it }.distinct()
        )
    }

    private enum class Kind { NAME, SEAT, COMMITTEE, CLASS, NATIONAL_ID, CODE, GENDER, RELIGION, STATUS, INDEX }

    /** يقرأ الملف ويعيد النتيجة (بدون لمس قاعدة البيانات). */
    fun parseFile(file: File, fallbackGrade: Int? = null): Outcome =
        parse(XlsxReader.read(file), fallbackGrade)

    fun parse(sheets: List<XlsxReader.Sheet>, fallbackGrade: Int? = null): Outcome {
        val students = ArrayList<Student>()
        val grades = LinkedHashSet<Int>()
        val warnings = ArrayList<String>()
        val sheetNames = ArrayList<String>()
        var skippedDuplicates = 0
        val seenSeat = HashSet<String>()
        val seenName = HashSet<String>()

        val skippedSheets = ArrayList<String>()
        for (sheet in sheets) {
            val hasNameColumn = sheet.rows.any { row -> row.any { classify(it) == Kind.NAME } }
            if (!hasNameColumn) {
                // زي ورقة «الملاحظون» في تصدير الكنترول — بيانات إضافية وليست أسماء تلاميذ
                skippedSheets.add(sheet.name)
                continue
            }
            val parsed = parseSheet(sheet, fallbackGrade, warnings)
            if (parsed.isEmpty()) continue
            sheetNames.add(sheet.name)
            for (student in parsed) {
                val seatKey = "s|${student.grade}|${student.seat}"
                val nameKey = "n|${student.grade}|${ArabicText.searchKey(student.name)}"
                val duplicate = (student.seat > 0 && seenSeat.contains(seatKey)) || seenName.contains(nameKey)
                if (duplicate) {
                    skippedDuplicates++
                    continue
                }
                if (student.seat > 0) seenSeat.add(seatKey)
                seenName.add(nameKey)
                students.add(student)
                grades.add(student.grade)
            }
        }

        if (students.isNotEmpty() && students.none { it.committee > 0 }) {
            warnings.add("لم يُعثر على عمود «اللجنة» في الملف — سيظهر التلاميذ بدون لجنة حتى تستورد ملفاً فيه اللجان.")
        }
        if (students.isNotEmpty() && students.all { it.seat == 0 }) {
            warnings.add("لم يُعثر على عمود «رقم الجلوس» في الملف — تأكد أنك تستورد ملف تصدير التلاميذ من برنامج الكنترول.")
        }
        if (skippedDuplicates > 0) warnings.add("تم تجاهل $skippedDuplicates صفاً مكرراً.")
        if (students.isEmpty()) {
            warnings.add("لم يُعثر على أي اسم تلميذ داخل الملف.")
            if (skippedSheets.isNotEmpty())
                warnings.add("أوراق تم تجاهلها لأنها لا تحتوي عمود «الاسم»: " + skippedSheets.joinToString("، "))
        }

        return Outcome(
            students = students,
            grades = grades.filter { it > 0 }.ifEmpty { listOf(0) },
            sheetNames = sheetNames,
            warnings = warnings
        )
    }

    private fun parseSheet(
        sheet: XlsxReader.Sheet,
        fallbackGrade: Int?,
        warnings: MutableList<String>
    ): List<Student> {
        val grid = sheet.rows
        if (grid.isEmpty()) return emptyList()

        val headerRows = ArrayList<Int>()
        for (row in grid.indices) {
            val kinds = grid[row].map { classify(it) }
            if (kinds.contains(Kind.NAME)) headerRows.add(row)
        }
        if (headerRows.isEmpty()) {
            warnings.add("الورقة «${sheet.name}» لا تحتوي على عمود «الاسم» — تم تجاهلها.")
            return emptyList()
        }

        val sheetGrade = ArabicText.gradeFromText(sheet.name)
        val result = ArrayList<Student>()

        headerRows.forEachIndexed { headerIndex, headerRow ->
            val headerCells = grid[headerRow]
            val kinds = headerCells.map { classify(it) }
            val nameColumns = kinds.indices.filter { kinds[it] == Kind.NAME }
            if (nameColumns.isEmpty()) return@forEachIndexed

            val dataEnd = if (headerIndex + 1 < headerRows.size) headerRows[headerIndex + 1] - 1 else grid.size - 1

            for (nameColumn in nameColumns) {
                val nextName = nameColumns.firstOrNull { it > nameColumn } ?: headerCells.size
                val prevName = nameColumns.lastOrNull { it < nameColumn } ?: -1
                // عمود واحد فقط في الصف = جدول واحد يمتد بعرض الورقة (ملف تصدير التلاميذ)
                // عدة أعمدة = ملف عريض فيه أكثر من جدول، فيُحدَّد لكل جدول نطاقه
                val left = if (nameColumns.size == 1) 0 else maxOf(prevName + 1, nameColumn - 4)
                val right = if (nameColumns.size == 1) kinds.lastIndex else minOf(nextName - 1, nameColumn + 4, kinds.lastIndex)

                // الصف يُقرأ من العنوان الأعلى في نفس مساحة الأعمدة (كل بلوك في الملف العريض له صفّه)
                val grade = gradeAboveHeader(grid, headerRow, left, right)
                    ?: gradeAboveHeader(grid, headerRow, null, null)
                    ?: sheetGrade
                    ?: fallbackGrade
                    ?: 0

                fun find(vararg wanted: Kind): Int? = findColumn(kinds, left, right, nameColumn, *wanted)

                // لا نستخدم عمود «م» (المسلسل) كرقم جلوس حتى لا تُحفظ أرقام غير حقيقية
                val seatColumn = find(Kind.SEAT)
                val committeeColumn = find(Kind.COMMITTEE)
                val classColumn = find(Kind.CLASS)
                val nationalIdColumn = find(Kind.NATIONAL_ID)
                val codeColumn = find(Kind.CODE)
                val genderColumn = find(Kind.GENDER)
                val religionColumn = find(Kind.RELIGION)
                val statusColumn = find(Kind.STATUS)
                val otherColumns = listOfNotNull(
                    seatColumn, committeeColumn, classColumn, nationalIdColumn, codeColumn,
                    genderColumn, religionColumn, statusColumn
                )

                for (row in (headerRow + 1)..dataEnd) {
                    if (row !in grid.indices) continue
                    val name = sheet.cell(row, nameColumn).trim()
                    if (name.length < 3) continue
                    if (name.toIntOrNull() != null) continue
                    if (classify(name) == Kind.NAME) continue

                    fun cell(column: Int?): String = if (column == null) "" else sheet.cell(row, column)

                    val extras = otherColumns.count { cell(it).isNotEmpty() }
                    if (otherColumns.isNotEmpty() && extras == 0) continue
                    if (otherColumns.isEmpty() && ArabicText.isSectionTitle(name)) continue

                    val seat = if (seatColumn == null) 0 else ArabicText.firstInt(sheet.cell(row, seatColumn)) ?: 0
                    val committee = if (committeeColumn == null) 0 else ArabicText.firstInt(sheet.cell(row, committeeColumn)) ?: 0
                    val nationalId = cell(nationalIdColumn).replace(" ", "")
                    result.add(
                        Student(
                            name = collapseSpaces(name),
                            seat = seat,
                            committee = committee,
                            grade = grade,
                            className = collapseSpaces(cell(classColumn)),
                            nationalId = nationalId,
                            code = cell(codeColumn).replace(" ", ""),
                            gender = collapseSpaces(cell(genderColumn)),
                            religion = collapseSpaces(cell(religionColumn)),
                            status = collapseSpaces(cell(statusColumn))
                        )
                    )
                }
            }
        }
        return result
    }

    private fun collapseSpaces(text: String): String =
        text.split(' ', '\t', '\n', '\r').filter { it.isNotBlank() }.joinToString(" ").trim()

    private fun findColumn(
        kinds: List<Kind?>,
        left: Int,
        right: Int,
        anchor: Int,
        vararg wanted: Kind
    ): Int? {
        for (kind in wanted) {
            var best: Int? = null
            for (column in left..right) {
                if (column < 0 || column >= kinds.size) continue
                if (kinds[column] != kind) continue
                if (best == null || kotlin.math.abs(column - anchor) < kotlin.math.abs(best - anchor)) best = column
            }
            if (best != null) return best
        }
        return null
    }

    private fun gradeAboveHeader(
        grid: List<List<String>>,
        headerRow: Int,
        left: Int?,
        right: Int?
    ): Int? {
        var row = headerRow - 1
        var scanned = 0
        while (row >= 0 && scanned < 8) {
            val line = grid[row]
            val from = (left ?: 0).coerceIn(0, maxOf(0, line.size - 1))
            val to = (right ?: (line.size - 1)).coerceIn(0, maxOf(0, line.size - 1))
            if (from <= to) {
                for (column in from..to) {
                    val grade = ArabicText.gradeFromText(line.getOrNull(column) ?: "")
                    if (grade != null) return grade
                }
            }
            row--
            scanned++
        }
        return null
    }

    private fun classify(raw: String): Kind? {
        val text = ArabicText.normalize(raw)
        if (text.isEmpty() || text.length > 30) return null
        val compact = text.replace(" ", "")
        if (compact == "م" || compact == "م." || compact == "م/" || compact == "#") return Kind.INDEX
        if (compact.contains("جلوس")) return Kind.SEAT
        if (compact.contains("مقعد")) return Kind.SEAT
        if (compact.contains("لجن")) return Kind.COMMITTEE
        if (compact.contains("قوم")) return Kind.NATIONAL_ID
        if (compact.contains("كود")) return Kind.CODE
        if (compact.contains("فصل")) return Kind.CLASS
        if (compact.contains("ديان")) return Kind.RELIGION
        if (compact.contains("قيد")) return Kind.STATUS
        if (compact == "النوع" || compact.contains("الجنس")) return Kind.GENDER
        // عنوان عمود الاسم فقط — لا يُطابق أسماء التلاميذ التي تبدأ بـ«اسم...» مثل «اسماعيل»
        if (compact == "الاسم" || compact == "اسم" || compact == "الاسماء" || compact == "أسماء") return Kind.NAME
        if (compact.contains("اسم") && (compact.contains("تلميذ") || compact.contains("طالب"))) return Kind.NAME
        return null
    }
}
