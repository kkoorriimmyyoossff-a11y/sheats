using System;
using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    public static class Levels
    {
        public const string Fail = "دون المستوى";
        public const string Acceptable = "مقبول";
        public const string Good = "جيد";
        public const string VeryGood = "جيد جداً";
        public const string Excellent = "ممتاز";
        public const string Passed = "اجتاز";
        public const string NotPassed = "لم يجتز";
        public const string Absent = "غ";

        /// <summary>دون 50%، مقبول حتى 59.9%، جيد حتى 74.9%، جيد جداً حتى 84.9%، ثم ممتاز.</summary>
        public static string Of(decimal score, decimal max)
        {
            if (score < max * 0.5m) return Fail;
            if (score <= max * 0.599m) return Acceptable;
            if (score <= max * 0.749m) return Good;
            if (score <= max * 0.849m) return VeryGood;
            return Excellent;
        }

        public static bool IsFailure(string level) => level == Fail || level == NotPassed || level == Absent;
    }

    /// <summary>مصدر الدرجات المرصودة لتلميذ واحد.</summary>
    public sealed class ScoreSet
    {
        private readonly Dictionary<(string, int, string), Mark> _marks = new Dictionary<(string, int, string), Mark>();

        public Mark this[string subject, int term, string component]
        {
            get => _marks.TryGetValue((subject, term, component), out var m) ? m : Mark.Empty;
            set => _marks[(subject, term, component)] = value;
        }
    }

    public sealed class TermScore
    {
        public Mark Coursework;
        public Mark Exam;
        public Mark Total;
        public bool Complete;
    }

    public sealed class SubjectResult
    {
        public Subject Subject;
        public TermScore First;
        public TermScore Second;
        /// <summary>درجة النصف أو متوسط الترمين.</summary>
        public Mark Score;
        public string Level = "";
        public bool Complete;
        public bool Failed => Complete && Levels.IsFailure(Level);
    }

    public enum Outcome { Incomplete, Passed, SecondRound, Remedial }

    public sealed class StudentResult
    {
        public List<SubjectResult> Subjects = new List<SubjectResult>();
        public Mark Total;
        public decimal TotalMax;
        public string TotalLevel = "";
        public Outcome Outcome;
        public bool AttendanceFailed;
        public int Rank;

        public IEnumerable<string> FailedSubjects => Subjects.Where(s => s.Failed).Select(s => s.Subject.Name);
        public IEnumerable<string> MissingSubjects => Subjects.Where(s => !s.Complete).Select(s => s.Subject.Name);

        public string OutcomeText
        {
            get
            {
                switch (Outcome)
                {
                    case Outcome.Passed: return "ناجح";
                    case Outcome.SecondRound: return "دور ثان";
                    case Outcome.Remedial: return "برنامج علاجي";
                    default: return "غير مكتمل";
                }
            }
        }
    }

    /// <summary>
    /// قواعد الحساب منقولة من صفحتي "شيت نصف" و"شيت اخر".
    /// الفرق الوحيد المتعمد: الخانة الفارغة لا تحسب صفراً في صمت، بل تظهر النتيجة "غير مكتمل".
    /// </summary>
    public static class GradeEngine
    {
        public const decimal FinalExamMinimum = 18m; // 30% من 60
        public const decimal AttendanceMinimum = 70m;

        public static TermScore Term(Subject subject, ScoreSet scores, int term)
        {
            var t = new TermScore();
            if (!subject.HasExam)
            {
                t.Total = scores[subject.Key, term, Components.Total];
                t.Complete = !t.Total.IsEmpty;
                return t;
            }

            var parts = Components.Coursework.Select(c => scores[subject.Key, term, c.Key]).ToList();
            var direct = scores[subject.Key, term, Components.Total];
            if (parts.All(p => p.IsEmpty))
            {
                t.Coursework = direct; // إدخال المجموع مباشرة (صفحة تجميع)
            }
            else if (parts.All(p => p.IsAbsent)) t.Coursework = Mark.Absent;
            else if (parts.All(p => !p.IsEmpty)) t.Coursework = Mark.Of(parts.Sum(p => p.Value));
            else t.Coursework = Mark.Empty; // خانات ناقصة

            t.Exam = scores[subject.Key, term, Components.Exam];
            t.Total = Sum(t.Coursework, t.Exam);
            t.Complete = !t.Coursework.IsEmpty && !t.Exam.IsEmpty;
            return t;
        }

        private static Mark Sum(Mark a, Mark b) =>
            a.IsAbsent && b.IsAbsent ? Mark.Absent : Mark.Of(a.Value + b.Value);

        /// <summary>نتيجة الفصل الدراسي الأول.</summary>
        public static StudentResult MidYear(int grade, ScoreSet scores)
        {
            var result = new StudentResult { TotalMax = Grades.TotalMax(grade) };
            foreach (var subject in Grades.Subjects(grade))
            {
                var term = Term(subject, scores, 1);
                var r = new SubjectResult { Subject = subject, First = term, Score = term.Total, Complete = term.Complete };
                if (r.Complete) r.Level = TermLevel(subject, term.Total);
                result.Subjects.Add(r);
            }
            Finish(result, Outcome.Remedial);
            return result;
        }

        private static string TermLevel(Subject subject, Mark total)
        {
            if (total.IsAbsent) return Levels.Absent;
            if (subject.Kind == SubjectKind.Core || subject.Kind == SubjectKind.Language)
                return Levels.Of(total.Value, 100m);
            return total.Value < subject.PassMark ? Levels.NotPassed : Levels.Passed;
        }

        /// <summary>نتيجة آخر العام. attendancePercent = null يعني لا يوجد رصد غياب.</summary>
        public static StudentResult Annual(int grade, ScoreSet scores, decimal? attendancePercent)
        {
            var result = new StudentResult
            {
                TotalMax = Grades.TotalMax(grade),
                AttendanceFailed = attendancePercent < AttendanceMinimum
            };
            foreach (var subject in Grades.Subjects(grade))
            {
                var first = Term(subject, scores, 1);
                var second = Term(subject, scores, 2);
                var r = new SubjectResult
                {
                    Subject = subject, First = first, Second = second,
                    Complete = first.Complete && second.Complete
                };
                var sum = Sum(first.Total, second.Total);
                r.Score = sum.IsAbsent ? Mark.Absent : Mark.Of(sum.Value / 2m);
                if (r.Complete) r.Level = AnnualLevel(subject, r);
                result.Subjects.Add(r);
            }
            Finish(result, Outcome.SecondRound);
            if (result.AttendanceFailed && result.Outcome == Outcome.Passed) result.Outcome = Outcome.SecondRound;
            return result;
        }

        private static string AnnualLevel(Subject subject, SubjectResult r)
        {
            if (!subject.HasExam)
                return r.Score.IsAbsent ? Levels.Absent
                    : r.Score.Value < subject.PassMark ? Levels.NotPassed : Levels.Passed;

            var fail = subject.Kind == SubjectKind.Religion ? Levels.NotPassed : Levels.Fail;
            if (r.Second.Exam.IsAbsent) return Levels.Absent;
            if (r.First.Exam.IsAbsent) return fail;
            if (r.Second.Exam.Value < FinalExamMinimum) return fail;
            if (r.Score.IsAbsent) return Levels.Absent;
            if (subject.Kind == SubjectKind.Religion)
                return r.Score.Value < subject.PassMark ? Levels.NotPassed : Levels.Passed;
            return Levels.Of(r.Score.Value, 100m);
        }

        private static void Finish(StudentResult result, Outcome failure)
        {
            var counted = result.Subjects.Where(s => s.Subject.Counted).ToList();
            if (counted.All(s => s.Complete))
            {
                if (counted.All(s => s.Score.IsAbsent))
                {
                    result.Total = Mark.Absent;
                    result.TotalLevel = Levels.Absent;
                }
                else
                {
                    result.Total = Mark.Of(counted.Sum(s => s.Score.Value));
                    result.TotalLevel = Levels.Of(result.Total.Value, result.TotalMax);
                }
            }
            result.Outcome = result.Subjects.Any(s => !s.Complete) ? Outcome.Incomplete
                : result.Subjects.Any(s => s.Failed) ? failure
                : Outcome.Passed;
        }

        /// <summary>ترتيب مثل RANK: المتساوون لهم نفس الترتيب. يرتب الناجحين فقط.</summary>
        public static void Rank(IEnumerable<StudentResult> results)
        {
            var list = results.Where(r => r.Outcome == Outcome.Passed && r.Total.IsNumber).ToList();
            foreach (var r in list) r.Rank = 1 + list.Count(o => o.Total.Value > r.Total.Value);
        }

        /// <summary>نتيجة الدور الثاني: درجة من 100 لكل مادة رسب فيها التلميذ.</summary>
        public static string SecondRound(StudentResult annual, ScoreSet scores, int grade, string status)
        {
            if (annual.Outcome != Outcome.SecondRound) return "";
            var required = annual.AttendanceFailed
                ? annual.Subjects.Select(s => s.Subject).ToList()
                : annual.Subjects.Where(s => s.Failed).Select(s => s.Subject).ToList();
            var failed = false;
            foreach (var subject in required)
            {
                var m = scores[subject.Key, 3, Components.Total];
                if (m.IsEmpty) return "غير مكتمل";
                if (m.IsAbsent || m.Value < subject.PassMark) failed = true;
            }
            if (!failed) return "ناجح";
            if (status == "منقول") return "راسب وباق للإعادة";
            return grade == 6 ? "يحول إلى مهني" : "ناجح بحكم القانون";
        }
    }
}
