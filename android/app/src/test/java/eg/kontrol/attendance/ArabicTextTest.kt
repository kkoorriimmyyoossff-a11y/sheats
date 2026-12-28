package eg.kontrol.attendance

import eg.kontrol.attendance.core.ArabicText
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class ArabicTextTest {

    @Test
    fun `التشكيل والحروف المختلفة تُوحَّد`() {
        assertEquals("احمد", ArabicText.normalize("أحمَد"))
        assertEquals("محمد علي", ArabicText.normalize("مُحَمَّد   عَلي"))
        assertEquals("مصطفي", ArabicText.normalize("مصطفى"))
        assertEquals("فاطمه", ArabicText.normalize("فاطمة"))
    }

    @Test
    fun `الأرقام العربية تتحول لإنجليزية`() {
        assertEquals("312", ArabicText.normalize("٣١٢"))
        assertEquals("312", ArabicText.normalize("۳۱۲"))
        assertEquals(3, ArabicText.firstInt("لجنة ٣"))
        assertEquals(12, ArabicText.firstInt("12/أ"))
        assertNull(ArabicText.firstInt("لجنة"))
    }

    @Test
    fun `البحث يتجاهل المسافات`() {
        assertEquals("عبدالله", ArabicText.searchKey("عبد الله"))
        assertEquals(ArabicText.searchKey("عبدالله"), ArabicText.searchKey("عبد الله"))
        assertEquals(ArabicText.searchKey("عبدالله"), ArabicText.searchKey("  عبد   الله  "))
    }

    @Test
    fun `الصف الدراسي يُقرأ من العنوان`() {
        assertEquals(1, ArabicText.gradeFromText("الصف الأول الإبتدائى"))
        assertEquals(2, ArabicText.gradeFromText("الصف الثانى الإبتدائى"))
        assertEquals(3, ArabicText.gradeFromText("الصف الثالث"))
        assertEquals(4, ArabicText.gradeFromText("الصف  الرابع  17-11-2026"))
        assertEquals(5, ArabicText.gradeFromText("الصف الخامس"))
        assertEquals(6, ArabicText.gradeFromText("الصف السادس الإبتدائى"))
        assertNull(ArabicText.gradeFromText("تلاميذ المدرسة"))
    }

    @Test
    fun `الكلمات الناقصة لا تُطابق الصف`() {
        // «ثاني» داخل كلمة أخرى لا تُحسب صفاً
        assertNull(ArabicText.gradeFromText("الصف الثانوي"))
        assertNull(ArabicText.gradeFromText("تلاميذ المدرسة"))
    }

    @Test
    fun `عناوين الأقسام تُعرف`() {
        assertTrue(ArabicText.isSectionTitle("الطلاب المنقولون"))
        assertTrue(ArabicText.isSectionTitle("المحولون"))
        assertFalse(ArabicText.isSectionTitle("احمد محمد علي"))
    }
}
