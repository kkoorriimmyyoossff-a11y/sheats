using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>
    /// عمود واحد في شيت النتائج. التعريف الواحد ده هو المصدر الوحيد لأعمدة الشيت:
    /// يستخدمه ملف الـPDF وشاشة الشيت معاً بنفس الترتيب ونفس العناوين ونفس النهايات العظمى والصغرى،
    /// فلا يمكن أن يختلف شكل المطبوع عن الشكل المعروض على الشاشة.
    /// </summary>
    public sealed class SheetColumn
    {
        /// <summary>مفتاح فريد للعمود (يُستخدم اسم عمود في جدول الشاشة).</summary>
        public string Key = "";
        /// <summary>الشريط العلوي: «مواد مضافة للمجموع» أو «مواد و أنشطة غير مضافة للمجموع».</summary>
        public string Band = "";
        /// <summary>اسم المادة (فاضي في الأعمدة المفردة: البيانات، المجموع، نسبة الحضور).</summary>
        public string Subject = "";
        /// <summary>اسم الفصل/السطر في شيت آخر العام: «الفصل الأول»، «الفصل الثاني»، «مجموع الفصلين»… (فاضي في شيت نصف العام).</summary>
        public string Term = "";
        /// <summary>العنوان الفرعي: ملف التقييم / امتحان / المجموع / التقدير / الإجراء / الدرجة.</summary>
        public string Title = "";
        /// <summary>النهاية العظمى كما تُطبع في رأس العمود.</summary>
        public string Max = "";
        /// <summary>النهاية الصغرى كما تُطبع في رأس العمود.</summary>
        public string Min = "";
        /// <summary>مسمّى العمود يُكتب رأسياً (دوران ٩٠° من أعلى لأسفل) في المطبوع والشاشة — يوفّر عرض الشيت.</summary>
        public bool Slant;
        /// <summary>قيم العمود نص طويل (النتيجة/التقدير/الإجراء) تُطبع بخط صغير جداً فلا تكبّر الصف ولا تلتف.</summary>
        public bool TinyValues;
        /// <summary>تُطوَّق درجة العمود بدائرة إذا رسب التلميذ في المادة (لبيان السقوط بنظرة واحدة).</summary>
        public Func<ResultRow, bool> Alarm;
        /// <summary>عرض العمود بالسنتيمتر كما في ملف الإكسل.</summary>
        public float Width;
        /// <summary>قيمة الخلية: (صف النتيجة، الرقم التسلسلي للتلميذ).</summary>
        public Func<ResultRow, int, string> Value;

        /// <summary>كل أسطر رأس العمود مجمّعة (العنوان ثم النهاية العظمى ثم الصغرى) كما تُطبع.</summary>
        public string SubText => string.Join("\n", new[] { Title, Max, Min }.Where(x => !string.IsNullOrEmpty(x)));


    }

    /// <summary>
    /// تعريفات أعمدة الشيتات الثلاثة (نصف العام/آخر العام/الدور الثاني) بالأعمدة والنهايات
    /// المطابقة لملفات الإكسل، مع الأخذ في الاعتبار ترتيب المواد المعتمد في البرنامج:
    /// المواد الأساسية ← مجموع المواد الأساسية ← التربية الدينية ← باقي المواد غير المضافة ← مواد المستوى.
    /// </summary>
    public static class SheetLayout
    {
        /// <summary>مقاس ورقة شيت نصف العام: عرض ١٢٠ سم وارتفاع ٦٠ سم، و٣٠ اسماً في الصفحة.</summary>
        public const float MidPageWidthCm = 120f;
        public const float MidPageHeightCm = 60f;
        /// <summary>عدد تلاميذ صفحة شيت نصف العام (كما في الشيت الورقي: ٣٠ اسماً في الورقة).</summary>
        public const int MidRowsPerPage = 30;

        // ─────────────────────────────────────────────────────────────────────────
        // قياس عرض النص: عرض كل حرف (مأخوذ من خط Tajawal-Bold نفسه) حتى تُضبط الخانة
        // على قد نصها بالظبط — لا فراغ قبل النص ولا بعده، ونوفر مساحة الشيت كلها.
        // ─────────────────────────────────────────────────────────────────────────
        /// <summary>رموز الحروف التي لها عرض حقيقي من خط Tajawal-Bold، وأمام كل رمز عرضه بوحدة 1/200 em.</summary>
        private static readonly int[] GlyphCodes =
{
            32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53,
            54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 69, 70, 71, 72, 73, 74, 75,
            76, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93, 94, 95, 96, 97,
            98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, 109, 110, 111, 112, 113, 114, 115, 116, 117, 118, 119,
            120, 121, 122, 123, 124, 125, 126, 160, 1548, 1563, 1567, 1569, 1570, 1571, 1572, 1573, 1574, 1575, 1576, 1577, 1578, 1579,
            1580, 1581, 1582, 1583, 1584, 1585, 1586, 1587, 1588, 1589, 1590, 1591, 1592, 1593, 1594, 1600, 1601, 1602, 1603, 1604, 1605, 1606,
            1607, 1608, 1609, 1610, 1611, 1612, 1613, 1614, 1615, 1616, 1617, 1618, 1619, 1620, 1621, 1632, 1633, 1634, 1635, 1636, 1637, 1638,
            1639, 1640, 1641, 1642, 1645, 1646, 1648, 1662, 1700, 8209, 8210, 8211, 8212, 8213, 8216, 8217, 8220, 8221, 8230, 8240, 8364, 64343,
            64344, 64345,
        };

        private static readonly int[] Advances =
{
            48, 56, 71, 95, 113, 156, 119, 46, 62, 62, 60, 100, 35, 60, 66, 61, 113, 74, 93, 101, 113, 99,
            104, 84, 106, 104, 58, 40, 99, 103, 99, 79, 139, 117, 111, 114, 126, 101, 99, 115, 138, 58, 54, 119,
            93, 167, 144, 131, 108, 131, 105, 107, 108, 130, 114, 160, 122, 115, 97, 69, 74, 70, 90, 81, 45, 100,
            112, 95, 112, 105, 77, 110, 110, 50, 53, 99, 52, 177, 110, 106, 110, 110, 83, 86, 79, 108, 98, 143,
            96, 100, 85, 79, 55, 79, 102, 48, 60, 61, 91, 108, 61, 61, 104, 61, 151, 61, 180, 108, 180, 180,
            126, 130, 130, 95, 95, 72, 72, 274, 274, 270, 270, 181, 181, 116, 116, 23, 196, 156, 179, 145, 125, 140,
            108, 104, 151, 151, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 68, 53, 83, 123, 88, 92, 83,
            108, 108, 91, 156, 73, 180, 0, 180, 196, 53, 117, 79, 130, 154, 64, 64, 107, 108, 107, 222, 125, 188,
            69, 77,
        };

        private static Dictionary<char, float> _advance;

        /// <summary>عرض حرف واحد بالوحدة em (1 = حجم الخط).</summary>
        private static float Advance(char ch)
        {
            var table = _advance;
            if (table == null)
            {
                table = new Dictionary<char, float>(GlyphCodes.Length);
                for (var i = 0; i < GlyphCodes.Length; i++) table[(char)GlyphCodes[i]] = Advances[i] / 200f;
                _advance = table;
            }
            if (table.TryGetValue(ch, out var a)) return a;
            if (ch >= '\u0621' && ch <= '\u064a') return 0.62f;
            if (ch >= '0' && ch <= '9') return 0.50f;
            return 0.45f;
        }

        /// <summary>
        /// عرض النص بالوحدة em (1 = عرض حجم الخط). الحروف العربية المتصلة أضيق من المنفصلة
        /// (متوسط مقيس على الخط نفسه 0.79) فنستخدم 0.88 هامش أمان حتى لا يُقص أي نص.
        /// </summary>
        public static float EmWidth(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var total = 0f;
            foreach (var ch in text)
            {
                var a = Advance(ch);
                if (ch >= '\u0621' && ch <= '\u064a') a *= 0.88f;
                total += a;
            }
            return total;
        }

        /// <summary>أطول كلمة في النص (العناوين والنصوص الطويلة تلتف عند المسافات).</summary>
        private static float LongestWordEm(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            var best = 0f;
            foreach (var word in text.Split(' '))
                best = Math.Max(best, EmWidth(word));
            return best;
        }

        /// <summary>أعمدة أرقام/قصيرة لا تلتف: عرضها = عرض أطول قيمة كاملة.</summary>
        private static bool SingleLine(string key) =>
            key == "seq" || key == "name" || key == "seat" || key == "class" || key == "birth" || key == "secret" || key == "rank"
            || key == "ageDay" || key == "ageMonth" || key == "ageYear"
            || key.EndsWith("_file") || key.EndsWith("_exam") || key.EndsWith("_total");

        /// <summary>
        /// أقل عرض لازم لكل عمود بالوحدة em: أطول كلمة في العنوان، وأطول قيمة (الأرقام كاملة،
        /// والنصوص على سطرين بحد أقصى مع تلتف عند المسافات).
        /// </summary>
        public static float[] ContentEm(IReadOnlyList<SheetColumn> cols, IReadOnlyList<ResultRow> rows)
        {
            var em = new float[cols.Count];
            for (var i = 0; i < cols.Count; i++)
            {
                var c = cols[i];
                var need = Math.Max(LongestWordEm(c.Title), Math.Max(LongestWordEm(c.Max), LongestWordEm(c.Min)));
                // اسم التلميذ مفرود في سطر واحد في كل الشيتات (حتى شيت آخر العام الذي مفاتيحه y0، y1…)
                var single = SingleLine(c.Key) || c.Title == "اسم التلميذ";
                for (var ri = 0; ri < rows.Count; ri++)
                {
                    var value = c.Value != null ? c.Value(rows[ri], ri + 1) : "";
                    var full = EmWidth(value);
                    // النصوص على سطرين بحد أقصى (0.55 بدل 0.5 حتى لا تصير ثلاثة أسطر بالتقريب)
                    need = Math.Max(need, single ? full : Math.Max(LongestWordEm(value), full * 0.55f));
                }
                // عمود الاسم: بحد أدنى معقول لو الأسماء كلها فاضية (الاسم لا يلتف لسطرين)
                if (c.Key == "name" || c.Title == "اسم التلميذ") need = Math.Max(need, 5.4f);
                em[i] = Math.Max(need, 1.3f);
            }
            // اسم المادة يقع فوق أعمدة مادته: لازم يدخل في مجموع عرضها
            for (var i = 0; i < cols.Count;)
            {
                var subject = cols[i].Subject;
                var run = 1;
                while (i + run < cols.Count && cols[i + run].Subject == subject) run++;
                if (subject != "")
                {
                    var need = LongestWordEm(subject);
                    var have = 0f;
                    for (var k = 0; k < run; k++) have += em[i + k];
                    var extra = need - have;
                    if (extra > 0)
                        for (var k = 0; k < run; k++) em[i + k] += extra / run;
                }
                i += run;
            }
            return em;
        }

        /// <summary>حجم الخط وعروض الأعمدة بعد ضبطها على قد النص داخل عرض الورقة المتاح.</summary>
        public sealed class SheetFit
        {
            public float Font;
            public float[] Em;
            public float[] Widths;
            public float Total;
        }

        /// <summary>
        /// يضبط الشيت كله على عرض الورقة: كل خانة على قد نصها، وحجم الخط يكبر أو يصغر
        /// حتى يمتلئ العرض المتاح بالظبط (نفس العرض للشاشة والمطبوع).
        /// </summary>
        public static SheetFit Fit(IReadOnlyList<SheetColumn> cols, IReadOnlyList<ResultRow> rows,
                                   float availablePt, float maxFont = 15f, float minFont = 4.6f)
        {
            const float pad = 6f;      // حشو الخانة + الحدود (فراغ ضئيل فقط قبل النص وبعده)
            const float safety = 1.06f; // هامش أمان صغير حتى لا يُقص أي نص
            var em = ContentEm(cols, rows);
            var sum = 0f;
            foreach (var e in em) sum += e;
            var font = (availablePt - pad * cols.Count) / Math.Max(sum * safety, 1f);
            font = Math.Max(minFont, Math.Min(maxFont, font));
            var widths = new float[em.Length];
            var total = 0f;
            for (var i = 0; i < em.Length; i++)
            {
                widths[i] = Math.Max(8f, em[i] * font * safety + pad);
                total += widths[i];
            }
            if (total > 0.5f)
                for (var i = 0; i < widths.Length; i++) widths[i] *= availablePt / total;
            var final = 0f;
            foreach (var w in widths) final += w;
            return new SheetFit { Font = font, Em = em, Widths = widths, Total = final };
        }

        /// <summary>أقصى حجم خط في شيت نصف العام: يضمن أن ٣٠ صفاً (سطران لكل خانة) تدخل الورقة ١٢٠×٦٠ سم.</summary>
        public const float MidMaxFont = 12.2f;

        public const string BandCounted = "مواد مضافة للمجموع";
        public const string BandOther = "مواد و أنشطة غير مضافة للمجموع";

        /// <summary>فئات «نتيجة التلميذ» الثلاثة في شيت نصف العام (نفس ترتيب عرضها في الزرار).</summary>
        public static readonly string[] OutcomeCategories = { "ناجح", "برنامج علاجي", "غير مكتمل" };

        // أعراض أعمدة «شيت نصف» كما هي في ملفات الإكسل (بالسنتيمتر) — الصفوف 1–3
        private static readonly float[] WidthsMid13 =
        {
            4.71f, 23.57f, 6.86f, 7.86f, 4.71f, 6.86f, 5.71f, 11.57f, 5.43f, 4.43f, 4.57f, 6.57f, 11.71f, 5.57f,
            4.14f, 4.14f, 4.57f, 9.43f, 7.57f, 4.00f, 4.00f, 4.57f, 9.43f, 7.57f, 4.00f, 4.00f, 4.57f, 9.43f, 7.57f,
            4.57f, 4.57f, 4.57f, 4.57f, 9.43f, 7.57f, 4.57f, 4.57f, 4.57f, 8.57f, 7.57f, 4.57f, 4.57f, 4.57f, 8.57f,
            5.57f, 4.57f, 4.57f, 4.57f, 8.57f, 7.57f, 10.00f, 12.14f, 6.71f, 4.43f, 3.71f, 4.43f, 6.86f, 7.57f,
            4.57f, 8.57f, 7.57f, 4.57f, 8.57f, 6.71f, 4.57f, 8.57f, 6.43f, 4.57f, 8.57f, 6.29f, 4.57f, 8.57f,
            5.14f, 5.14f, 5.14f, 5.14f, 5.14f, 5.14f, 5.14f, 5.14f, 5.14f, 5.14f, 5.14f
        };

        // أعراض أعمدة «شيت نصف» كما هي في ملفات الإكسل (بالسنتيمتر) — الصفوف 4–6
        private static readonly float[] WidthsMid46 =
        {
            4.75f, 23.62f, 6.88f, 7.88f, 4.75f, 6.88f, 5.75f, 11.62f, 5.38f, 4.38f, 4.62f, 6.62f, 11.75f, 5.62f,
            4.12f, 4.12f, 4.62f, 9.38f, 7.62f, 4.00f, 4.00f, 4.62f, 9.38f, 7.62f, 4.00f, 4.00f, 4.62f, 9.38f, 7.62f,
            4.62f, 4.62f, 4.62f, 4.62f, 9.50f, 7.62f, 4.62f, 4.62f, 4.62f, 8.62f, 7.62f, 8.62f, 9.12f, 9.62f, 8.62f,
            5.62f, 4.62f, 4.62f, 4.62f, 8.62f, 7.62f, 10.00f, 12.12f, 6.75f, 4.38f, 3.75f, 4.50f, 6.88f, 7.62f,
            4.62f, 8.62f, 7.62f, 4.62f, 8.62f, 6.75f, 4.62f, 8.62f, 6.50f, 4.62f, 8.62f, 6.25f, 4.62f, 8.62f,
            5.12f, 5.12f, 5.12f, 5.12f, 5.12f, 5.12f, 5.12f, 5.12f, 5.12f, 5.12f, 5.12f
        };

        /// <summary>
        /// أعمدة «شيت نصف العام» بالترتيب الذي تظهر به في الملف والبرنامج:
        /// ١٤ عموداً للبيانات (م ← الترتيب) ثم المواد المضافة ثم مجموع المواد الأساسية وتقديره وإجرائه
        /// ثم التربية الدينية ثم باقي المواد غير المضافة ثم مواد المستوى ثم نسبة الحضور.
        /// لا يُحذف أي عمود ولو كانت بياناته فاضية.
        /// </summary>
        public static List<SheetColumn> Mid(SchoolInfo school, int grade, IReadOnlyList<SubjectConfig> configs)
        {
            var upper = grade >= 4;
            var widths = upper ? WidthsMid46 : WidthsMid13;
            var cols = new List<SheetColumn>();
            var ageOn = AgeOnDate(school);
            var ageTitle = "السن فى أول أكتوبر " + ageOn.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
            var display = Grades.DisplaySubjects(grade, school, configs, true);
            var coreMax = display.Where(d => d.Counted).Sum(d => d.MaxTotal);

            void Add(string key, string title, int col, Func<ResultRow, int, string> get,
                string band = "", string subject = "", string max = "", string min = "", bool slant = false,
                bool rotateValues = false, Func<ResultRow, bool> alarm = null)
                => cols.Add(new SheetColumn
                {
                    Key = key, Band = band, Subject = subject, Title = title, Max = max, Min = min,
                    Slant = slant, TinyValues = rotateValues, Alarm = alarm,
                    Width = widths[col - 1], Value = get
                });

            // ١) بيانات التلميذ كما في ملف الإكسل بالحرف (A–N)
            Add("seq", "م", 1, (r, i) => i.ToString());
            Add("name", "اسم التلميذ", 2, (r, i) => r.Student.Name);
            Add("seat", "رقم الجلوس", 3, (r, i) => r.Student.SeatNumber == 0 ? "" : r.Student.SeatNumber.ToString(), slant: true);
            Add("gender", "النوع", 5, (r, i) => r.Student.Gender, slant: true);
            Add("religion1", "الديانة", 6, (r, i) => r.Student.Religion, slant: true);
            Add("status", "حالة القيد", 7, (r, i) => r.Student.Status, slant: true);
            Add("birth", "تاريخ الميلاد", 8, (r, i) => BirthText(r.Student), slant: true);
            Add("ageDay", "يوم", 9, (r, i) => AgeText(r.Student, ageOn, 2), subject: ageTitle);
            Add("ageMonth", "شهر", 10, (r, i) => AgeText(r.Student, ageOn, 1), subject: ageTitle);
            Add("ageYear", "سنة", 11, (r, i) => AgeText(r.Student, ageOn, 0), subject: ageTitle);
            Add("secret", "الرقم السرى", 12, (r, i) => r.Student.Code, slant: true);
            Add("outcome", "نتيجة التلميذ", 13, (r, i) => OutcomeCategory(r.Result), slant: true, rotateValues: true);
            Add("rank", "الترتيب", 14, (r, i) => !AnyMarks(r) || r.Result.Rank == 0 ? "" : r.Result.Rank.ToString(), slant: true);
            // توسيع أعمدة البيانات النصية الضيقة حتى لا تلف قيمها لسطرين
            cols[5].Width *= 1.6f;
            cols[6].Width *= 1.6f;
            cols[7].Width *= 1.6f;

            // ٢) مادة بامتحان: ملف التقييم / امتحان / المجموع / التقدير / الإجراء
            void ExamSubject(string key, string name, int c1, bool counted)
            {
                var meta = display.FirstOrDefault(d => d.Key == key);
                if (meta == null) return;
                var cwMax = FmtMax(meta.MaxTotal * 0.4m);
                var exMax = FmtMax(meta.MaxTotal * 0.6m);
                var totMax = FmtMax(meta.MaxTotal);
                var totMin = FmtMax(meta.PassMark);
                var band = counted ? BandCounted : BandOther;
                // اسم المادة كاملاً كما في البرنامج («اللغة العربية»، «الرياضيات»…) لا مختصراً
                var subject = string.IsNullOrEmpty(meta.Name) ? name : meta.Name;
                void S(string suffix, string title, string max, string min, Func<SubjectResult, string> get,
                    Func<ResultRow, bool> alarm = null)
                {
                    var col = c1++;
                    // مسميات الدرجات تُطبع رأسية (٩٠°) لتوفير مساحة عرض الشيت — الأسماء العادية تبقى أفقية
                    Add(key + suffix, title, col, (r, i) => { var s = Find(r, key, null); return s == null ? "" : get(s); },
                        band, subject, max, min, slant: true, alarm: alarm);
                }
                // عمودا «التقدير» و«الإجراء» لكل مادة أُلغيَا (مكرران: الدرجة والمجموع والنهاية الصغرى تكفي)،
                // والاكتفاء بـ«التقدير العام» و«الإجراء العام» في آخر الشيت — كل مادة توفّر عمودين.
                S("_file", "ملف التقييم", cwMax, "", s => Fmt(s.First.CourseworkShown));
                S("_exam", "امتحان", exMax, "", s => Fmt(s.First.Exam));
                S("_total", "المجموع", totMax, totMin, s => HasMarks(s) ? TermTotalText(s.First, false) : "",
                    r => FailedMid(Find(r, key, null), false));
            }

            // ٣) نشاط: الدرجة / التقدير / الإجراء
            void Activity(string key, int c1)
            {
                var meta = display.FirstOrDefault(d => d.Key == key);
                if (meta == null) return;
                void S(string suffix, string title, string max, string min, Func<SubjectResult, string> get,
                    Func<ResultRow, bool> alarm = null)
                {
                    var col = c1++;
                    Add(key + suffix, title, col, (r, i) => { var s = Find(r, key, null); return s == null ? "" : get(s); },
                        BandOther, SheetName(key), max, min, slant: true, alarm: alarm);
                }
                S("_total", "الدرجة", FmtMax(meta.MaxTotal), FmtMax(meta.PassMark), s => Fmt(s.First.Total),
                    r => FailedMid(Find(r, key, null), false));
            }

            ExamSubject("arabic", "عربى", 15, true);
            ExamSubject("math", "رياضيات", 20, true);
            ExamSubject("english", "لغة انجليزية", 25, true);
            if (upper)
            {
                ExamSubject("science", "علوم", 30, true);
                ExamSubject("social", "دراسات اجتماعية", 36, true);
            }

            // ٤) مجموع المواد الأساسية مباشرة بعد المواد المضافة، ثم المواد غير المضافة وأولها الدينية
            var (tc1, tc2, tc3) = upper ? (41, 42, 43) : (51, 52, 53);
            var totalFrom = cols.Count;
            Add("total", "مجموع المواد الأساسية", tc1,
                (r, i) => !AnyMarks(r) ? ""
                    : r.Result.Total.IsAbsent ? "غ"
                    : r.Result.Total.IsNumber ? r.Result.Total.ToString() : "",
                max: FmtMax(coreMax), min: FmtMax(coreMax / 2m), slant: true);
            Add("totalLevel", "التقدير العام", tc2, (r, i) => AnyMarks(r) ? r.Result.TotalLevel : "",
                slant: true, rotateValues: true);
            Add("totalProc", "الإجراء العام", tc3, (r, i) => AnyMarks(r) ? r.Result.GeneralProcedure : "",
                slant: true, rotateValues: true);
            cols[totalFrom].Width = 12f;
            cols[totalFrom + 2].Width = 10f;

            ExamSubject("religion", "تربية دينية", 54, false);
            if (upper) ExamSubject("ict", "ICT", 46, false);

            if (upper)
            {
                Activity("art", 59);
                Activity("pe", 62);
                Activity("fields", 65);
                Activity("music", 68);
            }
            else
            {
                Activity("pe", 62);
                Activity("tokkatsu", 65);
            }

            // ٥) مواد المستوى (٥ أعمدة لكل مادة) — تُطبع لو مفعّلة في الإعدادات، مثل البلوكين في الإكسل
            if (display.Any(s => s.Key == "level1"))
                ExamSubject("level1", display.First(s => s.Key == "level1").Name, 74, false);
            if (display.Any(s => s.Key == "level2"))
                ExamSubject("level2", display.First(s => s.Key == "level2").Name, 79, false);

            // ٦) نسبة الحضور — آخر عمود في الشيت
            Add("attendance", "نسبة الحضور", 82,
                (r, i) => r.Result.AttendancePercent.HasValue ? Percent(r.Result.AttendancePercent.Value) : "", slant: true);
            return cols;
        }

        /// <summary>
        /// أعمدة «شيت الدور الثاني» المدمج: مصدر واحد تقرأه شاشة النتائج والـPDF معاً.
        /// بياناته قليلة (درجات الترم ٣ من تاب «الدور الثاني» في شاشة الرصد)، فلكل مادة عمود درجة واحد
        /// بنهايته العظمى والصغرى، بلا «التقدير/الدرجة/الإجراء» لكل مادة؛ والصفوف ١–٣ موادها أقل من ٤–٦.
        /// </summary>
        public static List<SheetColumn> SecondRound(SchoolInfo school, int grade, IReadOnlyList<SubjectConfig> configs)
        {
            var display = Grades.DisplaySubjects(grade, school, configs, true);
            var coreMax = display.Where(d => d.Counted).Sum(d => d.MaxTotal);
            var cols = new List<SheetColumn>();
            void Add(string key, string title, float width, Func<ResultRow, int, string> get,
                string band = "", string subject = "", string max = "", string min = "",
                bool slant = false, bool tiny = false)
                => cols.Add(new SheetColumn
                {
                    Key = key, Band = band, Subject = subject, Title = title, Max = max, Min = min,
                    Slant = slant, TinyValues = tiny, Width = width, Value = get
                });

            Add("sr_seq", "م", 4.7f, (r, i) => i.ToString());
            Add("sr_name", "اسم التلميذ", 25f, (r, i) => r.Student.Name);
            Add("sr_absence", "الغياب", 6f, (r, i) => r.AbsenceDays.HasValue ? r.AbsenceDays.Value.ToString() : "", slant: true);
            Add("sr_status", "حالة القيد", 10f, (r, i) => r.Student.Status, slant: true);
            Add("sr_result", "نتيجة التلميذ", 14f, (r, i) => r.SecondRound, slant: true, tiny: true);

            // خانة واحدة لكل مادة: تظهر فقط درجة المادة التي رُصدت في الدور الثاني
            void SubjectColumn(string key, string name, decimal max, decimal min, string band)
            {
                Add("sr_" + key, "الدرجة", 10f, (r, i) =>
                {
                    if (!r.SecondRoundKeys.Contains(key)) return "";
                    var s = Find(r, key, null);
                    return s == null ? "" : Fmt(s.Score);
                }, band, name, FmtMax(max), FmtMax(min), slant: true);
            }
            foreach (var s in display.Where(d => d.Counted))
                SubjectColumn(s.Key, s.Name, s.MaxTotal, s.PassMark, BandCounted);

            // المجموع والتقدير والإجراء العام بعد استبدال درجات الدور الثاني بمتوسط الفصلين
            decimal Total(ResultRow r)
            {
                var sum = 0m;
                foreach (var s in r.Result.Subjects)
                    if (s.Subject.Counted && s.Complete && s.Score.IsNumber) sum += s.Score.Value;
                return sum;
            }
            bool IncompleteCore(ResultRow r) => r.Result.Subjects.Any(s => s.Subject.Counted && !s.Complete);
            Add("sr_total", "مجموع المواد الأساسية", 12f,
                (r, i) => IncompleteCore(r) ? "" : Mark.Of(Total(r)).ToString(),
                max: FmtMax(coreMax), min: FmtMax(coreMax / 2m), slant: true);
            Add("sr_level", "التقدير العام", 10f,
                (r, i) => IncompleteCore(r) ? "" : Levels.Of(Total(r), coreMax), slant: true, tiny: true);
            Add("sr_proc", "الإجراء العام", 10f,
                (r, i) => IncompleteCore(r) ? "" : Levels.ProcedureOf(Levels.Of(Total(r), coreMax), false),
                slant: true, tiny: true);

            foreach (var s in display.Where(d => !d.Counted))
                SubjectColumn(s.Key, s.Name, s.MaxTotal, s.PassMark, BandOther);
            Add("sr_rank", "الترتيب", 6.5f,
                (r, i) => r.Result.Rank == 0 ? "" : r.Result.Rank.ToString(), slant: true);
            Add("sr_attendance", "نسبة الحضور", 8f,
                (r, i) => r.Result.AttendancePercent.HasValue ? Percent(r.Result.AttendancePercent.Value) : "", slant: true);
            return cols;
        }

        /// <summary>
        /// الرسب في تقدير مادة: «دون المستوى» (المواد الدراسية) أو «لم يجتز» (الدين والأنشطة).
        /// الغياب «غ» ليس رسوباً في الدرجة فلا تُرسم حوله دائرة.
        /// </summary>
        private static bool FailedLevel(string level) => level == Levels.Fail || level == Levels.NotPassed;

        /// <summary>هل رسب التلميذ في المادة بشيت نصف العام؟ (تظهر دائرة حول درجته)</summary>
        public static bool FailedMid(SubjectResult s, bool practical) =>
            s != null && HasMarks(s) && FailedLevel(MidLevel(s, practical));

        /// <summary>هل رسب التلميذ في المادة بشيت آخر العام؟ (تظهر دائرة حول درجته)</summary>
        public static bool FailedAnnual(SubjectResult s) =>
            s != null && (HasMarks(s) || HasMarks2(s)) && FailedLevel(Pdf.YearLevel(s));

        /// <summary>رصد الفصل الثاني (لمادة آخر العام) — يُستخدم لمعرفة أن للمادة درجات أصلاً.</summary>
        private static bool HasMarks2(SubjectResult s)
        {
            if (s == null) return false;
            var t = s.Second;
            if (!s.Subject.HasExam) return !t.Total.IsEmpty;
            return !t.Coursework.IsEmpty || !t.CourseworkShown.IsEmpty || !t.Exam.IsEmpty || !t.Practical.IsEmpty;
        }

        /// <summary>«نتيجة التلميذ» في شيت نصف العام: ناجح / برنامج علاجي / غير مكتمل (فئات الشيت الثلاثة).</summary>
        public static string OutcomeCategory(StudentResult result)
        {
            if (result == null) return "";
            switch (result.Outcome)
            {
                case Outcome.Passed: return OutcomeCategories[0];
                case Outcome.SecondRound:
                case Outcome.Remedial: return OutcomeCategories[1];
                default: return OutcomeCategories[2];
            }
        }

        /// <summary>هل للمادة أي درجة مرصودة؟ (المادة اللي ما اترصدش فيها حاجة تفضل خاناتها فاضية)</summary>
        public static bool HasMarks(SubjectResult s)
        {
            if (s == null) return false;
            var t = s.First;
            // المواد بلا امتحان: الدرجة نفسها. المواد بامتحان: مجموعها مشتق (بيطلع صفر رمزي) فلا يُحتسب رصداً
            if (!s.Subject.HasExam) return !t.Total.IsEmpty;
            return !t.Coursework.IsEmpty || !t.CourseworkShown.IsEmpty || !t.Exam.IsEmpty || !t.Practical.IsEmpty;
        }

        /// <summary>هل للتلميذ أي درجة مرصودة في أي مادة؟</summary>
        public static bool AnyMarks(ResultRow r) =>
            r?.Result?.Subjects != null && r.Result.Subjects.Any(HasMarks);

        private static SubjectResult Find(ResultRow r, string key, SubjectKind? kind)
        {
            var found = r.Result.Subjects.FirstOrDefault(s => s.Subject.Key == key);
            if (found == null && kind.HasValue)
                found = r.Result.Subjects.FirstOrDefault(s => s.Subject.Kind == kind.Value);
            return found;
        }

        private static string SheetName(string key)
        {
            switch (key)
            {
                case "arabic": return "اللغة العربية";
                case "math": return "الرياضيات";
                case "english": return "اللغة الإنجليزية";
                case "science": return "العلوم";
                case "social": return "الدراسات الاجتماعية";
                case "ict": return "ICT";
                case "religion": return "التربية الدينية";
                case "pe": return "التربية البدنية";
                case "art": return "تربية فنية";
                case "fields": return "مجالات";
                case "music": return "تربية موسيقية";
                case "tokkatsu": return "توكاتسو";
                default: return null;
            }
        }

        internal static string FmtMax(decimal d) => d.ToString("0.##", CultureInfo.InvariantCulture);

        internal static string Fmt(Mark m) => m.IsAbsent ? "غ" : m.IsEmpty ? "" : m.ToString();

        internal static string Percent(decimal value) => value.ToString("0.#", CultureInfo.InvariantCulture) + "٪";

        internal static bool PassFail(SubjectResult s) =>
            s.Subject.Kind == SubjectKind.Religion || s.Subject.Kind == SubjectKind.Activity;

        /// <summary>مجموع الفصل كما يُحسب في الشيت: أعمال السنة + الامتحان (يتجاهل الفاضي، والغائب عن الكل غائب).</summary>
        internal static (bool Absent, decimal Value) TermShown(TermScore t, bool practical)
        {
            if (t.CourseworkShown.IsAbsent && t.Exam.IsAbsent) return (true, 0m);
            return (false, t.CourseworkShown.Value + t.Exam.Value + (practical ? t.Practical.Value : 0m));
        }

        internal static string TermTotalText(TermScore t, bool practical)
        {
            var d = TermShown(t, practical);
            return d.Absent ? "غ" : Mark.Of(d.Value).ToString();
        }

        internal static string MidLevel(SubjectResult s, bool practical)
        {
            if (!s.Subject.HasExam)
            {
                var t = s.First.Total;
                return t.IsAbsent ? Levels.Absent
                    : t.IsNumber ? (t.Value < s.Subject.PassMark ? Levels.NotPassed : Levels.Passed) : "";
            }
            var d = TermShown(s.First, practical);
            if (d.Absent) return Levels.Absent;
            return PassFail(s)
                ? (d.Value < s.Subject.PassMark ? Levels.NotPassed : Levels.Passed)
                : Levels.Of(d.Value, s.Subject.MaxTotal);
        }

        internal static string MidProcedure(SubjectResult s, bool practical) =>
            Levels.ProcedureOf(MidLevel(s, practical), PassFail(s));

        internal static string BirthText(Student s) =>
            Student.BirthDate(s.NationalId)?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "";

        internal static DateTime AgeOnDate(SchoolInfo school)
        {
            var m = System.Text.RegularExpressions.Regex.Match(school.Year ?? "", "\\d{4}");
            var year = m.Success && int.TryParse(m.Value, out var y) && y >= 1900 && y <= 2100 ? y : DateTime.Today.Year;
            return new DateTime(year, 10, 1);
        }

        internal static string AgeText(Student s, DateTime on, int part)
        {
            var age = Student.Age(s.NationalId, on);
            if (age == null) return "";
            var a = age.Value;
            return part == 0 ? a.Years.ToString() : part == 1 ? a.Months.ToString() : a.Days.ToString();
        }
    }
}
