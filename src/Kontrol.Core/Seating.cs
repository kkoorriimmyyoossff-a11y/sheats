using System;
using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>
    /// خطة توزيع صف واحد على لجانه: عدد تلاميذ الصف، وعدد التلاميذ في كل لجنة،
    /// والسعة المتاحة (أدراج) مقابل المطلوب. كل صف مستقل في إعداداته، والتلميذ يجلس على
    /// درج واحد مع زميله من الصف المتزاوج.
    /// </summary>
    public sealed class SeatingPlan
    {
        public int Grade { get; set; }
        public int SeatStart { get; set; }
        public int Students { get; set; }
        public int Committees { get; set; }
        /// <summary>عدد تلاميذ كل لجنة بالترتيب (لجنة 1 ← لجنة ن).</summary>
        public int[] PerCommittee { get; set; } = new int[0];
        /// <summary>إجمالي الأدراج المطلوبة للصف (درج لكل تلميذ — نصف الدرج الثاني للصف المتزاوج).</summary>
        public int NeededDesks { get; set; }
        /// <summary>السعة الكلية لدرجات اللجان (مجموع أدراج كل اللجان).</summary>
        public int Capacity { get; set; }
        public List<string> Problems { get; } = new List<string>();
        public bool Fits => Problems.Count == 0;
        public int SeatFrom => SeatStart;
        public int SeatTo => Students == 0 ? SeatStart : SeatStart + Students - 1;
    }

    /// <summary>حسابات التوزيع المشتركة.</summary>
    public static class SeatingMath
    {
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
