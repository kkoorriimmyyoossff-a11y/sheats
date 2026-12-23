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
        public Subject(string key, string name, SubjectKind kind) { Key = key; Name = name; Kind = kind; }
        public string Key { get; }
        public string Name { get; }
        public SubjectKind Kind { get; }
        public bool Counted => Kind == SubjectKind.Core;
        public bool HasExam => Kind != SubjectKind.Activity;
        public decimal PassMark => Kind == SubjectKind.Religion ? 70m : 50m;
        public override string ToString() => Name;
    }

    public static class Grades
    {
        public static readonly string[] Names =
        {
            "الصف الأول الابتدائي", "الصف الثاني الابتدائي", "الصف الثالث الابتدائي",
            "الصف الرابع الابتدائي", "الصف الخامس الابتدائي", "الصف السادس الابتدائي"
        };

        public static string Name(int grade) => Names[grade - 1];

        /// <summary>المواد كما في شيتات كل صف.</summary>
        public static IReadOnlyList<Subject> Subjects(int grade) => grade <= 3 ? Lower : Upper;

        public static Subject Find(int grade, string key) => Subjects(grade).First(s => s.Key == key);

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
            if (term == 3 || !subject.HasExam) return 100m;
            if (component == Exam) return 60m;
            if (component == Total) return 40m;
            return Coursework.First(c => c.Key == component).Max;
        }
    }
}
