using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using ClosedXML.Excel;

namespace Kontrol.Core
{
    public static class ExcelIO
    {
        private static readonly string[] GradeWords = { "الأول", "الثان", "الثالث", "الرابع", "الخامس", "السادس" };

        private static int GradeOf(string text)
        {
            if (!text.Contains("الصف")) return 0;
            for (var i = 0; i < 6; i++)
                if (text.Contains(GradeWords[i]) || (i == 0 && text.Contains("الاول"))) return i + 1;
            return 0;
        }

        /// <summary>عنوان قسم حالة القيد إن كان النص عنواناً (منقول/محول/مستجد)، وإلا null.</summary>
        private static string SectionStatusOf(string name)
        {
            var t = name.Trim();
            if (t.Length > 45) return null;
            // عنوان قسم فقط: يبدأ بكلمة الحالة نفسها أو بـ«الطلاب/طلبة/التلاميذ»، حتى لا تُحسب أسماء تحوي الكلمة وسطها
            var starts = t.StartsWith("منقول") || t.StartsWith("محول") || t.StartsWith("مستجد") || t.StartsWith("باق")
                || t.StartsWith("الطلاب") || t.StartsWith("طلبة") || t.StartsWith("التلاميذ");
            if (!starts) return null;
            if (t.Contains("للإعادة") || t.Contains("للاعادة")) return "باقٍ للإعادة";
            if (t.Contains("مستجد")) return "مستجد";
            if (t.Contains("محول")) return "محول";
            if (t.Contains("منقول")) return "منقول";
            return null;
        }

        /// <summary>
        /// يقرأ الأسماء من أي ملف فيه عمود عنوانه "الاسم" أو "اسم التلميذ"، ويدعم عدة صفوف متجاورة (مثل كنترول.xlsx).
        /// الصف يؤخذ من العنوان فوق العمود، أو من اسم الصفحة، وإلا يستخدم defaultGrade.
        /// </summary>
        public static List<Student> ReadStudents(string path, int defaultGrade)
        {
            var result = new List<Student>();
            using (var book = new XLWorkbook(path))
            {
                foreach (var sheet in book.Worksheets)
                {
                    var used = sheet.RangeUsed();
                    if (used == null) continue;
                    var headers = used.CellsUsed(c => c.GetFormattedString().Trim() is var t && (t == "الاسم" || t == "اسم التلميذ" || t == "اسم الطالب"))
                        .GroupBy(c => c.Address.ColumnNumber).Select(g => g.First()).ToList();
                    var columns = headers.Select(h => h.Address.ColumnNumber).ToList();
                    foreach (var header in headers)
                    {
                        var col = header.Address.ColumnNumber;
                        var row = header.Address.RowNumber;
                        // أعمدة هذه المجموعة: من بعد الاسم السابق حتى الاسم التالي
                        var from = columns.Where(c => c < col).DefaultIfEmpty(0).Max() + 1;
                        var to = columns.Where(c => c > col).DefaultIfEmpty(used.RangeAddress.LastAddress.ColumnNumber + 1).Min() - 1;

                        var grade = 0;
                        for (var r = row - 1; r >= 1 && grade == 0; r--)
                            for (var c = Math.Max(from, col - 2); c <= col && grade == 0; c++)
                                grade = GradeOf(sheet.Cell(r, c).GetFormattedString());
                        if (grade == 0) grade = GradeOf(sheet.Name);
                        if (grade == 0) grade = defaultGrade;

                        int Find(string word, int low, int high) => Enumerable.Range(low, Math.Max(0, high - low + 1))
                            .FirstOrDefault(c => sheet.Cell(row, c).GetFormattedString().Contains(word));
                        var idCol = Find("القومى", col + 1, Math.Min(to, col + 3));
                        if (idCol == 0) idCol = Find("القومي", col + 1, Math.Min(to, col + 3));
                        var codeCol = Find("كود", Math.Max(from, col - 2), col - 1);
                        var classCol = Find("الفصل", from, to);
                        var religionCol = Find("ديانة", from, to);
                        if (religionCol == 0) religionCol = Find("الديانة", from, to);
                        var statusCol = Find("القيد", from, to);
                        var mergeCol = Find("دمج", from, to);   // صفة الدمج (مربع اختيار) إن وُجد عمود لها

                        var last = sheet.Column(col).LastCellUsed()?.Address.RowNumber ?? row;
                        var sectionStatus = "";
                        for (var r = row + 1; r <= last; r++)
                        {
                            var name = string.Join(" ", sheet.Cell(r, col).GetFormattedString().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                            if (name.Length < 3) continue;
                            // صفوف عناوين الأقسام (المنقولون/المحولون/المستجدون) تحدد حالة قيد ما بعدها ولا تُعد تلاميذ أبداً
                            var section = SectionStatusOf(name);
                            if (section != null && new[] { idCol, codeCol, classCol }.All(c => c == 0 || sheet.Cell(r, c).GetFormattedString().Trim() == ""))
                            { sectionStatus = section; continue; }
                            string Text(int c) => c == 0 ? "" : sheet.Cell(r, c).Value.ToString().Trim();
                            var nationalId = Mark.NormalizeDigits(Text(idCol));
                            var religionText = Text(religionCol);
                            var student = new Student
                            {
                                Grade = grade, Name = name, NationalId = nationalId, Code = Text(codeCol), Class = Text(classCol),
                                Gender = Student.GenderFromNationalId(nationalId),
                                Religion = religionText.Contains("مسيح") || religionText.Contains("نصران") ? "مسيحي"
                                    : religionText.Contains("مسلم") ? "مسلم" : "مسلم"
                            };
                            var statusText = Text(statusCol).Trim();
                            if (statusText != "") student.Status = statusText.TrimEnd('*');
                            else if (sectionStatus != "") student.Status = sectionStatus;
                            if (mergeCol != 0)
                            {
                                var mark = Text(mergeCol).Trim();
                                student.Merge = mark == "✓" || mark == "✔" || mark == "نعم" || mark == "صح" || mark == "1"
                                    || mark.Equals("true", StringComparison.OrdinalIgnoreCase) || mark.Equals("yes", StringComparison.OrdinalIgnoreCase);
                            }
                            result.Add(student);
                        }
                    }
                }
            }
            return result;
        }

        /// <summary>يضيف الجديد فقط (بالرقم القومي أو الاسم داخل الصف). يرجع (المضاف، المكرر).</summary>
        public static (int Added, int Skipped) Import(Database db, IEnumerable<Student> students)
        {
            var added = 0;
            var skipped = 0;
            db.Transaction(() =>
            {
                var existing = Enumerable.Range(1, 6).SelectMany(db.Students).ToList();
                var ids = new HashSet<string>(existing.Where(s => s.NationalId != "").Select(s => s.NationalId));
                var names = new HashSet<(int, string)>(existing.Select(s => (s.Grade, s.Name)));
                foreach (var s in students)
                {
                    if ((s.NationalId != "" && ids.Contains(s.NationalId)) || names.Contains((s.Grade, s.Name))) { skipped++; continue; }
                    db.Save(s);
                    if (s.NationalId != "") ids.Add(s.NationalId);
                    names.Add((s.Grade, s.Name));
                    added++;
                }
            });
            db.Log($"استيراد من Excel: {added} جديد، {skipped} مكرر");
            return (added, skipped);
        }

        /// <summary>ورقة واحدة داخل ملف التصدير: اسم التبويب + العنوان داخل الورقة + الجدول.</summary>
        public sealed class ExportSheet
        {
            public string Name { get; set; } = "البيانات";
            public string Title { get; set; } = "";
            public DataTable Table { get; set; }
        }

        public static void WriteTable(DataTable table, string title, string path) =>
            WriteTables(new[] { new ExportSheet { Name = "البيانات", Title = title, Table = table } }, path);

        /// <summary>يكتب عدة جداول في ملف واحد، كل جدول في ورقة مستقلة.</summary>
        public static void WriteTables(IEnumerable<ExportSheet> sheets, string path)
        {
            using (var book = new XLWorkbook())
            {
                var used = new HashSet<string>();
                foreach (var sheet in sheets ?? Enumerable.Empty<ExportSheet>())
                {
                    if (sheet?.Table == null) continue;
                    var name = UniqueSheetName(used, sheet.Name);
                    FillSheet(book.Worksheets.Add(name), sheet.Table, sheet.Title);
                }
                if (!book.Worksheets.Any()) book.Worksheets.Add("البيانات").Cell(1, 1).Value = "لا توجد بيانات";
                book.SaveAs(path);
            }
        }

        private static string UniqueSheetName(HashSet<string> used, string requested)
        {
            var name = string.IsNullOrWhiteSpace(requested) ? "ورقة" : requested.Trim();
            if (name.Length > 28) name = name.Substring(0, 28);
            // أسماء لا يقبلها Excel في اسم الورقة
            foreach (var bad in new[] { ":", "\\", "/", "?", "*", "[", "]" })
                name = name.Replace(bad, " ");
            var candidate = name;
            var index = 2;
            while (!used.Add(candidate)) candidate = name + " " + index++;
            return candidate;
        }

        private static void FillSheet(IXLWorksheet sheet, DataTable table, string title)
        {
            sheet.RightToLeft = true;
            sheet.Cell(1, 1).Value = title;
            sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(16);
            for (var c = 0; c < table.Columns.Count; c++) sheet.Cell(3, c + 1).Value = table.Columns[c].Caption;
            for (var r = 0; r < table.Rows.Count; r++)
                for (var c = 0; c < table.Columns.Count; c++)
                    // نصوص دائماً: لا تتحول الأكواد لأرقام ولا تنفذ كمعادلات
                    sheet.Cell(r + 4, c + 1).Value = Convert.ToString(table.Rows[r][c]);
            var range = sheet.Range(3, 1, Math.Max(3, table.Rows.Count + 3), table.Columns.Count);
            range.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorder(XLBorderStyleValues.Thin);
            range.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);
            sheet.Range(3, 1, 3, table.Columns.Count).Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCEEF2"));
            sheet.Range(3, 1, 3, table.Columns.Count).Style.Alignment.SetWrapText(true);
            sheet.Row(3).Height = 30;
            sheet.Cell(table.Rows.Count + 5, 1).Value = Branding.Credit;
            sheet.Columns().AdjustToContents(3, 200);
            sheet.SheetView.FreezeRows(3);
        }

        /// <summary>قالب تلاميذ جاهز بأقسام حالة القيد (منقول/محول/مستجد)؛ يملأه المستخدم ويستورده فيفهم البرنامج الأقسام تلقائياً.</summary>
        public static void WriteStudentsTemplate(int grade, string path)
        {
            using (var book = new XLWorkbook())
            {
                var sheet = book.Worksheets.Add("البيانات الأساسية");
                sheet.RightToLeft = true;
                sheet.Cell(1, 1).Value = $"بيانات تلاميذ {Grades.Name(grade)}";
                sheet.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);
                var headers = new[] { "الاسم", "الرقم القومي", "الفصل", "الديانة", "حالة القيد", "دمج" };
                for (var c = 0; c < headers.Length; c++)
                {
                    var cell = sheet.Cell(2, c + 1);
                    cell.Value = headers[c];
                    cell.Style.Font.SetBold().Fill.SetBackgroundColor(XLColor.FromHtml("#DCEEF2"));
                }
                var r = 3;
                foreach (var section in new[] { "الطلاب المنقولون", "الطلاب المحولون", "الطلاب المستجدون" })
                {
                    var head = sheet.Cell(r++, 1);
                    head.Value = section;
                    head.Style.Font.SetBold().Font.SetFontColor(XLColor.FromHtml("#0F4C5C"));
                    r += 8; // صفوف فارغة يكتب فيها المستخدم
                }
                for (var c = 1; c <= headers.Length; c++) sheet.Column(c).Width = 22;
                sheet.Column(2).Width = 18;
                var guide = book.Worksheets.Add("تعليمات");
                guide.RightToLeft = true;
                guide.Cell(1, 1).Value = "اكتب كل تلميذ في صف مستقل داخل قسم حالته (منقول / محول / مستجد).";
                guide.Cell(2, 1).Value = "عناوين الأقسام لا تُعد تلاميذ. ويمكنك كتابة حالة القيد صراحة في عمودها فتتقدّم على القسم.";
                guide.Cell(3, 1).Value = "اكتب ✓ في عمود «دمج» أمام تلميذ الدمج (صفة مستقلة عن حالة القيد).";
                guide.Cell(4, 1).Value = "ثم استورد الملف من زر (استيراد من Excel) في صفحة التلاميذ.";
                book.SaveAs(path);
            }
        }

        /// <summary>قالب رصد: يصدر ثم يملأ في Excel ثم يستورد. العمود الأول معرف التلميذ.</summary>
        public static void WriteMarksTemplate(Database db, int grade, Subject subject, int term, string path)
        {
            var table = MarksTable(db, grade, subject, term);
            using (var book = new XLWorkbook())
            {
                var sheet = book.Worksheets.Add("الرصد");
                sheet.RightToLeft = true;
                sheet.Cell(1, 1).Value = $"{grade}|{subject.Key}|{term}";
                sheet.Row(1).Hide();
                for (var c = 0; c < table.Columns.Count; c++) sheet.Cell(2, c + 1).Value = table.Columns[c].Caption;
                for (var r = 0; r < table.Rows.Count; r++)
                    for (var c = 0; c < table.Columns.Count; c++)
                        sheet.Cell(r + 3, c + 1).Value = Convert.ToString(table.Rows[r][c]);
                sheet.Row(2).Style.Font.SetBold();
                sheet.Row(2).Style.Alignment.SetWrapText(true);
                sheet.Row(2).Height = 30;
                sheet.Columns().AdjustToContents(2, 100);
                book.SaveAs(path);
            }
        }

        public static DataTable MarksTable(Database db, int grade, Subject subject, int term)
        {
            var table = new DataTable();
            table.Columns.Add("id").Caption = "م التلميذ";
            table.Columns.Add("name").Caption = "الاسم";
            table.Columns.Add("seat").Caption = "رقم الجلوس";
            foreach (var (key, caption) in MarkColumns(subject, term))
                table.Columns.Add(key).Caption = $"{caption}\n{Components.Max(subject, term, key):0}";
            var scores = db.Scores(grade);
            foreach (var s in db.Students(grade))
            {
                var row = table.NewRow();
                row["id"] = s.Id;
                row["name"] = s.Name;
                row["seat"] = s.SeatNumber == 0 ? "" : s.SeatNumber.ToString();
                if (scores.TryGetValue(s.Id, out var set))
                    foreach (var (key, _) in MarkColumns(subject, term))
                        row[key] = set[subject.Key, term, key].ToString();
                table.Rows.Add(row);
            }
            return table;
        }

        public static IEnumerable<(string Key, string Caption)> MarkColumns(Subject subject, int term)
        {
            if (term == 3) return new[] { (Components.Total, "درجة الدور الثاني") };
            if (!subject.HasExam) return new[] { (Components.Total, "الدرجة") };
            var columns = Components.Coursework.Select(c => (c.Key, c.Name))
                .Concat(new[] { (Components.Total, "المجموع"), (Components.Exam, "الامتحان") }).ToList();
            return columns;
        }

        /// <summary>يستورد قالب الرصد كله أو لا شيء. أي خطأ يوقف العملية ويذكر مكانه.</summary>
        public static int ImportMarks(Database db, string path, string expectedSubjectKey = null)
        {
            using (var book = new XLWorkbook(path))
            {
                var sheet = book.Worksheet(1);
                var meta = sheet.Cell(1, 1).GetString().Split('|');
                if (meta.Length != 3) throw new InvalidOperationException("الملف ليس قالب رصد صادراً من البرنامج");
                var grade = int.Parse(meta[0]);
                var subject = Grades.Find(grade, meta[1], db.School);
                if (expectedSubjectKey != null && expectedSubjectKey != subject.Key)
                    throw new InvalidOperationException($"المادة في الملف هي ({subject.Name}) وليست المادة المقصودة حالياً. لم يُستورد شيء — افتح رصد المادة الصحيحة ثم أعد الاستيراد.");
                var term = int.Parse(meta[2]);
                var columns = MarkColumns(subject, term).ToList();
                var students = db.Students(grade).ToDictionary(s => s.Id);
                var count = 0;
                var last = sheet.LastRowUsed().RowNumber();
                db.Transaction(() =>
                {
                    for (var r = 3; r <= last; r++)
                    {
                        if (!long.TryParse(sheet.Cell(r, 1).Value.ToString(), out var id)) continue;
                        if (!students.TryGetValue(id, out var student) || student.Name != sheet.Cell(r, 2).GetString())
                            throw new InvalidOperationException($"الصف {r}: التلميذ لا يطابق قاعدة البيانات");
                        var texts = columns.Select((cc, i) => sheet.Cell(r, 4 + i).Value.ToString()).ToList();
                        var partKeys = Components.Coursework.Select(cp => cp.Key).ToList();
                        var splitImport = subject.HasExam && term < 3;
                        var hasParts = splitImport && columns
                            .Select((cc, i) => (cc.Key, Text: texts[i])).Any(x => partKeys.Contains(x.Key) && x.Text.Trim() != "");
                        for (var i = 0; i < columns.Count; i++)
                        {
                            var key = columns[i].Key;
                            if (splitImport && key == Components.Total && hasParts) continue;
                            if (splitImport && partKeys.Contains(key) && !hasParts) continue;
                            if (!Mark.TryParseEntry(texts[i], Components.Max(subject, term, key), out var mark, out var error))
                                throw new InvalidOperationException($"الصف {r} ({student.Name}): {error}");
                            db.SetMark(id, subject.Key, term, key, mark);
                        }
                        if (splitImport)
                        {
                            if (hasParts) db.SetMark(id, subject.Key, term, Components.Total, Mark.Empty);
                            else foreach (var k in partKeys) db.SetMark(id, subject.Key, term, k, Mark.Empty);
                        }
                        count++;
                    }
                });
                db.Log($"استيراد رصد {subject.Name} ({count} تلميذ)");
                return count;
            }
        }
    }
}
