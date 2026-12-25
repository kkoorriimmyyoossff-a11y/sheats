using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    public enum SubjectKind
    {
        Core,      // تضاف للمجموع: أعمال سنة 40 + امتحان 60، النجاح من 50
        Language,  // مثل ICT: نفس التقسيم ولا تضاف للمجموع
        Religion,  // لا تضاف للمجموع، النجاح من 70
        Activity   // درجة واحدة من 100 لكل ترم، النجاح من 50
    }

    public sealed class Subject
    {
        public Subject(string key, string name, SubjectKind kind, decimal maxTotal = 100m) { Key = key; Name = name; Kind = kind; MaxTotal = maxTotal; }
        public string Key { get; }
        public string Name { get; }
        public SubjectKind Kind { get; }
        /// <summary>النهاية العظمى القابلة للتعديل من الإعدادات لكل صف (الافتراضي 100).</summary>
        public decimal MaxTotal { get; }
        public Subject WithMax(decimal maxTotal) => new Subject(Key, Name, Kind, maxTotal);
        public bool Counted => Kind == SubjectKind.Core;
        public bool HasExam => Kind != SubjectKind.Activity;
        public decimal PassMark => Kind == SubjectKind.Religion ? MaxTotal * 0.7m : MaxTotal * 0.5m;
        public override string ToString() => Name;
    }

    /// <summary>إعدادات مادة لكل صف: الظهور في الرصد والشيت والنهاية العظمى.</summary>
    public sealed class SubjectConfig
    {
        public string Key;
        public bool ShowEntry = true;
        public bool ShowSheet = true;
        public decimal MaxTotal = 100m;
    }

    /// <summary>خانة واحدة في جدول الامتحانات: مادة صفٍّ ما في تاريخ ووقت معينين.</summary>
    public sealed class ExamSlot
    {
        public int Grade;
        public string SubjectKey = "";
        public string Date = "";    // yyyy-MM-dd
        public string Session = ""; // نص الوقت كما أدخله المستخدم (مثل «9:00»)
        public string SessionKey => Date + "|" + Session;
    }

    public static class Grades
    {
        public static readonly string[] Names =
        {
            "الصف الأول الابتدائي", "الصف الثاني الابتدائي", "الصف الثالث الابتدائي",
            "الصف الرابع الابتدائي", "الصف الخامس الابتدائي", "الصف السادس الابتدائي"
        };

        public static string Name(int grade) => Names[grade - 1];

        /// <summary>المواد كما في شيتات كل صف (التربية الدينية مادة واحدة للجميع).</summary>
        public static IReadOnlyList<Subject> Subjects(int grade) => grade <= 3 ? Lower : Upper;

        public static Subject Find(int grade, string key) => Find(grade, key, null);

        public static Subject Find(int grade, string key, SchoolInfo school)
        {
            // ملفات رصد قديمة بمفتاحي الدين المفصولين تُقرأ على المادة الموحدة
            if (key == "religion-islam" || key == "religion-christian") key = "religion";
            return SubjectsFor(grade, school, null).First(s => s.Key == key);
        }

        /// <summary>
        /// مواد الصف: التربية الدينية مادة واحدة («religion») لكل التلاميذ، بالإضافة إلى
        /// المادتين الاختياريتين (المستوى الأول والثاني) إن سماهما المدرسة في الإعدادات.
        /// بارامتر religion باقٍ لتوافق مواضع الاستدعاء ولا يؤثر في قائمة المواد بعد الآن.
        /// </summary>
        public static List<Subject> SubjectsFor(int grade, SchoolInfo school, string religion)
        {
            var result = Subjects(grade).ToList();
            if (school != null)
            {
                if (!string.IsNullOrWhiteSpace(school.Optional1Name))
                    result.Add(new Subject("level1", school.Optional1Name.Trim(), SubjectKind.Language));
                if (!string.IsNullOrWhiteSpace(school.Optional2Name))
                    result.Add(new Subject("level2", school.Optional2Name.Trim(), SubjectKind.Language));
            }
            return result;
        }

        /// <summary>تطبيق إعدادات المواد: حذف المخفي من الرصد، ونسخ المعدّلة النهايةَ العظمى.</summary>
        public static List<Subject> ApplyConfig(IEnumerable<Subject> subjects, IReadOnlyList<SubjectConfig> configs)
        {
            var list = subjects.ToList();
            if (configs == null || configs.Count == 0) return list;
            var byKey = configs.ToDictionary(c => c.Key);
            var result = new List<Subject>();
            foreach (var s in list)
            {
                if (!byKey.TryGetValue(s.Key, out var cfg)) { result.Add(s); continue; }
                if (!cfg.ShowEntry) continue;
                result.Add(cfg.MaxTotal != s.MaxTotal ? s.WithMax(cfg.MaxTotal) : s);
            }
            return result;
        }

        /// <summary>
        /// قائمة عرض موحدة للشيتات والجداول والرصد: التربية الدينية مادة واحدة للجميع،
        /// والمواد الاختيارية إن سماها المدرسة.
        /// </summary>
        public static List<Subject> DisplaySubjects(int grade, SchoolInfo school) => DisplaySubjects(grade, school, null);

        /// <summary>قائمة العرض مع إعدادات المواد؛ forSheet يحذف أيضاً مواد الشيت المخفية (لا يؤثر في الحساب).</summary>
        public static List<Subject> DisplaySubjects(int grade, SchoolInfo school, IReadOnlyList<SubjectConfig> configs, bool forSheet = false)
        {
            var result = ApplyConfig(SubjectsFor(grade, school, null), configs);
            if (forSheet && configs != null)
            {
                var hidden = new HashSet<string>(configs.Where(c => !c.ShowSheet).Select(c => c.Key));
                result.RemoveAll(s => hidden.Contains(s.Key));
            }
            return result;
        }

        /// <summary>نتيجة مادة عرض معينة لتلميذ (الدين من مادته الفعلية).</summary>
        public static SubjectResult FindResult(StudentResult result, Subject display)
        {
            var found = result.Subjects.FirstOrDefault(s => s.Subject.Key == display.Key);
            if (found == null && display.Kind == SubjectKind.Religion)
                found = result.Subjects.FirstOrDefault(s => s.Subject.Kind == SubjectKind.Religion);
            return found;
        }

        public static bool IsChristian(string religion) =>
            (religion ?? "").IndexOf("مسيح", System.StringComparison.Ordinal) >= 0 ||
            (religion ?? "").IndexOf("نصران", System.StringComparison.Ordinal) >= 0;

        public static decimal TotalMax(int grade) => Subjects(grade).Count(s => s.Counted) * 100m;

        private static readonly Subject Arabic = new Subject("arabic", "اللغة العربية", SubjectKind.Core);
        private static readonly Subject Math = new Subject("math", "الرياضيات", SubjectKind.Core);
        private static readonly Subject English = new Subject("english", "اللغة الإنجليزية", SubjectKind.Core);
        private static readonly Subject Religion = new Subject("religion", "التربية الدينية", SubjectKind.Religion);
        private static readonly Subject Pe = new Subject("pe", "التربية البدنية", SubjectKind.Activity);

        private static readonly Subject[] Lower =
        {
            Arabic, Math, English, Religion, Pe,
            new Subject("tokkatsu", "توكاتسو", SubjectKind.Activity)
        };

        private static readonly Subject[] Upper =
        {
            Arabic, Math, English,
            new Subject("science", "العلوم", SubjectKind.Core),
            new Subject("social", "الدراسات الاجتماعية", SubjectKind.Core),
            new Subject("ict", "تكنولوجيا المعلومات ICT", SubjectKind.Language),
            Religion,
            new Subject("art", "التربية الفنية", SubjectKind.Activity),
            Pe,
            new Subject("fields", "المجالات", SubjectKind.Activity),
            new Subject("music", "التربية الموسيقية", SubjectKind.Activity)
        };
    }

    public static class Components
    {
        public const string Total = "total";
        public const string Exam = "exam";
        /// <summary>درجة عملى العلوم بنصف العام (4–6) من 6، كما في خانة AE بـ"شيت نصف".</summary>
        public const string Practical = "practical";

        public static readonly (string Key, string Name, decimal Max)[] Coursework =
        {
            ("hw", "كراسة الواجب", 5m),
            ("cw", "كراسة الحصة", 5m),
            ("weekly", "التقييم الأسبوعي", 10m),
            ("monthly", "التقييم الشهري", 15m),
            ("behavior", "المواظبة والسلوك", 5m)
        };

        /// <summary>النهاية العظمى لخانة رصد. term = 3 تعني الدور الثاني.</summary>
        public static decimal Max(Subject subject, int term, string component)
        {
            if (component == Practical) return subject.Key == "science" && term == 1 ? 6m : 0m;
            if (term == 3 || !subject.HasExam) return subject.MaxTotal;
            var scale = subject.MaxTotal / 100m;
            if (component == Exam) return 60m * scale;
            if (component == Total) return 40m * scale;
            return Coursework.First(c => c.Key == component).Max * scale;
        }
    }
}
