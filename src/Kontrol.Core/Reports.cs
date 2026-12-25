using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Kontrol.Core
{
    public enum Period { MidYear, Annual, SecondRound }

    public sealed class ResultRow
    {
        public Student Student;
        public StudentResult Result;
        /// <summary>نتيجة الدور الثاني المختصرة (ناجح/راسب وباق للإعادة/.../غير مكتمل).</summary>
        public string SecondRound = "";
        /// <summary>القرار النهائي الكامل (BK في "نتيجة دور ثان").</summary>
        public string FinalDecision = "";
    }

    /// <summary>عدّات مستويات مادة واحدة في إحصاء مستويات المواد.</summary>
    public sealed class SubjectLevelStat
    {
        public Subject Subject;
        /// <summary>الدين والأنشطة: تصنيف اجتاز/لم يجتز بدل مستويات التقدير.</summary>
        public bool PassFail;
        public int Present;
        public int Absent;
        public int Exceeds;
        public int HasSkills;
        public int NeedsSupport;
        public int NotMastered;
        public int Passed;
        public int NotPassed;
    }

    public static class Results
    {
        public static List<ResultRow> Build(Database db, int grade, Period period)
        {
            var scores = db.Scores(grade);
            var absences = db.Absences(grade);
            var school = db.School;
            var configs = db.SubjectConfigs(grade);
            var days1 = school.SchoolDaysTerm1;
            var days2 = school.SchoolDaysTerm2;
            var totalDays = days1 + days2;
            var rows = db.Students(grade).Select(s =>
            {
                if (!scores.TryGetValue(s.Id, out var set)) set = new ScoreSet();
                // قواعد بيانات قديمة: مفتاح الدين كان "religion" واحداً قبل فصله إلى إسلامي/مسيحي
                set.CopyMarks("religion", Grades.IsChristian(s.Religion) ? "religion-christian" : "religion-islam");

                decimal? attendance = null;
                if (period == Period.MidYear)
                {
                    if (absences.TryGetValue((s.Id, 1), out var a1) && days1 > 0)
                        attendance = (days1 - a1) * 100m / days1;
                }
                else
                {
                    var has1 = absences.TryGetValue((s.Id, 1), out var a1);
                    var has2 = absences.TryGetValue((s.Id, 2), out var a2);
                    if ((has1 || has2) && totalDays > 0) attendance = (totalDays - a1 - a2) * 100m / totalDays;
                }

                var result = period == Period.MidYear
                    ? GradeEngine.MidYear(grade, set, school, s.Religion, attendance, configs)
                    : GradeEngine.Annual(grade, set, school, s.Religion, attendance, configs);
                var row = new ResultRow { Student = s, Result = result };
                if (period != Period.MidYear)
                {
                    row.SecondRound = GradeEngine.SecondRound(result, set, grade, s.Status);
                    var decision = GradeEngine.FinalDecision(result, set, grade, s.Status);
                    // قبل رصد درجات الدور الثاني لا قرار نهائي بعد (يظهر "غير مكتمل" في ملاحظات الجدول فقط)
                    row.FinalDecision = decision == "غير مكتمل" ? "" : decision;
                    if (period == Period.SecondRound) ApplySecondRound(result, set);
                }
                return row;
            }).ToList();
            GradeEngine.Rank(rows.Select(r => r.Result));
            return rows;
        }

        /// <summary>
        /// عدّ مستويات كل مادة كما في "احصاء مواد نصف/اخر": تُستبعد النتائج غير المكتملة الرصد،
        /// ويُحسب الغائب من التقدير "غ". الدين والأنشطة بتصنيف اجتاز/لم يجتز/غ كما في الإكسل.
        /// </summary>
        public static List<SubjectLevelStat> CountSubjectLevels(int grade, IReadOnlyList<ResultRow> rows, SchoolInfo school = null, IReadOnlyList<SubjectConfig> configs = null)
        {
            var result = new List<SubjectLevelStat>();
            foreach (var subject in Grades.DisplaySubjects(grade, school, configs))
            {
                var stat = new SubjectLevelStat
                {
                    Subject = subject,
                    PassFail = subject.Kind == SubjectKind.Religion || subject.Kind == SubjectKind.Activity
                };
                foreach (var row in rows)
                {
                    var s = Grades.FindResult(row.Result, subject);
                    if (s == null || !s.Complete) continue;
                    if (s.Level == Levels.Absent || s.Score.IsAbsent) { stat.Absent++; continue; }
                    stat.Present++;
                    if (stat.PassFail)
                    {
                        if (s.Level == Levels.Passed) stat.Passed++; else stat.NotPassed++;
                    }
                    else switch (Levels.BandOf(s.Level))
                    {
                        case Levels.ExceedsExpectations: stat.Exceeds++; break;
                        case Levels.HasSkills: stat.HasSkills++; break;
                        case Levels.NeedsSupport: stat.NeedsSupport++; break;
                        case Levels.NotMastered: stat.NotMastered++; break;
                    }
                }
                result.Add(stat);
            }
            return result;
        }

        /// <summary>
        /// نتيجة ما بعد الدور الثاني: درجة الدور الثاني تحل محل متوسط الفصلين في المادة الراسب فيها
        /// (كما في "درجات دور ثان" و"شهادات ثانى")، والتقدير منها بحد النجاح نفسه.
        /// </summary>
        private static void ApplySecondRound(StudentResult result, ScoreSet set)
        {
            if (result.Outcome != Outcome.SecondRound) return;
            foreach (var s in result.Subjects)
            {
                var m = set[s.Subject.Key, 3, Components.Total];
                if (m.IsEmpty)
                {
                    if (s.Failed) s.Complete = false;
                    continue;
                }
                s.Score = m;
                s.Complete = true;
                s.Level = m.IsAbsent ? Levels.Absent
                    : s.Subject.Kind == SubjectKind.Core || s.Subject.Kind == SubjectKind.Language ? Levels.Of(m.Value, s.Subject.MaxTotal)
                    : m.Value < s.Subject.PassMark ? Levels.NotPassed : Levels.Passed;
                s.Procedure = Levels.ProcedureOf(s.Level,
                    s.Subject.Kind == SubjectKind.Religion || s.Subject.Kind == SubjectKind.Activity);
            }
            result.Outcome = result.Subjects.Any(s => !s.Complete) ? Outcome.Incomplete
                : result.Subjects.Any(s => s.Failed) ? Outcome.SecondRound
                : Outcome.Passed;
        }

        public static DataTable ToTable(int grade, IEnumerable<ResultRow> rows, SchoolInfo school = null, IReadOnlyList<SubjectConfig> configs = null)
        {
            var table = new DataTable();
            void Add(string name, string caption) => table.Columns.Add(name).Caption = caption;
            Add("seat", "رقم الجلوس");
            Add("name", "الاسم");
            var display = Grades.DisplaySubjects(grade, school, configs);
            var list = rows.ToList();
            foreach (var s in display) Add(s.Key, s.Name);
            Add("total", $"المجموع\n{(list.Count > 0 ? list[0].Result.TotalMax : Grades.TotalMax(grade)):0}");
            Add("level", "التقدير العام");
            Add("procedure", "الإجراء العام");
            Add("outcome", "النتيجة");
            Add("rank", "الترتيب");
            Add("notes", "ملاحظات");
            foreach (var row in list)
            {
                var r = row.Result;
                var values = new List<object> { row.Student.SeatNumber == 0 ? "" : row.Student.SeatNumber.ToString(), row.Student.Name };
                values.AddRange(display.Select(d =>
                {
                    var s = Grades.FindResult(r, d);
                    return (object)(s == null || !s.Complete ? "—" : d.Counted ? $"{s.Score} {s.Level}" : s.Level);
                }));
                values.Add(r.Total.ToString());
                values.Add(r.TotalLevel);
                values.Add(r.GeneralProcedure);
                values.Add(r.OutcomeText);
                values.Add(r.Rank == 0 ? "" : r.Rank.ToString());
                var notes = r.Outcome == Outcome.Incomplete ? "ناقص: " + string.Join("، ", r.MissingSubjects)
                    : string.Join("، ", r.FailedSubjects);
                // الحضور: في آخر العام يسبب دوراً ثانياً، وفي نصف العام ملاحظة فقط كما في CN بـ"شيت نصف"
                if (r.AttendanceFailed)
                    notes += (notes == "" ? "" : " | ") + (r.Outcome == Outcome.SecondRound ? "دور ثان بسبب الغياب" : "عدم تحقيق نسبة الحضور");
                if (row.SecondRound != "") notes += " | الدور الثاني: " + row.SecondRound;
                values.Add(notes);
                table.Rows.Add(values.ToArray());
            }
            return table;
        }
    }
}
