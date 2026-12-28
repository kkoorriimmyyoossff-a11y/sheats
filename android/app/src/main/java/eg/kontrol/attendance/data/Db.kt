package eg.kontrol.attendance.data

import android.content.ContentValues
import android.content.Context
import android.database.Cursor
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper
import eg.kontrol.attendance.core.ArabicText

/**
 * قاعدة البيانات المحلية (SQLite) — كل البيانات تبقى على الموبايل بلا إنترنت.
 * بيانات التلميذ تُنسخ أيضاً داخل سجل الغياب حتى لو استُبدل ملف التلاميذ لاحقاً يبقى سجل الغياب سليماً.
 */
class Db(context: Context) : SQLiteOpenHelper(context, NAME, null, VERSION) {

    companion object {
        const val NAME = "kontrol_attendance.db"
        const val VERSION = 2
    }

    override fun onConfigure(db: SQLiteDatabase) {
        super.onConfigure(db)
        db.setForeignKeyConstraintsEnabled(true)
    }

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL(
            """CREATE TABLE students (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                name_key TEXT NOT NULL DEFAULT '',
                seat INTEGER NOT NULL DEFAULT 0,
                committee INTEGER NOT NULL DEFAULT 0,
                grade INTEGER NOT NULL DEFAULT 0,
                class_name TEXT NOT NULL DEFAULT '',
                national_id TEXT NOT NULL DEFAULT '',
                code TEXT NOT NULL DEFAULT '',
                gender TEXT NOT NULL DEFAULT '',
                religion TEXT NOT NULL DEFAULT '',
                status TEXT NOT NULL DEFAULT ''
            )"""
        )
        db.execSQL("CREATE INDEX idx_students_name ON students(name_key)")
        db.execSQL("CREATE INDEX idx_students_committee ON students(committee, seat)")
        db.execSQL(
            """CREATE TABLE days (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                day TEXT NOT NULL UNIQUE,
                opened_at TEXT NOT NULL DEFAULT '',
                observers TEXT NOT NULL DEFAULT ''
            )"""
        )
        db.execSQL(
            """CREATE TABLE absences (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                day_id INTEGER NOT NULL REFERENCES days(id) ON DELETE CASCADE,
                student_id INTEGER NOT NULL,
                student_name TEXT NOT NULL DEFAULT '',
                seat INTEGER NOT NULL DEFAULT 0,
                committee INTEGER NOT NULL DEFAULT 0,
                grade INTEGER NOT NULL DEFAULT 0,
                marked_at TEXT NOT NULL DEFAULT '',
                UNIQUE(day_id, student_id)
            )"""
        )
        db.execSQL("CREATE INDEX idx_absences_day ON absences(day_id)")
        db.execSQL("CREATE INDEX idx_absences_student ON absences(student_id)")
        createObserversTable(db)
    }

    /** ملاحظان لكل لجنة في كل يوم (slot 1 و2). */
    private fun createObserversTable(db: SQLiteDatabase) {
        db.execSQL(
            """CREATE TABLE IF NOT EXISTS day_observers (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                day_id INTEGER NOT NULL REFERENCES days(id) ON DELETE CASCADE,
                committee INTEGER NOT NULL DEFAULT 0,
                slot INTEGER NOT NULL DEFAULT 1,
                name TEXT NOT NULL DEFAULT '',
                UNIQUE(day_id, committee, slot)
            )"""
        )
        db.execSQL("CREATE INDEX IF NOT EXISTS idx_day_observers_day ON day_observers(day_id)")
    }

    override fun onUpgrade(db: SQLiteDatabase, oldVersion: Int, newVersion: Int) {
        if (oldVersion < 2) {
            createObserversTable(db)
            // ترحيل نص الملاحظين القديم (خانة واحدة لليوم كله) إلى «بدون لجنة» حتى لا تضيع الأسماء
            val legacy = ArrayList<Pair<Long, String>>()
            db.rawQuery("SELECT id, observers FROM days WHERE observers <> ''", null).use { cursor ->
                while (cursor.moveToNext()) legacy.add(cursor.getLong(0) to cursor.getString(1))
            }
            for ((dayId, text) in legacy) {
                text.split('\n', '\r')
                    .map { it.trim() }
                    .filter { it.isNotEmpty() }
                    .take(2)
                    .forEachIndexed { index, name ->
                        db.execSQL(
                            "INSERT OR IGNORE INTO day_observers (day_id, committee, slot, name) VALUES (?, 0, ?, ?)",
                            arrayOf<Any>(dayId, index + 1, name)
                        )
                    }
            }
        }
    }

    // ---------------- التلاميذ ----------------

    fun students(): List<Student> {
        val list = ArrayList<Student>()
        readableDatabase.query(
            "students", null, null, null, null, null, "committee ASC, seat ASC, name ASC"
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(studentFrom(cursor))
        }
        return list
    }

    fun studentCount(): Int = scalar("SELECT COUNT(*) FROM students")

    fun committeeSummary(): List<Pair<Int, Int>> {
        val list = ArrayList<Pair<Int, Int>>()
        readableDatabase.rawQuery(
            "SELECT committee, COUNT(*) FROM students GROUP BY committee ORDER BY committee", null
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(cursor.getInt(0) to cursor.getInt(1))
        }
        return list
    }

    fun studentsOfCommittee(committee: Int): List<Student> {
        val list = ArrayList<Student>()
        readableDatabase.query(
            "students", null, "committee = ?", arrayOf(committee.toString()),
            null, null, "seat ASC, name ASC"
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(studentFrom(cursor))
        }
        return list
    }

    fun clearStudents() {
        writableDatabase.beginTransaction()
        try {
            writableDatabase.delete("students", null, null)
            writableDatabase.setTransactionSuccessful()
        } finally {
            writableDatabase.endTransaction()
        }
    }

    /** استبدال كل التلاميذ بملف جديد. */
    fun replaceStudents(students: List<Student>): Int {
        val db = writableDatabase
        db.beginTransaction()
        try {
            db.delete("students", null, null)
            students.forEach { insertStudent(db, it) }
            db.setTransactionSuccessful()
        } finally {
            db.endTransaction()
        }
        return students.size
    }

    /** إضافة تلاميذ مع تجاهل الموجود مسبقاً (نفس رقم الجلوس أو نفس الاسم في نفس الصف). */
    fun addStudents(students: List<Student>): Int {
        val db = writableDatabase
        var added = 0
        db.beginTransaction()
        try {
            val seats = HashSet<String>()
            val names = HashSet<String>()
            db.rawQuery("SELECT grade, seat, name_key FROM students", null).use { cursor ->
                while (cursor.moveToNext()) {
                    seats.add(cursor.getInt(0).toString() + "|" + cursor.getInt(1))
                    names.add(cursor.getInt(0).toString() + "|" + cursor.getString(2))
                }
            }
            for (student in students) {
                val seatKey = student.grade.toString() + "|" + student.seat
                val nameKey = student.grade.toString() + "|" + ArabicText.searchKey(student.name)
                if (student.seat > 0 && seats.contains(seatKey)) continue
                if (names.contains(nameKey)) continue
                insertStudent(db, student)
                if (student.seat > 0) seats.add(seatKey)
                names.add(nameKey)
                added++
            }
            db.setTransactionSuccessful()
        } finally {
            db.endTransaction()
        }
        return added
    }

    private fun insertStudent(db: SQLiteDatabase, student: Student) {
        val values = ContentValues().apply {
            put("name", student.name)
            put("name_key", ArabicText.searchKey(student.name))
            put("seat", student.seat)
            put("committee", student.committee)
            put("grade", student.grade)
            put("class_name", student.className)
            put("national_id", student.nationalId)
            put("code", student.code)
            put("gender", student.gender)
            put("religion", student.religion)
            put("status", student.status)
        }
        db.insert("students", null, values)
    }

    private fun studentFrom(cursor: Cursor): Student = Student(
        id = cursor.getLong(cursor.getColumnIndexOrThrow("id")),
        name = cursor.getString(cursor.getColumnIndexOrThrow("name")),
        seat = cursor.getInt(cursor.getColumnIndexOrThrow("seat")),
        committee = cursor.getInt(cursor.getColumnIndexOrThrow("committee")),
        grade = cursor.getInt(cursor.getColumnIndexOrThrow("grade")),
        className = cursor.getString(cursor.getColumnIndexOrThrow("class_name")),
        nationalId = cursor.getString(cursor.getColumnIndexOrThrow("national_id")),
        code = cursor.getString(cursor.getColumnIndexOrThrow("code")),
        gender = cursor.getString(cursor.getColumnIndexOrThrow("gender")),
        religion = cursor.getString(cursor.getColumnIndexOrThrow("religion")),
        status = cursor.getString(cursor.getColumnIndexOrThrow("status"))
    )

    // ---------------- أيام الغياب ----------------

    fun dayOf(date: String): Day? {
        readableDatabase.query("days", null, "day = ?", arrayOf(date), null, null, null).use { cursor ->
            return if (cursor.moveToFirst()) dayFrom(cursor) else null
        }
    }

    fun days(): List<Day> {
        val list = ArrayList<Day>()
        readableDatabase.query("days", null, null, null, null, null, "day DESC").use { cursor ->
            while (cursor.moveToNext()) list.add(dayFrom(cursor))
        }
        return list
    }

    /** يفتح يوم غياب إن لم يكن مفتوحاً، ويرجع اليوم. */
    fun openDay(date: String, openedAt: String): Day {
        dayOf(date)?.let { return it }
        val values = ContentValues().apply {
            put("day", date)
            put("opened_at", openedAt)
            put("observers", "")
        }
        val id = writableDatabase.insert("days", null, values)
        return Day(id = id, date = date, openedAt = openedAt, observers = "")
    }

    /** حفظ اسم ملاحظ واحد (slot من 1 إلى 2). نص فارغ = حذف. */
    fun setObserver(dayId: Long, committee: Int, slot: Int, name: String) {
        val db = writableDatabase
        val clean = name.trim()
        if (clean.isEmpty()) {
            db.delete(
                "day_observers", "day_id = ? AND committee = ? AND slot = ?",
                arrayOf(dayId.toString(), committee.toString(), slot.toString())
            )
            return
        }
        val values = ContentValues().apply {
            put("day_id", dayId)
            put("committee", committee)
            put("slot", slot)
            put("name", clean)
        }
        db.insertWithOnConflict("day_observers", null, values, SQLiteDatabase.CONFLICT_REPLACE)
    }

    /** ملاحظو يوم واحد: رقم اللجنة ← أسماء الملاحظين بالترتيب. */
    fun observersOfDay(dayId: Long): Map<Int, List<String>> {
        val map = LinkedHashMap<Int, MutableList<String>>()
        readableDatabase.rawQuery(
            "SELECT committee, name FROM day_observers WHERE day_id = ? AND name <> '' ORDER BY committee, slot",
            arrayOf(dayId.toString())
        ).use { cursor ->
            while (cursor.moveToNext()) {
                map.getOrPut(cursor.getInt(0)) { ArrayList() }.add(cursor.getString(1))
            }
        }
        return map
    }

    /** عدد اللجان التي لها ملاحظ واحد على الأقل في كل يوم. */
    fun observerCommitteeCounts(): Map<Long, Int> {
        val map = HashMap<Long, Int>()
        readableDatabase.rawQuery(
            "SELECT day_id, COUNT(DISTINCT committee) FROM day_observers WHERE name <> '' GROUP BY day_id", null
        ).use { cursor ->
            while (cursor.moveToNext()) map[cursor.getLong(0)] = cursor.getInt(1)
        }
        return map
    }

    fun clearDayObservers(dayId: Long) {
        writableDatabase.delete("day_observers", "day_id = ?", arrayOf(dayId.toString()))
    }

    /** يعبّئ الخانات الفارغة من توزيع أقرب يوم سابق. يرجع عدد الأسماء المنسوخة. */
    fun copyObserversFromPreviousDay(dayId: Long, date: String): Int {
        val db = writableDatabase
        var previousId: Long? = null
        db.rawQuery(
            "SELECT id FROM days WHERE day < ? ORDER BY day DESC LIMIT 1", arrayOf(date)
        ).use { cursor -> if (cursor.moveToFirst()) previousId = cursor.getLong(0) }
        val source = previousId?.let { observersOfDay(it) } ?: return 0
        if (source.isEmpty()) return 0
        val current = observersOfDay(dayId)
        var copied = 0
        db.beginTransaction()
        try {
            for ((committee, names) in source) {
                val existing = current[committee] ?: emptyList()
                names.take(2).forEachIndexed { index, name ->
                    if (existing.getOrNull(index).isNullOrBlank()) {
                        setObserver(dayId, committee, index + 1, name)
                        copied++
                    }
                }
            }
            db.setTransactionSuccessful()
        } finally {
            db.endTransaction()
        }
        return copied
    }

    /** أسماء الملاحظين المستخدمة قبل كده (للالتocomplete) — الأكثر استخداماً أولاً. */
    fun observerNameHistory(): List<String> {
        val list = ArrayList<String>()
        readableDatabase.rawQuery(
            "SELECT name, COUNT(*) AS c FROM day_observers WHERE name <> '' GROUP BY name ORDER BY c DESC, name LIMIT 300", null
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(cursor.getString(0))
        }
        return list
    }

    fun deleteDay(dayId: Long) {
        writableDatabase.delete("days", "id = ?", arrayOf(dayId.toString()))
    }

    private fun dayFrom(cursor: Cursor): Day = Day(
        id = cursor.getLong(cursor.getColumnIndexOrThrow("id")),
        date = cursor.getString(cursor.getColumnIndexOrThrow("day")),
        openedAt = cursor.getString(cursor.getColumnIndexOrThrow("opened_at")),
        observers = cursor.getString(cursor.getColumnIndexOrThrow("observers"))
    )

    // ---------------- الغياب ----------------

    fun absentStudentIds(dayId: Long): Set<Long> {
        val ids = HashSet<Long>()
        readableDatabase.rawQuery(
            "SELECT student_id FROM absences WHERE day_id = ?", arrayOf(dayId.toString())
        ).use { cursor ->
            while (cursor.moveToNext()) ids.add(cursor.getLong(0))
        }
        return ids
    }

    fun absenceCount(dayId: Long): Int =
        scalar("SELECT COUNT(*) FROM absences WHERE day_id = ?", arrayOf(dayId.toString()))

    fun absenceCountsByDay(): Map<Long, Int> {
        val map = HashMap<Long, Int>()
        readableDatabase.rawQuery(
            "SELECT day_id, COUNT(*) FROM absences GROUP BY day_id", null
        ).use { cursor ->
            while (cursor.moveToNext()) map[cursor.getLong(0)] = cursor.getInt(1)
        }
        return map
    }

    /** تسجيل/إلغاء غياب تلميذ. يرجع true إذا صار غائباً. */
    fun toggleAbsence(dayId: Long, student: Student, markedAt: String): Boolean {
        val db = writableDatabase
        val existing = db.rawQuery(
            "SELECT id FROM absences WHERE day_id = ? AND student_id = ?",
            arrayOf(dayId.toString(), student.id.toString())
        ).use { cursor -> if (cursor.moveToFirst()) cursor.getLong(0) else null }

        if (existing != null) {
            db.delete("absences", "id = ?", arrayOf(existing.toString()))
            return false
        }
        val values = ContentValues().apply {
            put("day_id", dayId)
            put("student_id", student.id)
            put("student_name", student.name)
            put("seat", student.seat)
            put("committee", student.committee)
            put("grade", student.grade)
            put("marked_at", markedAt)
        }
        db.insertWithOnConflict("absences", null, values, SQLiteDatabase.CONFLICT_REPLACE)
        return true
    }

    fun clearDayAbsences(dayId: Long) {
        writableDatabase.delete("absences", "day_id = ?", arrayOf(dayId.toString()))
    }

    fun recordsOfDay(dayId: Long): List<AbsenceRecord> {
        val list = ArrayList<AbsenceRecord>()
        readableDatabase.rawQuery(
            """SELECT a.id, a.day_id, d.day, a.student_id, a.student_name, a.seat, a.committee, a.grade, a.marked_at
               FROM absences a JOIN days d ON d.id = a.day_id
               WHERE a.day_id = ?
               ORDER BY a.committee, a.seat, a.student_name""",
            arrayOf(dayId.toString())
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(recordFrom(cursor))
        }
        return list
    }

    fun allRecords(): List<AbsenceRecord> {
        val list = ArrayList<AbsenceRecord>()
        readableDatabase.rawQuery(
            """SELECT a.id, a.day_id, d.day, a.student_id, a.student_name, a.seat, a.committee, a.grade, a.marked_at
               FROM absences a JOIN days d ON d.id = a.day_id
               ORDER BY d.day DESC, a.committee, a.seat, a.student_name""",
            null
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(recordFrom(cursor))
        }
        return list
    }

    fun recordsOfDate(date: String): List<AbsenceRecord> {
        val list = ArrayList<AbsenceRecord>()
        readableDatabase.rawQuery(
            """SELECT a.id, a.day_id, d.day, a.student_id, a.student_name, a.seat, a.committee, a.grade, a.marked_at
               FROM absences a JOIN days d ON d.id = a.day_id
               WHERE d.day = ?
               ORDER BY a.committee, a.seat, a.student_name""",
            arrayOf(date)
        ).use { cursor ->
            while (cursor.moveToNext()) list.add(recordFrom(cursor))
        }
        return list
    }

    private fun recordFrom(cursor: Cursor): AbsenceRecord = AbsenceRecord(
        absenceId = cursor.getLong(0),
        dayId = cursor.getLong(1),
        date = cursor.getString(2),
        studentId = cursor.getLong(3),
        studentName = cursor.getString(4),
        seat = cursor.getInt(5),
        committee = cursor.getInt(6),
        grade = cursor.getInt(7),
        markedAt = cursor.getString(8)
    )

    private fun scalar(sql: String, args: Array<String>? = null): Int {
        readableDatabase.rawQuery(sql, args).use { cursor ->
            return if (cursor.moveToFirst()) cursor.getInt(0) else 0
        }
    }
}
