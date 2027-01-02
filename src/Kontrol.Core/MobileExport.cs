using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Kontrol.Core
{
    /// <summary>
    /// لقطة بيانات للعرض فقط على تطبيق الهاتف: بيانات المدرسة، التلاميذ بصفوفهم ولجانهم،
    /// المواد ومكوناتها، و«الرصد الخام» كما هو في قاعدة البيانات (subject/term/component/value)،
    /// مع النتائج المحسوبة للفترات الثلاث. لا تُصدَّر كلمات السر أو مفاتيح التفعيل،
    /// ولا يحتوي الملف على أي وسيلة تعديل أو رصد أو طباعة.
    /// </summary>
    public static class MobileExport
    {
        public const string Format = "kontrol-mobile";
        public const int Version = 1;

        /// <summary>يكتب ملف JSON بترميز UTF-8 بلا BOM حتى يقرأه الهاتف مباشرة.</summary>
        public static void Save(Database db, string path) =>
            File.WriteAllText(path, Build(db), new UTF8Encoding(false));

        public static string Build(Database db)
        {
            if (db == null) throw new ArgumentNullException(nameof(db));
            var school = db.School;
            // إعدادات المواد عامة على كل الصفوف (بارامتر الصف للتوافق فقط).
            var configs = db.SubjectConfigs(1);

            var grades = new List<string>();
            for (var grade = 1; grade <= 6; grade++)
                grades.Add(GradeJson(db, school, configs, grade));

            return Obj(
                P("format", S(Format)),
                P("version", Version.ToString(CultureInfo.InvariantCulture)),
                P("generatedAt", S(DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))),
                P("app", S(Branding.FullName)),
                P("developer", S(Branding.Developer)),
                P("phone", S(Branding.Phone)),
                P("school", SchoolJson(school)),
                P("grades", Arr(grades)));
        }

        private static string SchoolJson(SchoolInfo s) => Obj(
            P("governorate", S(s.Governorate)),
            P("administration", S(s.Administration)),
            P("directorate", S(s.Directorate)),
            P("school", S(s.School)),
            P("year", S(s.Year)),
            P("manager", S(s.Manager)),
            P("controlHead", S(s.ControlHead)),
            P("computerTeacher", S(s.ComputerTeacher)),
            P("committeesHead", S(s.CommitteesHead)),
            P("securityOfficer", S(s.SecurityOfficer)),
            P("nightGuard", S(s.NightGuard)),
            P("committeeLocation", S(s.CommitteeLocation)),
            P("optional1", S(s.Optional1Name)),
            P("optional2", S(s.Optional2Name)),
            P("secondRoundSeatStart", s.SecondRoundSeatStart.ToString(CultureInfo.InvariantCulture)),
            P("secondRoundDate", S(s.SecondRoundDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))),
            P("controlMembers", Arr(s.ControlMemberList().Select(S))),
            P("observers", Arr(s.ObserverList().Select(S))),
            P("floorSupervisors", Arr(s.FloorSupervisorList().Select(S))),
            P("credit", S(Branding.Credit)));

        private static string GradeJson(Database db, SchoolInfo school, IReadOnlyList<SubjectConfig> configs, int grade)
        {
            var subjects = Grades.DisplaySubjects(grade, school, configs);
            var students = db.Students(grade);
            var scores = db.Scores(grade);

            var subjectJson = subjects.Select(s => Obj(
                P("key", S(s.Key)),
                P("name", S(s.Name)),
                P("kind", S(s.Kind.ToString())),
                P("maxTotal", N(s.MaxTotal)),
                P("passMark", N(s.PassMark)),
                P("counted", B(s.Counted)),
                P("components", Arr(ComponentDefs(s).Select(c => Obj(
                    P("key", S(c.Key)),
                    P("name", S(c.Name)),
                    P("term", c.Term.ToString(CultureInfo.InvariantCulture)),
                    P("max", N(c.Max))))))));

            var studentJson = students.Select(t => Obj(
                P("id", t.Id.ToString(CultureInfo.InvariantCulture)),
                P("name", S(t.Name)),
                P("displayName", S(t.DisplayName)),
                P("seat", t.SeatNumber.ToString(CultureInfo.InvariantCulture)),
                P("committee", t.Committee.ToString(CultureInfo.InvariantCulture)),
                P("desk", t.Desk.ToString(CultureInfo.InvariantCulture)),
                P("class", S(t.Class)),
                P("gender", S(t.Gender)),
                P("religion", S(t.Religion)),
                P("status", S(t.Status)),
                P("code", S(t.Code)),
                P("code2", S(t.Code2)),
                P("merge", B(t.Merge)),
                P("nationalId", S(t.NationalId))));

            var scoreJson = new List<string>();
            foreach (var pair in scores)
                foreach (var e in pair.Value.Entries)
                {
                    var subject = subjects.FirstOrDefault(s => s.Key == e.Subject);
                    var max = subject == null ? 0m : ComponentMax(subject, e.Term, e.Component);
                    scoreJson.Add(Obj(
                        P("student", pair.Key.ToString(CultureInfo.InvariantCulture)),
                        P("subject", S(e.Subject)),
                        P("term", e.Term.ToString(CultureInfo.InvariantCulture)),
                        P("component", S(e.Component)),
                        P("value", S(e.Mark.ToString())),
                        P("max", N(max))));
                }

            // اللجان وأعدادها: عدد التلاميذ الفعلي في كل لجنة + عدد الأدراج المحفوظ في الإعدادات.
            var desks = db.GradeCommittees(grade);
            var byCommittee = students.Where(t => t.Committee > 0).GroupBy(t => t.Committee)
                .OrderBy(g => g.Key).ToList();
            var committeeJson = byCommittee.Select(g => Obj(
                P("number", g.Key.ToString(CultureInfo.InvariantCulture)),
                P("count", g.Count().ToString(CultureInfo.InvariantCulture)),
                P("desks", (g.Key <= desks.Count ? desks[g.Key - 1] : 0).ToString(CultureInfo.InvariantCulture))));

            var resultJson = new List<string>();
            foreach (var period in new[] { Period.MidYear, Period.Annual, Period.SecondRound })
                foreach (var row in Results.Build(db, grade, period))
                    resultJson.Add(Obj(
                        P("period", S(PeriodKey(period))),
                        P("student", row.Student.Id.ToString(CultureInfo.InvariantCulture)),
                        P("total", S(row.Result.Total.ToString())),
                        P("totalMax", N(row.Result.TotalMax)),
                        P("level", S(row.Result.TotalLevel)),
                        P("outcome", S(row.Result.OutcomeText)),
                        P("procedure", S(row.Result.GeneralProcedure)),
                        P("rank", row.Result.Rank.ToString(CultureInfo.InvariantCulture)),
                        P("attendance", row.Result.AttendancePercent.HasValue
                            ? N(row.Result.AttendancePercent.Value) : "-1"),
                        P("secondRound", S(row.SecondRound)),
                        P("finalDecision", S(row.FinalDecision)),
                        P("subjects", Arr(row.Result.Subjects.Select(sr => Obj(
                            P("key", S(sr.Subject.Key)),
                            P("score", S(sr.Score.ToString())),
                            P("level", S(sr.Level)),
                            P("procedure", S(sr.Procedure)),
                            P("complete", B(sr.Complete))))))));

            return Obj(
                P("grade", grade.ToString(CultureInfo.InvariantCulture)),
                P("name", S(Grades.Name(grade))),
                P("coreMax", N(Grades.TotalMax(grade))),
                P("subjects", Arr(subjectJson)),
                P("students", Arr(studentJson)),
                P("scores", Arr(scoreJson)),
                P("committees", Arr(committeeJson)),
                P("results", Arr(resultJson)));
        }

        private static string PeriodKey(Period period) =>
            period == Period.MidYear ? "mid" : period == Period.Annual ? "annual" : "second";

        /// <summary>مكونات الرصد المتوقعة لكل مادة: أعمال السنة + الامتحان + المجموع للفصلين،
        /// ومجموع واحد للدور الثاني (ومواد الأنشطة درجة واحدة لكل ترم).</summary>
        private static IEnumerable<(string Key, string Name, int Term, decimal Max)> ComponentDefs(Subject s)
        {
            var list = new List<(string, string, int, decimal)>();
            for (var term = 1; term <= 2; term++)
            {
                if (!s.HasExam)
                {
                    list.Add((Components.Total, "الدرجة", term, s.MaxTotal));
                    continue;
                }
                foreach (var c in Components.Coursework)
                    list.Add((c.Key, c.Name, term, ComponentMax(s, term, c.Key)));
                list.Add((Components.Exam, "الامتحان", term, ComponentMax(s, term, Components.Exam)));
                list.Add((Components.Total, "المجموع", term, ComponentMax(s, term, Components.Total)));
                if (s.Key == "science" && term == 1)
                    list.Add((Components.Practical, "عملى العلوم", term, 6m));
            }
            list.Add((Components.Total, "درجة الدور الثاني", 3, s.MaxTotal));
            return list;
        }

        private static decimal ComponentMax(Subject s, int term, string component)
        {
            if (component == Components.Practical) return 6m;
            if (term == 3 || !s.HasExam) return s.MaxTotal;
            if (component == Components.Exam) return Components.Max(s, term, Components.Exam);
            if (component == Components.Total) return Components.Max(s, term, Components.Total);
            return Components.Coursework.Any(c => c.Key == component)
                ? Components.Max(s, term, component) : s.MaxTotal;
        }

        // ---------- كتابة JSON يدوياً بلا مكتبات خارجية (net48 / Windows 7) ----------
        private static string Obj(params string[] members) => "{" + string.Join(",", members) + "}";
        private static string Arr(IEnumerable<string> items) => "[" + string.Join(",", items) + "]";
        private static string P(string name, string value) => S(name) + ":" + value;
        private static string B(bool value) => value ? "true" : "false";
        private static string N(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        private static string S(string value)
        {
            var sb = new StringBuilder((value ?? "").Length + 2);
            sb.Append('"');
            foreach (var c in value ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
