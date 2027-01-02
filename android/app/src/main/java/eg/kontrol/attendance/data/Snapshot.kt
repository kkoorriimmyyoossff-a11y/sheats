package eg.kontrol.attendance.data

import eg.kontrol.attendance.core.Json
import eg.kontrol.attendance.core.arr
import eg.kontrol.attendance.core.bool
import eg.kontrol.attendance.core.int
import eg.kontrol.attendance.core.num
import eg.kontrol.attendance.core.obj
import eg.kontrol.attendance.core.objects
import eg.kontrol.attendance.core.str
import eg.kontrol.attendance.core.strings

/** لقطة قراءة فقط صادرة من برنامج الكنترول على الكمبيوتر. */
data class Snapshot(
    val format: String,
    val version: Int,
    val generatedAt: String,
    val app: String,
    val developer: String,
    val phone: String,
    val school: SchoolInfo,
    val grades: List<GradeData>
) {
    fun grade(number: Int): GradeData? = grades.firstOrNull { it.grade == number }

    val studentCount: Int get() = grades.sumOf { it.students.size }
    /** اللجان مشتركة بين الصفوف (كل صفين معاً): تُعدّ أرقام اللجان الفريدة مرة واحدة. */
    val committeeCount: Int get() = grades.flatMap { it.committees.map { c -> c.number } }.distinct().size
    val scoreCount: Int get() = grades.sumOf { it.scores.size }

    companion object {
        fun parse(text: String): Snapshot {
            val root = Json.parse(text)
            if (root.str("format") != "kontrol-mobile")
                throw IllegalArgumentException("هذا الملف ليس لقطة كنترول للهاتف")
            return Snapshot(
                format = root.str("format"),
                version = root.int("version"),
                generatedAt = root.str("generatedAt"),
                app = root.str("app"),
                developer = root.str("developer"),
                phone = root.str("phone"),
                school = SchoolInfo(root.obj("school")),
                grades = root.arr("grades").objects().map { GradeData(it) }
            )
        }
    }
}

data class SchoolInfo(
    val governorate: String = "",
    val administration: String = "",
    val directorate: String = "",
    val school: String = "",
    val year: String = "",
    val manager: String = "",
    val controlHead: String = "",
    val computerTeacher: String = "",
    val committeesHead: String = "",
    val committeeLocation: String = "",
    val controlMembers: List<String> = emptyList(),
    val observers: List<String> = emptyList(),
    val floorSupervisors: List<String> = emptyList(),
    val credit: String = ""
) {
    constructor(o: Map<String, Any?>) : this(
        governorate = o.str("governorate"),
        administration = o.str("administration"),
        directorate = o.str("directorate"),
        school = o.str("school"),
        year = o.str("year"),
        manager = o.str("manager"),
        controlHead = o.str("controlHead"),
        computerTeacher = o.str("computerTeacher"),
        committeesHead = o.str("committeesHead"),
        committeeLocation = o.str("committeeLocation"),
        controlMembers = o.arr("controlMembers").strings(),
        observers = o.arr("observers").strings(),
        floorSupervisors = o.arr("floorSupervisors").strings(),
        credit = o.str("credit")
    )
}

data class ComponentDef(val key: String, val name: String, val term: Int, val max: Double) {
    constructor(o: Map<String, Any?>) : this(
        key = o.str("key"), name = o.str("name"),
        term = o.int("term"), max = o.num("max")
    )
}

data class SubjectDef(
    val key: String,
    val name: String,
    val kind: String,
    val maxTotal: Double,
    val passMark: Double,
    val counted: Boolean,
    val components: List<ComponentDef>
) {
    constructor(o: Map<String, Any?>) : this(
        key = o.str("key"), name = o.str("name"), kind = o.str("kind"),
        maxTotal = o.num("maxTotal"), passMark = o.num("passMark"),
        counted = o.bool("counted"),
        components = o.arr("components").objects().map { ComponentDef(it) }
    )
}

data class Student(
    val id: Long,
    val name: String,
    val displayName: String,
    val seat: Int,
    val committee: Int,
    val desk: Int,
    val className: String,
    val gender: String,
    val religion: String,
    val status: String,
    val code: String,
    val code2: String,
    val merge: Boolean,
    val nationalId: String
) {
    constructor(o: Map<String, Any?>) : this(
        id = o.num("id").toLong(),
        name = o.str("name"),
        displayName = o.str("displayName", o.str("name")),
        seat = o.int("seat"),
        committee = o.int("committee"),
        desk = o.int("desk"),
        className = o.str("class"),
        gender = o.str("gender"),
        religion = o.str("religion"),
        status = o.str("status"),
        code = o.str("code"),
        code2 = o.str("code2"),
        merge = o.bool("merge"),
        nationalId = o.str("nationalId")
    )
}

/** خانة رصد خام واحدة: تلميذ + مادة + فصل + مكوّن + القيمة + النهاية العظمى. */
data class ScoreEntry(
    val student: Long,
    val subject: String,
    val term: Int,
    val component: String,
    val value: String,
    val max: Double
) {
    constructor(o: Map<String, Any?>) : this(
        student = o.num("student").toLong(),
        subject = o.str("subject"),
        term = o.int("term"),
        component = o.str("component"),
        value = o.str("value"),
        max = o.num("max")
    )
}

data class SubjectResultEntry(
    val key: String, val score: String, val level: String,
    val procedure: String, val complete: Boolean
) {
    constructor(o: Map<String, Any?>) : this(
        key = o.str("key"), score = o.str("score"), level = o.str("level"),
        procedure = o.str("procedure"), complete = o.bool("complete")
    )
}

data class ResultEntry(
    val period: String,
    val student: Long,
    val total: String,
    val totalMax: Double,
    val level: String,
    val outcome: String,
    val procedure: String,
    val rank: Int,
    val attendance: Double,   // -1 = لم يُرصد الحضور بعد
    val secondRound: String,
    val finalDecision: String,
    val subjects: List<SubjectResultEntry>
) {
    constructor(o: Map<String, Any?>) : this(
        period = o.str("period"), student = o.num("student").toLong(),
        total = o.str("total"), totalMax = o.num("totalMax"),
        level = o.str("level"), outcome = o.str("outcome"),
        procedure = o.str("procedure"), rank = o.int("rank"),
        attendance = o.num("attendance", -1.0),
        secondRound = o.str("secondRound"), finalDecision = o.str("finalDecision"),
        subjects = o.arr("subjects").objects().map { SubjectResultEntry(it) }
    )
}

data class CommitteeInfo(val number: Int, val count: Int, val desks: Int) {
    constructor(o: Map<String, Any?>) : this(
        number = o.int("number"), count = o.int("count"), desks = o.int("desks")
    )
}

data class GradeData(
    val grade: Int,
    val name: String,
    val coreMax: Double,
    val subjects: List<SubjectDef>,
    val students: List<Student>,
    val scores: List<ScoreEntry>,
    val committees: List<CommitteeInfo>,
    val results: List<ResultEntry>,
    /** فهرس الرصد الخام للوصول السريع: "تلميذ|مادة|فصل|مكوّن" → القيمة. */
    val scoreIndex: Map<String, String>
) {
    constructor(o: Map<String, Any?>) : this(
        grade = o.int("grade"), name = o.str("name"), coreMax = o.num("coreMax"),
        subjects = o.arr("subjects").objects().map { SubjectDef(it) },
        students = o.arr("students").objects().map { Student(it) },
        scores = o.arr("scores").objects().map { ScoreEntry(it) },
        committees = o.arr("committees").objects().map { CommitteeInfo(it) },
        results = o.arr("results").objects().map { ResultEntry(it) },
        scoreIndex = o.arr("scores").objects().associate {
            ScoreEntry(it).let { e -> GradeData.scoreKey(e.student, e.subject, e.term, e.component) to e.value }
        }
    )

    fun subject(key: String): SubjectDef? = subjects.firstOrNull { it.key == key }
    fun student(id: Long): Student? = students.firstOrNull { it.id == id }
    fun score(student: Long, subject: String, term: Int, component: String): String =
        scoreIndex[scoreKey(student, subject, term, component)] ?: ""

    fun resultsOf(period: String): List<ResultEntry> = results.filter { it.period == period }

    companion object {
        fun scoreKey(student: Long, subject: String, term: Int, component: String) =
            "$student|$subject|$term|$component"
    }
}
