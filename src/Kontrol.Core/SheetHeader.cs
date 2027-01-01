using System;
using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>
    /// خانة واحدة في ترويسة الشيت (الصفوف العلوية فوق صفوف التلاميذ).
    /// الترويسة تُبنى مرة واحدة في الكور وتُستهلك كما هي في المطبوع (PDF) وفي شاشة البرنامج،
    /// فلا يمكن أن يختلف شكل الاثنين: نفس الدمج، نفس الألوان، نفس المسميات، ونفس ما يُكتب رأسياً.
    /// </summary>
    public sealed class SheetHeaderCell
    {
        /// <summary>صف البداية داخل الترويسة (٠ = الشريط … ٥ = النهاية الصغرى).</summary>
        public int Row;
        /// <summary>عدد الصفوف التي تمتد إليها الخانة.</summary>
        public int RowSpan = 1;
        /// <summary>رقم العمود الأول في الشيت (٠ = «م»).</summary>
        public int Col;
        /// <summary>عدد الأعمدة التي تمتد إليها الخانة (دمج أفقي).</summary>
        public int ColSpan = 1;
        /// <summary>نص الخانة كاملاً — لا يُفكّك إلى حروف أبداً.</summary>
        public string Text = "";
        /// <summary>لون الخلفية (‎#RRGGBB).</summary>
        public string Background = "#FFFFFF";
        /// <summary>أول عمود في مادة: فاصل سميك واضح على يمين الخانة.</summary>
        public bool Strong;
        /// <summary>الخانة تُكتب رأسياً (دوران ٩٠° من أعلى لأسفل) لتوفير عرض الشيت.</summary>
        public bool Slant;
        /// <summary>الصف الذي فيه نص الخانة (٠–٥) — يحدد اللون ومحاذاة النص.</summary>
        public int FillRow = -1;
        /// <summary>نص الشريط الداكن يُكتب أبيض.</summary>
        public bool WhiteText;

        public int RowEnd => Row + RowSpan - 1;
        public int ColEnd => Col + ColSpan - 1;
    }

    /// <summary>
    /// باني ترويسة الشيت: يحوّل أعمدة الشيت (<see cref="SheetColumn"/>) إلى خانات ترويسة مدموجة وملوّنة،
    /// بنفس المنطق الذي كان مكتوباً داخل مولّد الـPDF — لكنه الآن مصدر واحد يقرأه الـPDF والشاشة معاً.
    /// </summary>
    public static class SheetHeader
    {
        /// <summary>
        /// عدد صفوف الترويسة الستة كما في ملف الإكسل: الشريط ← المادة ← الفصل ← نوع الدرجة ← النهاية العظمى ← الصغرى.
        /// </summary>
        public const int Rows = 6;
        /// <summary>صفوف الشريط والمادة والفصل ونوع الدرجة والنهايتين داخل الخانات.</summary>
        public const int BandRow = 0, SubjectRow = 1, TermRow = 2, TitleRow = 3, MaxRow = 4, MinRow = 5;

        /// <summary>لون الشريط الداكن (نفس Primary في المطبوع).</summary>
        public const string BandColor = "#0F4C5C";
        /// <summary>لون صفوف الفصل ونوع الدرجة.</summary>
        public const string SoftColor = "#DDECF2";
        /// <summary>ألوان المواد بالتبادل ليتميّز كل عمود مادة عن مجاورتها.</summary>
        public static readonly string[] Palette =
        {
            "#DCEEF2", "#FAF0DC", "#E3F0E3", "#F3E7F5", "#FBE9E9", "#E4EAF7", "#FFF3E0", "#E6F2F0"
        };

        /// <summary>
        /// حجم خط المسميات الرأسية: أصغر من خط البيانات حتى لا تأكل الترويسة ارتفاع الورقة
        /// (الطول الرأسي للنص = طوله الأفقي، فكل نقطة في الخط تطول الخانة).
        /// </summary>
        public static float LabelSize(float bodyFont) => Math.Max(6.5f, Math.Min(9f, bodyFont * 0.8f));

        /// <summary>كل أسطر رأس العمود الستة كما تُطبع (الفاضي محجوز مكانه).</summary>
        public static string[] RowsOf(SheetColumn c) => new[]
        {
            c.Band ?? "",
            c.Subject ?? "",
            c.Term ?? "",
            c.Title ?? "",
            c.Max ?? "",
            c.Min ?? ""
        };

        /// <summary>
        /// بناء ترويسة الشيت كاملة: كل خانة بصفها ودمجها ونصها ولونها.
        /// الدمج الرأسي يلتحم بالخانة الفاضية التي تحته في نفس العمود، والدمج الأفقي يضم الأعمدة المتجاورة
        /// التي لها نفس النص ونفس الامتداد (اسم المادة فوق كل أعمدتها، والشريط فوق كل مواد الشريط).
        /// </summary>
        public static List<SheetHeaderCell> Build(IReadOnlyList<SheetColumn> cols)
        {
            var cells = new List<SheetHeaderCell>();
            if (cols == null || cols.Count == 0) return cells;

            var texts = cols.Select(RowsOf).ToList();

            // رقم المادة لكل عمود (لتلوين أعمدة المادة نفسها بلون واحد)
            var subjectIdx = new int[cols.Count];
            var current = "";
            var index = -1;
            for (var i = 0; i < cols.Count; i++)
            {
                var subject = texts[i][SubjectRow];
                if (subject != "" && subject != current) { current = subject; index++; }
                subjectIdx[i] = Math.Max(index, 0);
            }

            // أول عمود في كل مادة (والأعمدة العامة) له فاصل سميك واضح
            var strong = new bool[cols.Count];
            var previous = "";
            for (var i = 0; i < cols.Count; i++)
            {
                var subject = texts[i][SubjectRow];
                if (subject != "" && subject != previous) { strong[i] = true; previous = subject; }
                var title = texts[i][TitleRow];
                if (title == "مجموع المواد الأساسية" || title == "النتيجة النهائية") strong[i] = true;
            }

            // مقاطع كل عمود: (صف البداية، الصف المليان، الطول، النص)
            var segments = new List<List<(int Start, int Filled, int Len, string Text)>>();
            foreach (var column in texts)
            {
                var filled = Enumerable.Range(0, Rows).Where(r => column[r] != "").ToList();
                var list = new List<(int, int, int, string)>();
                if (filled.Count == 0) list.Add((0, 0, Rows, ""));
                else
                    for (var k = 0; k < filled.Count; k++)
                    {
                        var start = k == 0 ? 0 : filled[k];
                        var end = k + 1 < filled.Count ? filled[k + 1] - 1 : Rows - 1;
                        list.Add((start, filled[k], end - start + 1, column[filled[k]]));
                    }
                segments.Add(list);
            }

            for (var row = 0; row < Rows; row++)
            {
                var i = 0;
                while (i < cols.Count)
                {
                    var segment = segments[i].FirstOrDefault(s => s.Start == row);
                    if (segment.Len == 0) { i++; continue; }   // عمود مشغول بخانة ممتدة من أعلى
                    var startRow = segment.Start;
                    var filledRow = segment.Filled;
                    var length = segment.Len;
                    var text = segment.Text ?? "";

                    var span = 1;
                    if (text != "")
                        while (i + span < cols.Count)
                        {
                            var next = segments[i + span].FirstOrDefault(s => s.Start == row);
                            // نفس النص ونفس الامتداد، وداخل نفس المادة ونفس الفصل:
                            // فلا تُدمج «١٠٠» بتاعة الفصل الأول مع «١٠٠» بتاعة الفصل الثاني في خانة واحدة
                            // اسم المادة يُدمج فوق كل فصوله وخاناته مرة واحدة (لا يتكرر فوق كل فصل)،
                            // أما صفوف النهايات فتبقى محكومة بشرط الفصل حتى لا تُدمج «١٠٠» بين الفصلين
                            var sameGroup = filledRow == BandRow || filledRow == SubjectRow
                                || (texts[i + span][SubjectRow] == texts[i][SubjectRow]
                                    && texts[i + span][TermRow] == texts[i][TermRow]);
                            if (next.Text == text && next.Len == length && next.Filled == filledRow && sameGroup) span++;
                            else break;
                        }

                    var cell = new SheetHeaderCell
                    {
                        Row = startRow,
                        RowSpan = length,
                        Col = i,
                        ColSpan = span,
                        Text = text,
                        FillRow = filledRow,
                        Strong = strong[i],
                        Background = Color(filledRow, length, subjectIdx[i]),
                        WhiteText = filledRow == BandRow && length == 1,
                        Slant = (filledRow == TermRow || filledRow == TitleRow) && cols[i].Slant && text != ""
                    };
                    cells.Add(cell);
                    i += span;
                }
            }
            return cells;
        }

        /// <summary>لون الخلفية كما في المطبوع: الشريط داكن، أعمدة المادة بلونها، صفوف الدرجات فاتحة، النهايات بيضاء.</summary>
        private static string Color(int filledRow, int length, int subjectIdx) => filledRow switch
        {
            0 when length == 1 => BandColor,
            0 => Palette[subjectIdx % Palette.Length],
            1 => Palette[subjectIdx % Palette.Length],
            2 => SoftColor,
            3 => SoftColor,
            _ => "#FFFFFF"
        };

        /// <summary>طول النص بالوحدة em (بنفس جدول عروض حروف خط Tajawal-Bold المستخدم في الشيت).</summary>
        public static float EmLength(string text) => SheetLayout.EmWidth(text ?? "");

        /// <summary>
        /// ارتفاع كل صف من صفوف الترويسة (بالنقاط) بحيث يتّسع أطول نص رأسي فيه كاملاً بلا قص ولا تفكيك.
        /// الطول الرأسي للنص المدوّر = طوله الأفقي، فيُحجز له بنفس المقدار.
        /// </summary>
        public static float[] Heights(IReadOnlyList<SheetHeaderCell> cells, float labelSize)
        {
            var minimum = new[] { 15f, 18f, 16f, 20f, 12f, 12f };
            var heights = new float[Rows];
            for (var r = 0; r < Rows; r++) heights[r] = minimum[r];

            foreach (var cell in cells.OrderBy(c => c.RowSpan))
            {
                var need = Needed(cell, labelSize);
                var have = 0f;
                for (var r = cell.Row; r <= Math.Min(cell.RowEnd, Rows - 1); r++) have += heights[r];
                if (need <= have) continue;
                var extra = (need - have) / cell.RowSpan;
                for (var r = cell.Row; r <= Math.Min(cell.RowEnd, Rows - 1); r++) heights[r] += extra;
            }
            return heights;
        }

        /// <summary>ارتفاع الترويسة كله (نقاط) — يُخصم من المساحة المتاحة لصفوف التلاميذ.</summary>
        public static float TotalHeight(IReadOnlyList<SheetHeaderCell> cells, float labelSize) =>
            Heights(cells, labelSize).Sum();

        /// <summary>الارتفاع اللازم لخانة واحدة: النص الرأسي يحتاج طوله الأفقي، والأفقي يكفيه سطر أو سطران.</summary>
        public static float Needed(SheetHeaderCell cell, float labelSize)
        {
            if (cell.Text == "") return 0f;
            // +٢.٤ هامش الخانة (Padding 1.2 من كل جانب) + هامش أمان ٨٪ حتى لا يُقص أي مسمّى
            if (cell.Slant) return EmLength(cell.Text) * labelSize * 1.12f + 6.4f;
            // النص الأفقي: كلماته تلتف داخل عرض العمود، فيُحجز سطر لكل كلمة طويلة (بحد أقصى سطرين)
            var lines = Math.Min(2, Math.Max(1, cell.Text.Split(' ').Length > 2 ? 2 : 1));
            return lines * labelSize * 1.45f + 4f;
        }
    }
}
