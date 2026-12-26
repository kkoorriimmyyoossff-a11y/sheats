using System;
using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>مخطّط توزيع الملاحظين على اللجان: ملاحظان لكل لجنة بخلط عشوائي جديد في كل مرة.</summary>
    public static class ObserverPlanner
    {
        /// <summary>
        /// يخلط أسماء الملاحظين ويوزّع اثنين على كل لجنة بالترتيب. عند النقص تملأ اللجان الأولى باثنين،
        /// وتكون اللجنة الناقصة الأخيرة بملاحظ واحد وحده (أو بلا ملاحظ إن نفد الكل) لحين حل الموضوع بين المعلمين.
        /// </summary>
        public static Dictionary<int, string[]> Distribute(IReadOnlyList<string> observers, int committees, int seed = -1)
        {
            var result = new Dictionary<int, string[]>();
            if (committees < 1) return result;
            var names = (observers ?? new List<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
            var rng = seed >= 0 ? new Random(seed) : new Random();
            for (var i = names.Count - 1; i > 0; i--)
            {
                var j = rng.Next(i + 1);
                var tmp = names[i]; names[i] = names[j]; names[j] = tmp;
            }
            for (var c = 1; c <= committees; c++)
            {
                var pair = new List<string>();
                for (var k = 0; k < 2; k++)
                {
                    var idx = (c - 1) * 2 + k;
                    if (idx < names.Count) pair.Add(names[idx]);
                }
                result[c] = pair.ToArray();
            }
            return result;
        }

        /// <summary>أرقام اللجان الناقصة (أقل من ملاحظين اثنين).</summary>
        public static List<int> ShortCommittees(IReadOnlyDictionary<int, string[]> assignment) =>
            (assignment ?? new Dictionary<int, string[]>())
                .Where(kv => kv.Value == null || kv.Value.Length < 2)
                .Select(kv => kv.Key).OrderBy(x => x).ToList();
    }
}
