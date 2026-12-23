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

        private static IDocument Document(SchoolInfo school, string title, PageSize size, Action<ColumnDescriptor> content)
        {
            Setup();
            return QuestPDF.Fluent.Document.Create(doc => doc.Page(page =>
            {
                page.Size(size);
                page.Margin(24);
                page.ContentFromRightToLeft();
                page.DefaultTextStyle(t => t.FontFamily(Font).FontSize(10));
                page.Header().PaddingBottom(8).BorderBottom(2).BorderColor(Primary).PaddingBottom(6).Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().Text("محافظة " + school.Governorate);
                        c.Item().Text("إدارة " + school.Administration);
                        c.Item().Text("مدرسة " + school.School);
                    });
                    row.RelativeItem(3).AlignCenter().AlignMiddle().Text(title).FontSize(15).Bold().FontColor(Primary);
                    row.RelativeItem().AlignMiddle().Text("العام الدراسي " + school.Year);
                });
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

        private static IContainer HeadCell(IContainer c) =>
            c.Border(0.5f).BorderColor(Primary).Background(Primary).Padding(3).AlignCenter().AlignMiddle();

        private static IContainer Cell(IContainer c, bool shade) =>
            c.Border(0.5f).BorderColor(Colors.Grey.Lighten1).Background(shade ? Light : "#FFFFFF").Padding(3).AlignCenter().AlignMiddle();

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

        private static string PeriodName(Period p) => p == Period.MidYear ? "الفصل الدراسي الأول" : "آخر العام";

        public static IDocument ResultSheet(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"شيت {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A3.Landscape(), column =>
            {
                var subjects = Grades.Subjects(grade);
                var columns = new List<(string, float)> { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 3.2f) };
                columns.AddRange(subjects.Select(s => (s.Name, 1.25f)));
                columns.AddRange(new[] { ("المجموع", 1f), ("التقدير", 1.1f), ("النتيجة", 1.3f) });
                column.Item().Element(c => Table(c, columns, rows.Select((row, i) =>
                {
                    var r = row.Result;
                    var values = new List<string> { (i + 1).ToString(), row.Student.SeatNumber.ToString(), row.Student.Name };
                    values.AddRange(r.Subjects.Select(s => !s.Complete ? "—" : s.Subject.Counted ? $"{s.Score}\n{s.Level}" : s.Level));
                    values.AddRange(new[] { r.Total.ToString(), r.TotalLevel, r.OutcomeText });
                    return values.ToArray();
                })));
                Signatures(column, school);
            });

        public static IDocument Certificates(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"شهادة {PeriodName(period)}", PageSizes.A4, column =>
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var r = row.Result;
                    if (i > 0) column.Item().PageBreak();
                    column.Item().PaddingTop(10).Background(Light).Padding(10).Column(c =>
                    {
                        c.Item().Text("اسم التلميذ / " + row.Student.Name).FontSize(15).Bold();
                        c.Item().Text($"{Grades.Name(grade)}    |    رقم الجلوس: {row.Student.SeatNumber}    |    الفصل: {row.Student.Class}");
                    });
                    column.Item().PaddingTop(12).Element(e => Table(e,
                        new[] { ("المادة", 3f), ("الدرجة", 1.2f), ("النهاية العظمى", 1.2f), ("التقدير", 1.6f) },
                        r.Subjects.Select(s => new[]
                        {
                            s.Subject.Name, s.Complete ? s.Score.ToString() : "—", "100", s.Complete ? s.Level : "لم يرصد"
                        })));
                    column.Item().PaddingTop(12).Border(1.5f).BorderColor(Primary).Padding(10).Row(x =>
                    {
                        x.RelativeItem().Text($"المجموع: {r.Total} من {r.TotalMax:0}").FontSize(13).Bold();
                        x.RelativeItem().AlignCenter().Text("التقدير: " + r.TotalLevel).FontSize(13).Bold();
                        x.RelativeItem().AlignCenter().Text("النتيجة: " + r.OutcomeText).FontSize(13).Bold().FontColor(Primary);
                    });
                    if (r.Outcome == Outcome.SecondRound || r.Outcome == Outcome.Remedial)
                        column.Item().PaddingTop(8).Text(r.AttendanceFailed
                            ? "السبب: عدم تحقيق نسبة الحضور"
                            : (r.Outcome == Outcome.SecondRound ? "مواد الدور الثاني: " : "مواد البرنامج العلاجي: ") + string.Join("، ", r.FailedSubjects));
                    Signatures(column, school);
                }
            });

        public static IDocument SeatLabels(SchoolInfo school, int grade, IReadOnlyList<Student> students) =>
            Document(school, "أرقام الجلوس - " + Grades.Name(grade), PageSizes.A4, column =>
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(d => { d.RelativeColumn(); d.RelativeColumn(); });
                    foreach (var s in students)
                        table.Cell().ShowEntire().Padding(4).Border(1.5f).BorderColor(Primary).Padding(8).Height(112).Column(c =>
                        {
                            c.Item().AlignCenter().Text(school.School).FontSize(9);
                            c.Item().AlignCenter().Text(s.Name).FontSize(12).Bold();
                            c.Item().AlignCenter().Text(s.SeatNumber.ToString()).FontSize(30).Bold().FontColor(Primary);
                            c.Item().AlignCenter().Text($"لجنة رقم {s.Committee}");
                        });
                }));

        public static IDocument CommitteeList(SchoolInfo school, int grade, IReadOnlyList<Student> students) =>
            Document(school, "كشوف مناداة اللجان - " + Grades.Name(grade), PageSizes.A4, column =>
            {
                var first = true;
                foreach (var group in students.GroupBy(s => s.Committee).OrderBy(g => g.Key))
                {
                    if (!first) column.Item().PageBreak();
                    first = false;
                    column.Item().PaddingVertical(6).Text($"لجنة رقم {group.Key}    ({group.Count()} تلميذ)").FontSize(13).Bold();
                    column.Item().Element(c => Table(c,
                        new[] { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 3.5f), ("الديانة", 0.9f), ("حالة القيد", 1f), ("التوقيع", 1.8f) },
                        group.Select((s, i) => new[] { (i + 1).ToString(), s.SeatNumber.ToString(), s.Name, s.Religion, s.Status, " " })));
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

        public static IDocument SecondRoundList(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, "كشف الدور الثاني - " + Grades.Name(grade), PageSizes.A4.Landscape(), column =>
            {
                var list = rows.Where(r => r.Result.Outcome == Outcome.SecondRound).ToList();
                column.Item().PaddingTop(10).Element(c => Table(c,
                    new[] { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 3f), ("حالة القيد", 1f), ("مواد الدور الثاني", 4f), ("نتيجة الدور الثاني", 1.6f) },
                    list.Select((r, i) => new[]
                    {
                        (i + 1).ToString(), r.Student.SeatNumber.ToString(), r.Student.Name, r.Student.Status,
                        r.Result.AttendanceFailed ? "كل المواد (نسبة الحضور)" : string.Join("، ", r.Result.FailedSubjects),
                        r.SecondRound == "غير مكتمل" ? "لم ترصد بعد" : r.SecondRound
                    })));
                Signatures(column, school);
            });

        public static IDocument Statistics(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"إحصاء {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4.Landscape(), column =>
            {
                var levels = new[] { Levels.Fail, Levels.Acceptable, Levels.Good, Levels.VeryGood, Levels.Excellent };
                var columns = new List<(string, float)> { ("المادة", 2.2f), ("مرصود", 1f), ("غائب", 1f), ("ناجح", 1f), ("راسب", 1f), ("نسبة النجاح", 1.2f) };
                columns.AddRange(levels.Select(l => (l, 1f)));
                column.Item().PaddingTop(10).Element(c => Table(c, columns, Grades.Subjects(grade).Select(subject =>
                {
                    var list = rows.Select(r => r.Result.Subjects.First(s => s.Subject.Key == subject.Key)).Where(s => s.Complete).ToList();
                    var absent = list.Count(s => s.Level == Levels.Absent);
                    var passed = list.Count(s => !s.Failed);
                    var present = list.Count - absent;
                    var values = new List<string>
                    {
                        subject.Name, list.Count.ToString(), absent.ToString(), passed.ToString(), (present - passed).ToString(),
                        present == 0 ? "—" : (passed * 100m / present).ToString("0.0") + "%"
                    };
                    values.AddRange(levels.Select(l => subject.Kind == SubjectKind.Core || subject.Kind == SubjectKind.Language
                        ? list.Count(s => s.Level == l).ToString() : "—"));
                    return values.ToArray();
                })));
                column.Item().PaddingTop(14).Text(
                    $"المقيدون: {rows.Count}    ناجح: {rows.Count(r => r.Result.Outcome == Outcome.Passed)}    " +
                    $"دور ثان / علاجي: {rows.Count(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial)}    " +
                    $"غير مكتمل: {rows.Count(r => r.Result.Outcome == Outcome.Incomplete)}").FontSize(12).Bold();
                Signatures(column, school);
            });
    }
}
