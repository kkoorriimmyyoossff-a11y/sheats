package eg.kontrol.attendance

import eg.kontrol.attendance.core.ObserversText
import org.junit.Assert.assertEquals
import org.junit.Test

class ObserversTextTest {

    private val assignments = mapOf(
        3 to listOf("أ. محمود", "أ. سامي"),
        1 to listOf("أ. هدى", ""),
        2 to listOf("", "")
    )
    private val committees = listOf(1, 2, 3)

    @Test
    fun `الملاحظان يظهران في سطر واحد`() {
        assertEquals("أ. محمود — أ. سامي", ObserversText.pair(listOf("أ. محمود", "أ. سامي")))
        assertEquals("أ. هدى", ObserversText.pair(listOf("أ. هدى", "")))
        assertEquals("—", ObserversText.pair(emptyList()))
        assertEquals("—", ObserversText.pair(null))
    }

    @Test
    fun `عدد اللجان المكتملة والناقصة`() {
        assertEquals(1, ObserversText.completed(assignments, committees))
        assertEquals(2, ObserversText.assigned(assignments, committees))
    }

    @Test
    fun `اللجان تظهر مرتبة وبأسمائها`() {
        val lines = ObserversText.lines(assignments)
        assertEquals(listOf("لجنة 1", "لجنة 3"), lines.map { it.first })
        assertEquals("لجنة 3: أ. محمود — أ. سامي", ObserversText.toText(assignments).lines().last())
    }

    @Test
    fun `السطر المختصر يذكر الباقي`() {
        val many = (1..5).associateWith { listOf("أ. $it", "ب. $it") }
        assertEquals(true, ObserversText.shortLine(many).contains("(+3 لجنة)"))
        assertEquals("لم تُكتب أسماء الملاحظين", ObserversText.shortLine(emptyMap()))
    }
}
