using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace Kontrol.Core
{
    /// <summary>طريقة توليد الأرقام السرية: تصاعدي من البداية، أو معكوس (من الأعلى نزولاً)، أو بصفر بادئ (01).</summary>
    public enum SecretCodeMode { Ascending, Descending, ZeroPadded }

    public sealed class Database : IDisposable
    {
        private SqliteConnection _db;
        public string FilePath { get; }

        public Database(string filePath)
        {
            FilePath = filePath;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(filePath)));
            Open();
        }

        private void Open()
        {
            _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = FilePath, Pooling = false }.ToString());
            _db.Open();
            Exec("PRAGMA foreign_keys=ON; PRAGMA synchronous=FULL;");
            Exec(@"
CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS students(
  id INTEGER PRIMARY KEY AUTOINCREMENT, grade INTEGER NOT NULL, name TEXT NOT NULL, class TEXT NOT NULL,
  gender TEXT NOT NULL, religion TEXT NOT NULL, status TEXT NOT NULL, national_id TEXT NOT NULL, code TEXT NOT NULL,
  seat INTEGER NOT NULL, committee INTEGER NOT NULL, guardian TEXT NOT NULL, address TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS scores(
  student INTEGER NOT NULL REFERENCES students(id) ON DELETE CASCADE,
  subject TEXT NOT NULL, term INTEGER NOT NULL, component TEXT NOT NULL, value TEXT NOT NULL,
  PRIMARY KEY(student, subject, term, component));
CREATE TABLE IF NOT EXISTS absence(
  student INTEGER NOT NULL REFERENCES students(id) ON DELETE CASCADE,
  term INTEGER NOT NULL, days INTEGER NOT NULL, PRIMARY KEY(student, term));
CREATE TABLE IF NOT EXISTS audit(at TEXT NOT NULL, action TEXT NOT NULL);
");
            if (!Query("SELECT name FROM pragma_table_info('students')", r => r.GetString(0)).Contains("desk"))
                Exec("ALTER TABLE students ADD COLUMN desk INTEGER NOT NULL DEFAULT 0");
        }

        private SqliteCommand Command(string sql, params object[] args)
        {
            var c = _db.CreateCommand();
            c.CommandText = sql;
            for (var i = 0; i < args.Length; i++) c.Parameters.AddWithValue("$" + i, args[i] ?? DBNull.Value);
            return c;
        }

        private int Exec(string sql, params object[] args)
        {
            using (var c = Command(sql, args)) return c.ExecuteNonQuery();
        }

        private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object[] args)
        {
            using (var c = Command(sql, args))
            using (var r = c.ExecuteReader())
            {
                var list = new List<T>();
                while (r.Read()) list.Add(map(r));
                return list;
            }
        }

        public void Transaction(Action work)
        {
            Exec("BEGIN IMMEDIATE");
            try { work(); Exec("COMMIT"); }
            catch { Exec("ROLLBACK"); throw; }
        }

        public void Log(string action) =>
            Exec("INSERT INTO audit VALUES($0,$1)", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), action);

        public List<(string At, string Action)> AuditLog(int limit = 500) =>
            Query("SELECT at, action FROM audit ORDER BY rowid DESC LIMIT $0", r => (r.GetString(0), r.GetString(1)), limit);

        public string Get(string key, string fallback = "") =>
            Query("SELECT value FROM settings WHERE key=$0", r => r.GetString(0), key).FirstOrDefault() ?? fallback;

        public void Set(string key, string value) => Exec("INSERT OR REPLACE INTO settings VALUES($0,$1)", key, value ?? "");

        public SchoolInfo School
        {
            get
            {
                var d = new SchoolInfo();
                return new SchoolInfo
                {
                    Governorate = Get("governorate"), Administration = Get("administration"), Directorate = Get("directorate"), School = Get("school"),
                    Manager = Get("manager"), ControlHead = Get("controlHead"), ComputerTeacher = Get("computerTeacher"),
                    CommitteesHead = Get("committeesHead"), SecurityOfficer = Get("securityOfficer"), NightGuard = Get("nightGuard"),
                    ControlMembers = Get("controlMembers"), Observers = Get("observers"), FloorSupervisors = Get("floorSupervisors"),
                    Year = Get("year", d.Year),
                    SchoolDaysTerm1 = int.Parse(Get("days1", d.SchoolDaysTerm1.ToString())),
                    SchoolDaysTerm2 = int.Parse(Get("days2", d.SchoolDaysTerm2.ToString())),
                    Optional1Name = Get("optional1"), Optional2Name = Get("optional2"),
                    CommitteeLocation = Get("committeeLocation"),
                    SecondRoundSeatStart = int.TryParse(Get("secondRoundSeatStart"), out var srSeat) ? srSeat : 0,
                    SecondRoundDate = DateTime.TryParseExact(Get("secondRoundDate"), "yyyy-MM-dd",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var srDate) ? srDate : d.SecondRoundDate
                };
            }
            set => Transaction(() =>
            {
                Set("governorate", value.Governorate); Set("administration", value.Administration); Set("directorate", value.Directorate); Set("school", value.School);
                Set("manager", value.Manager); Set("controlHead", value.ControlHead); Set("computerTeacher", value.ComputerTeacher);
                Set("committeesHead", value.CommitteesHead); Set("securityOfficer", value.SecurityOfficer); Set("nightGuard", value.NightGuard);
                Set("controlMembers", value.ControlMembers); Set("observers", value.Observers); Set("floorSupervisors", value.FloorSupervisors);
                Set("year", value.Year);
                Set("days1", value.SchoolDaysTerm1.ToString()); Set("days2", value.SchoolDaysTerm2.ToString());
                Set("optional1", value.Optional1Name); Set("optional2", value.Optional2Name);
                Set("committeeLocation", value.CommitteeLocation);
                Set("secondRoundSeatStart", value.SecondRoundSeatStart.ToString());
                Set("secondRoundDate", value.SecondRoundDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            });
        }

        /// <summary>إعدادات المواد: النهاية العظمى لكل مادة (تُحفظ في جدول الإعدادات).</summary>
        /// <summary>إعدادات المواد على كامل البرنامج لكل الصفوف (تُحفظ تحت مفتاح عام واحد؛
        /// بارامتر الصف باقٍ للتوافق مع مواضع الاستدعاء). قبل أول حفظ عام تُقرأ الإعدادات
        /// القديمة الخاصة بأي صفٍّ ضُبطت سابقاً احتراماً لضبط المستخدم.</summary>
        public List<SubjectConfig> SubjectConfigs(int grade)
        {
            var result = new List<SubjectConfig>();
            var raw = Get("subjectcfg");
            if (raw == "")
                raw = Enumerable.Range(1, 6).Select(g => Get("subjectcfg" + g)).FirstOrDefault(x => x != "") ?? "";
            if (raw == "") return result;
            foreach (var part in raw.Split(';'))
            {
                var f = part.Split(',');
                if (f.Length < 2) continue;
                // الصيغة القديمة: مفتاح,ظهور الرصد,ظهور الشيت,النهاية — والجديدة: مفتاح,النهاية (الإخفاء ملغى)
                var maxText = f[f.Length - 1];
                result.Add(new SubjectConfig
                {
                    Key = f[0],
                    MaxTotal = decimal.TryParse(maxText, NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m : 100m
                });
            }
            // ضبط قديم بمفتاحي الدين المفصولين يُقرأ على المادة الموحدة «religion»
            if (!result.Any(c => c.Key == "religion"))
            {
                var legacyCfg = result.FirstOrDefault(c => c.Key == "religion-islam") ?? result.FirstOrDefault(c => c.Key == "religion-christian");
                if (legacyCfg != null)
                    result.Add(new SubjectConfig { Key = "religion", MaxTotal = legacyCfg.MaxTotal });
            }
            return result;
        }

        public void SaveSubjectConfigs(int grade, IEnumerable<SubjectConfig> configs)
        {
            var raw = string.Join(";", configs.Select(c =>
                $"{c.Key},{c.MaxTotal.ToString(CultureInfo.InvariantCulture)}"));
            Set("subjectcfg", raw);
            Log("إعدادات المواد (كامل البرنامج)");
        }

        public List<Student> Students(int grade)
        {
            var list = Query(
            "SELECT id,grade,name,class,gender,religion,status,national_id,code,seat,committee,guardian,address,desk FROM students WHERE grade=$0 ORDER BY name, id",
            r => new Student
            {
                Id = r.GetInt64(0), Grade = r.GetInt32(1), Name = r.GetString(2), Class = r.GetString(3), Gender = r.GetString(4),
                Religion = r.GetString(5), Status = r.GetString(6), NationalId = r.GetString(7), Code = r.GetString(8),
                SeatNumber = r.GetInt32(9), Committee = r.GetInt32(10), Guardian = r.GetString(11), Address = r.GetString(12), Desk = r.GetInt32(13)
            }, grade);
            SortStudents(list);
            return list;
        }

        /// <summary>طريقة فرز التلاميذ المحفوظة (الافتراضي: أبجدي).</summary>
        public StudentSortMode StudentSort()
        {
            switch (Get("studentSort"))
            {
                case "boys": return StudentSortMode.BoysFirst;
                case "girls": return StudentSortMode.GirlsFirst;
                default: return StudentSortMode.Alphabetical;
            }
        }

        public void SaveStudentSort(StudentSortMode mode) =>
            Set("studentSort", mode == StudentSortMode.BoysFirst ? "boys" : mode == StudentSortMode.GirlsFirst ? "girls" : "alpha");

        public void SortStudents(List<Student> list) => SortStudents(list, StudentSort());

        private static readonly StringComparer ArabicNameComparer =
            StringComparer.Create(new CultureInfo("ar-EG"), false);

        /// <summary>
        /// مقارنة أسماء بالترتيب الأبجدي اللغوي العربي (كما في فرز إكسل: الألف بهمزاتها
        /// أ/إ/آ في موضع الألف لغوياً، لا بترتيب رموز الحروف)، مع احتياطي رمزي عند التعادل اللغوي.
        /// </summary>
        public static int CompareArabicNames(string x, string y)
        {
            var c = ArabicNameComparer.Compare(x, y);
            return c != 0 ? c : string.CompareOrdinal(x, y);
        }

        public static void SortStudents(List<Student> list, StudentSortMode mode)
        {
            int GenderRank(Student s)
            {
                var girl = s.Gender == "أنثى";
                return mode == StudentSortMode.BoysFirst ? (girl ? 1 : 0) : (girl ? 0 : 1);
            }
            list.Sort((a, b) =>
            {
                if (mode != StudentSortMode.Alphabetical)
                {
                    var byGender = GenderRank(a).CompareTo(GenderRank(b));
                    if (byGender != 0) return byGender;
                }
                var byName = CompareArabicNames(a.Name, b.Name);
                return byName != 0 ? byName : a.Id.CompareTo(b.Id);
            });
        }

        public void Save(Student s)
        {
            if (string.IsNullOrWhiteSpace(s.Name)) throw new ArgumentException("اسم التلميذ مطلوب");
            var args = new object[]
            {
                s.Grade, s.Name.Trim(), s.Class ?? "", s.Gender ?? "", s.Religion ?? "", s.Status ?? "", s.NationalId ?? "",
                s.Code ?? "", s.SeatNumber, s.Committee, s.Guardian ?? "", s.Address ?? "", s.Desk, s.Id
            };
            if (s.Id == 0)
            {
                Exec("INSERT INTO students(grade,name,class,gender,religion,status,national_id,code,seat,committee,guardian,address,desk) VALUES($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12)", args);
                s.Id = Query("SELECT last_insert_rowid()", r => r.GetInt64(0))[0];
            }
            else Exec("UPDATE students SET grade=$0,name=$1,class=$2,gender=$3,religion=$4,status=$5,national_id=$6,code=$7,seat=$8,committee=$9,guardian=$10,address=$11,desk=$12 WHERE id=$13", args);
        }

        public void Delete(Student s)
        {
            Exec("DELETE FROM students WHERE id=$0", s.Id);
            Log($"حذف التلميذ {s.Name} ({Grades.Name(s.Grade)})");
        }

        public void SetMark(long student, string subject, int term, string component, Mark mark)
        {
            var old = Query("SELECT value FROM scores WHERE student=$0 AND subject=$1 AND term=$2 AND component=$3",
                r => r.GetString(0), student, subject, term, component).FirstOrDefault() ?? "";
            if (old == mark.ToString()) return;
            if (mark.IsEmpty)
                Exec("DELETE FROM scores WHERE student=$0 AND subject=$1 AND term=$2 AND component=$3", student, subject, term, component);
            else
                Exec("INSERT OR REPLACE INTO scores VALUES($0,$1,$2,$3,$4)", student, subject, term, component, mark.ToString());
            if (old != "") Log($"تعديل درجة: تلميذ #{student} {subject} ترم {term} {component} من {old} إلى {mark}");
        }

        public Dictionary<long, ScoreSet> Scores(int grade)
        {
            var result = new Dictionary<long, ScoreSet>();
            foreach (var x in Query("SELECT s.student,s.subject,s.term,s.component,s.value FROM scores s JOIN students t ON t.id=s.student WHERE t.grade=$0",
                         r => (Id: r.GetInt64(0), Subject: r.GetString(1), Term: r.GetInt32(2), Component: r.GetString(3), Value: r.GetString(4)), grade))
            {
                if (!result.TryGetValue(x.Id, out var set)) result[x.Id] = set = new ScoreSet();
                set[x.Subject, x.Term, x.Component] = Mark.FromStorage(x.Value);
            }
            // ترحيل درجات الدين بالمفتاحين القديمين (إسلامي/مسيحي) إلى مفتاح المادة الموحدة عند غيابه
            foreach (var set in result.Values)
            {
                set.CopyMarks("religion-islam", "religion");
                set.CopyMarks("religion-christian", "religion");
            }
            return result;
        }

        public void SetAbsence(long student, int term, int? days)
        {
            if (days == null) Exec("DELETE FROM absence WHERE student=$0 AND term=$1", student, term);
            else Exec("INSERT OR REPLACE INTO absence VALUES($0,$1,$2)", student, term, days.Value);
        }

        public Dictionary<(long, int), int> Absences(int grade) => Query(
                "SELECT a.student,a.term,a.days FROM absence a JOIN students t ON t.id=a.student WHERE t.grade=$0",
                r => (Id: r.GetInt64(0), Term: r.GetInt32(1), Days: r.GetInt32(2)), grade)
            .ToDictionary(x => (x.Id, x.Term), x => x.Days);

        /// <summary>توزيع أرقام الجلوس واللجان. order: "عام" أو "بنين" أو "بنات".</summary>
        /// <summary>توزيع الأرقام السرية لصف بترتيب أرقام الجلوس: تصاعدي من البداية، أو معكوس من الأعلى نزولاً، أو بصفر بادئ (01).</summary>
        public void AssignSecretCodes(int grade, int start, SecretCodeMode mode)
        {
            if (start < 0) throw new ArgumentException("بداية الرقم السري غير صحيحة");
            var list = Students(grade)
                .OrderBy(s => s.SeatNumber == 0 ? 1 : 0)
                .ThenBy(s => s.SeatNumber)
                .ThenBy(s => s.Name, Comparer<string>.Create(CompareArabicNames)).ToList();
            Transaction(() =>
            {
                for (var i = 0; i < list.Count; i++)
                {
                    var v = mode == SecretCodeMode.Descending ? start + list.Count - 1 - i : start + i;
                    var code = mode == SecretCodeMode.ZeroPadded ? v.ToString("00", CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture);
                    Exec("UPDATE students SET code=$0 WHERE id=$1", code, list[i].Id);
                }
            });
            Log($"توزيع الأرقام السرية: {Grades.Name(grade)} من {start} ({mode})");
        }

        private static int ClampSession(int v) => v < 1 ? 1 : v > 6 ? 6 : v;

        /// <summary>عدد جلسات الامتحان الكلي (1–6).</summary>
        public int ExamSessions()
        {
            var n = int.TryParse(Get("examSessions"), out var v) ? v : 1;
            return ClampSession(n);
        }

        public void SaveExamSessions(int count) => Set("examSessions", ClampSession(count).ToString(CultureInfo.InvariantCulture));

        /// <summary>جلسة الامتحان لكل صف (الصفوف 1–6 بالترتيب): الصفان في الجلسة نفسها يجلسان معاً في اللجنة.</summary>
        public int[] GradeSessions()
        {
            var parts = Get("gradeSessions").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var result = new int[6];
            for (var i = 0; i < 6; i++)
                result[i] = i < parts.Length && int.TryParse(parts[i], out var n) ? ClampSession(n) : 1;
            return result;
        }

        public void SaveGradeSessions(IEnumerable<int> sessions) =>
            Set("gradeSessions", string.Join(",", sessions.Take(6).Select(s => ClampSession(s).ToString(CultureInfo.InvariantCulture))));

        /// <summary>مسح توزيع اللجان والأدراج وأرقام الجلوس وإعداداتها (عدد أدراج اللجان والجلسات).</summary>
        public void ClearSeatDistribution()
        {
            Transaction(() =>
            {
                Exec("UPDATE students SET seat=0, committee=0, desk=0");
                Set("committeesDesks", "");
                Set("examSessions", "1");
                Set("gradeSessions", "1,1,1,1,1,1");
            });
            Log("مسح توزيع اللجان والأدراج وأرقام الجلوس");
        }

        /// <summary>عدد أدراج كل لجنة بالترتيب (من إعدادات تبويب اللجان).</summary>
        public List<int> CommitteesDesks()
        {
            var raw = Get("committeesDesks");
            if (raw == "") return new List<int>();
            return raw.Split(',').Select(x => int.TryParse(x, out var n) ? n : 0).Where(n => n > 0).ToList();
        }

        public void SaveCommitteesDesks(IEnumerable<int> desksPerCommittee) =>
            Set("committeesDesks", string.Join(",", desksPerCommittee));

        /// <summary>حفظ توزيع الملاحظين على اللجان (يُستخدم في طباعة السجلات بالبيانات: توزيع الملاحظة والغياب اليومي واستمارة الغياب).</summary>
        public void SetObserverAssignment(IReadOnlyDictionary<int, string[]> assignment)
        {
            var raw = assignment == null ? "" : string.Join(";", assignment.OrderBy(kv => kv.Key).Select(kv =>
                kv.Key + ":" + string.Join("|", kv.Value.Select(n => (n ?? "").Replace(";", " ").Replace("|", " ").Replace(":", " ").Trim()))));
            Set("observerAssignment", raw);
            Log("حفظ توزيع الملاحظين على اللجان");
        }

        /// <summary>حفظ ملاحظي لجنة واحدة يدوياً (ملاحظان) مع الإبقاء على بقية اللجان.</summary>
        public void SetCommitteeObservers(int committee, IEnumerable<string> names)
        {
            var map = ObserverAssignment();
            var clean = (names ?? Enumerable.Empty<string>())
                .Select(n => (n ?? "").Replace(";", " ").Replace("|", " ").Replace(":", " ").Trim())
                .Where(n => n != "").ToList();
            if (clean.Count == 0) map.Remove(committee);
            else map[committee] = clean.ToArray();
            SetObserverAssignment(map);
        }

        /// <summary>مسح كل أسماء الملاحظين.</summary>
        public void ClearObserverAssignment()
        {
            SetObserverAssignment(new Dictionary<int, string[]>());
            Log("مسح أسماء الملاحظين");
        }

        /// <summary>توزيع الملاحظين المحفوظ على اللجان (رقم اللجنة ← الملاحظان).</summary>
        public Dictionary<int, string[]> ObserverAssignment()
        {
            var result = new Dictionary<int, string[]>();
            var raw = Get("observerAssignment");
            if (raw == "") return result;
            foreach (var part in raw.Split(';'))
            {
                var idx = part.IndexOf(':');
                if (idx < 0 || !int.TryParse(part.Substring(0, idx), out var committee)) continue;
                result[committee] = part.Substring(idx + 1).Split('|')
                    .Select(x => x.Trim()).Where(x => x != "").ToArray();
            }
            return result;
        }

        /// <summary>
        /// توزيع اللجان والأدراج على المدرسة كلها: الصفان المشتركان في جلسة الامتحان نفسها
        /// (حسب جلسة كل صف) يجلسان معاً في اللجنة، والدرج الواحد يجمع تلميذين من الصفين المختلفين، والفيض
        /// يكمل في اللجنة التالية والأخيرة تأخذ البواقي. يثبت التوزيع وأرقام الجلوس طوال الامتحانات.
        /// </summary>
        public List<(int A, int B)> AssignCommittees(int seatStart, IReadOnlyList<int> desksPerCommittee, IReadOnlyList<int> gradeSessions = null)
        {
            if (seatStart < 1) throw new ArgumentException("أول رقم جلوس غير صحيح");
            if (desksPerCommittee == null || desksPerCommittee.Count == 0 || desksPerCommittee.Any(d => d < 1))
                throw new ArgumentException("حدد عدد اللجان وعدد الأدراج في كل لجنة أولاً");
            var sessions = GradeSessions();
            if (gradeSessions != null)
                for (var i = 0; i < 6 && i < gradeSessions.Count; i++)
                    sessions[i] = ClampSession(gradeSessions[i]);
            var rosters = Enumerable.Range(1, 6).ToDictionary(g => g, g => Students(g));
            var pool = Enumerable.Range(1, 6).Where(g => rosters[g].Count > 0).ToList();
            var groups = new List<(int A, int B)>();
            foreach (var sameSession in pool.GroupBy(g => sessions[g - 1]).OrderBy(x => x.Key))
            {
                var grades = sameSession.OrderBy(g => g).ToList();
                for (var i = 0; i < grades.Count; i += 2)
                    groups.Add((grades[i], i + 1 < grades.Count ? grades[i + 1] : 0));
            }
            groups.Sort((x, y) => x.A.CompareTo(y.A));

            void Place(Student s, int seatNo, int committee, int desk) =>
                Exec("UPDATE students SET seat=$0, committee=$1, desk=$2 WHERE id=$3", seatNo, committee, desk, s.Id);

            var seat = seatStart;
            Transaction(() =>
            {
                // لكل زوج صفوف لجانه الخاصة: فيضه يكمل في اللجنة التالية له وحده،
                // ولا يشاركه زوجٌ آخر لجانه (جدولان فقط لكل لجنة دائماً: صفّا الزوج)
                var firstCommittee = 1;
                foreach (var (a, b) in groups)
                {
                    var listA = rosters[a];
                    var listB = b == 0 ? new List<Student>() : rosters[b];
                    int ia = 0, ib = 0;
                    var lastCommittee = firstCommittee - 1;
                    for (var c = firstCommittee; c <= desksPerCommittee.Count && (ia < listA.Count || ib < listB.Count); c++)
                    {
                        lastCommittee = c;
                        for (var d = 1; d <= desksPerCommittee[c - 1]; d++)
                        {
                            if (ia < listA.Count) Place(listA[ia++], seat++, c, d);
                            if (b == 0) { if (ia < listA.Count) Place(listA[ia++], seat++, c, d); }
                            else if (ib < listB.Count) Place(listB[ib++], seat++, c, d);
                        }
                    }
                    if (ia < listA.Count || ib < listB.Count)
                        throw new InvalidOperationException($"عدد الأدراج في اللجان لا يكفي لطلاب {(b == 0 ? Grades.Name(a) : Grades.Name(a) + " و" + Grades.Name(b))} — زوّد عدد اللجان أو الأدراج ثم أعد التوزيع");
                    firstCommittee = lastCommittee + 1;
                }
            });
            Log($"توزيع اللجان والأدراج من {seatStart}: " + string.Join("، ", groups.Select(p => p.B == 0 ? Grades.Name(p.A) : Grades.Name(p.A) + " + " + Grades.Name(p.B))));
            return groups;
        }

        public void BackupTo(string destination)
        {
            if (string.Equals(Path.GetFullPath(destination), Path.GetFullPath(FilePath), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("اختر مكاناً غير ملف البيانات الأصلي");
            var temp = destination + ".tmp";
            File.Delete(temp);
            using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
            {
                target.Open();
                _db.BackupDatabase(target);
            }
            File.Delete(destination);
            File.Move(temp, destination);
        }

        /// <summary>نسخة تلقائية مع الاحتفاظ بآخر 20.</summary>
        public string AutoBackup(string reason)
        {
            var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(FilePath)), "Backups");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{reason}.ctlbak");
            BackupTo(file);
            foreach (var old in Directory.GetFiles(folder, "*.ctlbak").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(20))
                File.Delete(old);
            return file;
        }

        public void Restore(string source)
        {
            using (var check = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                check.Open();
                using (var c = check.CreateCommand())
                {
                    c.CommandText = "SELECT count(*) FROM sqlite_master WHERE name IN ('settings','students','scores','absence','audit')";
                    if ((long)c.ExecuteScalar() != 5) throw new InvalidDataException("الملف ليس نسخة احتياطية لهذا البرنامج");
                }
                AutoBackup("قبل-الاسترجاع");
                check.BackupDatabase(_db);
            }
            Log("استرجاع نسخة احتياطية");
        }

        /// <summary>مسح التلاميذ والدرجات بعد التحقق من كلمة السر، مع نسخة احتياطية أولاً.</summary>
        public bool WipeAll(string password)
        {
            if (!Password.Verify(password, Get("password"))) return false;
            AutoBackup("قبل-المسح");
            Transaction(() => Exec("DELETE FROM scores; DELETE FROM absence; DELETE FROM students; DELETE FROM audit;"));
            Log("مسح كل البيانات");
            return true;
        }

        public void Dispose() => _db.Dispose();
    }
}
