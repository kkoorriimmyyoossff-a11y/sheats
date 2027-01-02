package eg.kontrol.attendance

import eg.kontrol.attendance.data.ScreenTitles
import eg.kontrol.attendance.data.overview
import eg.kontrol.attendance.data.Snapshot
import eg.kontrol.attendance.data.gradeShort
import eg.kontrol.attendance.data.outcomeStats
import eg.kontrol.attendance.data.progress
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.fail
import org.junit.Test

/** لقطة JSON كما يصدّرها برنامج الكمبيوتر: قراءة وعرض فقط. */
class SnapshotTest {

    private val sample = """
    {
      "format":"kontrol-mobile","version":1,"generatedAt":"2026-12-28 10:30",
      "app":"MYControl — كنترول الامتحانات","developer":"محمود يوسف","phone":"01094083747",
      "school":{
        "governorate":"مطروح","administration":"مطروح","directorate":"مديرية التربية والتعليم",
        "school":"يونس جاب الله","year":"2026/2027","manager":"محمد فؤاد",
        "controlMembers":["أحلام عوض"],"observers":["Observer \"1\"","ملاحظ ثان"],
        "floorSupervisors":[],"credit":"تم التطوير والبرمجة بواسطة محمود يوسف"
      },
      "grades":[{
        "grade":1,"name":"الصف الأول الابتدائي","coreMax":300,
        "subjects":[{"key":"arabic","name":"اللغة العربية","kind":"Core","maxTotal":100,
          "passMark":50,"counted":true,"components":[
            {"key":"hw","name":"كراسة الواجب","term":1,"max":5},
            {"key":"exam","name":"الامتحان","term":1,"max":60},
            {"key":"total","name":"المجموع","term":1,"max":40},
            {"key":"hw","name":"كراسة الواجب","term":2,"max":5},
            {"key":"exam","name":"الامتحان","term":2,"max":60},
            {"key":"total","name":"المجموع","term":2,"max":40},
            {"key":"total","name":"درجة الدور الثاني","term":3,"max":100}
          ]}],
        "students":[
          {"id":1,"name":"ابراهيم الشاذلي","displayName":"ابراهيم الشاذلي","seat":1,"committee":1,"desk":1,"class":"1/1","gender":"ذكر","religion":"مسلم","status":"منقول","code":"","code2":"","merge":false,"nationalId":""},
          {"id":2,"name":"مريم على","displayName":"مريم على","seat":2,"committee":1,"desk":2,"class":"1/1","gender":"أنثى","religion":"مسلم","status":"منقول","code":"","code2":"","merge":false,"nationalId":""}
        ],
        "scores":[
          {"student":1,"subject":"arabic","term":1,"component":"hw","value":"4","max":5},
          {"student":2,"subject":"arabic","term":1,"component":"exam","value":"غ","max":60},
          {"student":1,"subject":"arabic","term":3,"component":"total","value":"80","max":100}
        ],
        "committees":[{"number":1,"count":2,"desks":30}],
        "results":[{"period":"annual","student":1,"total":"250","totalMax":300,"level":"جيد جدا",
          "outcome":"ناجح","procedure":"","rank":1,"attendance":100.0,
          "secondRound":"","finalDecision":"ناجح","subjects":[{"key":"arabic","score":"80","level":"جيد جدا","procedure":"","complete":true}]}]
      }]
    }
    """.trimIndent()

    @Test
    fun parsesSchoolStudentsAndRawScores() {
        val snap = Snapshot.parse(sample)
        assertEquals("kontrol-mobile", snap.format)
        assertEquals(1, snap.version)
        assertEquals("يونس جاب الله", snap.school.school)
        assertEquals("مطروح", snap.school.governorate)
        assertEquals(listOf("أحلام عوض"), snap.school.controlMembers)
        assertEquals("Observer \"1\"", snap.school.observers[0])
        assertEquals(2, snap.studentCount)
        assertEquals(1, snap.committeeCount)
        assertEquals(3, snap.scoreCount)
        val g = snap.grade(1)!!
        assertEquals("الصف الأول الابتدائي", g.name)
        assertEquals("4", g.score(1, "arabic", 1, "hw"))
        assertEquals("غ", g.score(2, "arabic", 1, "exam"))
        assertEquals("80", g.score(1, "arabic", 3, "total"))
        assertEquals("", g.score(2, "arabic", 2, "hw"))
        assertEquals(2, g.committees[0].count)
        assertEquals("ابراهيم الشاذلي", g.student(1)!!.name)
        assertEquals(1, g.resultsOf("annual").size)
        assertEquals("ناجح", g.resultsOf("annual")[0].outcome)
        assertEquals(100.0, g.resultsOf("annual")[0].attendance, 0.001)
        assertEquals(1, g.outcomeStats("annual").size)
        assertEquals("ناجح", g.outcomeStats("annual")[0].label)
        assertEquals(1, g.outcomeStats("annual")[0].count)
    }

    @Test
    fun dashboardCountsWhatWasEnteredAndWhatIsMissing() {
        val g = Snapshot.parse(sample).grade(1)!!
        val p = g.progress()
        // 6 مكونات للفصلين × تلميذين = 12، ومكوّن الدور الثاني لتلميذ واحد فقط = 13 خانة، رُصد منها 3
        assertEquals(13, p.total.expected)
        assertEquals(3, p.total.done)
        assertEquals(10, p.total.remaining)
        assertEquals(23, p.total.percent)
        assertEquals(6, p.byTerm[1]!!.expected)
        assertEquals(2, p.byTerm[1]!!.done)
        assertEquals(1, p.byTerm[3]!!.expected)
        assertEquals(1, p.byTerm[3]!!.done)
        assertEquals(13, p.bySubject["arabic"]!!.expected)
        assertEquals(5, p.byComponent["total"]!!.expected)
    }

    @Test
    fun tabNamesAreTheDesktopNames() {
        assertEquals(5, ScreenTitles.size)
        assertEquals("الرئيسية", ScreenTitles[0])
        assertEquals("الجلوس واللجان", ScreenTitles[2])
        assertEquals("النسخ والبيانات", ScreenTitles[3])
        assertEquals(false, ScreenTitles.contains("الشيت"))
        assertEquals(false, ScreenTitles.contains("الطباعة"))
        assertEquals(false, ScreenTitles.contains("رصد الدرجات"))
        assertEquals("الصف السادس", gradeShort(6))
        assertNotEquals("غياب الكنترول", ScreenTitles[0])
    }

    @Test
    fun rejectsUnrelatedFiles() {
        try {
            Snapshot.parse("{\"format\":\"something-else\"}")
            fail("كان لازم يرفض الملف")
        } catch (e: IllegalArgumentException) {
            assertEquals(true, e.message!!.contains("لقطة كنترول"))
        }
    }

    @Test
    fun statisticsAreAboutStudentsAndSubjectsNotCells() {
        val snap = Snapshot.parse(sample)
        val o = snap.overview()
        // 3 درجات مرصودة: للتلميذ الأول درجتان وللثاني درجة ⇒ التلميذان رصد جزئي
        assertEquals(2, o.students.total)
        assertEquals(0, o.students.complete)
        assertEquals(2, o.students.partial)
        assertEquals(0, o.students.none)
        assertEquals(3, o.students.recordedGrades)
        assertEquals(1, o.subjects.total)
        assertEquals(0, o.subjects.complete)
        assertEquals(1, o.subjects.partial)
        assertEquals(1, o.committees)
        assertEquals(1, o.grades.size)
        assertEquals("ناجح", o.outcomes[0].label)
    }

    @Test
    fun committeesAreCountedOnceAcrossPairedGrades() {
        val committees = (1..9).joinToString(",") { "{\"number\":$it,\"count\":0,\"desks\":30}" }
        val g1 = """{"grade":1,"name":"صف","coreMax":300,"subjects":[],"students":[],"scores":[],"committees":[$committees],"results":[]}"""
        val g2 = g1.replace("\"grade\":1", "\"grade\":2")
        val json = """{"format":"kontrol-mobile","school":{"school":"م"},"grades":[$g1,$g2]}"""
        val snap = Snapshot.parse(json)
        assertEquals(9, snap.committeeCount)
        assertEquals(9, snap.overview().committees)
        assertEquals(2, snap.overview().grades.size)
    }
}
