using System;
using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>
    /// خطة توزيع جلسة واحدة: الصفوف التي تمتحن في هذه الجلسة، وعدد تلاميذها،
    /// وعدد الأدراج المطلوب في اللجنة الأكبر، وأقل عدد أدراج متاح بين اللجان.
    /// </summary>
    public sealed class SeatingSession
    {
        public int Session { get; set; }
        public int[] GradeNumbers { get; set; } = new int[0];
        public int Students { get; set; }
        /// <summary>أقصى عدد أدراج مطلوب في لجنة واحدة داخل هذه الجلسة.</summary>
        public int NeededDesks { get; set; }
        /// <summary>أقل عدد أدراج متاح بين اللجان (المُدخل في الشاشة).</summary>
        public int ShortestCommittee { get; set; }
        /// <summary>عدد تلاميذ كل لجنة في هذه الجلسة بالترتيب (لجنة 1 ← لجنة ن).</summary>
        public int[] PerCommittee { get; set; } = new int[0];
        public List<string> Problems { get; } = new List<string>();

        public string GradesText => string.Join(" + ", GradeNumbers.Select(SeatingMath.GradeName));
    }

    /// <summary>خطة توزيع اللجان كاملة: كل جلسة على حدة (اللجان نفسها تُستخدم في كل الجلسات).</summary>
    public sealed class SeatingPlan
    {
        public int Committees { get; set; }
        public List<SeatingSession> Sessions { get; } = new List<SeatingSession>();
        public List<string> Problems { get; } = new List<string>();
        public bool Fits => Problems.Count == 0;
        public int TotalStudents => Sessions.Sum(s => s.Students);
    }

    /// <summary>حسابات التوزيع المشتركة: القسمة بالتساوي وصياغة الجلسات.</summary>
    public static class SeatingMath
    {
        public static readonly string[] SessionWords =
            { "الجلسة الأولى", "الجلسة الثانية", "الجلسة الثالثة", "الجلسة الرابعة", "الجلسة الخامسة", "الجلسة السادسة" };

        public static string SessionWord(int session) =>
            SessionWords[Math.Min(Math.Max(session, 1), SessionWords.Length) - 1];

        public static string GradeName(int grade) => Kontrol.Core.Grades.Name(grade);

        /// <summary>قسمة عدد على لجان بالتساوي: الباقي يُوزَّع على اللجان الأولى لجنة واحدة لكل واحدة.</summary>
        public static int[] EvenSplit(int total, int committees)
        {
            var counts = new int[committees];
            if (committees <= 0) return counts;
            var baseCount = total / committees;
            var rest = total % committees;
            for (var i = 0; i < committees; i++) counts[i] = baseCount + (i < rest ? 1 : 0);
            return counts;
        }
    }
}
