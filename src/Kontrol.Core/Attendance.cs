using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>
    /// نسبة الحضور تُحتسب من درجة «المواظبة والسلوك» في رصد كل مادة (٥ درجات ⇒ كل درجة ٢٠٪).
    /// لا توجد أيام غياب ولا عدد أيام دراسة: التاب «نسبة الحضور» في شاشة الرصد تعرض النسبة تلقائياً،
    /// والشيتات تقرأ نفس القيمة. المواظبة لازم تُحسب في كل المواد؛ أي مادة غير مرصودة تُحسب صفراً
    /// (فالرصد الناقص يظهر فوراً في النسبة ولا يُخفى باستبعاد المادة).
    /// </summary>
    public static class Attendance
    {
        /// <summary>مفتاح درجة المواظبة داخل أجزاء أعمال السنة.</summary>
        public const string Behavior = "behavior";

        /// <summary>المواد التي لها درجة مواظبة (كل المواد الممتحنة؛ الأنشطة درجة واحدة فقط).</summary>
        public static List<Subject> Subjects(int grade, SchoolInfo school, IReadOnlyList<SubjectConfig> configs) =>
            Grades.DisplaySubjects(grade, school, configs).Where(s => s.HasExam).ToList();

        /// <summary>عدد المواد التي رُصدت فيها المواظبة فعلاً (لعداد إتمام الرصد في التاب).</summary>
        public static int Recorded(ScoreSet set, int term, IReadOnlyList<Subject> subjects) =>
            subjects.Count(s => !set[s.Key, term, Behavior].IsEmpty);

        /// <summary>
        /// نسبة ترم واحد = متوسط (درجة المواظبة ÷ نهايتها العظمى) في كل المواد × ١٠٠.
        /// «غ» والخانة الفاضية تُحسب صفراً، ولا تُستبعد المادة من المتوسط.
        /// ترجع null لو لم تُرصد أي مواظبة أصلاً (لا يوجد رصد حضور بعد).
        /// </summary>
        public static decimal? Percent(ScoreSet set, int term, IReadOnlyList<Subject> subjects)
        {
            if (subjects == null || subjects.Count == 0) return null;
            var recorded = 0;
            var total = 0m;
            foreach (var subject in subjects)
            {
                var mark = set[subject.Key, term, Behavior];
                if (!mark.IsEmpty) recorded++;
                var max = Components.Max(subject, term, Behavior);
                if (max > 0) total += (mark.IsNumber ? mark.Value : 0m) / max;
            }
            return recorded == 0 ? (decimal?)null : total * 100m / subjects.Count;
        }

        /// <summary>نسبة آخر العام (الفصل الأول والثاني معاً) = متوسط نسبتي الترمين المرصودتين.</summary>
        public static decimal? Overall(decimal? first, decimal? second) =>
            first.HasValue && second.HasValue ? (first.Value + second.Value) / 2m : first ?? second;

        /// <summary>نص النسبة كما يظهر في التاب والشيت: «٨٠٪»، وفارغ لو لم تُرصد المواظبة.</summary>
        public static string Text(decimal? value) =>
            value.HasValue ? value.Value.ToString("0.#", CultureInfo.InvariantCulture) + "٪" : "";
    }
}
