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
        // أسماء مستويات "احصاء مواد" في ملفات الإكسل
        public const string ExceedsExpectations = "يفوق التوقعات";
        public const string HasSkills = "يمتلك المهارات";
        public const string NeedsSupport = "يحتاج دعم";
        public const string NotMastered = "لم يتقن";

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

        /// <summary>
        /// تصنيف تقدير الشيت إلى مستويات "احصاء مواد" في الإكسل: العمودان يفوق/يمتلك كانا يحسبان
        /// من تقدير المادة نفسه (COUNTIF على عمود التقدير)، فالتعيين هنا تجميع مباشر لدرجات التقدير الخمس:
        /// ممتاز ← يفوق التوقعات، جيد جداً أو جيد ← يمتلك المهارات، مقبول ← يحتاج دعم، دون المستوى ← لم يتقن.
        /// </summary>
        public static string BandOf(string level) => level switch
        {
            Excellent => ExceedsExpectations,
            VeryGood or Good => HasSkills,
            Acceptable => NeedsSupport,
            Fail => NotMastered,
            _ => ""
        };

        /// <summary>الإجراء المقابل للتقدير كما في الشيتات (EC1/EC2 في "شيت نصف").</summary>
        public static string ProcedureOf(string level, bool passFail)
        {
            if (level == Absent) return Absent;
            if (passFail) return level == Passed ? "أنشطة إثرائية" : "أنشطة علاجية";
            switch (level)
            {
                case Fail: return "أنشطة علاجية";
                case Acceptable: return "رفع مستوى";
                case Good: return "رفع كفاءة";
                case VeryGood: return "رعاية و تحفيز";
                case Excellent: return "أنشطة إثرائية";
                default: return "";
            }
        }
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

        /// <summary>نسخ درجات مادة إلى أخرى عند غيابها (ترحيل درجات الدين القديمة إسلامي/مسيحي إلى المفتاح الموحد "religion").</summary>
        public void CopyMarks(string fromKey, string toKey)
        {
            foreach (var pair in _marks.ToList())
                if (pair.Key.Item1 == fromKey && !_marks.ContainsKey((toKey, pair.Key.Item2, pair.Key.Item3)))
                    _marks[(toKey, pair.Key.Item2, pair.Key.Item3)] = pair.Value;
        }
    }

    public sealed class TermScore
    {
        public Mark Coursework;
        /// <summary>أعمال السنة كما تُعرض في الشيت: مجموع ما رُصد فعلاً من المكونات (كمعادلة SUM في صفحات المواد بالإكسل)، للعرض فقط.</summary>
        public Mark CourseworkShown;
        /// <summary>درجة عملى العلوم (تُحسب في المجموع بنصف العام للصفوف 4–6 فقط).</summary>
        public Mark Practical;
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
        /// <summary>الإجراء التربوي المقابل للتقدير.</summary>
        public string Procedure = "";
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
        /// <summary>نسبة الحضور المحسوبة، أو null إن لم يرصد غياب.</summary>
        public decimal? AttendancePercent;
        /// <summary>غائب في جميع المواد الأساسية والدين (BZ في "نتيجة دور ثان").</summary>
        public bool OverallAbsent;
        /// <summary>الإجراء العام من التقدير العام للمجموع.</summary>
        public string GeneralProcedure = "";
        public int Rank;

        public IEnumerable<string> FailedSubjects => Subjects.Where(s => s.Failed).Select(s => s.Subject.Name);
        public IEnumerable<string> MissingSubjects => Subjects.Where(s => !s.Complete).Select(s => s.Subject.Name);

        /// <summary>مواد الدور الثاني للعرض (نص FV في "شيت اخر").</summary>
        public string SecondRoundSubjectsText => string.Join("، ", GradeEngine.SecondRoundSubjects(this).Select(s => s.Name));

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
        public const decimal AttendanceMinimum = 70m;

        public static TermScore Term(Subject subject, ScoreSet scores, int term) => Term(subject, scores, term, true);

        /// <param name="includePractical">عملى العلوم يدخل في نصف العام فقط؛ آخر العام يحسبه من ملف التقييم مباشرة.</param>
        public static TermScore Term(Subject subject, ScoreSet scores, int term, bool includePractical)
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

            // للعرض في الشيت: مجموع المكونات المرصودة فعلاً كما في SUM(F:J) بصفحات المواد
            t.CourseworkShown = parts.All(p => p.IsEmpty) ? direct
                : parts.All(p => p.IsAbsent) ? Mark.Absent
                : parts.Any(p => p.IsNumber) ? Mark.Of(parts.Where(p => p.IsNumber).Sum(p => p.Value))
                : Mark.Of(0);
            t.Practical = scores[subject.Key, term, Components.Practical];

            t.Exam = scores[subject.Key, term, Components.Exam];
            t.Total = Sum(t.Coursework, t.Exam);
            // عملى العلوم في نصف العام (4–6): خانة AE في "شيت نصف" داخلة في SUM(AD:AF)، من 6 درجات.
            // في "شيت اخر" أعمدة العملى بلا معادلات ولا تدخل في المتوسط (يُحسب من ملف التقييم مباشرة).
            if (includePractical && subject.Key == "science" && term == 1)
            {
                var practical = scores[subject.Key, term, Components.Practical];
                t.Total = t.Coursework.IsAbsent && t.Exam.IsAbsent ? Mark.Absent
                    : Mark.Of(t.Coursework.Value + t.Exam.Value + practical.Value);
            }
            t.Complete = !t.Coursework.IsEmpty && !t.Exam.IsEmpty;
            return t;
        }

        private static Mark Sum(Mark a, Mark b) =>
            a.IsAbsent && b.IsAbsent ? Mark.Absent : Mark.Of(a.Value + b.Value);

        /// <summary>نتيجة الفصل الدراسي الأول.</summary>
        public static StudentResult MidYear(int grade, ScoreSet scores) => MidYear(grade, scores, null, "مسلم", null);

        /// <summary>نتيجة الفصل الدراسي الأول لتلميذ بعينه بديانته ومواد صفه الاختيارية ونسبة حضوره.</summary>
        public static StudentResult MidYear(int grade, ScoreSet scores, SchoolInfo school, string religion, decimal? attendancePercent, IReadOnlyList<SubjectConfig> configs = null)
        {
            var result = StudentResultShell(grade, attendancePercent);
            var subjects = Grades.ApplyConfig(Grades.SubjectsFor(grade, school, religion), configs);
            result.TotalMax = subjects.Where(s => s.Counted).Sum(s => s.MaxTotal);
            foreach (var subject in subjects)
            {
                var term = Term(subject, scores, 1);
                var r = new SubjectResult { Subject = subject, First = term, Score = term.Total, Complete = term.Complete };
                if (r.Complete) r.Level = TermLevel(subject, term.Total);
                result.Subjects.Add(r);
            }
            Finish(result, Outcome.Remedial);
            // في "شيت نصف" نسبة الحضور لا تغير النتيجة (M): العمود CP يعتمد على المواد فقط،
            // والحضور أقل من 70% يظهر ملاحظة فقط في CN ("( عدم تحقيق نسبة الحضور )"). لذا لا انتقال هنا؛
            // يظهر التنبيه في الملاحظات والشهادات عبر AttendanceFailed.
            return result;
        }

        private static StudentResult StudentResultShell(int grade, decimal? attendancePercent) => new StudentResult
        {
            TotalMax = Grades.TotalMax(grade),
            AttendancePercent = attendancePercent,
            AttendanceFailed = attendancePercent < AttendanceMinimum
        };

        private static string TermLevel(Subject subject, Mark total)
        {
            if (total.IsAbsent) return Levels.Absent;
            if (subject.Kind == SubjectKind.Core || subject.Kind == SubjectKind.Language)
                return Levels.Of(total.Value, subject.MaxTotal);
            return total.Value < subject.PassMark ? Levels.NotPassed : Levels.Passed;
        }

        /// <summary>نتيجة آخر العام. attendancePercent = null يعني لا يوجد رصد غياب.</summary>
        public static StudentResult Annual(int grade, ScoreSet scores, decimal? attendancePercent) =>
            Annual(grade, scores, null, "مسلم", attendancePercent);

        /// <summary>نتيجة آخر العام لتلميذ بعينه بديانته ومواد صفه الاختيارية ونسبة حضوره (متوسط الترمين).</summary>
        public static StudentResult Annual(int grade, ScoreSet scores, SchoolInfo school, string religion, decimal? attendancePercent, IReadOnlyList<SubjectConfig> configs = null)
        {
            var result = StudentResultShell(grade, attendancePercent);
            var subjects = Grades.ApplyConfig(Grades.SubjectsFor(grade, school, religion), configs);
            result.TotalMax = subjects.Where(s => s.Counted).Sum(s => s.MaxTotal);
            foreach (var subject in subjects)
            {
                var first = Term(subject, scores, 1, false);
                var second = Term(subject, scores, 2, false);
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
            // حارسا التقدير العام في BX بـ"شيت اخر" (4–6): متوسط الدراسات "غ" ⇒ التقدير العام "غ"،
            // وامتحان آخر العام للدراسات "غ" ⇒ التقدير العام "دون المستوى" مهما كان المجموع.
            if (grade >= 4)
            {
                var social = result.Subjects.FirstOrDefault(s => s.Subject.Key == "social");
                if (social != null && social.Complete)
                {
                    if (social.Score.IsAbsent) result.TotalLevel = Levels.Absent;
                    else if (social.Second.Exam.IsAbsent) result.TotalLevel = Levels.Fail;
                    result.GeneralProcedure = result.TotalLevel == "" ? "" : Levels.ProcedureOf(result.TotalLevel, false);
                }
            }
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
            if (r.Second.Exam.Value < subject.MaxTotal * 0.18m) return fail; // بوابة امتحان الترم الثاني: 30% من الامتحان
            if (r.Score.IsAbsent) return Levels.Absent;
            if (subject.Kind == SubjectKind.Religion)
                return r.Score.Value < subject.PassMark ? Levels.NotPassed : Levels.Passed;
            return Levels.Of(r.Score.Value, subject.MaxTotal);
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
            foreach (var s in result.Subjects)
                if (s.Level != "")
                    s.Procedure = Levels.ProcedureOf(s.Level, s.Subject.Kind == SubjectKind.Religion || s.Subject.Kind == SubjectKind.Activity);
            result.GeneralProcedure = result.TotalLevel == "" ? "" : Levels.ProcedureOf(result.TotalLevel, false);
            var coreAndReligion = result.Subjects.Where(s => s.Subject.Counted || s.Subject.Kind == SubjectKind.Religion).ToList();
            result.OverallAbsent = coreAndReligion.Count > 0 && coreAndReligion.All(s => s.Complete && s.Score.IsAbsent);
        }

        /// <summary>
        /// ترتيب مثل RANK في الشيتات: على كل من له مجموع رقمي (ناجحاً كان أم لا)، والمتساوون لهم نفس الترتيب.
        /// </summary>
        public static void Rank(IEnumerable<StudentResult> results)
        {
            var list = results.Where(r => r.Total.IsNumber).ToList();
            foreach (var r in list) r.Rank = 1 + list.Count(o => o.Total.Value > r.Total.Value);
        }

        /// <summary>
        /// مواد الدور الثاني كما في FW–GK: كل مادة راسب فيها، وإن كان سبب الدور الثاني الحضور فقط
        /// فكل المواد عدا الأنشطة (لأن شروط الحضور غير موجودة في خانات الأنشطة).
        /// </summary>
        public static IReadOnlyList<Subject> SecondRoundSubjects(StudentResult annual)
        {
            if (annual.Outcome != Outcome.SecondRound) return new List<Subject>();
            return annual.Subjects
                .Where(s => s.Failed || (annual.AttendanceFailed && s.Subject.Kind != SubjectKind.Activity))
                .Select(s => s.Subject).ToList();
        }

        private static string StatusKey(string status) => (status ?? "").Trim().TrimEnd('*');

        /// <summary>
        /// قرار ما بعد الدور الثاني (BK في "نتيجة دور ثان" وBI للنجاح/الرسوب).
        /// يرجع "غير مكتمل" إن نقصت درجة دور ثانٍ مطلوبة.
        /// </summary>
        public static string SecondRound(StudentResult annual, ScoreSet scores, int grade, string status)
        {
            if (annual.Outcome != Outcome.SecondRound) return "";
            var key = StatusKey(status);
            if (annual.OverallAbsent)
            {
                if (key == "منقطع") return "موقوف قيده";
                if (key == "منقول") return "راسب وباق للإعادة";
                return grade == 6 ? "يحول إلى مهني" : "ناجح بحكم القانون";
            }
            var failed = false;
            foreach (var subject in SecondRoundSubjects(annual))
            {
                var m = scores[subject.Key, 3, Components.Total];
                if (m.IsEmpty) return "غير مكتمل";
                if (m.IsAbsent || m.Value < subject.PassMark) failed = true;
            }
            if (!failed) return "ناجح";
            if (key == "منقول") return "راسب وباق للإعادة";
            return grade == 6 ? "يحول إلى مهني" : "ناجح بحكم القانون";
        }

        /// <summary>القرار النهائي الكامل كما في BK، بصيغة "ناجح و منقول للصف التالي" عند النجاح في الدور الثاني.</summary>
        public static string FinalDecision(StudentResult annual, ScoreSet scores, int grade, string status)
        {
            var decision = SecondRound(annual, scores, grade, status);
            if (decision != "ناجح") return decision;
            return "ناجح و منقول للصف " + NextGradeName(grade);
        }

        /// <summary>اسم الصف التالي كما في البيانات Z3 (والأول الإعدادي بعد السادس).</summary>
        public static string NextGradeName(int grade)
        {
            var names = new[] { "الأول", "الثاني الابتدائي", "الثالث الابتدائي", "الرابع الابتدائي", "الخامس الابتدائي", "السادس الابتدائي", "الأول الإعدادي" };
            return names[grade];
        }
    }
}
