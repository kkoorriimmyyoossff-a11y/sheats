package eg.kontrol.attendance

import eg.kontrol.attendance.core.ArabicText
import eg.kontrol.attendance.core.ExcelImport
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class ExcelImportTest {

    @Test
    fun `ملف تصدير التلاميذ يُقرأ كاملاً`() {
        val outcome = ExcelImport.parseFile(TestFiles.xlsx("export_grade1.xlsx"))
        assertEquals(9, outcome.students.size)
        assertEquals(listOf(1), outcome.grades)

        val first = outcome.students.first()
        assertEquals(ArabicText.normalize("تلميذ تجريبى أول"), ArabicText.normalize(first.name))
        assertEquals(1001, first.seat)
        assertEquals(1, first.committee)
        assertEquals(1, first.grade)
        assertEquals("1/1", first.className)
        assertEquals("31911053300001", first.nationalId)
        assertEquals("5100001", first.code)

        // أرقام الجلوس واللجان كما في الملف: 3 تلاميذ في كل لجنة
        assertEquals((1001..1009).toList(), outcome.students.map { it.seat })
        assertEquals(listOf(1, 1, 1, 2, 2, 2, 3, 3, 3), outcome.students.map { it.committee })
        assertTrue(outcome.warnings.none { it.contains("اللجنة") })
    }

    @Test
    fun `الصف يُقرأ من عنوان الملف`() {
        val outcome = ExcelImport.parseFile(TestFiles.xlsx("export_grade4.xlsx"))
        assertEquals(7, outcome.students.size)
        assertEquals(listOf(4), outcome.grades)
        assertEquals(1007, outcome.students.last().seat)
    }

    @Test
    fun `ملف فيه ورقة لكل صف`() {
        val outcome = ExcelImport.parseFile(TestFiles.xlsx("multi_sheet.xlsx"))
        assertEquals(11, outcome.students.size)
        assertEquals(listOf(1, 2, 3), outcome.grades)
        assertEquals(4, outcome.students.count { it.grade == 1 })
        assertEquals(4, outcome.students.count { it.grade == 2 })
        assertEquals(3, outcome.students.count { it.grade == 3 })
        assertEquals(listOf(1, 2, 3, 4), outcome.students.map { it.committee }.distinct().sorted())
        assertEquals(201, outcome.students.first { it.grade == 1 }.seat)
    }

    @Test
    fun `ملف أسماء بدون جلوس أو لجنة يُستورد مع تنبيه`() {
        val outcome = ExcelImport.parseFile(TestFiles.xlsx("names_only.xlsx"))
        assertEquals(4, outcome.students.size)
        assertTrue(outcome.students.all { it.seat == 0 && it.committee == 0 })
        assertTrue(outcome.warnings.any { it.contains("رقم الجلوس") })
        assertTrue(outcome.warnings.any { it.contains("اللجنة") })
    }

    @Test
    fun `الملف العريض متعدد الصفوف يُقرأ لكل صف على حدة`() {
        val outcome = ExcelImport.parseFile(TestFiles.xlsx("kontrol_wide.xlsx"))
        assertEquals(180, outcome.students.size) // 6 صفوف × 30 تلميذاً (بيانات صناعية)
        assertEquals(listOf(1, 2, 3, 4, 5, 6), outcome.grades)

        // عدد التلاميذ متساوٍ في الصفوف الستة
        for (grade in 1..6) {
            assertEquals("الصف $grade", 30, outcome.students.count { it.grade == grade })
        }

        val known = outcome.students.first { ArabicText.searchKey(it.name) == ArabicText.searchKey("تلميذ تجريبى أول") }
        assertEquals(1, known.grade)
        assertEquals("31911053000001", known.nationalId)
        assertEquals("5100001", known.code)

        // الملف لا يحتوي على رقم جلوس أو لجنة
        assertTrue(outcome.students.all { it.seat == 0 })
        assertTrue(outcome.students.all { it.committee == 0 })
    }

    @Test
    fun `اسم يبدأ بكلمة اسم لا يُحسب عنواناً`() {
        val outcome = ExcelImport.parseFile(TestFiles.xlsx("kontrol_wide.xlsx"))
        // «اسماعيل تجريبى رقم 3» من الصف الأول: اسم عادي وليس عنوان عمود
        assertTrue(outcome.students.any { ArabicText.searchKey(it.name).startsWith("اسماعيل") })
    }

    @Test(expected = Exception::class)
    fun `ملف ليس Excel يرفض`() {
        val fake = java.io.File.createTempFile("fake", ".xlsx")
        fake.writeText("this is not an excel file")
        try {
            ExcelImport.parseFile(fake)
        } finally {
            fake.delete()
        }
    }
}
