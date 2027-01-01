using System;
using System.Collections.Generic;
using System.Linq;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Kontrol.Core
{
    public static class Pdf
    {
        private const string Font = "Tajawal";
        private const string Primary = "#0F4C5C";
        private const string Light = "#E8F3F5";
        private static bool _ready;

        /// <summary>
        /// معامل أمان لمساحات الصفحة (1 = عادي). عند فشل التنسيق لأي سبب يُعاد التوليد بمقاس أصغر
        /// بدل أن يتوقف البرنامج، فلا يضيع على المستخدم كشفه.
        /// </summary>
        public static float SafetyScale = 1f;

        private static void Setup()
        {
            if (_ready) return;
            QuestPDF.Settings.License = LicenseType.Community;
            var assembly = typeof(Pdf).Assembly;
            foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ttf")))
                using (var s = assembly.GetManifestResourceStream(name))
                    FontManager.RegisterFont(s);
            _ready = true;
        }

        private static IDocument Document(SchoolInfo school, string title, PageSize size, Action<ColumnDescriptor> content, float margin = 24f, bool sheetBadge = false)
        {
            Setup();
            return QuestPDF.Fluent.Document.Create(doc => doc.Page(page =>
            {
                page.Size(size);
                page.PageColor(Colors.White);
                page.Margin(margin);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(10));
                page.Header().PaddingBottom(6).BorderBottom(2).BorderColor(Primary).Column(head =>
                {
                    // الديباجة: المحافظة والمديرية يميناً والعام الدراسي يساراً، ثم الإدارة والمدرسة، ثم العنوان وسطاً —
                    // كل سطر بعرض الصفحة حتى لا يلتف النص ويختل التنسيق
                    head.Item().Row(row =>
                    {
                        row.RelativeItem().AlignRight().Text("محافظة " + school.Governorate + "  —  مديرية التربية والتعليم " + school.Directorate).FontSize(9);
                        row.ConstantItem(115).AlignLeft().Text("العام الدراسي " + school.Year).FontSize(9);
                    });
                    head.Item().Row(row =>
                    {
                        row.RelativeItem().AlignRight().Text("إدارة " + school.Administration + "  —  مدرسة " + school.School).FontSize(9).Bold();
                        row.ConstantItem(115);
                    });
                    head.Item().AlignCenter().PaddingTop(3).PaddingBottom(2).Text(title).FontSize(14).Bold().FontColor(Primary);
                });
                page.Content().Column(content);
                // ترقيم الشيتات: رقم الصفحة داخل دائرة كبيرة في يمين ووسط ويسار التذييل
                // (نفس شيتَي الفصل الأول والثاني)، وباقي المستندات تذييلها المعتاد
                if (sheetBadge)
                    page.Footer().PaddingTop(2).Column(foot =>
                    {
                        foot.Item().Row(row =>
                        {
                            row.RelativeItem().Element(PageBadge);
                            row.RelativeItem().AlignCenter().Element(PageBadge);
                            row.RelativeItem().AlignLeft().Element(PageBadge);
                        });
                        foot.Item().AlignCenter().PaddingTop(1).Text(Branding.Credit).FontSize(7).FontColor(Colors.Grey.Darken2);
                    });
                else
                    page.Footer().BorderTop(1).BorderColor(Primary).PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Text(Branding.Credit).FontSize(8).FontColor(Colors.Grey.Darken2);
                        row.ConstantItem(90).Text(t =>
                        {
                            t.DefaultTextStyle(s => s.FontSize(8));
                            t.Span("صفحة ");
                            t.CurrentPageNumber();
                            t.Span(" من ");
                            t.TotalPages();
                        });
                    });
            }));
        }

        private static IContainer HeadCell(IContainer c) =>
            c.Border(0.5f).BorderColor(Primary).Background(Primary).Padding(3).AlignCenter().AlignMiddle();

        private static IContainer Cell(IContainer c, bool shade, bool compact = false) =>
            c.Border(0.5f).BorderColor(Colors.Grey.Lighten1).Background(shade ? Light : "#FFFFFF").Padding(compact ? 0.75f : 3f).AlignCenter().AlignMiddle();

        private static void Table(IContainer container, IReadOnlyList<(string Title, float Width)> columns, IEnumerable<string[]> rows) =>
            container.Table(table =>
            {
                table.ColumnsDefinition(d => { foreach (var c in columns) d.RelativeColumn(c.Width); });
                table.Header(h =>
                {
                    foreach (var c in columns) h.Cell().Element(HeadCell).Text(c.Title).FontColor(Colors.White).Bold();
                });
                var i = 0;
                foreach (var row in rows)
                {
                    var shade = i++ % 2 == 1;
                    foreach (var value in row) table.Cell().ShowEntire().Element(c => Cell(c, shade)).Text(value);
                }
            });

        private static void Signatures(ColumnDescriptor column, SchoolInfo school) =>
            column.Item().PaddingTop(18).ShowEntire().Row(row =>
            {
                row.RelativeItem().AlignCenter().Text("كتبه\n\n................");
                row.RelativeItem().AlignCenter().Text("راجعه\n\n................");
                row.RelativeItem().AlignCenter().Text("رئيس الكنترول\n\n" + school.ControlHead);
                row.RelativeItem().AlignCenter().Text("مدير المدرسة\n\n" + school.Manager);
            });

        private static string PeriodName(Period p) => p switch
        {
            Period.MidYear => "الفصل الدراسي الأول",
            Period.SecondRound => "الدور الثاني",
            _ => "آخر العام"
        };

        /// <summary>توقيعات الشهادات والبيانات كما في الشيتات: مسئول الحاسب الآلي، رئيس الكنترول، مدير المدرسة.</summary>
        private static void NamedSignatures(ColumnDescriptor column, SchoolInfo school, bool compact = false) =>
            column.Item().PaddingTop(compact ? 6f : 18f).ShowEntire().Row(row =>
            {
                row.RelativeItem().AlignCenter().Text((compact ? "مسئول الحاسب الآلي\n" : "مسئول الحاسب الآلي\n\n") + (school.ComputerTeacher == "" ? "................" : school.ComputerTeacher)).FontSize(compact ? 8f : 10f);
                row.RelativeItem().AlignCenter().Text((compact ? "رئيس الكنترول\n" : "رئيس الكنترول\n\n") + (school.ControlHead == "" ? "................" : school.ControlHead)).FontSize(compact ? 8f : 10f);
                row.RelativeItem().AlignCenter().Text((compact ? "مدير المدرسة\n" : "مدير المدرسة\n\n") + (school.Manager == "" ? "................" : school.Manager)).FontSize(compact ? 8f : 10f);
            });

        private static string Percent(decimal value) => value.ToString("0.#") + "٪";
private static readonly float[] Widths_year_13 = { 3.57f, 4.71f, 25.00f, 4.86f, 4.29f, 4.29f, 4.86f, 4.86f, 8.86f, 3.14f, 3.43f, 3.43f, 5.00f, 4.71f, 11.43f, 4.71f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 5.57f, 3.57f, 10.71f, 8.14f, 4.57f, 4.57f, 4.57f, 4.57f, 4.57f, 4.57f, 3.57f, 5.57f, 3.57f, 10.43f, 8.71f, 3.86f, 3.86f, 3.86f, 3.86f, 3.86f, 3.86f, 3.57f, 4.57f, 3.57f, 9.71f, 6.86f, 8.43f, 8.29f, 7.29f, 4.57f, 4.57f, 3.86f, 4.57f, 3.86f, 4.57f, 3.57f, 4.57f, 3.57f, 9.00f, 7.71f, 4.14f, 4.14f, 4.14f, 4.14f, 4.14f, 4.14f, 3.57f, 5.14f, 3.57f, 10.86f, 8.00f, 4.14f, 4.14f, 4.14f, 4.14f, 4.14f, 4.14f, 3.57f, 5.14f, 3.57f, 10.43f, 2.71f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 6.43f, 8.14f, 7.71f, 8.29f, 9.14f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 7.00f, 8.14f, 3.43f, 3.43f, 3.57f, 3.57f, 3.57f, 5.57f, 6.43f, 3.43f, 3.43f, 3.57f, 3.57f, 3.57f, 4.86f, 5.57f, 3.43f, 3.43f, 3.57f, 3.57f, 3.57f, 5.57f, 5.57f, 3.43f, 3.43f, 3.57f, 3.57f, 3.57f, 5.57f, 3.14f, 3.43f, 3.43f, 3.57f, 3.57f, 5.57f, 6.29f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 7.86f, 7.14f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 3.57f, 5.29f, 5.29f, 5.29f };
private static readonly float[] Widths_year_46 = { 3.62f, 4.75f, 25.00f, 4.88f, 4.25f, 4.25f, 4.88f, 4.88f, 8.88f, 3.12f, 3.50f, 3.38f, 5.00f, 4.75f, 11.50f, 4.75f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 5.62f, 3.62f, 10.75f, 8.12f, 4.62f, 4.62f, 4.62f, 4.62f, 4.62f, 4.62f, 3.62f, 5.62f, 3.62f, 10.50f, 8.75f, 3.88f, 3.88f, 3.88f, 3.88f, 3.88f, 3.88f, 3.62f, 4.62f, 3.62f, 9.75f, 6.88f, 4.62f, 3.88f, 4.62f, 4.62f, 4.62f, 3.88f, 4.62f, 3.88f, 4.62f, 3.62f, 4.62f, 3.62f, 9.00f, 7.75f, 4.12f, 4.12f, 4.12f, 4.12f, 4.12f, 4.12f, 3.62f, 5.12f, 3.62f, 10.88f, 8.00f, 7.88f, 9.38f, 6.75f, 4.12f, 4.12f, 4.12f, 3.62f, 5.12f, 3.62f, 10.50f, 2.75f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 6.50f, 8.12f, 7.75f, 8.25f, 9.12f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 7.00f, 8.12f, 3.38f, 3.38f, 3.62f, 3.62f, 3.62f, 5.62f, 6.50f, 3.38f, 3.38f, 3.62f, 3.62f, 3.62f, 4.88f, 5.62f, 3.38f, 3.38f, 3.62f, 3.62f, 3.62f, 5.62f, 5.62f, 3.38f, 3.38f, 3.62f, 3.62f, 3.62f, 5.62f, 3.12f, 3.38f, 3.38f, 3.62f, 3.62f, 5.62f, 6.25f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 7.88f, 7.12f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 3.62f, 5.25f, 5.25f, 5.25f };

        /// <summary>
        /// شيت النتائج الكبير (100×60 سم) مطابق لشيت نصف العام وآخر العام في ملفات الإكسل:
        /// نفس أعمدة البيانات بالترتيب والعروض نفسها والترويسات والنهايات العظمى والصغرى.
        /// تُحسب قيم العرض من درجات الفصلين مباشرة كما في الشيت، فلا يغيّرها رصد الدور الثاني.
        /// </summary>
        public static IDocument ResultSheet(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows, IReadOnlyList<SubjectConfig> configs = null)
        {
            Setup();
            var mid = period == Period.MidYear;
            var cols = mid ? MidSheetColumns(school, grade, configs) : YearSheetColumns(school, grade, configs);
            // نصوص شيت آخر العام (الذي يضم الفصلين) بنفس حجم نصوص شيت الفصل الأول لكل الصفوف
            var font = SheetLayout.MidMaxFont;
            // شيت نصف العام على ورقة ١٢٠ × ٦٠ سم: كل خانة على قد نصها بالظبط (لا فراغ قبل النص ولا بعده)،
            // وحجم الخط يتحدد تلقائياً حتى يمتلئ عرض الورقة — و٣٠ اسماً في الصفحة الواحدة.
            // ٣٠ تلميذاً في الصفحة للشيتين (كما في الشيت الورقي) فلا تُكسر النصوص ولا تُضاف صفحات
            var perPage = SheetLayout.MidRowsPerPage;
            var pageW = mid ? SheetLayout.MidPageWidthCm : 120f;
            var pageH = mid ? SheetLayout.MidPageHeightCm : 70f;
            var scale = Math.Max(0.5f, Math.Min(1f, SafetyScale));
            var contentW = pageW * 28.3465f - (mid ? 28f : 40f);   // هامش الصفحة (١٤ نقطة للشيت الكبير)
            // نفس أعمدة الشيت المطبوعة لكن بتعريف SheetLayout حتى نحسب عرض كل خانة من نصها
            var fitCols = cols.Select(c => new SheetColumn
            {
                Key = c.Key, Title = c.Title, Max = c.Max, Min = c.Min,
                Subject = c.Group, Term = c.Subject, Band = c.Band, Slant = c.Slant,
                TinyValues = c.TinyValues, Alarm = c.Alarm, Value = c.Value
            }).ToList();
            var fit = mid ? SheetLayout.Fit(fitCols, rows, contentW * scale, SheetLayout.MidMaxFont) : null;
            // ارتفاع الترويسة الحقيقي كما سيُرسم: المسميات الرأسية تحتاج ارتفاعاً بقدر طولها،
            // فيُخصم من المساحة المتاحة لصفوف التلاميذ حتى لا تخرج الورقة عن مقاسها ولا تُضاف صفحات زائدة.
            var sizeCells = SheetHeader.Build(fitCols);
            var headerHeight = SheetHeader.TotalHeight(sizeCells, SheetHeader.LabelSize(fit != null ? fit.Font : font));
            var rowMinHeight = 0f;
            if (mid)
            {
                var contentH = pageH * 28.3465f - 28f;
                // نطرح الديباجة + الترويسة + التذييل + هامش أمان، ونوزّع الباقي على
                // عدد صفوف الصفحة الفعلي (٣٠ أو أقل) فيمتلئ طول الورقة بالتلاميذ الموجودين فعلاً
                var rowsOnPage = Math.Min(SheetLayout.MidRowsPerPage, Math.Max(rows.Count, 1));
                rowMinHeight = Math.Max(14f, (contentH - 280f - headerHeight * 1.05f) / rowsOnPage * scale);
            }
            // حشو صفوف شيت آخر العام يُضبط على المساحة المتبقية بعد الترويسة حتى تدخل الصفحة كاملة
            var annualPad = Math.Max(1.5f, Math.Min(8.5f,
                ((pageH * 28.3465f - 40f - 190f - headerHeight * 1.05f) / perPage - font * 1.35f) / 2f));
            return QuestPDF.Fluent.Document.Create(doc => doc.Page(page =>
            {
                page.Size(new PageSize(pageW, pageH, Unit.Centimetre));
                page.Margin(mid ? 14 : 20);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(font));
                // الديباجة (المحافظة/الإدارة/المدرسة والعنوان والعام الدراسي) تتكرر في كل صفحة من صفحات الشيت
                page.Header().PaddingBottom(6).Row(row =>
                {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("محافظة " + school.Governorate).FontSize(12).Bold();
                            c.Item().Text("مديرية التربية والتعليم " + school.Directorate).FontSize(12).Bold();
                            c.Item().Text("إدارة " + school.Administration).FontSize(12).Bold();
                            c.Item().Text("مدرسة " + school.School).FontSize(12).Bold();
                        });
                        row.RelativeItem(4).AlignCenter().Column(c =>
                        {
                            c.Item().AlignCenter().Text((mid ? "شيت نصف العام لتلاميذ " : $"شيت عام {school.Year} لتلاميذ ") + Grades.Name(grade))
                                .FontSize(17).Bold().FontColor(Primary);
                            c.Item().AlignCenter().Text("العام الدراسى " + school.Year + "م").FontSize(12);
                        });
                        row.RelativeItem();
                });
                page.Content().Column(column =>
                {
                    // كل صفحة: ٣٠ تلميذاً في شيت نصف العام (و٥٠ في آخر العام)، وتتكرر الترويسة في كل صفحة
                    for (var start = 0; start < Math.Max(rows.Count, 1); start += perPage)
                    {
                        var chunk = rows.Skip(start).Take(perPage).ToList();
                        if (start > 0) column.Item().PageBreak();
                        var offset = start + 1;
                        // شيت نصف العام: حشو رأسي صغير حتى لا يتضخم الصف بالتفاف النصوص (٣٠ صفاً في الورقة)
                        // شيت نصف العام وشيت آخر العام: كل الأعمدة تُطبع دائماً ولو كانت بياناتها فاضية
                        // (الأرقام السرية، نتيجة التلميذ، الترتيب، نسبة الحضور…) كما في ملف الإكسل الأصلي
                        var keepEmpty = mid || period == Period.Annual;
                        column.Item().Element(c => SheetTable(c, cols, chunk, fit != null ? fit.Font : font, mid ? 2f : annualPad, offset, keepEmpty,
                            fit != null ? fit.Widths : null, rowMinHeight, !mid));
                    }
                });
                // رقم الصفحة كبير داخل دائرة في يمين ووسط ويسار أسفل كل صفحة ليكون واضحاً للمعلم
                page.Footer().PaddingTop(2).Column(foot =>
                {
                    foot.Item().Row(row =>
                    {
                        row.RelativeItem().Element(PageBadge);
                        row.RelativeItem().AlignCenter().Element(PageBadge);
                        row.RelativeItem().AlignLeft().Element(PageBadge);
                    });
                    foot.Item().AlignCenter().PaddingTop(1).Text(Branding.Credit).FontSize(7).FontColor(Colors.Grey.Darken2);
                });
            }));
        }

        /// <summary>رقم الصفحة داخل دائرة كبيرة في تذييل الشيت (يمين ووسط ويسار الصفحة).</summary>
        private static void PageBadge(IContainer container) =>
            container.Width(34).Height(34).Layers(layers =>
            {
                // نص الـSVG نفسه (لا مسار ملف) حتى تُرسم الدائرة دائماً بلا اعتماد على ملفات خارجية
                layers.Layer().Svg(SvgImage.FromText(
                    "<svg xmlns='http://www.w3.org/2000/svg' width='34' height='34' viewBox='0 0 34 34'>"
                    + "<circle cx='17' cy='17' r='16' fill='none' stroke='" + Primary + "' stroke-width='1.8'/></svg>"));
                layers.PrimaryLayer().AlignCenter().AlignMiddle().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(14).Bold().FontColor(Primary));
                    t.CurrentPageNumber();
                });
            });

        private sealed class SheetCol
        {
            public bool Slant;
            /// <summary>قيم نصية طويلة تُطبع بخط صغير جداً فلا تكبّر الصف.</summary>
            public bool TinyValues;
            /// <summary>تُطوَّق درجة العمود بدائرة إذا رسب التلميذ في المادة.</summary>
            public Func<ResultRow, bool> Alarm;
            public string Band = "";
            public string Group = "";
            public string Subject = "";
            public string Key = "";
            public string Title = "";
            public string Max = "";
            public string Min = "";
            public float Width;
            public Func<ResultRow, int, string> Value;
        }

        private static IContainer SheetHead(IContainer c, string bg, bool strong = false)
        {
            // فاصل واضح جداً بين المواد: حد سميك داكن على يمين أول عمود في كل مادة فلا يتشتت القارئ بين المواد.
            // مهم: الحد يُضاف قبل AlignCenter — أي حد يُضاف بعد المحاذاة يُرسم حول صندوق النص المصغّر
            // فيظهر كشرطة رأسية سوداء داخل الخانة (الخط الزائد الذي كان يظهر بعد الأرقام وفي الخلايا الفاضية).
            var bordered = strong ? c.Border(1.1f).BorderRight(2.4f) : c.Border(1.1f);
            return bordered.BorderColor(Primary).Background(bg).Padding(1.2f).AlignCenter().AlignMiddle();
        }

        /// <summary>
        /// رسم مسمّى العمود رأسياً ٩٠° من أعلى لأسفل كنص واحد متصل (لا تفكيك حروف):
        /// يُرسم النص أفقياً بطوله الطبيعي ثم يُدار في مرحلة الرسم فقط (Rotate) بلا أي تأثير في القياس،
        /// فلا يتضخم ارتفاع الترويسة ولا تتأثر صفحات الشيت — والارتفاع اللازم يُحجز خارجياً (MinHeight).
        /// </summary>
        private static void VerticalLabel(IContainer cell, string text, float size)
        {
            // دوران واعٍ بالتخطيط: Text واحد متصل يُدار ٩٠° فيظهر مقروءاً من أعلى لأسفل كما يراه المستخدم،
            // والقياس يتبادل العرض والارتفاع تلقائياً فيأخذ المسمّى ارتفاعه بقدر طوله بلا تفكيك حروف
            // وبلا تجاوز للخانة. (الرسم اليدوي بإزاحات ثابتة كان يرفضه المحرّك: قيود مساحة متعارضة.)
            cell.AlignCenter().AlignMiddle()
                .RotateRight()
                .Text(text).FontSize(size).Bold().LineHeight(1f);
        }

        private static void SheetTable(IContainer container, List<SheetCol> cols, IReadOnlyList<ResultRow> rows, float font, float padY = 8.5f, int firstSeq = 1, bool keepEmptyColumns = false, float[] widthsPt = null, float rowMinHeight = 0f, bool wideName = false)
        {
            // شيت نصف العام: كل الأعمدة تُطبع دائماً حتى لو كانت بياناتها فاضية — كما في ملف الإكسل الأصلي
            // (لا يُحذف عمود أبداً: السن، الرقم السرى، نتيجة التلميذ، الترتيب، نسبة الحضور... تظهر فاضية).
            // شيت الدور الثاني فقط: ما زال العمود الفاضي يُحذف مؤقتاً حتى يأتي دوره في الإصلاح.
            var values = new List<string[]>();
            for (var i = 0; i < rows.Count; i++)
                values.Add(cols.Select(c => c.Value != null ? c.Value(rows[i], firstSeq + i) : "").ToArray());
            var shown = cols;
            if (!keepEmptyColumns)
            {
                var keep = new List<int>();
                for (var ci = 0; ci < cols.Count; ci++)
                    if (cols[ci].Title == "م" || cols[ci].Title == "اسم التلميذ" || cols[ci].Title == "نسبة الحضور" || values.Any(v => v[ci] != "")) keep.Add(ci);
                shown = keep.Select(i => cols[i]).ToList();
            }
            string rowTextsSubject(SheetCol c) => c.Group ?? "";

            // حدود المواد: أول عمود في كل مادة (وقبل المجموع الكلى والنتيجة النهائية) له فاصل سميك واضح
            var groupStartShown = new bool[shown.Count];
            var prevSubjectShown = "";
            for (var i = 0; i < shown.Count; i++)
            {
                var stShown = rowTextsSubject(shown[i]);
                if (stShown != "" && stShown != prevSubjectShown) { groupStartShown[i] = true; prevSubjectShown = stShown; }
                if (shown[i].Title == "مجموع المواد الأساسية" || shown[i].Title == "النتيجة النهائية") groupStartShown[i] = true;
            }
            container.Table(table =>
            {
                // أوزان الأعمدة: خلايا الدرجات الضيقة تُعطى مساحة كافية لرقم من ثلاث خانات بخط واضح،
                // والأعمدة الواسعة أصلاً (الاسم والمجاميع) لا تتضخم أكثر من اللازم على حساب الباقي
                // widthsPt: عرض كل خانة محسوب من نصها (شيت نصف العام) — لا فراغ زائد ولا نص مقصوص.
                // غيره: أوزان نسبية كما كانت لشيت آخر العام حتى يأتي دوره.
                table.ColumnsDefinition(d =>
                {
                    for (var ci = 0; ci < shown.Count; ci++)
                    {
                        var c = shown[ci];
                        if (widthsPt != null && ci < widthsPt.Length) d.ConstantColumn(widthsPt[ci]);
                        else
                        {
                            var weight = c.Width < 6f ? c.Width * 2.3f : c.Width * 1.05f;
                            // شيت آخر العام فقط: خانة الاسم أوسع قليلاً فلا ينزل الاسم الطويل لسطر ثانٍ
                            if (wideName && c.Title == "اسم التلميذ") weight *= 1.2f;
                            d.RelativeColumn(weight);
                        }
                    }
                });
                // ترويسة الشيت: تُبنى في الكور (SheetHeader) من نفس تعريف الأعمدة الذي تقرأه الشاشة،
                // فالمطبوع والشاشة لهما ترويسة واحدة: نفس الدمج ونفس الألوان ونفس المسميات.
                // المسميات الرأسية تُكتب نصاً متصلاً مدوَّراً ٩٠° (لا تُفكَّك إلى حروف متفرقة).
                var headerCols = shown.Select(c => new SheetColumn
                {
                    Key = c.Key,
                    Band = c.Band,
                    Subject = c.Group,
                    Term = c.Subject,
                    Title = c.Title,
                    Max = c.Max,
                    Min = c.Min,
                    Slant = c.Slant,
                    Width = c.Width
                }).ToList();
                var headCells = SheetHeader.Build(headerCols);
                var labelSize = SheetHeader.LabelSize(font);
                table.Header(h =>
                {
                    foreach (var cell in headCells)
                    {
                        // بعد الدوران يصبح طول النص ارتفاعاً، فيُحجز له ارتفاعه كاملاً من أول مرة
                        // (بلا هذا الحجز تُقص المسميات أو تخرج عن خانتها). الحجز داخل الخلفية فتمتلئ الخانة كلها.
                        var head = h.Cell().ColumnSpan((uint)cell.ColSpan).RowSpan((uint)cell.RowSpan)
                            .Element(x => SheetHead(x, cell.Background, cell.Strong));
                        if (cell.Slant)
                        {
                            VerticalLabel(head, cell.Text, labelSize);
                            continue;
                        }
                        var size = cell.FillRow >= SheetHeader.MaxRow ? Math.Max(6.5f, labelSize * 0.92f) : labelSize;
                        var label = head.AlignCenter().AlignMiddle().Text(cell.Text).FontSize(size).Bold().LineHeight(1.05f);
                        if (cell.WhiteText) label.FontColor(Colors.White);
                    }
                });
                for (var ri = 0; ri < rows.Count; ri++)
                {
                    var shade = ri % 2 == 1;
                    for (var ci = 0; ci < shown.Count; ci++)
                    {
                        var value = shown[ci].Value != null ? shown[ci].Value(rows[ri], firstSeq + ri) : "";
                        var strongCell = groupStartShown[ci];
                        var alarm = value != "" && shown[ci].Alarm != null && shown[ci].Alarm(rows[ri]);
                        var tiny = value != "" && shown[ci].TinyValues;
                        if (tiny)
                        {
                            // نص طويل (النتيجة/التقدير/الإجراء) بخط صغير جداً على سطر واحد:
                            // يعرّف النتيجة ولا يكبّر الصف ولا يُكسر النص — الشيت يبقى ٣٠ تلميذاً في الصفحة
                            table.Cell().ShowEntire().Element(c => SheetDataBox(c, strongCell, shade, padY, rowMinHeight))
                                .Text(value).FontSize(Math.Max(4.8f, font * 0.58f)).Bold().LineHeight(1f).ClampLines(1);
                            continue;
                        }
                        if (alarm)
                        {
                            // دائرة صغيرة حول درجة المادة التي رسب فيها التلميذ (بدل خانة رمادية)
                            table.Cell().ShowEntire().Element(c => SheetDataBox(c, strongCell, shade, padY, rowMinHeight))
                                .Element(x => x.Border(1.1f).BorderColor(AlarmColor).CornerRadius(font * 0.72f)
                                    .PaddingHorizontal(2.4f).PaddingVertical(0.4f).AlignCenter().AlignMiddle())
                                .Text(value).FontSize(font * 0.9f).Bold().FontColor(AlarmColor);
                            continue;
                        }
                        table.Cell().ShowEntire().Element(c => SheetDataBox(c, strongCell, shade, padY, rowMinHeight))
                            .Text(value).FontSize(font).Bold();
                    }
                }
            });
        }

        /// <summary>لون دائرة السقوط حول درجة المادة (أحمر واضح على الورق).</summary>
        private const string AlarmColor = "#C62828";

        /// <summary>خلفية وحدود خانة بيانات في الشيت (تُبنى قبل إضافة النص حتى تغطي كل الخانة).</summary>
        private static IContainer SheetDataBox(IContainer c, bool strongCell, bool shade, float padY, float rowMinHeight)
        {
            var sized = rowMinHeight > 0f ? c.MinHeight(rowMinHeight) : c;
            // الحدود تُضاف قبل المحاذاة: الحد البعدي بعد AlignCenter يُرسم حول صندوق النص المصغّر
            // فيظهر شرطة رأسية سوداء وسط الخانة (كان يظهر بعد كل رقم وفي الخلايا الفاضية)
            var bordered = strongCell ? sized.Border(1.1f).BorderRight(2.4f) : sized.Border(1.1f);
            return bordered.BorderColor(Primary)
                .Background(shade ? Light : "#FFFFFF")
                .PaddingTop(padY).PaddingBottom(padY).PaddingLeft(1.2f).PaddingRight(1.2f)
                .AlignCenter().AlignMiddle();
        }

        private static string SheetName(string key) => key switch
        {
            "arabic" => "اللغة العربية", "math" => "الرياضيات", "english" => "اللغة الإنجليزية",
            "science" => "العلوم", "social" => "الدراسات الاجتماعية", "ict" => "ICT",
            "religion" => "التربية الدينية",
            "pe" => "التربية البدنية", "art" => "التربية الفنية", "fields" => "المجالات",
            "music" => "التربية الموسيقية", "tokkatsu" => "توكاتسو",
            _ => null
        };

        private static SubjectResult ByKey(ResultRow r, string key) =>
            r.Result.Subjects.First(s => s.Subject.Key == key);

        private static SubjectResult ByKind(ResultRow r, SubjectKind kind) =>
            r.Result.Subjects.First(s => s.Subject.Kind == kind);

        private static string FmtMax(decimal d) => d.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        private static string Fmt(Mark m) => m.IsAbsent ? "غ" : m.IsEmpty ? "" : m.ToString();

        private static bool PassFail(SubjectResult s) =>
            s.Subject.Kind == SubjectKind.Religion || s.Subject.Kind == SubjectKind.Activity;

        /// <summary>مجموع الفصل كما يُحسب في الشيت: SUM(ملف:امتحان) مع تجاهل النصوص، والعملى للعلوم بنصف العام.</summary>
        private static (bool Absent, decimal Value) TermShown(TermScore t, bool practical)
        {
            if (t.CourseworkShown.IsAbsent && t.Exam.IsAbsent) return (true, 0m);
            return (false, t.CourseworkShown.Value + t.Exam.Value + (practical ? t.Practical.Value : 0m));
        }

        private static string TermTotalText(TermScore t, bool practical)
        {
            var d = TermShown(t, practical);
            return d.Absent ? "غ" : Mark.Of(d.Value).ToString();
        }

        private static string MidLevel(SubjectResult s, bool practical)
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

        private static string MidProcedure(SubjectResult s, bool practical) =>
            Levels.ProcedureOf(MidLevel(s, practical), PassFail(s));

        /// <summary>مجموع الفصلين ومتوسطهما كما في الشيت: SUM مع تجاهل النصوص، والعملى لا يدخل آخر العام.</summary>
        private static (bool Absent, decimal Sum, decimal Avg) YearShown(SubjectResult s)
        {
            if (!s.Subject.HasExam)
            {
                if (s.First.Total.IsAbsent && s.Second.Total.IsAbsent) return (true, 0m, 0m);
                var sumA = s.First.Total.Value + s.Second.Total.Value;
                return (false, sumA, sumA / 2m);
            }
            var t1 = TermShown(s.First, false);
            var t2 = TermShown(s.Second, false);
            if (t1.Absent && t2.Absent) return (true, 0m, 0m);
            var sum = t1.Value + t2.Value;
            return (false, sum, sum / 2m);
        }

        internal static string YearLevel(SubjectResult s)
        {
            var y = YearShown(s);
            if (y.Absent) return Levels.Absent;
            if (!s.Subject.HasExam)
                return y.Avg < s.Subject.PassMark ? Levels.NotPassed : Levels.Passed;
            if (s.Second.Exam.IsAbsent) return Levels.Absent;
            if (s.Subject.Kind == SubjectKind.Religion)
                return s.First.Exam.IsAbsent || s.Second.Exam.Value < s.Subject.MaxTotal * 0.18m || y.Avg < s.Subject.PassMark ? Levels.NotPassed : Levels.Passed;
            if (s.First.Exam.IsAbsent || s.Second.Exam.Value < s.Subject.MaxTotal * 0.18m) return Levels.Fail;
            return Levels.Of(y.Avg, s.Subject.MaxTotal);
        }

        internal static string YearProcedure(SubjectResult s) =>
            Levels.ProcedureOf(YearLevel(s), PassFail(s));

        private static bool DisplayComplete(SubjectResult s) => s.First.Complete && s.Second.Complete;

        private static string BirthText(Student s) =>
            Student.BirthDate(s.NationalId)?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "";

        private static DateTime AgeOnDate(SchoolInfo school)
        {
            var m = System.Text.RegularExpressions.Regex.Match(school.Year ?? "", "\\d{4}");
            var year = m.Success && int.TryParse(m.Value, out var y) && y >= 1900 && y <= 2100 ? y : DateTime.Today.Year;
            return new DateTime(year, 10, 1);
        }

        private static string AgeText(Student s, DateTime on, int part)
        {
            var age = Student.Age(s.NationalId, on);
            if (age == null) return "";
            var a = age.Value;
            return part == 0 ? a.Years.ToString() : part == 1 ? a.Months.ToString() : a.Days.ToString();
        }

        private static string YearOutcomeText(ResultRow row) => row.Result.OutcomeText;

        /// <summary>
        /// أعمدة شيت نصف العام: تُبنى من التعريف الوحيد <see cref="SheetLayout.Mid"/> الذي تستخدمه شاشة الشيت أيضاً،
        /// فالمطبوع والشاشة بنفس الأعمدة ونفس الترتيب حتماً. لا يُحذف أي عمود ولو كانت بياناته فاضية.
        /// </summary>
        private static List<SheetCol> MidSheetColumns(SchoolInfo school, int grade, IReadOnlyList<SubjectConfig> configs)
        {
            return SheetLayout.Mid(school, grade, configs).Select(c => new SheetCol
            {
                Key = c.Key,
                Band = c.Band,
                Group = c.Subject,
                Subject = "",
                Title = c.Title,
                Max = c.Max,
                Min = c.Min,
                Slant = c.Slant,
                TinyValues = c.TinyValues,
                Alarm = c.Alarm,
                Width = c.Width,
                Value = c.Value
            }).ToList();
        }

        /// <summary>
        /// أعمدة شيت آخر العام كما تُطبع، لتعرضها شاشة الشيت بنفس الأعمدة والترتيب والقيم:
        /// مصدر واحد للمطبوع والشاشة (مثل شيت نصف العام) فلا يمكن أن يختلفا.
        /// </summary>
        public static List<SheetColumn> AnnualColumns(SchoolInfo school, int grade, IReadOnlyList<SubjectConfig> configs)
        {
            var list = new List<SheetColumn>();
            var index = 0;
            foreach (var c in YearSheetColumns(school, grade, configs))
            {
                // نفس تعريف المطبوع بالحرف: Subject = اسم المادة، Term = اسم الفصل/السطر
                // («الفصل الأول»، «الفصل الثاني»، «مجموع الفصلين»…)، Title = عنوان العمود (ملف التقييم/امتحان/…)
                list.Add(new SheetColumn
                {
                    Key = "y" + (index++),
                    Band = c.Band,
                    Subject = c.Group,
                    Term = c.Subject,
                    Title = c.Title,
                    Max = c.Max,
                    Min = c.Min,
                    Slant = c.Slant,
                    TinyValues = c.TinyValues,
                    Alarm = c.Alarm,
                    Width = c.Width,
                    Value = c.Value
                });
            }
            return list;
        }

        private static List<SheetCol> YearSheetColumns(SchoolInfo school, int grade, IReadOnlyList<SubjectConfig> configs)
        {
            var upper = grade >= 4;
            var widths = upper ? Widths_year_46 : Widths_year_13;
            var cols = new List<SheetCol>();
            var ageOn = AgeOnDate(school);
            var ageTitle = $"السن في {ageOn.Day}/{ageOn.Month}/{ageOn.Year}";
            var display = Grades.DisplaySubjects(grade, school, configs, true);
            var coreMax = display.Where(d => d.Counted).Sum(d => d.MaxTotal);
            void Add(string title, int col, Func<ResultRow, int, string> get, string band = "", string group = "", string subject = "", string max = "", string min = "", bool slant = false,
                bool rotateValues = false, Func<ResultRow, bool> alarm = null) =>
                cols.Add(new SheetCol
                {
                    Band = band, Group = group, Subject = subject, Title = title, Max = max, Min = min,
                    Slant = slant, TinyValues = rotateValues, Alarm = alarm, Width = widths[col - 1], Value = get
                });

            Add("م", 1, (r, i) => i.ToString());
            Add("اسم التلميذ", 3, (r, i) => r.Student.Name);
            Add("رقم الجلوس", 4, (r, i) => r.Student.SeatNumber == 0 ? "" : r.Student.SeatNumber.ToString(), slant: true);
            Add("النوع", 6, (r, i) => r.Student.Gender, slant: true);
            Add("الديانة", 7, (r, i) => r.Student.Religion, slant: true);
            Add("حالة القيد", 8, (r, i) => r.Student.Status, slant: true);
            Add("تاريخ الميلاد", 9, (r, i) => BirthText(r.Student), slant: true);
            Add("يوم", 10, (r, i) => AgeText(r.Student, ageOn, 2), "", "", ageTitle);
            Add("شهر", 11, (r, i) => AgeText(r.Student, ageOn, 1), "", "", ageTitle);
            Add("سنة", 12, (r, i) => AgeText(r.Student, ageOn, 0), "", "", ageTitle);
            Add("الرقم السرى نصف العام", 13, (r, i) => r.Student.Code, slant: true);
            Add("الرقم السرى آخر العام", 14, (r, i) => r.Student.Code2, slant: true);
            Add("نتيجة التلميذ", 15, (r, i) => YearOutcomeText(r), slant: true, rotateValues: true);
            Add("الترتيب", 16, (r, i) => r.Result.Rank == 0 ? "" : r.Result.Rank.ToString(), slant: true);
            // توسيع أعمدة البيانات النصية الضيقة حتى لا تلف قيمها (مسلم/منقول/تاريخ الميلاد) لسطرين بالخط المكبّر
            // (عرض مباشر فوق عتبة معامل الأعمدة الضيقة حتى يتحقق الاتساع فعلياً)
            // مساحة عمود «الفصل» الملغي تُوزَّع على «م» والديانة وحالة القيد وتاريخ الميلاد
            cols[0].Width = 4.7f;
            cols[4].Width = 18.1f;
            cols[5].Width = 18.1f;
            cols[6].Width = 18.1f;

            void ExamSubject(Func<ResultRow, SubjectResult> pick, string name, int[] idx, string metaKey, string band)
            {
                var meta = display.FirstOrDefault(d => d.Key == metaKey || (metaKey == "religion" && d.Kind == SubjectKind.Religion));
                if (meta == null) return;
                var cwMax = FmtMax(meta.MaxTotal * 0.4m);
                var exMax = FmtMax(meta.MaxTotal * 0.6m);
                var totMax = FmtMax(meta.MaxTotal);
                var totMin = FmtMax(meta.PassMark);
                var sumMax = FmtMax(meta.MaxTotal * 2m);
                var p = 0;
                // اسم المادة كاملاً كما في البرنامج، ومسميات الدرجات رأسية (٩٠°) لتوفير المساحة
                var subject = string.IsNullOrEmpty(meta.Name) ? name : meta.Name;
                void S(string subjectRow, string title, string max, string min, Func<SubjectResult, string> get,
                    Func<ResultRow, bool> alarm = null)
                {
                    var col = idx[p++];
                    Add(title, col, (r, i) => get(pick(r)), band, subject, subjectRow, max, min, slant: true, alarm: alarm);
                }
                // عمودا «التقدير» و«الإجراء» لكل مادة أُلغيَا (مكرران)، والاكتفاء بالتقدير والإجراء العامين
                S("الفصل الأول", "ملف التقييم", cwMax, "", s => Fmt(s.First.CourseworkShown));
                S("الفصل الأول", "امتحان", exMax, "", s => Fmt(s.First.Exam));
                S("الفصل الأول", "المجموع", totMax, totMin, s => TermTotalText(s.First, false));
                S("الفصل الثاني", "ملف التقييم", cwMax, "", s => Fmt(s.Second.CourseworkShown));
                // خانات الفصل الثاني = خانات الفصل الأول بالظبط: لا نهاية صغرى «١٨» تحت الامتحان
                S("الفصل الثاني", "امتحان", exMax, "", s => Fmt(s.Second.Exam));
                S("الفصل الثاني", "المجموع", totMax, totMin, s => TermTotalText(s.Second, false));
                S("مجموع الفصلين", "", sumMax, "", s => { var y = YearShown(s); return y.Absent ? "غ" : Mark.Of(y.Sum).ToString(); });
                S("متوسط الفصلين", "", totMax, totMin, s => { var y = YearShown(s); return y.Absent ? "غ" : Mark.Of(y.Avg).ToString(); },
                    r => SheetLayout.FailedAnnual(pick(r)));
                // تخطّي عمودَي التقدير والإجراء في أرقام أعمدة الإكسل
                p += 2;
            }

            void Activity(string key, int[] idx)
            {
                var meta = display.FirstOrDefault(d => d.Key == key);
                if (meta == null) return;
                var p = 0;
                void S(string subjectRow, string title, string max, string min, Func<SubjectResult, string> get,
                    Func<ResultRow, bool> alarm = null)
                {
                    var col = idx[p++];
                    Add(title, col, (r, i) => get(ByKey(r, key)), "مواد و أنشطة غير مضافة للمجموع", SheetName(key), subjectRow, max, min, slant: true, alarm: alarm);
                }
                S("الفصل الأول", "", FmtMax(meta.MaxTotal), FmtMax(meta.PassMark), s => Fmt(s.First.Total));
                S("الفصل الثاني", "", FmtMax(meta.MaxTotal), FmtMax(meta.PassMark), s => Fmt(s.Second.Total));
                // مجموع الفصلين لنشاط: النهاية العظمى ضعف درجة النشاط (٢٠٠) والنهاية الصغرى درجته (١٠٠)
                S("مجموع الفصلين", "", FmtMax(meta.MaxTotal * 2m), FmtMax(meta.MaxTotal),
                    s => { var y = YearShown(s); return y.Absent ? "غ" : Mark.Of(y.Sum).ToString(); });
                S("متوسط الفصلين", "", FmtMax(meta.MaxTotal), FmtMax(meta.PassMark),
                    s => { var y = YearShown(s); return y.Absent ? "غ" : Mark.Of(y.Avg).ToString(); },
                    r => SheetLayout.FailedAnnual(ByKey(r, key)));
                p += 2;   // تخطّي عمودَي التقدير والإجراء
            }

            ExamSubject(r => ByKey(r, "arabic"), "عربى", new[] { 17, 18, 19, 20, 21, 22, 23, 24, 26, 27 }, "arabic", "مواد مضافة للمجموع");
            ExamSubject(r => ByKey(r, "math"), "رياضيات", new[] { 28, 29, 30, 31, 32, 33, 34, 35, 37, 38 }, "math", "مواد مضافة للمجموع");
            ExamSubject(r => ByKey(r, "english"), "لغة انجليزية", new[] { 39, 40, 41, 42, 43, 44, 45, 46, 48, 49 }, "english", "مواد مضافة للمجموع");
            if (upper)
            {
                ExamSubject(r => ByKey(r, "science"), "علوم", new[] { 50, 52, 53, 54, 56, 58, 59, 60, 62, 63 }, "science", "مواد مضافة للمجموع");
                ExamSubject(r => ByKey(r, "social"), "دراسات اجتماعية", new[] { 64, 65, 66, 67, 68, 69, 70, 71, 73, 74 }, "social", "مواد مضافة للمجموع");
            }

            // مجموع المواد الأساسية يأتي مباشرة بعد المواد المضافة للمجموع، ثم المواد غير المضافة (وأولها الدينية)
            var (tc1, tc2, tc3) = upper ? (75, 76, 77) : (50, 51, 52);
            var totalFrom = cols.Count;
            Add("مجموع المواد الأساسية", tc1, (r, i) => r.Result.Total.IsAbsent ? "غ" : r.Result.Total.IsNumber ? r.Result.Total.ToString() : "",
                "", "", "", FmtMax(coreMax), FmtMax(coreMax / 2m), slant: true);
            Add("التقدير العام", tc2, (r, i) => r.Result.TotalLevel, slant: true, rotateValues: true);
            Add("الإجراء العام", tc3, (r, i) => r.Result.GeneralProcedure, slant: true, rotateValues: true);
            // أعمدة المجاميع العامة أوسع من أعمدة الدرجات الضيقة حتى تستوعب القيم الكبيرة والنصوص بالخط المكبّر
            cols[totalFrom].Width = 12f;
            cols[totalFrom + 2].Width = 10f;

            ExamSubject(r => ByKind(r, SubjectKind.Religion), "تربية دينية",
                new[] { 100, 101, 102, 103, 104, 105, 106, 107, 109, 110 }, "religion", "مواد و أنشطة غير مضافة للمجموع");
            if (upper)
                ExamSubject(r => ByKey(r, "ict"), "ICT", new[] { 86, 87, 88, 89, 90, 91, 92, 93, 95, 96 }, "ict", "مواد و أنشطة غير مضافة للمجموع");

            if (upper)
            {
                Activity("art", new[] { 111, 112, 113, 114, 116, 117 });
                Activity("pe", new[] { 118, 119, 120, 121, 123, 124 });
                Activity("fields", new[] { 125, 126, 127, 128, 130, 131 });
                Activity("music", new[] { 135, 136, 137, 138, 139, 140 });
            }
            else
            {
                Activity("pe", new[] { 118, 119, 120, 121, 123, 124 });
                Activity("tokkatsu", new[] { 125, 126, 127, 128, 130, 131 });
            }

            if (display.Any(s => s.Key == "level1"))
                ExamSubject(r => ByKey(r, "level1"), display.First(s => s.Key == "level1").Name,
                    new[] { 141, 142, 143, 144, 145, 146, 147, 148, 150, 151 }, "level1", "مواد و أنشطة غير مضافة للمجموع");
            if (display.Any(s => s.Key == "level2"))
                ExamSubject(r => ByKey(r, "level2"), display.First(s => s.Key == "level2").Name,
                    new[] { 152, 153, 154, 155, 156, 157, 158, 159, 161, 162 }, "level2", "مواد و أنشطة غير مضافة للمجموع");

            cols.Add(new SheetCol { Title = "نسبة الحضور", Slant = true, Width = 6.5f, Value = (r, i) => r.Result.AttendancePercent.HasValue ? Percent(r.Result.AttendancePercent.Value) : "" });
            if (upper)
            {
                // الصفوف ٤–٦: «الديانة» و«حالة القيد» أوسع من «مسلم»/«منقول» بفراغ قبل النص وبعده،
                // فتُضبطان على قد النص بالظبط (النص + الحدود والحشو)، والفرق يُضاف لخانة الاسم
                // حتى لا ينزل الاسم الرباعي لسطر ثانٍ. «تاريخ الميلاد» والصفوف ١–٣ لا تتغيّر.
                float Weight(SheetCol c) => (c.Width < 6f ? c.Width * 2.3f : c.Width * 1.05f)
                    * (c.Title == "اسم التلميذ" ? 1.2f : 1f);   // نفس أوزان SheetTable
                var total = cols.Sum(Weight);
                var contentPt = 120f * 28.3465f - 40f;
                var textPt = Math.Max(SheetLayout.EmWidth("مسلم"), SheetLayout.EmWidth("منقول"))
                    / 0.88f * SheetLayout.MidMaxFont * 1.02f + 4.5f;
                var exact = (float)(textPt / contentPt * total / 1.05f);
                var freed = 18.1f - exact;
                cols[4].Width = exact;
                cols[5].Width = exact;
                cols[1].Width += 2f * freed / 1.2f;   // الاسم يُضرب في ١٫٢ في شيت آخر العام
            }
            return cols;
        }

        /// <summary>ترتيب مواد الشهادة: الأساسية ← الدينية ← غير المضافة ← الأنشطة ← المستوى (ثابتة الاختبار الآلي على العدّات والترتيب).</summary>
        private static int CertificateGroup(SubjectResult s)
        {
            if (s.Subject.Kind == SubjectKind.Core) return 0;
            if (s.Subject.Kind == SubjectKind.Religion) return 1;
            if (s.Subject.Key == "level1" || s.Subject.Key == "level2") return 4;
            if (s.Subject.Kind == SubjectKind.Activity) return 3;
            return 2;
        }

        private static readonly (int Group, string Title)[] CertificateGroups =
        {
            (0, "مواد أساسية مضافة للمجموع"),
            (1, "التربية الدينية"),
            (2, "مواد غير مضافة للمجموع"),
            (3, "الأنشطة"),
            (4, "مواد المستوى")
        };

        private static string CertValue(Mark m, decimal max) =>
            m.IsAbsent ? "غ" : m.IsNumber ? $"{m} / {FmtMax(max)}" : "—";

        /// <summary>
        /// جدول شهادة تلميذ واحد كما في "شهادات نصف (2)" و"شهادات اخر" بالإكسل: بنصف العام تفصيل
        /// أعمال السنة/الامتحان لكل مادة، وبآخر العام درجة كل فصل والمتوسط النهائي، مع التقدير والإجراء.
        /// </summary>
        private static void CertificateTable(IContainer container, Period period, ResultRow row, bool showPractical, bool compact = false)
        {
            var mid = period == Period.MidYear;
            var titles = new List<string> { "المادة" };
            var widths = new List<float> { 3f };
            if (mid)
            {
                titles.Add("أعمال السنة"); widths.Add(1.2f);
                if (showPractical) { titles.Add("عملى"); widths.Add(0.9f); }
                titles.Add("الامتحان"); widths.Add(1.2f);
            }
            else
            {
                titles.Add("نصف العام"); widths.Add(1.2f);
                titles.Add("آخر العام"); widths.Add(1.2f);
            }
            titles.Add("الدرجة"); widths.Add(1.3f);
            titles.Add("التقدير"); widths.Add(1.5f);
            titles.Add("الإجراء"); widths.Add(1.7f);

            container.Table(table =>
            {
                table.ColumnsDefinition(d => { foreach (var w in widths) d.RelativeColumn(w); });
                table.Header(h =>
                {
                    foreach (var t in titles) h.Cell().Element(c => compact ? c.Border(0.5f).BorderColor(Primary).Background(Primary).Padding(0.75f).AlignCenter().AlignMiddle() : HeadCell(c)).Text(t).FontSize(compact ? 7.5f : 10f).FontColor(Colors.White).Bold();
                });
                var shadeIndex = 0;
                foreach (var (group, groupTitle) in CertificateGroups)
                {
                    var subjects = row.Result.Subjects.Where(s => CertificateGroup(s) == group).ToList();
                    if (subjects.Count == 0) continue;
                    table.Cell().ColumnSpan((uint)titles.Count)
                        .Element(c => c.Background(Light).Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(compact ? 1.5f : 5f))
                        .AlignRight().Text(groupTitle).FontSize(compact ? 8f : 10f).Bold().FontColor(Primary);
                    foreach (var s in subjects)
                    {
                        var shade = shadeIndex++ % 2 == 1;
                        void AddCell(string text) =>
                            table.Cell().ShowEntire().Element(c => Cell(c, shade, compact)).Text(text).FontSize(compact ? 7.5f : 10f);
                        var max = s.Subject.MaxTotal;
                        if (mid)
                        {
                            AddCell(s.Subject.Name);
                            if (s.Subject.HasExam)
                            {
                                AddCell(CertValue(s.First.CourseworkShown, max * 0.4m));
                                if (showPractical) AddCell(s.Subject.Key == "science" ? CertValue(s.First.Practical, 6m) : "—");
                                AddCell(CertValue(s.First.Exam, max * 0.6m));
                            }
                            else
                            {
                                AddCell("—");
                                if (showPractical) AddCell("—");
                                AddCell("—");
                            }
                        }
                        else
                        {
                            AddCell(s.Subject.Name);
                            AddCell(CertValue(s.First.Total, max));
                            AddCell(CertValue(s.Second.Total, max));
                        }
                        AddCell(s.Complete ? CertValue(s.Score, max) : "—");
                        AddCell(s.Complete ? s.Level : "لم يرصد");
                        AddCell(s.Complete ? s.Procedure : "");
                    }
                }
            });
        }

        /// <summary>
        /// شهادات التلاميذ كما في "شهادات نصف/اخر" بالإكسل: لكل تلميذ جدول بمواد مرتبة
        /// (أساسية ← دينية ← غير مضافة ← أنشطة ← مستوى) ونهايات عظمى فعلية لكل مادة،
        /// ثم المجموع بالحروف والنسبة والنتيجة وتوقيعات مسئول الحاسب ورئيس الكنترول والمدير.
        /// </summary>
        public static IDocument Certificates(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"شهادة {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4, column =>
            {
                // لا توجد خانة «عملى» بعد الآن في أي شهادة أو شيت
                var showPractical = false;
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var r = row.Result;
                    if (i > 0 && i % 2 == 0) column.Item().PageBreak(); // شهادتان (نصف ورقة A4 لكل منهما) في كل صفحة
                    column.Item().PaddingTop(6).Background(Light).Padding(5).Column(c =>
                    {
                        c.Item().Text("اسم التلميذ / " + row.Student.Name).FontSize(11.5f).Bold();
                        var birth = Student.BirthDate(row.Student.NationalId);
                        var extra = new List<string>();
                        if (r.Rank > 0) extra.Add("الترتيب: " + r.Rank);
                        if (r.AttendancePercent.HasValue) extra.Add("نسبة الحضور: " + Percent(r.AttendancePercent.Value));
                        c.Item().Text($"{Grades.Name(grade)} | رقم الجلوس: {row.Student.SeatNumber} | الفصل: {row.Student.Class}" +
                            (birth == null ? "" : $" | تاريخ الميلاد: {birth.Value:dd/MM/yyyy}") +
                            (extra.Count > 0 ? " | " + string.Join(" | ", extra) : "")).FontSize(8f);
                    });
                    column.Item().PaddingTop(6).Element(e => CertificateTable(e, period, row, showPractical, true));
                    column.Item().PaddingTop(6).Border(1.5f).BorderColor(Primary).Padding(6).Column(x =>
                    {
                        x.Item().Row(y =>
                        {
                            y.RelativeItem().Text($"المجموع: {r.Total} من {FmtMax(r.TotalMax)}").FontSize(10f).Bold();
                            y.RelativeItem().AlignCenter().Text("التقدير العام: " + r.TotalLevel).FontSize(10f).Bold();
                            y.RelativeItem().AlignCenter().Text("النتيجة: " + r.OutcomeText).FontSize(10f).Bold().FontColor(Primary);
                        });
                        if (r.Total.IsNumber)
                            x.Item().PaddingTop(4).Text("المجموع بالحروف: " + ArabicWords.TotalWords(r.Total.Value) + " | النسبة المئوية: " + Percent(r.Total.Value * 100m / r.TotalMax)).FontSize(8f);
                        if (row.FinalDecision != "") x.Item().PaddingTop(3).Text("القرار النهائي: " + row.FinalDecision).FontSize(9).Bold();
                    });
                    if (period != Period.MidYear)
                        column.Item().PaddingTop(4).Text(
                            "شرط النجاح: الحصول على 50٪ على الأقل من مجموع الترمين، و30٪ على الأقل من درجة الامتحان التحريري آخر العام، ونسبة حضور 70٪ على الأقل.").FontSize(7f);
                    if (r.Outcome == Outcome.SecondRound || r.Outcome == Outcome.Remedial)
                        column.Item().PaddingTop(5).Text(r.AttendanceFailed && !r.FailedSubjects.Any()
                            ? "السبب: عدم تحقيق نسبة الحضور"
                            : (r.Outcome == Outcome.SecondRound ? "مواد الدور الثاني: " : "مواد البرنامج العلاجي: ") + string.Join("، ", r.FailedSubjects) +
                              (r.AttendanceFailed ? " (بالإضافة إلى عدم تحقيق نسبة الحضور)" : ""));
                    else if (r.AttendanceFailed)
                        // كما في CN بـ"شيت نصف": الحضور أقل من 70% ملاحظة مع النجاح لا تغير النتيجة
                        column.Item().PaddingTop(5).Text("ملاحظة: عدم تحقيق نسبة الحضور");
                    NamedSignatures(column, school, true);
                }
            }, 16f);


        // ================= شهادات الصفوف ١–٣ (المرحلة الأولى) =================
        // استمارة التقييم (نصف العام / آخر العام) وشهادة الفصل الدراسي الوزارية (القرار الوزاري ١٥١ لسنة ٢٠٢٦).
        // مصدر البيانات واحد: Results.Build ⇒ ResultRow (الطالب + النتيجة + درجات الرصد الخام Parts)،
        // وشهادتان في كل ورقة A4 (كل شهادة نصف ورقة) للتلاميذ المحددين في جدول النتائج.

        private const string CertCyan = "#0FB9D4";
        private const string CertOrange = "#E85D0C";
        private const string CertOrangeDark = "#C24A08";
        private const string CertYellow = "#FFC000";
        private const string CertMagenta = "#E500B7";
        private const string CertPurple = "#E6D5F2";
        private const string CertGrey = "#D9D9D9";

        /// <summary>شهادتان في كل ورقة A4: كل شهادة نصف ورقة، بلا قصّ ولا انقسام بين صفحتين.</summary>
        private static void CertificatePairs(ColumnDescriptor column, IReadOnlyList<ResultRow> rows,
            Action<IContainer, ResultRow> draw)
        {
            const float half = 340f;
            for (var i = 0; i < rows.Count; i++)
            {
                if (i > 0 && i % 2 == 0) column.Item().PageBreak();
                column.Item().ShowEntire().MinHeight(half).PaddingBottom(3).Element(c => draw(c, rows[i]));
            }
        }

        private static IContainer CertBox(IContainer c, string background, float pad = 1.4f) =>
            c.Border(0.6f).BorderColor("#7F8C8D").Background(background).Padding(pad).AlignCenter().AlignMiddle();

        private static string CertMark(Mark m) => m.IsAbsent ? "غ" : m.IsNumber ? m.ToString() : "0";

        /// <summary>نص النتيجة كما في استمارة التقييم: برنامج علاجي/دور ثان بقائمة المواد.</summary>
        private static string CertificateOutcome(StudentResult r)
        {
            var names = r.Subjects.Where(s => s.Failed || !s.Complete).Select(s => s.Subject.Name).ToList();
            var text = r.Outcome == Outcome.Remedial ? "برنامج علاجي في "
                : r.Outcome == Outcome.SecondRound ? "دور ثان في " : r.OutcomeText;
            if (names.Count > 0 && (r.Outcome == Outcome.Remedial || r.Outcome == Outcome.SecondRound))
                text += string.Join(". ", names) + ".";
            if (r.AttendanceFailed) text += " (عدم تحقيق نسبة الحضور)";
            return text;
        }

        /// <summary>
        /// استمارة تقييم الصفوف ١–٣ كما في ملف الإكسل: المواد أعمدة (المادة/النهاية العظمى/درجة التلميذ/
        /// التقدير/الإجراء)، وفوقها الترتيب ونسبة الحضور، وتحتها المجموع بالحروف والنسبة المئوية والنتيجة وشرط النجاح.
        /// </summary>
        public static IDocument AssessmentCertificates(SchoolInfo school, int grade, Period period,
            IReadOnlyList<ResultRow> rows, IReadOnlyList<SubjectConfig> configs = null) =>
            Document(school, "استمارة تقييم " + (period == Period.MidYear ? "نصف العام" : "آخر العام") + " - " + Grades.Name(grade),
                PageSizes.A4, column => CertificatePairs(column, rows,
                    (c, row) => AssessmentCertificate(c, school, grade, period, row, configs)), 16f);

        private static void AssessmentCertificate(IContainer container, SchoolInfo school, int grade,
            Period period, ResultRow row, IReadOnlyList<SubjectConfig> configs)
        {
            var r = row.Result;
            var display = Grades.DisplaySubjects(grade, school, configs);
            var core = display.Where(d => d.Counted).ToList();
            var other = display.Where(d => !d.Counted).ToList();
            var coreMax = core.Sum(d => d.MaxTotal);
            var mid = period == Period.MidYear;

            container.Border(1f).BorderColor(Primary).Padding(6).Column(c =>
            {
                c.Item().AlignCenter().Text("استمارة تقييم " + Grades.Name(grade)).FontSize(13).Bold();
                c.Item().AlignCenter().Text(mid ? "نصف العام" : "آخر العام").FontSize(11).Bold();
                c.Item().AlignCenter().Text("العام الدراسي " + school.Year + "م").FontSize(10);
                c.Item().PaddingTop(2).Row(x =>
                {
                    x.RelativeItem().Column(y =>
                    {
                        y.Item().AlignRight().Text("إدارة " + school.Administration).FontSize(8.5f);
                        y.Item().AlignRight().Text("مدرسة " + school.School).FontSize(8.5f);
                    });
                    x.ConstantItem(96).Background(CertPurple).Border(0.6f).Padding(2).Column(y =>
                    {
                        y.Item().AlignCenter().Text("الترتيب: " + (r.Rank > 0 ? r.Rank.ToString() : "—")).FontSize(8f).Bold();
                        y.Item().AlignCenter().Text("نسبة الحضور: " +
                            (r.AttendancePercent.HasValue ? Percent(r.AttendancePercent.Value) : "—")).FontSize(8f).Bold();
                    });
                });
                c.Item().PaddingTop(4).Row(x =>
                {
                    x.RelativeItem().AlignRight().Text("اسم التلميذ: " + row.Student.Name).FontSize(10).Bold();
                    x.ConstantItem(95).AlignLeft().Text("رقم الجلوس: " + row.Student.SeatNumber).FontSize(9);
                });
                c.Item().PaddingTop(3).Element(e => AssessmentCertificateTable(e, r, core, other, coreMax));
                c.Item().PaddingTop(4).Row(x =>
                {
                    x.ConstantItem(70).Element(z => CertBox(z, CertGrey)).Text("المجموع بالحروف").FontSize(7.5f).Bold();
                    x.RelativeItem().Element(z => CertBox(z, "#FFFFFF"))
                        .Text(r.Total.IsNumber ? ArabicWords.TotalWords(r.Total.Value) : "صفر لا غير").FontSize(8.5f).Bold();
                    x.ConstantItem(70).Element(z => CertBox(z, CertGrey)).Text("النسبة المئوية").FontSize(7.5f).Bold();
                    x.ConstantItem(50).Element(z => CertBox(z, "#FFFFFF"))
                        .Text(r.Total.IsNumber && r.TotalMax > 0 ? Percent(r.Total.Value * 100m / r.TotalMax) : "0.0٪").FontSize(8.5f);
                });
                c.Item().PaddingTop(3).Row(x =>
                {
                    x.ConstantItem(60).Element(z => CertBox(z, CertGrey)).Text("النتيجة").FontSize(8f).Bold();
                    x.RelativeItem().Element(z => CertBox(z, "#FFFFFF")).Text(CertificateOutcome(r)).FontSize(7.5f).Bold();
                });
                if (!mid)
                    c.Item().PaddingTop(3).AlignCenter().Text(
                        "شرط نجاح الطالب آخر العام: ٥٠٪ على الأقل من مجموع الترمين، و٣٠٪ على الأقل من درجة الامتحان التحريري آخر العام، ونسبة حضور ٧٠٪ على الأقل.")
                        .FontSize(7f);
                NamedSignatures(c, school, true);
            });
        }

        private static void AssessmentCertificateTable(IContainer container, StudentResult r,
            IReadOnlyList<Subject> core, IReadOnlyList<Subject> other, decimal coreMax)
        {
            var titles = new List<string> { "المادة" };
            var widths = new List<float> { 2.2f };
            foreach (var s in core) { titles.Add(s.Name); widths.Add(1.25f); }
            titles.Add("مجموع المواد الأساسية"); widths.Add(1.7f);
            foreach (var s in other) { titles.Add(s.Name); widths.Add(1.25f); }

            container.Table(table =>
            {
                table.ColumnsDefinition(d => { foreach (var w in widths) d.RelativeColumn(w); });
                table.Header(h =>
                {
                    foreach (var t in titles)
                        h.Cell().Element(c => CertBox(c, CertGrey)).Text(t).FontSize(7f).Bold();
                });
                void AddRow(string label, Func<Subject, string> value, string total)
                {
                    table.Cell().Element(c => CertBox(c, "#FFFFFF")).Text(label).FontSize(7f).Bold();
                    foreach (var s in core) table.Cell().Element(c => CertBox(c, "#FFFFFF")).Text(value(s)).FontSize(8f);
                    table.Cell().Element(c => CertBox(c, "#FFFFFF")).Text(total).FontSize(8f).Bold();
                    foreach (var s in other) table.Cell().Element(c => CertBox(c, "#FFFFFF")).Text(value(s)).FontSize(8f);
                }
                string Score(Subject s)
                {
                    var sr = Grades.FindResult(r, s);
                    return sr == null || !sr.Complete ? "0" : sr.Score.IsAbsent ? "غ" : sr.Score.ToString();
                }
                string Level(Subject s)
                {
                    var sr = Grades.FindResult(r, s);
                    return sr == null || !sr.Complete
                        ? (s.Counted || s.Kind == SubjectKind.Language ? "دون المستوى" : "لم يجتز") : sr.Level;
                }
                string Procedure(Subject s)
                {
                    var sr = Grades.FindResult(r, s);
                    return sr == null || !sr.Complete ? (s.Counted ? "أنشطة علاجية" : "لم يجتز") : sr.Procedure;
                }
                AddRow("النهاية العظمى", s => FmtMax(s.MaxTotal), FmtMax(coreMax));
                AddRow("درجة التلميذ", Score, r.Total.IsNumber ? r.Total.ToString() : "0");
                AddRow("التقدير", Level, r.TotalLevel == "" ? "دون المستوى" : r.TotalLevel);
                AddRow("الإجراء", Procedure, r.GeneralProcedure == "" ? "أنشطة علاجية" : r.GeneralProcedure);
            });
        }

        /// <summary>
        /// شهادة الفصل الدراسي (الأول/الثاني) للصفوف ١–٣ وفق القرار الوزاري ١٥١ لسنة ٢٠٢٦:
        /// جدول المكونات السبعة (واجب منزلي … امتحان الفصل … مجموع الدرجات للفصل) أمام كل مادة،
        /// مع ملاحظة المواد غير المضافة، والنتيجة، وختم المدرسة وشريط التوقيعات.
        /// </summary>
        public static IDocument MinisterialCertificates(SchoolInfo school, int grade, Period period,
            IReadOnlyList<ResultRow> rows, IReadOnlyList<SubjectConfig> configs = null) =>
            Document(school, "شهادة الفصل الدراسي " + (period == Period.MidYear ? "الأول" : "الثاني") + " - " + Grades.Name(grade),
                PageSizes.A4, column => CertificatePairs(column, rows,
                    (c, row) => MinisterialCertificate(c, school, grade, period, row, configs)), 16f);

        private static void MinisterialCertificate(IContainer container, SchoolInfo school, int grade,
            Period period, ResultRow row, IReadOnlyList<SubjectConfig> configs)
        {
            var r = row.Result;
            var mid = period == Period.MidYear;
            container.Border(1f).BorderColor(Primary).Padding(6).Column(c =>
            {
                c.Item().Row(x =>
                {
                    x.RelativeItem().Column(y =>
                    {
                        y.Item().AlignRight().Text("مديرية التربية والتعليم بمحافظة " + school.Governorate).FontSize(8.5f).Bold();
                        y.Item().AlignRight().Text("إدارة " + school.Administration).FontSize(8.5f);
                        y.Item().AlignRight().Text("مدرسة " + school.School).FontSize(8.5f);
                    });
                    x.ConstantItem(58); // موضع شعار الوزارة (يُضاف عند توفير صورته)
                });
                c.Item().PaddingTop(3).Border(1f).Padding(3).AlignCenter().Text(
                    "شهادة الفصل الدراسي " + (mid ? "الأول" : "الثاني") + " للعام الدراسي " + school.Year +
                    " وفقاً للقرار الوزاري 151 لسنة 2026").FontSize(9f).Bold();
                c.Item().PaddingTop(3).AlignCenter().Border(1f).Padding(2).Text(Grades.Name(grade)).FontSize(10f).Bold();
                c.Item().PaddingTop(3).AlignRight().Text("اسم التلميذ / " + row.Student.Name).FontSize(10f).Bold();
                c.Item().PaddingTop(3).Element(e => MinisterialCertificateTable(e, school, grade, period, row, configs));
                c.Item().PaddingTop(3).Row(x =>
                {
                    x.RelativeItem().Element(z => CertBox(z, CertCyan)).Text("النسبة المئوية للنجاح").FontSize(8f).Bold().FontColor(Colors.White);
                    x.ConstantItem(80).Element(z => CertBox(z, "#FFFFFF"))
                        .Text("٪ " + (r.Total.IsNumber && r.TotalMax > 0 ? FmtMax(r.Total.Value * 100m / r.TotalMax) : "0")).FontSize(9f).Bold();
                });
                c.Item().PaddingTop(3).Row(x =>
                {
                    x.ConstantItem(55).Element(z => CertBox(z, CertMagenta)).Text("النتيجة").FontSize(8f).Bold().FontColor(Colors.White);
                    x.RelativeItem().Element(z => CertBox(z, "#FFFFFF")).Text(CertificateOutcome(r)).FontSize(7.5f).Bold();
                    x.ConstantItem(50).Height(34).Background(CertCyan).Border(0.6f).AlignCenter().AlignMiddle()
                        .Text("ختم\nالمدرسة").FontSize(7f);
                });
                c.Item().PaddingTop(4).Element(e => MinisterialSignatures(e, school));
            });
        }

        private static void MinisterialCertificateTable(IContainer container, SchoolInfo school, int grade,
            Period period, ResultRow row, IReadOnlyList<SubjectConfig> configs)
        {
            var mid = period == Period.MidYear;
            var term = mid ? 1 : 2;
            var columns = new List<(string Title, float Width)>
            {
                ("البيان", 2.2f),
                ("مجموع الدرجات للفصل", 1.5f),
                ("امتحان الفصل الدراسي " + (mid ? "الأول" : "الثاني"), 1.6f),
                ("المواظبة والسلوك", 1.2f),
                ("التقييم الشهري", 1.2f),
                ("التقييم الأسبوعي", 1.2f),
                ("كراسة الحصة", 1.1f),
                ("واجب منزلي", 1.1f),
                ("الإجراء", 1.4f)
            };
            var maxima = new[] { "", "100", "60", "5", "15", "10", "5", "5", "" };
            var display = Grades.DisplaySubjects(grade, school, configs);
            var core = display.Where(d => d.Counted).ToList();
            var other = display.Where(d => !d.Counted).ToList();
            // ترتيب الإكسل من اليمين لليسار: مواظبة ← شهري ← أسبوعي ← كراسة الحصة ← واجب منزلي
            var parts = Components.Coursework.Reverse().ToArray();

            container.Table(table =>
            {
                table.ColumnsDefinition(d => { foreach (var c in columns) d.RelativeColumn(c.Width); });
                table.Header(h =>
                {
                    for (var i = 0; i < columns.Count; i++)
                    {
                        var band = i == 0 || i == columns.Count - 1;
                        h.Cell().Element(c => CertBox(c, band ? CertCyan : CertOrange, 1f))
                            .Text(columns[i].Title).FontSize(6.6f).Bold().FontColor(Colors.White);
                    }
                    for (var i = 0; i < maxima.Length; i++)
                    {
                        var band = i == 0 || i == maxima.Length - 1;
                        h.Cell().Element(c => CertBox(c, band ? "#FFFFFF" : CertOrangeDark, 1f))
                            .Text(maxima[i]).FontSize(7.5f).Bold().FontColor(band ? "#000000" : "#FFFFFF");
                    }
                });
                void SubjectRow(Subject s)
                {
                    var sr = Grades.FindResult(row.Result, s);
                    var score = sr == null ? null : term == 1 ? sr.First : sr.Second;
                    var set = row.Parts;
                    table.Cell().Element(c => CertBox(c, CertYellow, 1f)).Text(s.Name).FontSize(7f).Bold();
                    table.Cell().Element(c => CertBox(c, "#FFFFFF", 1f))
                        .Text(score == null ? "0" : CertMark(score.Total)).FontSize(8f);
                    table.Cell().Element(c => CertBox(c, "#FFFFFF", 1f))
                        .Text(s.HasExam && set != null ? CertMark(set[s.Key, term, Components.Exam]) : "0").FontSize(8f);
                    foreach (var part in parts)
                        table.Cell().Element(c => CertBox(c, "#FFFFFF", 1f))
                            .Text(s.HasExam && set != null ? CertMark(set[s.Key, term, part.Key]) : "0").FontSize(8f);
                    table.Cell().Element(c => CertBox(c, "#FFFFFF", 1f))
                        .Text(sr != null && sr.Complete ? sr.Procedure : (s.Counted ? "أنشطة علاجية" : "لم يجتز")).FontSize(6.8f);
                }
                foreach (var s in core) SubjectRow(s);
                table.Cell().ColumnSpan((uint)columns.Count).Element(c => c.Border(0.6f).Padding(2).AlignCenter())
                    .Text("مواد غير مضافة (يتطلب النجاح فيها ٧٠٪ على الأقل من الدرجة الكلية)").FontSize(7f).Bold();
                foreach (var s in other) SubjectRow(s);
            });
        }

        private static void MinisterialSignatures(IContainer container, SchoolInfo school)
        {
            var titles = new[] { "ش.ب", "م الحاسب", "رئيس الكنترول", "وكيل المدرسة", "مدير المدرسة" };
            var names = new[] { "", school.ComputerTeacher, school.ControlHead, "", school.Manager };
            container.Table(t =>
            {
                t.ColumnsDefinition(d => { for (var i = 0; i < titles.Length; i++) d.RelativeColumn(1); });
                foreach (var title in titles)
                    t.Cell().Element(c => CertBox(c, CertCyan, 1f)).Text(title).FontSize(7f).Bold().FontColor(Colors.White);
                foreach (var name in names)
                    t.Cell().Element(c => CertBox(c, "#FFFFFF", 1f)).Text(name).FontSize(7f);
            });
        }

        /// <summary>بيان نجاح (أو رسوب في الدور الثاني) لكل تلميذ، كما في صفحات "بيان نجاح 1/2/3". الشهادات نفسها (Certificates) نصف ورقة A4 ‏portrait لكل تلميذ، شهادتان في الصفحة.</summary>
        public static IDocument SuccessStatement(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, "بيان نجاح", PageSizes.A4, column =>
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var r = row.Result;
                    if (i > 0) column.Item().PageBreak();
                    var heading = period == Period.SecondRound
                        ? (r.Outcome == Outcome.Passed ? "بيان نجاح الدور الثاني" : "بيان رسوب الدور الثاني")
                        : "بيان نجاح " + (period == Period.MidYear ? "نصف العام" : "آخر العام");
                    column.Item().PaddingTop(12).AlignCenter().Text(heading).FontSize(17).Bold().FontColor(Primary);
                    var birth = Student.BirthDate(row.Student.NationalId);
                    column.Item().PaddingTop(10).Background(Light).Padding(10).Column(c =>
                    {
                        c.Item().Text("اسم التلميذ / " + row.Student.Name).FontSize(15).Bold();
                        c.Item().Text($"{Grades.Name(grade)} | رقم الجلوس: {row.Student.SeatNumber} | الفصل: {row.Student.Class}" +
                            (birth == null ? "" : $" | تاريخ الميلاد: {birth.Value:dd/MM/yyyy}"));
                    });
                    column.Item().PaddingTop(10).Text(
                        $"بالكشف في سجلات المدرسة وُجد أن التلميذ مقيد بالمدرسة بال{Grades.Name(grade)}، وبيان نتيجته ({PeriodName(period)}) كالآتي:");
                    column.Item().PaddingTop(10).Element(e => Table(e,
                        new[] { ("المادة", 3f), ("الدرجة", 1.2f), ("النهاية العظمى", 1.2f), ("التقدير", 1.6f), ("الإجراء", 1.8f) },
                        r.Subjects.OrderBy(s => CertificateGroup(s)).Select(s => new[]
                        {
                            s.Subject.Name, s.Complete ? s.Score.ToString() : "—", FmtMax(s.Subject.MaxTotal),
                            s.Complete ? s.Level : "لم يرصد", s.Complete ? s.Procedure : ""
                        })));
                    column.Item().PaddingTop(12).Border(1.5f).BorderColor(Primary).Padding(10).Column(x =>
                    {
                        x.Item().Row(y =>
                        {
                            y.RelativeItem().Text($"المجموع: {r.Total} من {FmtMax(r.TotalMax)}").FontSize(13).Bold();
                            y.RelativeItem().AlignCenter().Text("التقدير: " + r.TotalLevel).FontSize(13).Bold();
                        });
                        if (r.Total.IsNumber)
                        {
                            x.Item().PaddingTop(6).Text("المجموع بالحروف: " + ArabicWords.TotalWords(r.Total.Value));
                            x.Item().Text($"النسبة المئوية: {Percent(r.Total.Value * 100m / r.TotalMax)}");
                        }
                        x.Item().PaddingTop(4).Text("النتيجة: " + (row.FinalDecision != "" ? row.FinalDecision : r.OutcomeText) +
                            (period == Period.MidYear && r.AttendanceFailed ? " (عدم تحقيق نسبة الحضور)" : "")).Bold();
                    });
                    column.Item().PaddingTop(10).Text("وقد استُخرج هذا البيان بناءً على طلب ولي الأمر");
                    NamedSignatures(column, school);
                }
            });

        private static void SeatLabelCell(TableDescriptor table, SchoolInfo school, string name, int seat, int committee, string klass, bool secondRound)
        {
            table.Cell().ShowEntire().Padding(4).Border(1.5f).BorderColor(Primary).Padding(8).Height(132).Column(c =>
            {
                c.Item().AlignCenter().Text(school.School).FontSize(9);
                c.Item().AlignCenter().Text(name).FontSize(12).Bold();
                c.Item().AlignCenter().Text(seat.ToString()).FontSize(28).Bold().FontColor(Primary);
                c.Item().AlignCenter().Text($"لجنة رقم {committee}" + (klass == "" ? "" : $" | فصل {klass}") +
                    (secondRound ? " | الدور الثاني" : "") +
                    (school.CommitteeLocation == "" ? "" : $" | مقر اللجنة: {school.CommitteeLocation}"));
            });
        }

        public static IDocument SeatLabels(SchoolInfo school, int grade, IReadOnlyList<Student> students) =>
            Document(school, "أرقام الجلوس - " + Grades.Name(grade), PageSizes.A4, column =>
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(d => { d.RelativeColumn(); d.RelativeColumn(); });
                    foreach (var s in students) SeatLabelCell(table, school, s.Name, s.SeatNumber, s.Committee, s.Class, false);
                }));

        /// <summary>ترتيب تلاميذ الدور الثاني وأرقام جلوسهم ولجانهم (كما في "بيانات دور ثان": مربع مستقل يبدأ من رقم يحدده المستخدم).</summary>
        private static List<(ResultRow Row, int Seat, int Committee)> SecondRoundSeats(
            IReadOnlyList<ResultRow> rows, int seatStart, int perCommittee)
        {
            var start = seatStart < 1 ? 1 : seatStart;
            var size = perCommittee < 1 ? 30 : perCommittee;
            return rows.Where(r => r.Result.Outcome == Outcome.SecondRound)
                .OrderBy(r => r.Student.SeatNumber).ThenBy(r => r.Student.Name, Comparer<string>.Create(Database.CompareArabicNames))
                .Select((r, i) => (r, start + i, i / size + 1)).ToList();
        }

        public static IDocument SecondRoundLabels(SchoolInfo school, int grade, IReadOnlyList<ResultRow> rows, int seatStart, int perCommittee) =>
            Document(school, "أرقام جلوس الدور الثاني - " + Grades.Name(grade), PageSizes.A4, column =>
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(d => { d.RelativeColumn(); d.RelativeColumn(); });
                    foreach (var (row, seat, committee) in SecondRoundSeats(rows, seatStart, perCommittee))
                        SeatLabelCell(table, school, row.Student.Name, seat, committee, row.Student.Class, true);
                }));

        /// <summary>كشوف مناداة الدور الثاني مع علامة (√) أمام مواد الدور الثاني لكل تلميذ، كما في "مناداة ثانى".</summary>
        public static IDocument SecondRoundCommittees(SchoolInfo school, int grade, IReadOnlyList<ResultRow> rows, int seatStart, int perCommittee) =>
            Document(school, "كشوف مناداة الدور الثاني - " + Grades.Name(grade), PageSizes.A4.Landscape(), column =>
            {
                var subjects = Grades.DisplaySubjects(grade, school);
                var columns = new List<(string, float)> { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 2.6f) };
                columns.AddRange(subjects.Select(s => (s.Name, 1f)));
                var first = true;
                foreach (var group in SecondRoundSeats(rows, seatStart, perCommittee).GroupBy(x => x.Committee))
                {
                    if (!first) column.Item().PageBreak();
                    first = false;
                    column.Item().PaddingVertical(6).Text($"لجنة رقم {group.Key}    ({group.Count()} تلميذ)    -    الدور الثاني").FontSize(13).Bold();
                    column.Item().Element(c => Table(c, columns, group.Select((x, i) =>
                    {
                        var required = new HashSet<string>(GradeEngine.SecondRoundSubjects(x.Row.Result).Select(s => s.Key));
                        var values = new List<string> { (i + 1).ToString(), x.Seat.ToString(), x.Row.Student.Name };
                        values.AddRange(subjects.Select(d =>
                        {
                            var result = Grades.FindResult(x.Row.Result, d);
                            return result != null && (required.Contains(result.Subject.Key)) ? "√" : "";
                        }));
                        return values.ToArray();
                    })));
                }
            });

        /// <summary>
        /// كشوف المناداة لكل الصفوف: تُطبع الصفوف أزواجاً (الأول+الثاني، الثالث+الرابع، الخامس+السادس)،
        /// ولكل لجنة صفحة A4 كاملة. الجدول مرتب بالأدراج: كل سطر = درج واحد فيه تلميذ من الصف الأول
        /// في الزوج وتلميذ من الصف الثاني بنفس رقم الدرج. الجدول يُفرد لآخر الورقة: سطوره تتمدد لو العدد
        /// قليل، وتضيق أحجامها لو العدد كبير. الصف الذي ليس له تلاميذ في اللجنة لا يُذكر لها عمود ولا عنوان.
        /// </summary>
        public static IDocument CommitteeCallLists(SchoolInfo school, IReadOnlyDictionary<int, List<Student>> byGrade)
        {
            return Document(school, "كشف مناداة", PageSizes.A4, column =>
            {
                var first = true;
                foreach (var pair in GradePairs())
                {
                    var gradeA = pair[0];
                    var gradeB = pair[1];
                    var studentsA = Seated(byGrade, gradeA);
                    var studentsB = Seated(byGrade, gradeB);
                    if (studentsA.Count == 0 && studentsB.Count == 0) continue;

                    var committees = studentsA.Select(x => x.Committee).Concat(studentsB.Select(x => x.Committee))
                        .Where(c => c > 0).Distinct().OrderBy(c => c).ToList();

                    foreach (var committee in committees)
                    {
                        var desksA = DesksOf(studentsA, committee);
                        var desksB = DesksOf(studentsB, committee);
                        // الصفوف الموجودة فعلاً في هذه اللجنة فقط: الصف اللي ملهوش تلاميذ هنا ما يتذكرش خالص
                        var present = new List<(int Grade, Dictionary<int, Student> Desks)>();
                        if (desksA.Count > 0) present.Add((gradeA, desksA));
                        if (desksB.Count > 0) present.Add((gradeB, desksB));
                        if (present.Count == 0) continue;

                        if (!first) column.Item().PageBreak();
                        first = false;

                        var desks = present.Max(p => p.Desks.Keys.Where(k => k != int.MaxValue).DefaultIfEmpty(0).Max());
                        var longest = present.SelectMany(p => p.Desks.Values)
                            .Select(x => (x.DisplayName ?? "").Length).DefaultIfEmpty(0).Max();
                        var metrics = CallListMetrics(desks, longest, present.Count);

                        column.Item().ShowEntire().Column(page =>
                        {
                            page.Item().AlignCenter().Text($"لجنة رقم {committee}").FontSize(26).Bold().FontColor(Primary);
                            page.Item().PaddingTop(4).PaddingBottom(6)
                                .Element(c => CallListDeskTable(c, present, desks, metrics));
                            page.Item().PaddingTop(5).AlignCenter().Text(string.Join("    •    ",
                                    present.Select(p => $"{Grades.Name(p.Grade)}: {p.Desks.Count} تلميذ" +
                                                         $" (أرقام الجلوس {p.Desks.Values.Min(m => m.SeatNumber)} – {p.Desks.Values.Max(m => m.SeatNumber)})")))
                                .FontSize(10).Bold().FontColor(Colors.Grey.Darken2);
                        });
                    }
                }
            }, margin: 16f);
        }

        /// <summary>مقاسات كشف المناداة: ارتفاع السطر وخطه حسب عدد الأدراج حتى يُفرد الجدول لآخر الورقة.</summary>
        private static (float Font, float RowHeight, float HeadFont) CallListMetrics(int rows, int longestName, int gradeCount)
        {
            // ارتفاع ورقة A4 = 841.89 نقطة، ونطرح منه: الهوامش + ديباجة المدرسة + التذييل +
            // عنوان اللجنة + سطر إجمالي التلاميذ + هامش أمان. الرقم الناتج هو المساحة الحقيقية
            // المتاحة للجدول كله (رؤوس + سطور)، فلا يمكن أن يفيض الجدول عن الورقة أصلاً.
            const float pageHeight = 841.89f;
            const float margins = 32f;       // هامش الصفحة أعلى وأسفل (16 + 16)
            const float letterhead = 68f;    // ديباجة المدرسة + عنوان «كشف مناداة»
            const float footer = 16f;        // تذييل الترقيم
            const float committeeTitle = 46f;
            const float summaryLine = 20f;
            const float safety = 12f;

            var count = Math.Max(rows, 1);
            var scale = Math.Max(0.5f, Math.Min(1f, SafetyScale));
            var budget = (pageHeight - margins - letterhead - footer - committeeTitle - summaryLine - safety) * scale;

            // حجم خط الرؤوس أولاً، ثم نطرح ارتفاع صفَّي الرأس من ميزانية السطور
            var headFont = Math.Max(7f, Math.Min(13f, 260f / count + 6f));
            var headRows = headFont * 2.4f + headFont * 2.0f + 6f;
            var available = Math.Max(60f, budget - headRows);

            var rowHeight = Math.Max(10f, Math.Min(96f, available / count));
            // ارتفاع السطر = 1.35 × حجم الخط تقريباً؛ نترك هامشاً إضافياً حتى لا يتجاوز النص الخلية
            var font = Math.Max(4.6f, Math.Min(17f, rowHeight / 1.55f));
            // أطول اسم لازم يفضل في سطر واحد داخل عمود الاسم (تقدير متحفظ لعرض الحروف العربية)
            var nameWidth = gradeCount >= 2 ? 175f : 320f;
            var byName = nameWidth / Math.Max(1f, longestName * 0.52f);
            font = Math.Min(font, Math.Max(4.8f, byName));
            return (font, rowHeight, headFont);
        }

        /// <summary>تلاميذ صف واحد الموزّعين على لجان (بلا غير الموزّعين).</summary>
        private static List<Student> Seated(IReadOnlyDictionary<int, List<Student>> byGrade, int grade) =>
            byGrade.TryGetValue(grade, out var list)
                ? list.Where(x => x.Committee > 0).ToList()
                : new List<Student>();

        /// <summary>أدراج لجنة واحدة: رقم الدرج ← التلميذ الجالس عليه في هذا الصف.</summary>
        private static Dictionary<int, Student> DesksOf(IEnumerable<Student> students, int committee) =>
            students.Where(x => x.Committee == committee)
                .GroupBy(x => x.Desk > 0 ? x.Desk : int.MaxValue)
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.SeatNumber).First());

        /// <summary>
        /// جدول اللجنة مرتباً بالأدراج: عمود الدرج ثم أعمدة كل صف موجود (اسم + رقم جلوس [ + الديانة لو صف واحد]).
        /// فوق أعمدة كل صف عنوانه الكبير، والسطور تتمدد لآخر الورقة.
        /// </summary>
        private static void CallListDeskTable(IContainer container, List<(int Grade, Dictionary<int, Student> Desks)> present,
            int desks, (float Font, float RowHeight, float HeadFont) metrics)
        {
            var paired = present.Count >= 2;
            container.Table(table =>
            {
                table.ColumnsDefinition(d =>
                {
                    d.RelativeColumn(0.6f);
                    foreach (var _ in present)
                    {
                        d.RelativeColumn(2.7f);
                        d.RelativeColumn(1.0f);
                        if (!paired) d.RelativeColumn(0.85f);
                    }
                });

                table.Header(h =>
                {
                    // الصف الأول: اسم الصف كبير وواضح فوق أعمدة صفه
                    h.Cell().Element(c => CallListHeadCell(c, metrics.HeadFont * 2.4f, true))
                        .Text("الدرج").FontSize(metrics.HeadFont).Bold().FontColor(Colors.White);
                    foreach (var (grade, _) in present)
                        h.Cell().ColumnSpan((uint)(paired ? 2 : 3)).Element(c => CallListHeadCell(c, metrics.HeadFont * 2.4f, true))
                            .Text(Grades.Name(grade)).FontSize(metrics.HeadFont + 1.5f).Bold().FontColor(Colors.White);
                    // الصف الثاني: عناوين الأعمدة
                    h.Cell().Element(c => CallListHeadCell(c, metrics.HeadFont * 2.0f, false));
                    foreach (var _ in present)
                    {
                        h.Cell().Element(c => CallListHeadCell(c, metrics.HeadFont * 2.0f, false))
                            .Text("الاسم").FontSize(metrics.HeadFont).Bold().FontColor(Colors.White);
                        h.Cell().Element(c => CallListHeadCell(c, metrics.HeadFont * 2.0f, false))
                            .Text("رقم الجلوس").FontSize(metrics.HeadFont).Bold().FontColor(Colors.White);
                        if (!paired)
                            h.Cell().Element(c => CallListHeadCell(c, metrics.HeadFont * 2.0f, false))
                                .Text("الديانة").FontSize(metrics.HeadFont).Bold().FontColor(Colors.White);
                    }
                });

                for (var desk = 1; desk <= desks; desk++)
                {
                    var shade = desk % 2 == 0;
                    table.Cell().Element(c => CallListBodyCell(c, shade, metrics.RowHeight)).AlignCenter()
                        .Text(desk.ToString()).FontSize(metrics.Font + 0.5f).Bold();
                    foreach (var (_, members) in present)
                    {
                        members.TryGetValue(desk, out var student);
                        // تلميذ الدمج يظهر اسمه بين قوسين
                        table.Cell().Element(c => CallListBodyCell(c, shade, metrics.RowHeight)).AlignRight().PaddingHorizontal(2)
                            .Text(student == null ? "" : student.DisplayName).FontSize(metrics.Font);
                        table.Cell().Element(c => CallListBodyCell(c, shade, metrics.RowHeight)).AlignCenter()
                            .Text(student == null || student.SeatNumber == 0 ? "" : student.SeatNumber.ToString()).FontSize(metrics.Font);
                        if (!paired)
                            table.Cell().Element(c => CallListBodyCell(c, shade, metrics.RowHeight)).AlignCenter()
                                .Text(student?.Religion ?? "").FontSize(metrics.Font);
                    }
                }
            });
        }

        private static IContainer CallListHeadCell(IContainer c, float height, bool gradeRow) =>
            c.MinHeight(height).Border(0.7f).BorderColor(Colors.White).Padding(2)
                .Background(gradeRow ? Primary : "#1B6679").AlignCenter().AlignMiddle();

        private static IContainer CallListBodyCell(IContainer c, bool shade, float height) =>
            c.MinHeight(height).Border(0.7f).BorderColor(Colors.Grey.Lighten1)
                .Background(shade ? Light : "#FFFFFF").Padding(1).AlignMiddle();

        /// <summary>أزواج الصفوف المطبوعة معاً: الأول+الثاني، الثالث+الرابع، الخامس+السادس.</summary>
        public static IEnumerable<int[]> GradePairs()
        {
            for (var grade = 1; grade <= 6; grade += 2) yield return new[] { grade, grade + 1 };
        }

        /// <summary>هل كل الصفوف التي فيها تلاميذ موزّعة على لجان؟ (لا تُطبع الكشوف قبل ذلك).</summary>
        public static List<int> UngradedSeating(IReadOnlyDictionary<int, List<Student>> byGrade) =>
            byGrade.Where(kv => kv.Value.Count > 0 && kv.Value.Any(s => s.Committee == 0))
                .Select(kv => kv.Key).OrderBy(g => g).ToList();

        /// <summary>حجم خط مناسب لأطول اسم في اللجنة (حتى لا يلتف الاسم على سطرين).</summary>
        /// <summary>حجم الخط يتدرّج مع طول أطول اسم: كل ما الاسم يطول الخط يصغر ليبقى السطر واحداً.</summary>
        private static float CallListFontSize(int longest)
        {
            if (longest <= 14) return 10f;
            if (longest <= 18) return 9.5f;
            if (longest <= 22) return 9f;
            if (longest <= 27) return 8.5f;
            if (longest <= 32) return 8f;
            return 7.5f;
        }

        /// <summary>مطبوعات الدور الثاني في ملف واحد: أرقام الجلوس أولاً ثم كشوف المناداة بعلامة (√) أمام مواد الدور الثاني.</summary>
        public static IDocument SecondRoundPack(SchoolInfo school, int grade, IReadOnlyList<ResultRow> rows, int seatStart, int perCommittee) =>
            Document(school, "الدور الثاني - أرقام وكشوف " + Grades.Name(grade), PageSizes.A4, column =>
            {
                var seats = SecondRoundSeats(rows, seatStart, perCommittee);
                column.Item().PaddingBottom(6).Text("أرقام جلوس الدور الثاني").FontSize(13).Bold().FontColor(Primary);
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(d => { d.RelativeColumn(); d.RelativeColumn(); });
                    foreach (var (row, seat, committee) in seats) SeatLabelCell(table, school, row.Student.Name, seat, committee, row.Student.Class, true);
                });
                column.Item().PageBreak();
                var subjects = Grades.DisplaySubjects(grade, school);
                var columns = new List<(string, float)> { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 2.6f) };
                columns.AddRange(subjects.Select(s => (s.Name, 1f)));
                var first = true;
                foreach (var group in seats.GroupBy(x => x.Committee))
                {
                    if (!first) column.Item().PageBreak();
                    first = false;
                    column.Item().PaddingVertical(6).Text($"لجنة رقم {group.Key}    ({group.Count()} تلميذ)    -    الدور الثاني").FontSize(13).Bold();
                    column.Item().Element(c => Table(c, columns, group.Select((x, i) =>
                    {
                        var required = new HashSet<string>(GradeEngine.SecondRoundSubjects(x.Row.Result).Select(s => s.Key));
                        var values = new List<string> { (i + 1).ToString(), x.Seat.ToString(), x.Row.Student.Name };
                        values.AddRange(subjects.Select(d =>
                        {
                            var result = Grades.FindResult(x.Row.Result, d);
                            return result != null && required.Contains(result.Subject.Key) ? "√" : "";
                        }));
                        return values.ToArray();
                    })));
                }
            });

        public static IDocument TopTen(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"أوائل {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4, column =>
            {
                column.Item().PaddingTop(10).Element(c => Table(c,
                    new[] { ("الترتيب", 1f), ("الاسم", 3.5f), ("رقم الجلوس", 1.2f), ("المجموع", 1.2f) },
                    rows.Where(r => r.Result.Rank >= 1 && r.Result.Rank <= 10).OrderBy(r => r.Result.Rank).Select(r => new[]
                    {
                        r.Result.Rank.ToString(), r.Student.Name, r.Student.SeatNumber.ToString(), r.Result.Total.ToString()
                    })));
                Signatures(column, school);
            });

        /// <summary>
        /// شيت الدور الثاني: نفس تعريف الأعمدة المدمج الذي تقرأه شاشة «الدور الثاني» (مصدر واحد)،
        /// ٥٠ اسماً في الصفحة لأن بياناته قليلة، وترقيم الصفحات بدائرة كبيرة كشيتَي الفصلين،
        /// وكل الأعمدة تُطبع دائماً كما في الشيت الورقي.
        /// </summary>
        public static IDocument SecondRoundSheet(SchoolInfo school, int grade, IReadOnlyList<ResultRow> rows, IReadOnlyList<SubjectConfig> configs = null)
        {
            Setup();
            var cols = SheetLayout.SecondRound(school, grade, configs).Select(c => new SheetCol
            {
                Key = c.Key, Band = c.Band, Group = c.Subject, Subject = c.Term,
                Title = c.Title, Max = c.Max, Min = c.Min, Slant = c.Slant,
                TinyValues = c.TinyValues, Alarm = c.Alarm, Width = c.Width, Value = c.Value
            }).ToList();
            const int perPage = 50;
            var font = grade <= 3 ? 9f : 8.5f;
            // ورقة مريحة تكفي ٥٠ صفاً + الترويسة المدوّرة + تذييل الترقيم، والاسم ما ينزلش سطرين
            var size = new PageSize(59.4f, 45f, Unit.Centimetre);
            return Document(school, "شيت الدور الثاني — " + Grades.Name(grade), size, column =>
            {
                if (rows.Count == 0)
                {
                    column.Item().PaddingTop(20).AlignCenter().Text("لا يوجد تلاميذ في هذا الصف").FontSize(12);
                    return;
                }
                for (var start = 0; start < rows.Count; start += perPage)
                {
                    if (start > 0) column.Item().PageBreak();
                    var chunk = rows.Skip(start).Take(perPage).ToList();
                    column.Item().Element(c => SheetTable(c, cols, chunk, font, 2f, start + 1, true));
                }
                Signatures(column, school);
            }, margin: 12f, sheetBadge: true);
        }

        public static IDocument SecondRoundList(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, "كشف الدور الثاني - " + Grades.Name(grade), PageSizes.A4.Landscape(), column =>
            {
                var list = rows.Where(r => r.Result.Outcome == Outcome.SecondRound).ToList();
                column.Item().PaddingTop(10).Element(c => Table(c,
                    new[] { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 3f), ("حالة القيد", 1f), ("مواد الدور الثاني", 4f), ("نتيجة الدور الثاني", 1.6f), ("القرار النهائي", 1.8f) },
                    list.Select((r, i) => new[]
                    {
                        (i + 1).ToString(), r.Student.SeatNumber.ToString(), r.Student.Name, r.Student.Status,
                        r.Result.SecondRoundSubjectsText +
                            (r.Result.AttendanceFailed ? " (بسبب عدم تحقيق نسبة الحضور)" : ""),
                        r.SecondRound == "غير مكتمل" ? "لم ترصد بعد" : r.SecondRound,
                        r.SecondRound == "غير مكتمل" ? "" : r.FinalDecision
                    })));
                Signatures(column, school);
            });

        /// <summary>كشف تنسيق الإعدادية للصف السادس: ناجحو الدورين بقوائم منفصلة، كما في "كشف اعدادى" و"كشف اعدادى2".</summary>
        public static IDocument PreparatoryList(SchoolInfo school, int grade, IReadOnlyList<ResultRow> rows) =>
            Document(school, "كشف تنسيق الإعدادية - " + Grades.Name(grade), PageSizes.A4.Landscape(), column =>
            {
                void Section(string title, IEnumerable<ResultRow> list)
                {
                    var items = list.ToList();
                    column.Item().PaddingTop(10).Text($"{title} ({items.Count})").FontSize(14).Bold().FontColor(Primary);
                    column.Item().PaddingTop(6).Element(c => Table(c,
                        new[] { ("م", 0.6f), ("رقم الجلوس", 1.1f), ("الاسم", 3.4f), ("تاريخ الميلاد", 1.5f), ("المجموع", 1.1f), ("التقدير", 1.3f), ("الإجراء", 1.6f), ("ملاحظات", 1.4f) },
                        items.Select((r, i) =>
                        {
                            var birth = Student.BirthDate(r.Student.NationalId);
                            return new[]
                            {
                                (i + 1).ToString(), r.Student.SeatNumber.ToString(), r.Student.Name,
                                birth == null ? "" : birth.Value.ToString("dd/MM/yyyy"),
                                r.Result.Total.ToString(), r.Result.TotalLevel, r.Result.GeneralProcedure, r.Student.Status
                            };
                        })));
                }
                Section("تنسيق إعدادية - ناجح الدور الأول", rows.Where(r => r.Result.Outcome == Outcome.Passed));
                Section("تنسيق إعدادية - ناجح الدور الثاني", rows.Where(r => r.Result.Outcome == Outcome.SecondRound && r.SecondRound == "ناجح"));
                NamedSignatures(column, school);
            });

        /// <summary>توزيع درجات الامتحان (استمارة 65٪): مقيدون وغائبون وحاضرون وناجحون في الامتحان التحريري لكل مادة.</summary>
        public static IDocument ExamDistribution(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"توزيع درجات الامتحان (65٪) - {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4.Landscape(), column =>
            {
                var subjects = Grades.DisplaySubjects(grade, school);
                column.Item().PaddingTop(10).Element(c => Table(c,
                    new[] { ("المادة", 2.6f), ("مقيدون", 1f), ("غائب في الامتحان", 1.4f), ("حاضر", 1f), ("ناجح في الامتحان (30٪ فأكثر)", 1.8f), ("نسبة نجاح الامتحان", 1.5f) },
                    subjects.Select(subject =>
                    {
                        var exams = rows.Select(r => Grades.FindResult(r.Result, subject))
                            .Where(s => s != null && (period == Period.MidYear ? s.First : s.Second).Exam.IsNumberOrAbsent)
                            .Select(s => (period == Period.MidYear ? s.First : s.Second).Exam).ToList();
                        var absent = exams.Count(e => e.IsAbsent);
                        var present = exams.Count(e => e.IsNumber);
                        // بوابة الامتحان: 30% من درجة الامتحان (60% من النهاية العظمى الفعلية للمادة)
                        var passed = rows.Select(r => Grades.FindResult(r.Result, subject))
                            .Count(s2 => s2 != null && (period == Period.MidYear ? s2.First : s2.Second).Exam.IsNumber
                                && (period == Period.MidYear ? s2.First : s2.Second).Exam.Value >= s2.Subject.MaxTotal * 0.18m);
                        return new[]
                        {
                            subject.Name, rows.Count.ToString(), absent.ToString(), present.ToString(), passed.ToString(),
                            present == 0 ? "—" : Percent(passed * 100m / present)
                        };
                    })));
                NamedSignatures(column, school);
            });

        public static IDocument Statistics(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"إحصاء {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4.Landscape(), column =>
            {
                var levels = new[] { Levels.Fail, Levels.Acceptable, Levels.Good, Levels.VeryGood, Levels.Excellent };
                var columns = new List<(string, float)> { ("المادة", 2.2f), ("مرصود", 1f), ("غائب", 1f), ("ناجح", 1f), ("راسب", 1f), ("نسبة النجاح", 1.2f) };
                columns.AddRange(levels.Select(l => (l, 1f)));
                column.Item().PaddingTop(10).Element(c => Table(c, columns, Grades.DisplaySubjects(grade, school).Select(subject =>
                {
                    var list = rows.Select(r => Grades.FindResult(r.Result, subject)).Where(s => s != null && s.Complete).ToList();
                    var absent = list.Count(s => s.Level == Levels.Absent);
                    var passed = list.Count(s => !s.Failed);
                    var present = list.Count - absent;
                    var values = new List<string>
                    {
                        subject.Name, list.Count.ToString(), absent.ToString(), passed.ToString(), (present - passed).ToString(),
                        present == 0 ? "—" : Percent(passed * 100m / present)
                    };
                    values.AddRange(levels.Select(l => subject.Kind == SubjectKind.Core || subject.Kind == SubjectKind.Language
                        ? list.Count(s => s.Level == l).ToString() : "—"));
                    return values.ToArray();
                })));
                column.Item().PaddingTop(14).Text(
                    $"المقيدون: {rows.Count}    ناجح: {rows.Count(r => r.Result.Outcome == Outcome.Passed)}    " +
                    $"دور ثان / علاجي: {rows.Count(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial)}    " +
                    $"غير مكتمل: {rows.Count(r => r.Result.Outcome == Outcome.Incomplete)}").FontSize(12).Bold();

                // قسم الدور الثاني كما في "احصاء ثانى" و"احصاء الدورين"
                var second = rows.Where(r => r.Result.Outcome == Outcome.SecondRound ||
                    r.SecondRound == "ناجح" || r.FinalDecision.StartsWith("ناجح و منقول")).ToList();
                if (period == Period.Annual && second.Count > 0)
                {
                    int Count(Func<ResultRow, bool> f, string gender) =>
                        second.Count(r => f(r) && (gender == "" || r.Student.Gender == gender));
                    var passed2 = Count(r => r.SecondRound == "ناجح", "");
                    var present2 = second.Count(r => !r.Result.OverallAbsent);
                    column.Item().PaddingTop(16).Text("إحصاء الدور الثاني").FontSize(14).Bold().FontColor(Primary);
                    column.Item().PaddingTop(6).Element(c => Table(c,
                        new[] { ("البيان", 3.4f), ("بنون", 1.2f), ("بنات", 1.2f), ("جملة", 1.2f) },
                        new[]
                        {
                            new[] { "مقيدون للدور الثاني", Count(r => true, "ذكر").ToString(), Count(r => true, "أنثى").ToString(), second.Count.ToString() },
                            new[] { "غائبون (غياب كلي)", Count(r => r.Result.OverallAbsent, "ذكر").ToString(), Count(r => r.Result.OverallAbsent, "أنثى").ToString(), second.Count(r => r.Result.OverallAbsent).ToString() },
                            new[] { "حاضرون", Count(r => !r.Result.OverallAbsent, "ذكر").ToString(), Count(r => !r.Result.OverallAbsent, "أنثى").ToString(), present2.ToString() },
                            new[] { "ناجحون في الدور الثاني", Count(r => r.SecondRound == "ناجح", "ذكر").ToString(), Count(r => r.SecondRound == "ناجح", "أنثى").ToString(), passed2.ToString() },
                            new[] { "راسب وباق للإعادة", Count(r => r.FinalDecision == "راسب وباق للإعادة", "ذكر").ToString(), Count(r => r.FinalDecision == "راسب وباق للإعادة", "أنثى").ToString(), second.Count(r => r.FinalDecision == "راسب وباق للإعادة").ToString() },
                            new[] { "ناجح بحكم القانون", Count(r => r.FinalDecision == "ناجح بحكم القانون", "ذكر").ToString(), Count(r => r.FinalDecision == "ناجح بحكم القانون", "أنثى").ToString(), second.Count(r => r.FinalDecision == "ناجح بحكم القانون").ToString() },
                            new[] { "موقوف قيده", Count(r => r.FinalDecision == "موقوف قيده", "ذكر").ToString(), Count(r => r.FinalDecision == "موقوف قيده", "أنثى").ToString(), second.Count(r => r.FinalDecision == "موقوف قيده").ToString() },
                            new[] { "يحول إلى مهني", Count(r => r.FinalDecision == "يحول إلى مهني", "ذكر").ToString(), Count(r => r.FinalDecision == "يحول إلى مهني", "أنثى").ToString(), second.Count(r => r.FinalDecision == "يحول إلى مهني").ToString() },
                            new[] { "نسبة نجاح الدور الثاني", "", "", present2 == 0 ? "—" : Percent(passed2 * 100m / present2) }
                        }));
                    column.Item().PaddingTop(10).Text("غياب المواد في الدور الثاني").FontSize(12).Bold();
                    column.Item().PaddingTop(4).Element(c => Table(c,
                        new[] { ("المادة", 3f), ("عدد الغائبين", 1.4f) },
                        Grades.DisplaySubjects(grade, school).Select(subject => new[]
                        {
                            subject.Name,
                            second.Count(r => { var s = Grades.FindResult(r.Result, subject); return s != null && s.Complete && s.Score.IsAbsent; }).ToString()
                        })));
                }
                NamedSignatures(column, school);
            });
        /// <summary>
        /// إحصاء مستويات المواد كما في "احصاء مواد نصف/اخر" بالإكسل: ملخص الصف (مقيدون/حاضرون/غائبون/
        /// ناجحون) بنون وبنات، ثم لكل مادة عدد الحاضرين وتوزيع المستويات (يفوق التوقعات/يمتلك المهارات/
        /// يحتاج دعم/لم يتقن/غ) مع النسب من الحاضرين، والدين والأنشطة بتصنيف اجتاز/لم يجتز/غ.
        /// </summary>
        public static IDocument SubjectLevels(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows, IReadOnlyList<SubjectConfig> configs = null) =>
            Document(school, $"إحصاء مستويات المواد {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4.Landscape(), column =>
            {
                string Pct(int n, int d) => d == 0 ? "—" : Percent(n * 100m / d);
                string GenderCount(Func<ResultRow, bool> f, string gender) =>
                    rows.Count(r => f(r) && (gender == "" || r.Student.Gender == gender)).ToString();
                string GenderPct(Func<ResultRow, bool> f, string gender) =>
                    Pct(rows.Count(r => f(r) && r.Student.Gender == gender),
                        rows.Count(r => !r.Result.OverallAbsent && r.Student.Gender == gender));

                column.Item().PaddingTop(10).Text("ملخص الصف").FontSize(13).Bold().FontColor(Primary);
                column.Item().PaddingTop(6).Element(c => Table(c,
                    new[] { ("البيان", 3.4f), ("بنون", 1.2f), ("بنات", 1.2f), ("جملة", 1.2f) },
                    new[]
                    {
                        new[] { "مقيدون", GenderCount(r => true, "ذكر"), GenderCount(r => true, "أنثى"), rows.Count.ToString() },
                        new[] { "حاضرون", GenderCount(r => !r.Result.OverallAbsent, "ذكر"), GenderCount(r => !r.Result.OverallAbsent, "أنثى"), rows.Count(r => !r.Result.OverallAbsent).ToString() },
                        new[] { "غائبون", GenderCount(r => r.Result.OverallAbsent, "ذكر"), GenderCount(r => r.Result.OverallAbsent, "أنثى"), rows.Count(r => r.Result.OverallAbsent).ToString() },
                        new[] { "ناجحون", GenderCount(r => r.Result.Outcome == Outcome.Passed, "ذكر"), GenderCount(r => r.Result.Outcome == Outcome.Passed, "أنثى"), rows.Count(r => r.Result.Outcome == Outcome.Passed).ToString() },
                        new[] { "دور ثان / برنامج علاجي", GenderCount(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial, "ذكر"), GenderCount(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial, "أنثى"), rows.Count(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial).ToString() },
                        new[] { "رصد غير مكتمل", GenderCount(r => r.Result.Outcome == Outcome.Incomplete, "ذكر"), GenderCount(r => r.Result.Outcome == Outcome.Incomplete, "أنثى"), rows.Count(r => r.Result.Outcome == Outcome.Incomplete).ToString() },
                        new[] { "نسبة النجاح ٪", GenderPct(r => r.Result.Outcome == Outcome.Passed, "ذكر"), GenderPct(r => r.Result.Outcome == Outcome.Passed, "أنثى"), Pct(rows.Count(r => r.Result.Outcome == Outcome.Passed), rows.Count(r => !r.Result.OverallAbsent)) }
                    }));

                var stats = Results.CountSubjectLevels(grade, rows, school, configs);
                var levelStats = stats.Where(s => !s.PassFail).ToList();
                if (levelStats.Count > 0)
                {
                    column.Item().PaddingTop(14).Text("إحصاء مستويات المواد").FontSize(13).Bold().FontColor(Primary);
                    column.Item().PaddingTop(6).Element(c => Table(c,
                        new[]
                        {
                            ("المادة", 2.2f), ("عدد الحاضرين", 1.1f),
                            ("يفوق التوقعات", 1.2f), ("٪", 0.8f),
                            ("يمتلك المهارات", 1.2f), ("٪", 0.8f),
                            ("يحتاج دعم", 1.1f), ("٪", 0.8f),
                            ("لم يتقن", 1.1f), ("٪", 0.8f),
                            ("غ", 0.8f), ("النسبة ٪ (يحتاج دعم فأعلى)", 1.5f)
                        },
                        levelStats.Select(s => new[]
                        {
                            s.Subject.Name, s.Present.ToString(),
                            s.Exceeds.ToString(), Pct(s.Exceeds, s.Present),
                            s.HasSkills.ToString(), Pct(s.HasSkills, s.Present),
                            s.NeedsSupport.ToString(), Pct(s.NeedsSupport, s.Present),
                            s.NotMastered.ToString(), Pct(s.NotMastered, s.Present),
                            s.Absent.ToString(),
                            Pct(s.Exceeds + s.HasSkills + s.NeedsSupport, s.Present)
                        })));
                }

                var passFailStats = stats.Where(s => s.PassFail).ToList();
                if (passFailStats.Count > 0)
                {
                    column.Item().PaddingTop(14).Text("الدين والأنشطة (اجتاز / لم يجتز)").FontSize(13).Bold().FontColor(Primary);
                    column.Item().PaddingTop(6).Element(c => Table(c,
                        new[]
                        {
                            ("المادة", 2.6f), ("عدد الحاضرين", 1.2f),
                            ("اجتاز", 1.2f), ("٪", 0.9f),
                            ("لم يجتز", 1.2f), ("٪", 0.9f), ("غ", 0.9f)
                        },
                        passFailStats.Select(s => new[]
                        {
                            s.Subject.Name, s.Present.ToString(),
                            s.Passed.ToString(), Pct(s.Passed, s.Present),
                            s.NotPassed.ToString(), Pct(s.NotPassed, s.Present),
                            s.Absent.ToString()
                        })));
                }

                column.Item().PaddingTop(10).Text(
                    "ملاحظة: تصنيف المستويات من تقدير المادة في الشيت (ممتاز ← يفوق التوقعات، جيد جداً أو جيد ← يمتلك المهارات، " +
                    "مقبول ← يحتاج دعم، دون المستوى ← لم يتقن)، والنسب محسوبة من عدد الحاضرين في كل مادة، " +
                    "وتُستبعد المواد غير مكتملة الرصد من العدّ.").FontSize(9);
                NamedSignatures(column, school);
            });

        // ================= سجلات الكنترول الـ27 (من ملفات إكسل الصفوف الستة) =================
        // قوالب رسمية بنفس نصوص وتصميم أوراق الإكسل الأصلية. وضعان للطباعة:
        // مفرغ (فارغة تُملأ وتُوقَّع يدوياً) وبالبيانات (تُملأ من بيانات أشخاص المدرسة وتوزيع الملاحظين المحفوظ).

        /// <summary>بيانات سجل كنترول عند الطباعة: المدرسة والفترة ووضع التعبئة وما يلزم التعبئة من التلاميذ واللجان والملاحظين.</summary>
        private sealed class RegData
        {
            public SchoolInfo School;
            public Period Period;
            public bool Filled;
            public IReadOnlyList<Student> Students;
            public IReadOnlyList<(int Committee, int From, int To, int Count)> Ranges;
            public IReadOnlyDictionary<int, string[]> Assignment;
        }

        private static string ExamName(Period p) => p switch
        {
            Period.MidYear => "امتحان نصف العام",
            Period.SecondRound => "امتحان الدور الثاني",
            _ => "امتحان آخر العام"
        };

        private static IDocument RegisterDocument(SchoolInfo school, Action<ColumnDescriptor> content, bool landscape = false)
        {
            Setup();
            return QuestPDF.Fluent.Document.Create(doc => doc.Page(page =>
            {
                page.Size(landscape ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(24f);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(11));
                page.Content().Column(content);
                page.Footer().BorderTop(1).BorderColor(Primary).PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Text(Branding.Credit).FontSize(8).FontColor(Colors.Grey.Darken2);
                    row.ConstantItem(90).Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(8));
                        t.Span("صفحة ");
                        t.CurrentPageNumber();
                        t.Span(" من ");
                        t.TotalPages();
                    });
                });
            }));
        }

        /// <summary>ترويسة نموذج: محافظة/إدارة/مدرسة يميناً، والعنوان وسطاً، وتحته نوع الامتحان والعام الدراسي — كما في أوراق الإكسل.</summary>
        private static void RegFormHeader(ColumnDescriptor column, SchoolInfo school, Period period, string title)
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("محافظة " + school.Governorate);
                    c.Item().Text("إدارة " + school.Administration);
                    c.Item().Text("مدرسة " + school.School);
                });
                row.RelativeItem(2).AlignCenter().AlignMiddle().Text(title).FontSize(16).Bold();
                row.RelativeItem();
            });
            column.Item().PaddingTop(4).AlignCenter().Text(ExamName(period)).FontSize(13).Bold();
            column.Item().AlignCenter().Text("العام الدراسي " + school.Year + "م");
            column.Item().PaddingTop(12);
        }

        /// <summary>ترويسة مصغّرة للملصقات: بيانات المدرسة يميناً ونوع الامتحان والعام وسطاً.</summary>
        private static void RegMiniHeader(ColumnDescriptor column, SchoolInfo school, Period period)
        {
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("محافظة " + school.Governorate).FontSize(10);
                    c.Item().Text("إدارة " + school.Administration).FontSize(10);
                    c.Item().Text("مدرسة " + school.School).FontSize(10);
                });
                row.RelativeItem(2).AlignCenter().AlignMiddle().Column(c =>
                {
                    c.Item().AlignCenter().Text(ExamName(period)).FontSize(13).Bold();
                    c.Item().AlignCenter().Text("العام الدراسي " + school.Year + "م").FontSize(10);
                });
                row.RelativeItem();
            });
        }

        private static void RegText(ColumnDescriptor column, string text, float size = 12f, bool bold = false)
        {
            var t = column.Item().PaddingBottom(6).Text(text).FontSize(size);
            if (bold) t.Bold();
        }

        /// <summary>صف حقول تُملأ يدوياً (اليوم : ...... التاريخ : ...) بعروض متساوية أو محددة.</summary>
        private static void RegFields(ColumnDescriptor column, params string[] fields)
        {
            column.Item().PaddingBottom(8).Row(row =>
            {
                foreach (var f in fields) row.RelativeItem().Text(f);
            });
        }

        private static void RegFields(ColumnDescriptor column, (string Text, float Width)[] fields)
        {
            column.Item().PaddingBottom(8).Row(row =>
            {
                foreach (var f in fields) row.RelativeItem(f.Width).Text(f.Text);
            });
        }

        private static IContainer RegHeadCell(IContainer c) =>
            c.Border(0.6f).BorderColor(Colors.Black).Background("#D9D9D9").Padding(4).AlignCenter().AlignMiddle();

        private static IContainer RegCell(IContainer c, float vPad, float fixedHeight = 0f)
        {
            var box = c.Border(0.5f).BorderColor(Colors.Black).Background("#FFFFFF")
                .PaddingTop(vPad).PaddingBottom(vPad).PaddingLeft(4).PaddingRight(4);
            if (fixedHeight > 0) box = box.Height(fixedHeight);
            return box.AlignCenter().AlignMiddle();
        }

        /// <summary>جدول سجل: ترويسات قد تمتد صفين بدمج أعمدة وصفوف (الخلايا الفاضية تحت الرأس المدمج تختفي)، وصفوف نصوص (غالباً فارغة مرقّمة).
        /// fixedRowHeight يجعل كل صفوف الجسم بارتفاع واحد ثابت مهما قلّ النص أو طال.</summary>
        private static void RegTable(IContainer container, float[] widths, (string Text, int Span, int RowSpan)[][] heads, IEnumerable<string[]> rows, float vPad = 5f, float fontSize = 0f, float fixedRowHeight = 0f)
        {
            container.Table(table =>
            {
                table.ColumnsDefinition(d => { foreach (var w in widths) d.RelativeColumn(w); });
                table.Header(h =>
                {
                    foreach (var head in heads)
                        foreach (var cell in head)
                        {
                            var target = h.Cell();
                            if (cell.Span > 1) target = target.ColumnSpan((uint)cell.Span);
                            if (cell.RowSpan > 1) target = target.RowSpan((uint)cell.RowSpan);
                            target.Element(RegHeadCell).Text(cell.Text).Bold();
                        }
                });
                foreach (var row in rows)
                    for (var i = 0; i < widths.Length; i++)
                    {
                        var t = table.Cell().Element(c => RegCell(c, vPad, fixedRowHeight)).Text(i < row.Length ? row[i] : "");
                        if (fontSize > 0) t.FontSize(fontSize);
                    }
            });
        }

        /// <summary>صفوف فارغة مرقّمة في عمود «م» (أو بلا ترقيم عند numberCol سالب).</summary>
        private static IEnumerable<string[]> RegBlankRows(int count, int cols, int start = 1, int numberCol = 0)
        {
            for (var i = 0; i < count; i++)
            {
                var row = new string[cols];
                for (var j = 0; j < cols; j++) row[j] = "";
                if (numberCol >= 0 && numberCol < cols) row[numberCol] = (start + i).ToString();
                yield return row;
            }
        }

        /// <summary>صفوف مرقّمة بعمود أسماء يُملأ من قائمة عند الطباعة بالبيانات.</summary>
        private static IEnumerable<string[]> RegNamedRows(int count, int cols, int nameCol, IReadOnlyList<string> names, bool filled)
        {
            for (var i = 0; i < count; i++)
            {
                var row = new string[cols];
                for (var j = 0; j < cols; j++) row[j] = "";
                row[0] = (i + 1).ToString();
                if (filled && names != null && nameCol >= 0 && nameCol < cols && i < names.Count) row[nameCol] = names[i];
                yield return row;
            }
        }

        /// <summary>نموذج سجل قصير كامل لا ينقسم بين صفحتين (للنماذج التي تتسع لها صفحة).</summary>
        private static void RegForm(ColumnDescriptor column, Action<ColumnDescriptor> form) =>
            column.Item().ShowEntire().Column(form);

        /// <summary>اسم صاحب التوقيع من بيانات المدرسة عند الطباعة بالبيانات، أو فارغاً للنقاط.</summary>
        private static string SignName(RegData d, string title)
        {
            if (!d.Filled) return "";
            return title switch
            {
                "رئيس الكنترول" => d.School.ControlHead,
                "رئيس اللجان" => d.School.CommitteesHead,
                _ => ""
            };
        }

        /// <summary>خطوط «اللجنة :» المرقّمة؛ تُملأ بأسماء أعضاء الكنترول عند الطباعة بالبيانات.</summary>
        private static void RegCommittee(ColumnDescriptor column, RegData d, int count = 3, string heading = "اللجنة :")
        {
            if (heading != "") column.Item().PaddingBottom(4).Text(heading).Bold();
            var members = d.School.ControlMemberList();
            for (var i = 1; i <= count; i++)
            {
                var name = d.Filled && i - 1 < members.Count ? members[i - 1] : "...............................................";
                column.Item().PaddingBottom(7).Text("-" + i + "  " + name);
            }
        }

        /// <summary>توقيعات أسفل النموذج: العنوان فوق خط التوقيع (أو الاسم من بيانات المدرسة عند التعبئة)، من اليمين لليسار كما في إكسل.</summary>
        private static void RegSignatures(ColumnDescriptor column, RegData d, params string[] titles)
        {
            column.Item().PaddingTop(20).Row(row =>
            {
                foreach (var title in titles)
                {
                    var name = SignName(d, title);
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().AlignCenter().Text(title).Bold();
                        c.Item().AlignCenter().PaddingTop(12).Text(name != "" ? name : "....................");
                    });
                }
            });
        }

        /// <summary>سجل الكنترول رقم <paramref name="number"/> (1..27) من فهرس «سجلات الكنترول» في ملفات إكسل الصفوف الستة.
        /// filled=false: قالب مفرغ يُملأ يدوياً. filled=true: يُملأ من بيانات أشخاص المدرسة وتوزيع الملاحظين واللجان المحفوظ.</summary>
        public static IDocument ControlRegister(SchoolInfo school, Period period, int number, bool filled = false,
            IReadOnlyList<Student> students = null,
            IReadOnlyList<(int Committee, int From, int To, int Count)> committeeRanges = null,
            IReadOnlyDictionary<int, string[]> observerAssignment = null)
        {
            var d = new RegData { School = school, Period = period, Filled = filled, Students = students, Ranges = committeeRanges, Assignment = observerAssignment };
            return number switch
            {
                1 => RegCommitteeFormation(d),
                2 => RegCommitteeObservers(d),
                3 => RegWorkPlan(d),
                4 => RegSecurityOfficer(d),
                5 => RegSecurityInstructions(d),
                6 => RegConductInstructions(d),
                7 => RegBarriersDeclaration(d),
                8 => RegAnswerSortingMinutes(d),
                9 => RegSecondedTeachers(d),
                10 => RegSecondedBarriers(d),
                11 => RegSecondedAttendance(d),
                12 => RegExamNumbers(d),
                13 => RegAbsenceForm(d),
                14 => RegDailyAbsence(d),
                15 => RegControlRoomMinutes(d),
                16 => RegQuestionsRoomMinutes(d),
                17 => RegEnvelopeMinutes(d),
                18 => RegModelAnswerMinutes(d),
                19 => RegReceiptMinutes(d),
                20 => RegObservationDistribution(d),
                21 => RegCorrectionDistribution(d),
                22 => RegBellTimes(d),
                23 => RegExtraPapersMinutes(d),
                24 => RegTenPercentReview(d),
                25 => RegCommitteesGuide(d),
                26 => RegCurriculumEndDeclaration(d),
                27 => RegControlCovers(d),
                _ => throw new ArgumentOutOfRangeException(nameof(number))
            };
        }

        // 1) محضر تشكيل لجنة النظام والمراقبة — مضغوط ليدخل كاملاً في صفحة واحدة بالتوقيعات
        private static IDocument RegCommitteeFormation(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                var school = d.School;
                RegFormHeader(column, school, d.Period, "تشكيل لجنة النظام والمراقبة");
                RegText(column, "إنه في يوم ........................ الموافق :  /  /  20 م قد تم تكليف لجنة الكنترول على النحو التالي :", size: 11.5f);
                RegTable(column.Item(), new float[] { 1, 3.2f, 2, 2.6f, 2 },
                    new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("الوظيفة", 1, 1), ("العمل المكلف به", 1, 1), ("التوقيع", 1, 1) } },
                    RegNamedRows(15, 5, 1, school.ControlMemberList(), d.Filled), vPad: 2.5f);
                column.Item().PaddingTop(8);
                RegText(column, "وعلى اللجنة مراعاة الآتي :-", size: 11.5f, bold: true);
                var duties = new[]
                {
                    "الدقة التامة فى مراجعة أسماء الطلبة وبياناتهم الإدارية من واقع الكشوف",
                    "الدقة التامة فى رصد الدرجات لكل طالب والتأكد من الدرجة هى درجته الحقيقية",
                    "تجهيز أوراق الاجابة للسادة معاونى اللجان لتسليمهم للسادة المراقبين قبل بدأ اللجنة",
                    "تسليم أوراق الاجابة بعد نهاية فترة الامتحان والتأكد من أن جميع البيانات كاملة",
                    "تسليم الاوراق للمدرسين الاوائل للتصحيح بالعدد بعد التوقيع",
                    "مراجعة الدرجات قبل الرصد والتأكد من أن جميع الجزئيات مصححة وسليمة",
                    "رصد درجات كل مادة أول بأول ومراجعتها",
                    "المراجعة الرأسية والأفقية مع مراعاة قانون الرفع",
                    "استخراج النتيجة وتسليم صورة لشئون الطلبة وإعلانها"
                };
                for (var i = 0; i < duties.Length; i++)
                    column.Item().PaddingBottom(2).Text((i + 1) + ". " + duties[i]).FontSize(11);
                RegText(column, "وقد قامت اللجنة بالتصديق على ذلك .", size: 11.5f);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 2) تعيين مراقبي اللجان
        private static IDocument RegCommitteeObservers(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "تعيين مراقبي اللجان");
                RegText(column, "إنه في يوم ........................ الموافق :  /  /  20 م قد تم تكليف كل من السادة الآتية أسماؤهم كمراقبي أدوار اللجان :");
                RegTable(column.Item(), new float[] { 1, 3.2f, 2, 2.6f, 2 },
                    new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("الوظيفة", 1, 1), ("العمل المكلف به", 1, 1), ("التوقيع", 1, 1) } },
                    RegNamedRows(10, 5, 1, d.School.ControlMemberList(), d.Filled));
                column.Item().PaddingTop(10);
                RegText(column, "مهام مراقبي اللجان :-", bold: true);
                var duties = new[]
                {
                    "التأكد من سلامة بيانات التلاميذ و جلوس كل طالب في مكانه وهدوء اللجنة من أول يوم في الامتحانات .",
                    "استلام أوراق الإجابة قبل الامتحان بمدة ربع ساعة .",
                    "الالتزام في الدور الذى تشرف عليه .",
                    "بعد انتهاء اللجنة في سلام ... عليك باستلام الأوراق و ترتيبها في كل لجنة و تسلمها بنفسك .",
                    "يداً بيد لحجرة النظام والمراقبة وعدم المغادرة إلا بعد التأكد من سلامة جميع الأوراق .",
                    "توقيع الملاحظين على بيانات التلاميذ واستمارة الغياب ."
                };
                for (var i = 0; i < duties.Length; i++) RegText(column, (i + 1) + ". " + duties[i]);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 3) توزيع خطة العمل داخل الكنترول — كل صفوف عمود «العمل» بارتفاع واحد ثابت مهما قلّ النص أو طال
        private static IDocument RegWorkPlan(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "توزيع خطة العمل داخل الكنترول");
                var works = new[]
                {
                    "فرز أوراق الإجابة وختمها .",
                    "عد أوراق الإجابة ووضعها فى مظاريف الإجابة .",
                    "تسليم أوراق الإجابة للمراقبين .",
                    "تسجيل الغياب فى اللجان وتوزيع استمارات الغياب فى اللجان .",
                    "استلام أوراق الإجابة من المراقبين والتأكد من سلامة الأوراق واستمارات الغياب وإمضاءات الملاحظين عليها .",
                    "دق السرى على أوراق الإجابة",
                    "تسليم أوراق الإجابة إلى لجنة التصحيح و استلامها بعد التصحيح .",
                    "رصد الدرجات فى الشيت كنترول .",
                    "كتابة الشيت الورقى .",
                    "مراجعة رصد الدرجات ."
                };
                var members = d.School.ControlMemberList();
                var rows = works.Select((t, i) => new[]
                {
                    (i + 1).ToString(), t,
                    d.Filled && members.Count > 0 ? members[i % members.Count] : "",
                    ""
                });
                RegTable(column.Item(), new float[] { 1, 5.2f, 2.6f, 2 },
                    new[] { new[] { ("م", 1, 1), ("العمل", 1, 1), ("القائم بالعمل", 1, 1), ("التوقيع", 1, 1) } },
                    rows, vPad: 2f, fontSize: 10.5f, fixedRowHeight: 54f);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 4) تعيين مسئول الأمن
        private static IDocument RegSecurityOfficer(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "تعيين مسئول الأمن");
                RegText(column, "إنه في يوم ........................ الموافق :  /  /  20 م قد تم تكليف كل من السادة الآتية أسماؤهم كمسئول أمن للجنة :");
                var rows = new[]
                {
                    new[] { "1", d.Filled ? d.School.SecurityOfficer : "", "" },
                    new[] { "2", "", "" }
                };
                RegTable(column.Item(), new float[] { 1, 4.2f, 2.4f },
                    new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("التوقيع", 1, 1) } },
                    rows);
                column.Item().PaddingTop(10);
                RegText(column, "مهام مسئول الأمن :-", bold: true);
                RegText(column, "الالتزام بتعليمات أمن الامتحانات وعدم السماح بخروج أحد العاملين باللجنة أثناء أعمال الامتحانات إلا بعد موافقة رئيس اللجان وهيئة الكنترول للتأكد من أن جميع الأعمال المكلفين بها قد تم انجازها .");
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 5) تعليمات أمن اللجنة
        private static IDocument RegSecurityInstructions(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "تعليمات أمن اللجنة");
                var items = new[]
                {
                    "أثناء تأدية الامتحان لا يسمح لأي شخص دخول اللجنة سوى :\n* السيد المحافظ\n* السيد وكيل أول الوزارة .\n* السيد مدير عام الإدارة التعليمية .\n* السادة متابعي المديرية و الإدارة التعليمية .",
                    "إثبات ساعة دخول وخروج الزوار وإثبات رقم البطاقة والوظيفة .",
                    "أي حالة تخالف ذلك يجب الرجوع إلى السيد رئيس اللجنة للتصرف .",
                    "عدم مغادرة جميع العاملين باللجنة أو الطلاب إلا بعد انتهاء وقت الامتحان و التصحيح للمواد وتسليم المظاريف .",
                    "توفير الهدوء اللازم لحسن سير الامتحان أثناء الفسحة .",
                    "عدم التدخين طبقاً للقرار الوزاري الخاص بذلك أو شرب المشروبات أو تناول الأطعمة داخل اللجنة .",
                    "فحص الحقائب واللفائف قبل دخول اللجنة .",
                    "الأمانات الشخصية توضع في مكتب الأمن خارج اللجنة .",
                    "عدم انصراف أعضاء الأمن إلا بعد خروج أوراق الإجابة من اللجنة .",
                    "عدم استخدام التليفون المحمول في اللجنة .",
                    "مراجعة التوصيلات الكهربائية قبل مغادرة اللجنة على أن يراعى أنه تتوفر بها الشروط الفنية ."
                };
                RegTable(column.Item(), new float[] { 1, 9.4f },
                    new[] { new[] { ("م", 1, 1), ("التعليمات", 1, 1) } },
                    items.Select((t, i) => new[] { (i + 1).ToString(), t }));
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 6) تعليمات سير الامتحانات + توقيعات بالعلم بها
        private static IDocument RegConductInstructions(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegForm(column, form =>
                {
                    RegFormHeader(form, d.School, d.Period, "تعليمات سير الامتحانات");
                    var items = new[]
                    {
                        "الالتزام التام بالحضور قبل بدء الامتحان بزمن كاف لإعداد ترتيب اللجان والتلاميذ في الأماكن المخصصة لجلوسهم باللجان .",
                        "التأكد من أن كل تلميذ يجلس في مكانه المخصص له وبهدوء .",
                        "التأكد من أن أوراق الإجابة مطابقة لأسماء التلاميذ ومستوفاة حسب بيانات كل تلميذ .",
                        "تسليم أوراق الإجابة في الوقت المخصص والتوقيع على صحة بيانات التلميذ بحيث يكون الاسم ثلاثياً وعدم توقيع ملاحظ لآخر تجنبا للمسؤولية .",
                        "أن يكتب التلميذ بقلم أزرق حتى لا يتعرض الطالب للجنة خاصة في التصحيح .",
                        "التوقيع على استمارة الغياب والتأكد منه و إبلاغ رئيس الدور و رئيس اللجنة لعمل اللازم .",
                        "عدم الوقوف بجانب التلاميذ أثناء سير الامتحان .",
                        "ممنوع استعمال أساليب الإرهاب والقسوة للتلاميذ أثناء سير الامتحانات والعمل على راحتهم .",
                        "ممنوع تناول الأطعمة أو المشروبات أثناء تأدية الامتحانات وأي من أعمالها أو قراءة الصحف أو المجلات أو استخدام المحمول .",
                        "عدم قراءة ورقة الأسئلة إلا بحضور المدرس الأول للمادة إذا كان هناك شيء يستدعى الأمر ذلك",
                        "بث روح الاطمئنان بين الطلاب وأن يكون الامتحان في جو نظيف وهادئ .",
                        "بعد انتهاء الوقت المناسب لكل مادة تجمع الأوراق وتسلسل و تسلم لمراقب الدور لتسليمها للجنة النظام و المراقبة ."
                    };
                    RegTable(form.Item(), new float[] { 1, 9.4f },
                        new[] { new[] { ("م", 1, 1), ("التعليمات", 1, 1) } },
                        items.Select((t, i) => new[] { (i + 1).ToString(), t }));
                    RegSignatures(form, d, "رئيس الكنترول", "رئيس اللجان");
                });
                column.Item().PageBreak();
                RegForm(column, form =>
                {
                    RegFormHeader(form, d.School, d.Period, "توقيعات بالعلم بتعليمات سير الامتحانات");
                    var people = d.School.ControlMemberList().Concat(d.School.ObserverList()).ToList();
                    RegTable(form.Item(), new float[] { 1, 3.1f, 2, 1, 3.1f, 2 },
                        new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("التوقيع", 1, 1), ("م", 1, 1), ("الاسم", 1, 1), ("التوقيع", 1, 1) } },
                        Enumerable.Range(0, 20).Select(i => new[]
                        {
                            (i + 1).ToString(), d.Filled && i < people.Count ? people[i] : "", "",
                            (i + 21).ToString(), d.Filled && i + 20 < people.Count ? people[i + 20] : "", ""
                        }));
                    RegSignatures(form, d, "رئيس الكنترول", "رئيس اللجان");
                });
            });

        // 7) إقرار موانع الامتحانات (+ جدول درجات القرابة كما في الورقة) — نموذج طويل يسمح بتقسيم الجدول
        private static IDocument RegBarriersDeclaration(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "إقرار موانع الامتحانات");
                RegText(column, "أقر أنا الموقع أدناه بأن هذا إقرار مني بوجود موانع للامتحانات من عدمه :");
                RegTable(column.Item(), new float[] { 1, 3, 1.2f, 1.6f, 2, 1.2f, 2 },
                    new[]
                    {
                        new[] { ("م", 1, 2), ("الاسم", 1, 2), ("المانع", 2, 1), ("اسم التلميذ", 1, 2), ("الصف", 1, 2), ("التوقيع", 1, 2) },
                        new[] { ("يوجد", 1, 1), ("لا يوجد", 1, 1) }
                    },
                    RegNamedRows(25, 7, 1, d.School.ControlMemberList(), d.Filled), vPad: 3f);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
                column.Item().PaddingTop(16);
                RegFormHeader(column, d.School, d.Period, "درجات القرابة");
                var kinship = new[]
                {
                    new[] { "الأولى", "الأب" }, new[] { "", "الأم" }, new[] { "", "الابن" }, new[] { "", "الابنة" },
                    new[] { "الثانية", "الجد" }, new[] { "", "الجدة" }, new[] { "", "الحفيد" }, new[] { "", "الحفيدة" },
                    new[] { "", "الأخ" }, new[] { "", "الأخت" },
                    new[] { "الثالثة", "الأعمام" }, new[] { "", "العمات" }, new[] { "", "الأخوال" }, new[] { "", "الخالات" },
                    new[] { "", "أولاد الأخ" }, new[] { "", "أولاد الأخت" },
                    new[] { "الرابعة", "أبناء الأعمام" }, new[] { "", "أبناء الأخوال" }
                };
                RegTable(column.Item(), new float[] { 2.4f, 3.4f },
                    new[] { new[] { ("درجة القرابة", 1, 1), ("صلة القرابة", 1, 1) } },
                    kinship);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 8) محضر فرز أوراق الإجابة
        private static IDocument RegAnswerSortingMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "محضر فرز أوراق الإجابة");
                RegText(column, "إنه في يوم ........................ الموافق :  /  /  20 م قد تم تشكيل لجنة من السادة الإداريين لفرز أوراق الإجابة للصفوف الرابع والخامس والسادس والتأكد من صحة الأوراق ومدى مناسبتها للإجابة");
                RegTable(column.Item(), new float[] { 1, 4.2f, 2.4f },
                    new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("التوقيع", 1, 1) } },
                    RegNamedRows(5, 3, 1, d.School.ControlMemberList(), d.Filled));
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 9) كشف المنتدبين من خارج المدرسة
        private static IDocument RegSecondedTeachers(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "كشف بأسماء المنتدبين من خارج المدرسة");
                RegTable(column.Item(), new float[] { 1, 3.4f, 1, 3.4f },
                    new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("م", 1, 1), ("الاسم", 1, 1) } },
                    Enumerable.Range(0, 15).Select(i => new[] { (i + 1).ToString(), "", (i + 16).ToString(), "" }),
                    vPad: 7f);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 10) إقرار موانع المنتدبين — 20 اسماً والرؤوس المفردة مدمجة عمودياً مع الخلايا الفارغة تحتها
        private static IDocument RegSecondedBarriers(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "إقرار موانع الامتحانات للسادة المنتدبين");
                RegText(column, "أقر أنا الموقع أدناه بأن هذا إقرار مني بوجود موانع للامتحانات من عدمه :");
                RegTable(column.Item(), new float[] { 1, 3, 1.2f, 1.6f, 2, 1.2f, 2 },
                    new[]
                    {
                        new[] { ("م", 1, 2), ("الاسم", 1, 2), ("المانع", 2, 1), ("اسم التلميذ", 1, 2), ("الصف", 1, 2), ("التوقيع", 1, 2) },
                        new[] { ("يوجد", 1, 1), ("لا يوجد", 1, 1) }
                    },
                    RegBlankRows(20, 7));
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 11) كشف حضور وانصراف المنتدبين (أفقي) — 10 أسماء، والرؤوس مدمجة عمودياً (م والاسم والأيام)
        private static IDocument RegSecondedAttendance(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "كشف حضور وانصراف السادة المنتدبين");
                var widths = new float[] { 1, 3.4f, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
                var days = new[] { "السبت", "الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس" };
                var head1 = new List<(string, int, int)> { ("م", 1, 2), ("الاسم", 1, 2) };
                var head2 = new List<(string, int, int)>();
                foreach (var day in days)
                {
                    head1.Add((day, 2, 2));
                    head2.Add(("حضور", 1, 1));
                    head2.Add(("انصراف", 1, 1));
                }
                RegTable(column.Item(), widths, new[] { head1.ToArray(), head2.ToArray() },
                    RegBlankRows(10, 14));
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            }, landscape: true);

        // 12) بيان أعداد التلاميذ المتقدمين للامتحان (لكل صف جدول) — خطوط مضغوطة لتدخل الجداول الستة في صفحة واحدة
        private static IDocument RegExamNumbers(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "بيان بأعداد التلاميذ المتقدمين للامتحان");
                for (var g = 1; g <= 6; g++)
                {
                    column.Item().PaddingBottom(2).Text("بيان بأعداد تلاميذ " + Grades.Name(g)).Bold().FontSize(11.5f);
                    var boys = d.Filled && d.Students != null ? d.Students.Where(s => s.Grade == g && s.Gender == "ذكر").ToList() : new List<Student>();
                    var girls = d.Filled && d.Students != null ? d.Students.Where(s => s.Grade == g && s.Gender == "أنثى").ToList() : new List<Student>();
                    Func<List<Student>, string> muslim = list => d.Filled ? list.Count(s => !(s.Religion ?? "").Contains("مسيح")).ToString() : "";
                    Func<List<Student>, string> christian = list => d.Filled ? list.Count(s => (s.Religion ?? "").Contains("مسيح")).ToString() : "";
                    Func<List<Student>, string> total = list => d.Filled ? list.Count.ToString() : "";
                    if (g == 1)
                        RegTable(column.Item(), new float[] { 2, 1.4f, 1.4f, 1.4f, 1.4f },
                            new[] { new[] { ("البيانات", 1, 1), ("مقيد", 1, 1), ("مستجد", 1, 1), ("مسلم", 1, 1), ("مسيحي", 1, 1) } },
                            new[]
                            {
                                new[] { "بنون", total(boys), "", muslim(boys), christian(boys) },
                                new[] { "بنات", total(girls), "", muslim(girls), christian(girls) },
                                new[] { "جملة", d.Filled ? (boys.Count + girls.Count).ToString() : "", "", d.Filled ? (boys.Count(s => !(s.Religion ?? "").Contains("مسيح")) + girls.Count(s => !(s.Religion ?? "").Contains("مسيح"))).ToString() : "", d.Filled ? (boys.Count(s => (s.Religion ?? "").Contains("مسيح")) + girls.Count(s => (s.Religion ?? "").Contains("مسيح"))).ToString() : "" }
                            }, vPad: 2f, fontSize: 9.5f);
                    else
                        RegTable(column.Item(), new float[] { 2, 1.4f, 1.4f, 1.4f, 1.4f, 1.4f },
                            new[] { new[] { ("البيانات", 1, 1), ("مقيد", 1, 1), ("منقول", 1, 1), ("معيد", 1, 1), ("مسلم", 1, 1), ("مسيحي", 1, 1) } },
                            new[]
                            {
                                new[] { "بنون", total(boys), "", "", muslim(boys), christian(boys) },
                                new[] { "بنات", total(girls), "", "", muslim(girls), christian(girls) },
                                new[] { "جملة", d.Filled ? (boys.Count + girls.Count).ToString() : "", "", "", d.Filled ? (boys.Count(s => !(s.Religion ?? "").Contains("مسيح")) + girls.Count(s => !(s.Religion ?? "").Contains("مسيح"))).ToString() : "", d.Filled ? (boys.Count(s => (s.Religion ?? "").Contains("مسيح")) + girls.Count(s => (s.Religion ?? "").Contains("مسيح"))).ToString() : "" }
                            }, vPad: 2f, fontSize: 9.5f);
                    column.Item().PaddingBottom(6);
                }
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 13) استمارة غياب (ثلاث استمارات في الصفحة، بين كل واحدة والتانية خط قصّ بمقص كما في الشيتات الجاهزة)
        private static IDocument RegAbsenceForm(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                var supervisors = d.School.FloorSupervisorList();
                for (var i = 1; i <= 3; i++)
                {
                    if (i > 1)
                        column.Item().PaddingTop(8).PaddingBottom(4).Row(row =>
                        {
                            row.ConstantItem(24).Text("✂").FontSize(13).FontColor(Colors.Grey.Darken1);
                            row.RelativeItem().Text(string.Concat(Enumerable.Repeat("– ", 72))).FontSize(10).FontColor(Colors.Grey.Darken1);
                        });
                    RegForm(column, form =>
                    {
                        RegFormHeader(form, d.School, d.Period, "استمارة غياب");
                        RegFields(form, new[] { ("الاسم : ..........................................", 2.3f), ("رقم الجلوس : ........................", 1.7f) });
                        RegFields(form, new[] { ("الصف : ...............................", 2f), ("المادة : .........................", 2f) });
                        RegText(form, "التاريخ :  /  /  20 م");
                        RegFields(form, new[] { ("الملاحظان :  1- ..........................................", 1.6f), ("2- ..........................................", 1.6f) });
                        RegText(form, d.Filled && supervisors.Count > 0 ? "مراقب الدور : " + supervisors[0] : "مراقب الدور : ............................................");
                    });
                }
            });

        // 14) الغياب اليومي — بالتعبئة: ملاحظا كل لجنة من توزيع الملاحظين المحفوظ
        private static IDocument RegDailyAbsence(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "الغياب اليومي");
                RegFields(column, new[] { ("اليوم : .......................", 1.6f), ("التاريخ :  /  /  20 م", 1.6f) });
                RegFields(column, new[] { ("الصف : .....................", 1.4f), ("المادة : .....................", 1.4f), ("الفترة : .....................", 1.4f) });
                IEnumerable<string[]> rows;
                if (d.Filled && d.Assignment != null && d.Assignment.Count > 0)
                {
                    var supervisors = d.School.FloorSupervisorList();
                    rows = d.Assignment.OrderBy(kv => kv.Key).Select((kv, idx) => new[]
                    {
                        kv.Key.ToString(), "", "", "", "",
                        string.Join(" - ", kv.Value.Where(x => x != "")),
                        supervisors.Count > 0 ? supervisors[idx % supervisors.Count] : ""
                    });
                }
                else rows = RegBlankRows(10, 7);
                RegTable(column.Item(), new float[] { 1.2f, 1.2f, 1.2f, 3, 1.8f, 2, 2 },
                    new[] { new[] { ("اللجنة", 1, 1), ("العدد", 1, 1), ("غائب", 1, 1), ("اسم التلميذ", 1, 1), ("رقم الجلوس", 1, 1), ("الملاحظان", 1, 1), ("مراقب الدور", 1, 1) } },
                    rows, vPad: 12f);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 15) محضر فتح وغلق حجرة الكنترول — اللجنة 5 أعضاء، والنوبتجى ومسئول الأمن خارج عدّ اللجنة في الغلق
        private static IDocument RegControlRoomMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegForm(column, form =>
                {
                    RegFormHeader(form, d.School, d.Period, "محضر فتح حجرة الكنترول");
                    RegText(form, "إنه في يوم .................... الموافق  /  /  20 م وفي تمام الساعة ....... : .......");
                    RegText(form, "تم فتح حجرة الكنترول ، ووجدنا الشمع عليها والأختام سليمة ، وتم ذلك بمعرفتنا نحن أعضاء لجنة الكنترول والمكونة من :");
                    RegCommittee(form, d, 5);
                    RegSignatures(form, d, "رئيس اللجان");
                });
                column.Item().PageBreak();
                RegForm(column, form =>
                {
                    RegFormHeader(form, d.School, d.Period, "محضر غلق حجرة الكنترول");
                    RegText(form, "إنه في يوم .................... الموافق  /  /  20 م وفي تمام الساعة ....... : .......");
                    RegText(form, "تم غلق حجرة الكنترول ، و ختمها بالضاغط باسم السيد / ................................................");
                    RegText(form, "وذلك بعد التأكد من سلامة غلق النوافذ وقطع التيار الكهربى وسلامة الأختام وسلمت الحجرة للنوبتجى");
                    RegText(form, "بعد الغلق و التشميع بالشمع الأحمر و مضغوطة بالضاغط المذكور ،،،");
                    RegCommittee(form, d, 5);
                    RegFields(form,
                        "النوبتجى المستلم : " + (d.Filled && d.School.NightGuard != "" ? d.School.NightGuard : ".............................."),
                        "مسئول الأمن : " + (d.Filled && d.School.SecurityOfficer != "" ? d.School.SecurityOfficer : ".............................."));
                    RegSignatures(form, d, "رئيس اللجان");
                });
            });

        // 16) محضر فتح وغلق حجرة الأسئلة (نموذجان)
        private static IDocument RegQuestionsRoomMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegForm(column, form =>
                {
                    RegFormHeader(form, d.School, d.Period, "محضر فتح حجرة الأسئلة");
                    RegText(form, "إنه في يوم .................... الموافق  /  /  20 م وفي تمام الساعة ....... : .......");
                    RegText(form, "تم فتح حجرة الأسئلة بعد التأكد من الغلق و الأختام");
                    RegCommittee(form, d);
                    RegSignatures(form, d, "رئيس اللجان");
                });
                column.Item().PageBreak();
                RegForm(column, form =>
                {
                    RegFormHeader(form, d.School, d.Period, "محضر غلق حجرة الأسئلة");
                    RegText(form, "إنه في يوم .................... الموافق  /  /  20 م وفي تمام الساعة ....... : .......");
                    RegText(form, "تم غلق حجرة الأسئلة و تسليمها للعامل / .........................................");
                    RegCommittee(form, d);
                    RegSignatures(form, d, "رئيس اللجان");
                });
            });

        // 17) محضر فتح مظروف الأسئلة (نموذجان في الورقة) — اللجنة 5 أعضاء
        private static IDocument RegEnvelopeMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                for (var i = 1; i <= 2; i++)
                {
                    if (i > 1) column.Item().PaddingTop(26);
                    RegForm(column, form =>
                    {
                        RegFormHeader(form, d.School, d.Period, "محضر فتح مظروف");
                        RegText(form, "إنه في يوم .................... الموافق  /  /  20 م وفي تمام الساعة ....... : .......");
                        RegText(form, "تم فتح مظروف مادة : ...................... الصف : ...................... الفترة : ......................");
                        RegText(form, "ووجد عدد الأوراق كافٍ لعدد التلاميذ وهو ............ تلميذ و تلميذة و كان عدد الأوراق بالمظروف ............ ورقة");
                        RegCommittee(form, d, 5);
                        RegSignatures(form, d, "مراقب أول", "رئيس اللجان");
                    });
                }
            });

        // 18) محضر فتح نموذج الإجابة (نموذجان)
        private static IDocument RegModelAnswerMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                for (var i = 1; i <= 2; i++)
                {
                    if (i > 1) column.Item().PaddingTop(26);
                    RegForm(column, form =>
                    {
                        RegFormHeader(form, d.School, d.Period, "محضر فتح نموذج الإجابة");
                        RegText(form, "إنه في يوم .................... الموافق  /  /  20 م وفي تمام الساعة ....... : .......");
                        RegText(form, "تم فتح مظروف إجابة مادة : ...................... الصف : ......................");
                        RegText(form, "ووجدت الأختام سليمة وتأكدنا أن النموذج للمادة المذكورة");
                        RegText(form, "- وأن الإجابات مطابقة لأسئلة الامتحان والدرجات موزعة على كل جزئية من جزئيات السؤال لكل الأسئلة");
                        RegText(form, "- وأن مجموعها على كل سؤال مطابق للتوزيع والمجموع الكلى مطابق للدرجة الكلية للمادة");
                        RegText(form, "- ولا توجد أي أخطاء فى توزيع الدرجات أو أخطاء فى إجابات الأسئلة");
                        RegSignatures(form, d, "المدرس الأول المسئول عن المادة", "رئيس اللجان");
                    });
                }
            });

        // 19) محضر استلام أوراق الإجابة للتصحيح (نموذجان)
        private static IDocument RegReceiptMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                for (var i = 1; i <= 2; i++)
                {
                    if (i > 1) column.Item().PaddingTop(26);
                    RegForm(column, form =>
                    {
                        RegFormHeader(form, d.School, d.Period, "محضر استلام أوراق الإجابة للتصحيح");
                        RegText(form, "إنه في يوم .................... الموافق  /  /  20 م");
                        RegText(form, "استلمت أنا / .............................. عدد ........ ورقة إجابة لمادة ........................ للصف ..............");
                        RegText(form, "وتأكدت من سلامة الأوراق ولا توجد بها أى مشاكل من أى نوع وذلك حتى يتم تقدير درجات الأوراق ، وكذلك عمليات المراجعة ،،");
                        RegText(form, "وأكون مسئول مسئولية كاملة عن إرجاعها وتسليمها إلى الكنترول مرة ثانية مصححة ومراجعة دون أى ضرر لأى ورقة ،،");
                        RegText(form, "وأى ضرر أكون مسئول عنه بالاشتراك مع زملائى فى المادة والمشتركين فى عملية تقدير الدرجات .");
                        RegSignatures(form, d, "المدرس الأول المسئول عن المادة", "عضو الكنترول المسلم", "رئيس اللجان");
                    });
                }
            });

        // 20) محضر توزيع الملاحظة — الرؤوس المفردة مدمجة عمودياً؛ وبالتعبئة: صف لكل ملاحظ من توزيع الملاحظين المحفوظ
        private static IDocument RegObservationDistribution(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "توزيع الملاحظة");
                RegFields(column, new[] { ("اليوم : .......................", 1.5f), ("التاريخ :  /  /  20 م", 1.5f) });
                RegFields(column, new[] { ("الصف : .....................", 1.4f), ("المادة : .........................", 1.4f), ("الفترة : .....................", 1.4f) });
                IEnumerable<string[]> rows;
                if (d.Filled && d.Assignment != null && d.Assignment.Count > 0)
                {
                    var supervisors = d.School.FloorSupervisorList();
                    var list = new List<string[]>();
                    var idx = 0;
                    foreach (var kv in d.Assignment.OrderBy(kv => kv.Key))
                        foreach (var observer in kv.Value.Where(x => x != ""))
                        {
                            list.Add(new[]
                            {
                                kv.Key.ToString(), "", "", "", "", observer, "",
                                supervisors.Count > 0 ? supervisors[idx % supervisors.Count] : ""
                            });
                            idx++;
                        }
                    rows = list;
                }
                else rows = RegBlankRows(10, 8);
                RegTable(column.Item(), new float[] { 1.2f, 1.4f, 1.2f, 1.4f, 1.4f, 2.4f, 1.8f, 1.8f },
                    new[]
                    {
                        new[] { ("اللجنة", 1, 2), ("الصف", 1, 2), ("العدد", 1, 2), ("أرقام الجلوس", 2, 1), ("اسم الملاحظ", 1, 2), ("التوقيع", 1, 2), ("المراقب", 1, 2) },
                        new[] { ("من", 1, 1), ("إلى", 1, 1) }
                    },
                    rows, vPad: 12f);
                column.Item().PaddingTop(10);
                RegFields(column, new[] { ("الاحتياطي : الاسم ........................", 1.6f), ("التوقيع ........................", 1.4f) });
                RegText(column, d.Filled && d.School.SecurityOfficer != "" ? "أمن اللجنة : " + d.School.SecurityOfficer : "أمن اللجنة : ........................");
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 21) محضر توزيع التصحيح
        private static IDocument RegCorrectionDistribution(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "محضر توزيع التصحيح");
                RegFields(column, new[] { ("اليوم : .......................", 1.6f), ("التاريخ :  /  /  20 م", 1.6f) });
                RegFields(column, "الصف : .....................", "المادة : .....................");
                RegTable(column.Item(), new float[] { 1, 3, 2.6f, 1.8f, 2.2f },
                    new[] { new[] { ("م", 1, 1), ("اسم المصحح", 1, 1), ("سؤال التصحيح", 1, 1), ("التوقيع", 1, 1), ("ملاحظات", 1, 1) } },
                    RegBlankRows(15, 5));
                column.Item().PaddingTop(10);
                RegFields(column, "مجمع الدرجات : ........................", "مراجع المادة : ........................");
                RegTable(column.Item(), new float[] { 2, 2, 2 },
                    new[] { new[] { ("عدد الأوراق", 1, 1), ("المستلم", 1, 1), ("التوقيع", 1, 1) } },
                    RegBlankRows(2, 3, numberCol: -1));
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 22) مواعيد دق الجرس (نموذجان في الورقة)
        private static IDocument RegBellTimes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                for (var i = 1; i <= 2; i++)
                {
                    if (i > 1) column.Item().PageBreak();
                    RegForm(column, form =>
                    {
                        RegFormHeader(form, d.School, d.Period, "مواعيد دق الجرس");
                        RegFields(form, new[] { ("اليوم : .......................", 1.5f), ("التاريخ :  /  /  20 م", 1.5f) });
                        RegFields(form, new[] { ("الصف : .....................", 1.4f), ("المادة : .........................", 1.4f), ("الفترة : .....................", 1.4f) });
                        var rows = new[]
                        {
                            new[] { "", "", "دخول التلاميذ اللجان", "متواصل" },
                            new[] { "", "", "توزيع اوراق الإجابة", "3دقات" },
                            new[] { "", "", "توزيع اوراق الأسئلة", "دقتان" },
                            new[] { "", "", "بدء زمن الإجابة", "دقة واحدة" },
                            new[] { "", "", "نهاية زمن الإجابة و خروج التلاميذ من اللجان", "متواصل" }
                        };
                        RegTable(form.Item(), new float[] { 1.4f, 1.4f, 4.6f, 2 },
                            new[]
                            {
                                new[] { ("الوقت", 2, 1), ("البيان", 1, 1), ("عدد الدقات", 1, 1) },
                                new[] { ("الدقيقة", 1, 1), ("الساعة", 1, 1), ("", 1, 1), ("", 1, 1) }
                            },
                            rows, vPad: 7f);
                        RegSignatures(form, d, "رئيس الكنترول", "رئيس اللجان");
                    });
                }
            });

        // 23) محضر الأوراق الزائدة بالمظاريف (ثلاثة نماذج في الورقة)
        private static IDocument RegExtraPapersMinutes(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                for (var i = 1; i <= 3; i++)
                {
                    if (i > 1) column.Item().PaddingTop(26);
                    RegForm(column, form =>
                    {
                        RegFormHeader(form, d.School, d.Period, "محضر بأوراق الأسئلة الزائدة بالمظاريف");
                        RegFields(form, new[] { ("اليوم : .......................", 1.5f), ("التاريخ :  /  /  20 م", 1.5f) });
                        RegFields(form, new[] { ("الصف : .....................", 1.4f), ("المادة : .........................", 1.4f), ("الفترة : .....................", 1.4f) });
                        RegText(form, "تم فتح مظروف الأسئلة الخاص بالمادة المذكورة ووجد بعد عد الأوراق عدد ........ ورقة زائدة");
                        RegSignatures(form, d, "رئيس الكنترول", "رئيس اللجان");
                    });
                }
            });

        // 24) محضر مراجعة نسبة 10٪ من أوراق الإجابة — الرؤوس المفردة مدمجة عمودياً مع الخلايا الفارغة تحتها
        private static IDocument RegTenPercentReview(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "محضر مراجعة نسبة ال 10 ٪");
                RegText(column, "إنه في يوم .............................. الموافق :  /  /  20 م");
                RegText(column, "حضر السيد الأستاذ / .......................................... موجه مادة ..........................");
                RegText(column, "وقد قام بفحص ومراجعة عينات عشوائية بنسبة 10 % من أوراق إجابة مادة / ..........................");
                RegText(column, "للصف .......................... وتم فحص الأوراق الآتية : -");
                RegFields(column, "مقيد : ..................", "حاضر : ..................", "غائب : ..................");
                RegTable(column.Item(), new float[] { 1, 2, 1.8f, 1.8f, 1.8f, 1.8f, 2 },
                    new[]
                    {
                        new[] { ("م", 1, 2), ("الرقم السري", 1, 2), ("قبل المراجعة", 2, 1), ("بعد المراجعة", 2, 1), ("ملاحظات", 1, 2) },
                        new[] { ("الدرجة بالأرقام", 1, 1), ("الدرجة بالحروف", 1, 1), ("الدرجة بالأرقام", 1, 1), ("الدرجة بالحروف", 1, 1) }
                    },
                    RegBlankRows(15, 7));
                RegText(column, "وقد أقر السيد الموجه بأن التصحيح سليم ومطابق للمواصفات والدرجات مطابقة للنموذج ولا توجد أخطاء");
                RegFields(column, new[] { ("موجه المادة : الاسم / .......................................", 1.6f), ("التوقيع / .....................................", 1.4f) });
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 25) دليل اللجان — بالتعبئة: النطاقات الفعلية من توزيع اللجان المنفّذ
        private static IDocument RegCommitteesGuide(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "دليل اللجان");
                IEnumerable<string[]> rows;
                if (d.Filled && d.Ranges != null && d.Ranges.Count > 0)
                    rows = d.Ranges.Take(20).Select((r, i) => new[]
                    {
                        (i + 1).ToString(), r.Committee.ToString(), r.From.ToString(), r.To.ToString(), r.Count.ToString(), ""
                    });
                else rows = RegBlankRows(20, 6);
                RegTable(column.Item(), new float[] { 1, 2.2f, 2.2f, 2.2f, 1.6f, 3 },
                    new[] { new[] { ("م", 1, 1), ("رقم اللجنة", 1, 1), ("من", 1, 1), ("إلى", 1, 1), ("العدد", 1, 1), ("ملاحظات", 1, 1) } },
                    rows);
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 26) إقرار الانتهاء من تدريس المناهج الدراسية — 20 اسماً
        private static IDocument RegCurriculumEndDeclaration(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                RegFormHeader(column, d.School, d.Period, "إقرار الانتهاء من تدريس المناهج الدراسية");
                RegText(column, "نقر نحن أعضاء هيئة التدريس بالمدرسة بأننا قد انتهينا من تدريس المناهج الدراسية قبل موعد الامتحانات");
                RegTable(column.Item(), new float[] { 1, 3.6f, 2.6f, 2.2f },
                    new[] { new[] { ("م", 1, 1), ("الاسم", 1, 1), ("مادة التدريس", 1, 1), ("التوقيع", 1, 1) } },
                    RegBlankRows(20, 4));
                RegText(column, "وهذا إقرار منا بذلك ،،،");
                RegSignatures(column, d, "رئيس الكنترول", "رئيس اللجان");
            });

        // 27) أغلفة وملصقات الكنترول: ثلاثة أغلفة عامة + ملصق لجنة وملصق تفصيلي لكل صف كما في ملفات الصفوف الستة
        /// <summary>
        /// 27) أغلفة الكنترول — ملصقات A4 بالعرض، أسود سميك وواضح:
        /// (١) ملصق باب اللجنة: صفحة كاملة لكل لجنة، برقمها الكبير، وتحت الرقم صفوف اللجنة في عمودين
        ///     (ثلاثة صفوف في كل عمود)، ولكل صف مدى أرقام جلوسه.
        /// (٢) ملصقات الدوسيهات: أربعة ملصقات في الصفحة (2×2)، وكل ملصق للجنة واحدة بصفَّيها فقط
        ///     (الأول+الثاني، الثالث+الرابع، الخامس+السادس)، مع خطوط قص بينها.
        /// كل البيانات من توزيع اللجان والجلوس المحفوظ.
        /// </summary>
        private static IDocument RegControlCovers(RegData d) =>
            RegisterDocument(d.School, column =>
            {
                var committees = CommitteeCovers(d);
                var dossiers = DossierCovers(d);
                if (committees.Count == 0 && dossiers.Count == 0)
                {
                    // قالب مفرغ: صفحتان فارغتان تُكتب فيهما البيانات يدوياً
                    for (var i = 0; i < 2; i++)
                    {
                        if (i > 0) column.Item().PageBreak();
                        column.Item().Border(3).BorderColor(Colors.Black).Padding(16).Height(460);
                    }
                    return;
                }

                // (١) ملصقات أبواب اللجان — صفحة كاملة لكل لجنة
                for (var i = 0; i < committees.Count; i++)
                {
                    if (i > 0) column.Item().PageBreak();
                    var entry = committees[i];
                    var left = entry.Ranges.Take(3).ToList();
                    var right = entry.Ranges.Skip(3).ToList();
                    column.Item().Border(4).BorderColor(Colors.Black).Padding(16).Height(460).Column(c =>
                    {
                        c.Item().AlignCenter().Text("لجنة رقم").FontSize(28).Bold().FontColor(Colors.Black);
                        c.Item().AlignCenter().Text(entry.Committee.ToString()).FontSize(150).Bold().FontColor(Colors.Black);
                        c.Item().PaddingTop(6).Row(row =>
                        {
                            row.RelativeItem().Column(col =>
                            {
                                foreach (var (grade, from, to) in left)
                                    col.Item().AlignCenter().PaddingTop(4).Text(RangeText(grade, from, to))
                                        .FontSize(16).Bold().FontColor(Colors.Black);
                            });
                            row.ConstantItem(20);
                            row.RelativeItem().Column(col =>
                            {
                                foreach (var (grade, from, to) in right)
                                    col.Item().AlignCenter().PaddingTop(4).Text(RangeText(grade, from, to))
                                        .FontSize(16).Bold().FontColor(Colors.Black);
                            });
                        });
                    });
                }

                // (٢) ملصقات الدوسيهات — أربعة ملصقات في الصفحة (2×2)
                for (var i = 0; i < dossiers.Count; i += 4)
                {
                    if (committees.Count > 0 || i > 0) column.Item().PageBreak();
                    DossierRow(column, dossiers, i);
                    column.Item().PaddingVertical(6).BorderTop(1).BorderColor(Colors.Grey.Medium);
                    DossierRow(column, dossiers, i + 2);
                }
            }, landscape: true);

        /// <summary>صف من ملصقَي دوسيه جنب بعض (يمين وشمال) بخط قص بينهما.</summary>
        private static void DossierRow(ColumnDescriptor column, List<(int Committee, List<(int Grade, int From, int To)> Ranges)> labels, int index) =>
            column.Item().Row(row =>
            {
                for (var k = 0; k < 2; k++)
                {
                    var i = index + k;
                    if (k > 0) row.ConstantItem(16).BorderLeft(1).BorderColor(Colors.Grey.Medium);
                    if (i < labels.Count) row.RelativeItem().Element(c => DossierLabel(c, labels[i]));
                    else row.RelativeItem();
                }
            });

        /// <summary>ملصق دوسيه واحد: رقم اللجنة وصفَّيها بمدى أرقام الجلوس.</summary>
        private static void DossierLabel(IContainer container, (int Committee, List<(int Grade, int From, int To)> Ranges) entry) =>
            container.Border(3).BorderColor(Colors.Black).Padding(10).Height(212).AlignMiddle().Column(c =>
            {
                c.Item().AlignCenter().Text($"لجنة رقم ( {entry.Committee} )").FontSize(21).Bold().FontColor(Colors.Black);
                c.Item().PaddingTop(8);
                foreach (var (grade, from, to) in entry.Ranges)
                    c.Item().AlignCenter().PaddingTop(4).Text(RangeText(grade, from, to))
                        .FontSize(14).Bold().FontColor(Colors.Black);
            });

        /// <summary>سطر مدى أرقام الجلوس لصف داخل لجنة: «الصف الثالث الإبتدائي : من 3001 إلى 3030».</summary>
        private static string RangeText(int grade, int from, int to) =>
            from > 0 && to > 0
                ? $"{Grades.Name(grade)} : من {from} إلى {to}"
                : $"{Grades.Name(grade)} : من ........... إلى ...........";

        /// <summary>لجان المدرسة المحفوظة: رقم اللجنة + كل الصفوف التي لها تلاميذ فيها + مدى أرقام الجلوس لكل صف.</summary>
        private static List<(int Committee, List<(int Grade, int From, int To)> Ranges)> CommitteeCovers(RegData d)
        {
            var result = new List<(int, List<(int, int, int)>)>();
            if (d.Students == null) return result;
            foreach (var group in d.Students.Where(s => s.Committee > 0).GroupBy(s => s.Committee).OrderBy(g => g.Key))
            {
                var ranges = new List<(int, int, int)>();
                for (var grade = 1; grade <= 6; grade++)
                {
                    var members = group.Where(s => s.Grade == grade).ToList();
                    if (members.Count == 0) continue;
                    var seats = members.Where(s => s.SeatNumber > 0).Select(s => s.SeatNumber).ToList();
                    ranges.Add((grade, seats.Count > 0 ? seats.Min() : 0, seats.Count > 0 ? seats.Max() : 0));
                }
                if (ranges.Count > 0) result.Add((group.Key, ranges));
            }
            return result;
        }

        /// <summary>
        /// ملصقات الدوسيهات: لكل زوج صفوف (الأول+الثاني ثم الثالث+الرابع ثم الخامس+السادس) وبالترتيب من ١ إلى ٩،
        /// ملصق واحد لكل لجنة بصفَّيها فقط — والصف الغائب من اللجنة لا يُكتب.
        /// </summary>
        private static List<(int Committee, List<(int Grade, int From, int To)> Ranges)> DossierCovers(RegData d)
        {
            var result = new List<(int, List<(int, int, int)>)>();
            if (d.Students == null) return result;
            var seated = d.Students.Where(s => s.Committee > 0).ToList();
            foreach (var pair in GradePairs())
            {
                var committees = seated.Where(s => pair.Contains(s.Grade)).Select(s => s.Committee).Distinct().OrderBy(c => c);
                foreach (var committee in committees)
                {
                    var ranges = new List<(int, int, int)>();
                    foreach (var grade in pair)
                    {
                        var members = seated.Where(s => s.Grade == grade && s.Committee == committee).ToList();
                        if (members.Count == 0) continue;
                        var seats = members.Where(s => s.SeatNumber > 0).Select(s => s.SeatNumber).ToList();
                        ranges.Add((grade, seats.Count > 0 ? seats.Min() : 0, seats.Count > 0 ? seats.Max() : 0));
                    }
                    if (ranges.Count > 0) result.Add((committee, ranges));
                }
            }
            return result;
        }
    }
}
