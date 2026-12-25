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

        private static string PeriodName(Period p) => p switch
        {
            Period.MidYear => "الفصل الدراسي الأول",
            Period.SecondRound => "الدور الثاني",
            _ => "آخر العام"
        };

        /// <summary>توقيعات الشهادات والبيانات كما في الشيتات: مسئول الحاسب الآلي، رئيس الكنترول، مدير المدرسة.</summary>
        private static void NamedSignatures(ColumnDescriptor column, SchoolInfo school) =>
            column.Item().PaddingTop(18).ShowEntire().Row(row =>
            {
                row.RelativeItem().AlignCenter().Text("مسئول الحاسب الآلي\n\n" + (school.ComputerTeacher == "" ? "................" : school.ComputerTeacher));
                row.RelativeItem().AlignCenter().Text("رئيس الكنترول\n\n" + (school.ControlHead == "" ? "................" : school.ControlHead));
                row.RelativeItem().AlignCenter().Text("مدير المدرسة\n\n" + (school.Manager == "" ? "................" : school.Manager));
            });

        private static string Percent(decimal value) => value.ToString("0.#") + "٪";

        public static IDocument ResultSheet(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"شيت {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A3.Landscape(), column =>
            {
                var subjects = Grades.DisplaySubjects(grade, school);
                var columns = new List<(string, float)> { ("م", 0.5f), ("رقم الجلوس", 1f), ("الاسم", 3.2f) };
                columns.AddRange(subjects.Select(s => (s.Name, 1.25f)));
                columns.AddRange(new[] { ("المجموع", 1f), ("التقدير العام", 1.1f), ("الإجراء العام", 1.4f), ("النتيجة", 1.4f), ("القرار النهائي", 1.6f), ("الترتيب", 0.8f) });
                column.Item().Element(c => Table(c, columns, rows.Select((row, i) =>
                {
                    var r = row.Result;
                    var values = new List<string> { (i + 1).ToString(), row.Student.SeatNumber.ToString(), row.Student.Name };
                    values.AddRange(subjects.Select(d =>
                    {
                        var s = Grades.FindResult(r, d);
                        return s == null || !s.Complete ? "—" : d.Counted ? $"{s.Score}\n{s.Level}" : s.Level;
                    }));
                    values.AddRange(new[]
                    {
                        r.Total.ToString(), r.TotalLevel, r.GeneralProcedure, r.OutcomeText,
                        row.FinalDecision, r.Rank == 0 ? "" : r.Rank.ToString()
                    });
                    return values.ToArray();
                })));
                Signatures(column, school);
            });

        public static IDocument Certificates(SchoolInfo school, int grade, Period period, IReadOnlyList<ResultRow> rows) =>
            Document(school, $"شهادة {PeriodName(period)} - {Grades.Name(grade)}", PageSizes.A4, column =>
            {
                for (var i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    var r = row.Result;
                    if (i > 0) column.Item().PageBreak();
                    column.Item().PaddingTop(10).Background(Light).Padding(10).Column(c =>
                    {
                        c.Item().Text("اسم التلميذ / " + row.Student.Name).FontSize(15).Bold();
                        var birth = Student.BirthDate(row.Student.NationalId);
                        c.Item().Text($"{Grades.Name(grade)}    |    رقم الجلوس: {row.Student.SeatNumber}    |    الفصل: {row.Student.Class}" +
                            (birth == null ? "" : $"    |    تاريخ الميلاد: {birth.Value:dd/MM/yyyy}"));
                        var extra = new List<string>();
                        if (r.Rank > 0) extra.Add("الترتيب: " + r.Rank);
                        if (r.AttendancePercent.HasValue) extra.Add("نسبة الحضور: " + Percent(r.AttendancePercent.Value));
                        if (extra.Count > 0) c.Item().Text(string.Join("    |    ", extra));
                    });
                    column.Item().PaddingTop(12).Element(e => Table(e,
                        new[] { ("المادة", 3f), ("الدرجة", 1.2f), ("النهاية العظمى", 1.2f), ("التقدير", 1.6f), ("الإجراء", 1.8f) },
                        r.Subjects.Select(s => new[]
                        {
                            s.Subject.Name, s.Complete ? s.Score.ToString() : "—", "100",
                            s.Complete ? s.Level : "لم يرصد", s.Complete ? s.Procedure : ""
                        })));
                    column.Item().PaddingTop(12).Border(1.5f).BorderColor(Primary).Padding(10).Column(x =>
                    {
                        x.Item().Row(y =>
                        {
                            y.RelativeItem().Text($"المجموع: {r.Total} من {r.TotalMax:0}").FontSize(13).Bold();
                            y.RelativeItem().AlignCenter().Text("التقدير: " + r.TotalLevel).FontSize(13).Bold();
                            y.RelativeItem().AlignCenter().Text("النتيجة: " + r.OutcomeText).FontSize(13).Bold().FontColor(Primary);
                        });
                        if (r.Total.IsNumber)
                        {
                            x.Item().PaddingTop(6).Text("المجموع بالحروف: " + ArabicWords.TotalWords(r.Total.Value));
                            x.Item().Text($"النسبة المئوية: {Percent(r.Total.Value * 100m / r.TotalMax)}");
                        }
                        if (row.FinalDecision != "") x.Item().PaddingTop(4).Text("القرار النهائي: " + row.FinalDecision).Bold();
                    });
                    if (r.Outcome == Outcome.SecondRound || r.Outcome == Outcome.Remedial)
                        column.Item().PaddingTop(8).Text(r.AttendanceFailed && !r.FailedSubjects.Any()
                            ? "السبب: عدم تحقيق نسبة الحضور"
                            : (r.Outcome == Outcome.SecondRound ? "مواد الدور الثاني: " : "مواد البرنامج العلاجي: ") + string.Join("، ", r.FailedSubjects) +
                              (r.AttendanceFailed ? " (بالإضافة إلى عدم تحقيق نسبة الحضور)" : ""));
                    else if (r.AttendanceFailed)
                        // كما في CN بـ"شيت نصف": الحضور أقل من 70% ملاحظة مع النجاح لا تغير النتيجة
                        column.Item().PaddingTop(8).Text("ملاحظة: عدم تحقيق نسبة الحضور");
                    NamedSignatures(column, school);
                }
            });

        /// <summary>بيان نجاح (أو رسوب في الدور الثاني) لكل تلميذ، كما في صفحات "بيان نجاح 1/2/3".</summary>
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
                        c.Item().Text($"{Grades.Name(grade)}    |    رقم الجلوس: {row.Student.SeatNumber}    |    الفصل: {row.Student.Class}" +
                            (birth == null ? "" : $"    |    تاريخ الميلاد: {birth.Value:dd/MM/yyyy}"));
                    });
                    column.Item().PaddingTop(10).Text(
                        $"بالكشف في سجلات المدرسة وُجد أن التلميذ مقيد بالمدرسة بال{Grades.Name(grade)}، وبيان نتيجته ({PeriodName(period)}) كالآتي:");
                    column.Item().PaddingTop(10).Element(e => Table(e,
                        new[] { ("المادة", 3f), ("الدرجة", 1.2f), ("النهاية العظمى", 1.2f), ("التقدير", 1.6f), ("الإجراء", 1.8f) },
                        r.Subjects.Select(s => new[]
                        {
                            s.Subject.Name, s.Complete ? s.Score.ToString() : "—", "100",
                            s.Complete ? s.Level : "لم يرصد", s.Complete ? s.Procedure : ""
                        })));
                    column.Item().PaddingTop(12).Border(1.5f).BorderColor(Primary).Padding(10).Column(x =>
                    {
                        x.Item().Row(y =>
                        {
                            y.RelativeItem().Text($"المجموع: {r.Total} من {r.TotalMax:0}").FontSize(13).Bold();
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
                c.Item().AlignCenter().Text($"لجنة رقم {committee}" + (klass == "" ? "" : $"    |    فصل {klass}") +
                    (secondRound ? "    |    الدور الثاني" : "") +
                    (school.CommitteeLocation == "" ? "" : $"    |    مقر اللجنة: {school.CommitteeLocation}"));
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
                .OrderBy(r => r.Student.SeatNumber).ThenBy(r => r.Student.Name)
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
                    new[] { ("المادة", 2.6f), ("مقيدون", 1f), ("غائب في الامتحان", 1.4f), ("حاضر", 1f), ("ناجح في الامتحان (18 فأكثر)", 1.8f), ("نسبة نجاح الامتحان", 1.5f) },
                    subjects.Select(subject =>
                    {
                        var exams = rows.Select(r => Grades.FindResult(r.Result, subject))
                            .Where(s => s != null && (period == Period.MidYear ? s.First : s.Second).Exam.IsNumberOrAbsent)
                            .Select(s => (period == Period.MidYear ? s.First : s.Second).Exam).ToList();
                        var absent = exams.Count(e => e.IsAbsent);
                        var present = exams.Count(e => e.IsNumber);
                        var passed = exams.Count(e => e.IsNumber && e.Value >= GradeEngine.FinalExamMinimum);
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
    }
}
