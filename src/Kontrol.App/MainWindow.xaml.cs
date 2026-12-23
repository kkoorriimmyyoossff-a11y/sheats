using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Kontrol.Core;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using LicenseManager = Kontrol.Core.LicenseManager;

namespace Kontrol.App
{
    public partial class MainWindow : Window
    {
        private const string ExcelFilter = "Excel|*.xlsx;*.xlsm";
        private const string AbsenceItem = "الغياب (عدد الأيام)";

        private readonly Database _db;
        private readonly LicenseManager _license;
        private DataTable _marks;
        private (int Grade, int Term, Subject Subject) _markContext;
        private bool _loading;

        public MainWindow(Database db, LicenseManager license)
        {
            _db = db;
            _license = license;
            InitializeComponent();
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = Branding.AppName + " - " + Branding.Credit;
            CreditText.Text = Branding.Credit;

            _loading = true;
            foreach (var box in new[] { StudentGrade, MarkGrade, ResultGrade, SeatGrade })
                Fill(box, Grades.Names);
            Fill(MarkTerm, new[] { "الترم الأول", "الترم الثاني", "الدور الثاني" });
            Fill(ResultPeriod, new[] { "نصف العام", "آخر العام" });
            Fill(SeatOrder, new[] { "عام", "بنين", "بنات" });
            FillSubjects();
            _loading = false;

            BuildStudentColumns();
            BuildSettings();
            WireEvents();
            Tabs.SelectedIndex = 0;
            RefreshTab();
        }

        private static void Fill(ComboBox box, IEnumerable<string> items)
        {
            box.ItemsSource = items.ToList();
            box.SelectedIndex = 0;
        }

        private static void Click(Button button, Action action) => button.Click += (s, e) =>
        {
            try { action(); }
            catch (Exception ex) { Ui.Error(ex.Message); }
        };

        private void WireEvents()
        {
            Tabs.SelectionChanged += (s, e) => { if (e.Source == Tabs) RefreshTab(); };
            StudentGrade.SelectionChanged += (s, e) => { if (!_loading) LoadStudents(); };
            ResultGrade.SelectionChanged += (s, e) => { if (!_loading) LoadResults(); };
            ResultPeriod.SelectionChanged += (s, e) => { if (!_loading) LoadResults(); };
            SeatGrade.SelectionChanged += (s, e) => { if (!_loading) LoadSeats(); };
            MarkGrade.SelectionChanged += (s, e) => { if (!_loading) ChangeMarks(true); };
            MarkTerm.SelectionChanged += (s, e) => { if (!_loading) ChangeMarks(true); };
            MarkSubject.SelectionChanged += (s, e) => { if (!_loading) ChangeMarks(false); };

            Click(AddStudent, () =>
            {
                var s = new Student { Grade = StudentGrade.SelectedIndex + 1, Name = "تلميذ جديد" };
                _db.Save(s);
                LoadStudents();
                var added = ((List<Student>)StudentsGrid.ItemsSource).First(x => x.Id == s.Id);
                StudentsGrid.SelectedItem = added;
                StudentsGrid.ScrollIntoView(added);
            });
            Click(DeleteStudent, () =>
            {
                var selected = StudentsGrid.SelectedItems.OfType<Student>().ToList();
                if (selected.Count == 0 || !Ui.Confirm($"حذف {selected.Count} تلميذ وكل درجاتهم؟")) return;
                _db.AutoBackup("قبل-الحذف");
                foreach (var s in selected) _db.Delete(s);
                LoadStudents();
            });
            Click(ImportStudents, () =>
            {
                var path = Ui.OpenPath(ExcelFilter);
                if (path == null) return;
                var students = ExcelIO.ReadStudents(path, StudentGrade.SelectedIndex + 1);
                if (students.Count == 0) { Ui.Error("لم أجد عموداً بعنوان (الاسم) أو (اسم التلميذ)"); return; }
                var summary = string.Join("\n", students.GroupBy(s => s.Grade).OrderBy(g => g.Key).Select(g => $"{Grades.Name(g.Key)}: {g.Count()}"));
                if (!Ui.Confirm("سيتم استيراد:\n" + summary + "\n\nمتابعة؟")) return;
                _db.AutoBackup("قبل-الاستيراد");
                var (added, skipped) = ExcelIO.Import(_db, students);
                Ui.Info($"تمت إضافة {added} تلميذ، وتخطي {skipped} مكرر");
                LoadStudents();
            });
            Click(ExportStudents, () =>
            {
                var grade = StudentGrade.SelectedIndex + 1;
                var table = new DataTable();
                foreach (var c in new[] { "رقم الجلوس", "الاسم", "الفصل", "النوع", "الديانة", "حالة القيد", "الرقم القومي", "الكود", "اللجنة" })
                    table.Columns.Add(c);
                foreach (var s in _db.Students(grade))
                    table.Rows.Add(s.SeatNumber, s.Name, s.Class, s.Gender, s.Religion, s.Status, s.NationalId, s.Code, s.Committee);
                ExportExcel(table, "تلاميذ " + Grades.Name(grade));
            });
            StudentsGrid.RowEditEnding += (s, e) =>
            {
                if (e.EditAction != DataGridEditAction.Commit || !(e.Row.Item is Student student)) return;
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        student.NationalId = Mark.NormalizeDigits(student.NationalId).Trim();
                        if (student.NationalId != "" && Student.BirthDate(student.NationalId) == null)
                            Ui.Error($"الرقم القومي غير صحيح: {student.Name}");
                        if (student.Gender == "") student.Gender = Student.GenderFromNationalId(student.NationalId);
                        _db.Save(student);
                    }
                    catch (Exception ex) { Ui.Error(ex.Message); LoadStudents(); }
                }));
            };

            Click(SaveMarks, () => SaveMarkTable());
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control || Tabs.SelectedIndex != 2) return;
                e.Handled = true;
                SaveMarkTable();
            };
            Click(ExportTemplate, () =>
            {
                var c = _markContext;
                if (c.Subject == null) { Ui.Error("اختر مادة (الغياب يدخل من هنا مباشرة)"); return; }
                if (!SaveIfDirty()) return;
                var path = Ui.SavePath($"رصد {c.Subject.Name} - {Grades.Name(c.Grade)}.xlsx", ExcelFilter);
                if (path == null) return;
                ExcelIO.WriteMarksTemplate(_db, c.Grade, c.Subject, c.Term, path);
                Ui.Open(path);
            });
            Click(ImportMarks, () =>
            {
                if (!SaveIfDirty()) return;
                var path = Ui.OpenPath(ExcelFilter);
                if (path == null) return;
                _db.AutoBackup("قبل-استيراد-الرصد");
                Ui.Info($"تم استيراد رصد {ExcelIO.ImportMarks(_db, path)} تلميذ");
                LoadMarks();
            });

            Click(PdfSheet, () => ExportResultsPdf("شيت", (sc, g, p, r) => Pdf.ResultSheet(sc, g, p, r)));
            Click(PdfCertificates, () => ExportResultsPdf("شهادات", Pdf.Certificates));
            Click(PdfStatistics, () => ExportResultsPdf("إحصاء", Pdf.Statistics));
            Click(PdfTop, () => ExportResultsPdf("أوائل", Pdf.TopTen));
            Click(PdfSecondRound, () =>
            {
                if (!CurrentResults().Any(r => r.Result.Outcome == Outcome.SecondRound))
                {
                    Ui.Info("لا يوجد تلاميذ دور ثان (اختر آخر العام)");
                    return;
                }
                ExportResultsPdf("الدور الثاني", Pdf.SecondRoundList);
            });
            Click(ExcelResults, () =>
            {
                var grade = ResultGrade.SelectedIndex + 1;
                ExportExcel(Results.ToTable(grade, CurrentResults()), $"نتيجة {ResultPeriod.SelectedItem} {Grades.Name(grade)}");
            });

            Click(AssignSeats, () =>
            {
                var grade = SeatGrade.SelectedIndex + 1;
                if (!int.TryParse(Mark.NormalizeDigits(SeatStart.Text), out var start) || !int.TryParse(Mark.NormalizeDigits(SeatSize.Text), out var size))
                { Ui.Error("أدخل أرقاماً صحيحة"); return; }
                if (!Ui.Confirm("سيعاد توزيع أرقام الجلوس لهذا الصف. متابعة؟")) return;
                _db.AssignSeats(grade, start, size, (string)SeatOrder.SelectedItem);
                LoadSeats();
            });
            Click(PdfLabels, () => ExportPdf("أرقام الجلوس", Pdf.SeatLabels(_db.School, SeatGrade.SelectedIndex + 1, SeatedStudents())));
            Click(PdfCommittees, () => ExportPdf("كشوف المناداة", Pdf.CommitteeList(_db.School, SeatGrade.SelectedIndex + 1, SeatedStudents())));

            Click(Backup, () =>
            {
                var path = Ui.SavePath($"kontrol-{DateTime.Now:yyyyMMdd-HHmm}.ctlbak", "نسخة احتياطية|*.ctlbak");
                if (path == null) return;
                _db.BackupTo(path);
                _db.Log("حفظ نسخة احتياطية");
                Ui.Info("تم حفظ النسخة. يفضل نقلها على فلاشة.");
                LoadAudit();
            });
            Click(Restore, () =>
            {
                var path = Ui.OpenPath("نسخة احتياطية|*.ctlbak");
                if (path == null) return;
                var password = Ui.AskPassword("استرجاع نسخة يستبدل كل البيانات الحالية (مع كلمة سرها). أدخل كلمة السر الحالية:");
                if (password == null) return;
                if (!Core.Password.Verify(password, _db.Get("password"))) { Ui.Error("كلمة السر خاطئة"); return; }
                _db.Restore(path);
                Ui.Info("تم الاسترجاع");
                BuildSettings();
                LoadAudit();
            });
            Click(OpenBackups, () =>
            {
                var folder = Path.Combine(Path.GetDirectoryName(_db.FilePath), "Backups");
                Directory.CreateDirectory(folder);
                Ui.Open(folder);
            });
            Click(Wipe, () =>
            {
                var password = Ui.AskPassword("سيتم مسح كل التلاميذ والدرجات. أدخل كلمة السر للتأكيد:");
                if (password == null) return;
                if (!_db.WipeAll(password)) { Ui.Error("كلمة السر خاطئة"); return; }
                _marks = null;
                Ui.Info("تم المسح. توجد نسخة احتياطية تلقائية في مجلد النسخ.");
                LoadAudit();
            });
        }

        private void RefreshTab()
        {
            switch (Tabs.SelectedIndex)
            {
                case 0: LoadHome(); break;
                case 1: LoadStudents(); break;
                case 2: if (_marks == null || !Dirty) LoadMarks(); break;
                case 3: LoadResults(); break;
                case 4: LoadSeats(); break;
                case 5: LoadAudit(); break;
                case 7: About.Content = ActivationWindow.Panel(_license, _db, RefreshTab); break;
            }
            var status = _license.Check(DateTime.UtcNow);
            LicenseText.Text = status.State == LicenseState.Licensed ? "نسخة مفعلة"
                : $"نسخة تجريبية - باقي {Math.Ceiling(Math.Max(0, status.Remaining.TotalHours)):0} ساعة";
        }

        private void LoadHome()
        {
            var school = _db.School;
            SchoolTitle.Text = school.School == "" ? "أهلاً بك — ابدأ بإدخال بيانات المدرسة من الإعدادات" : $"مدرسة {school.School} — {school.Year}";
            Cards.Children.Clear();
            for (var g = 1; g <= 6; g++)
            {
                var panel = new StackPanel();
                panel.Children.Add(Ui.Text(Grades.Name(g), 15, true));
                panel.Children.Add(Ui.Text(_db.Students(g).Count.ToString(), 36, true));
                panel.Children.Add(Ui.Text("تلميذ"));
                Cards.Children.Add(new Border
                {
                    Child = panel, Width = 240, Margin = new Thickness(6), Padding = new Thickness(16),
                    Background = System.Windows.Media.Brushes.White, CornerRadius = new CornerRadius(10)
                });
            }
        }

        private void BuildStudentColumns()
        {
            void Text(string header, string property, double width, bool readOnly = false) => StudentsGrid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Width = width, IsReadOnly = readOnly,
                Binding = new Binding(property) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay }
            });
            void Choice(string header, string property, double width, params string[] items) => StudentsGrid.Columns.Add(new DataGridComboBoxColumn
            {
                Header = header, Width = width, ItemsSource = items, SelectedItemBinding = new Binding(property)
            });
            Text("الجلوس", nameof(Student.SeatNumber), 70, true);
            Text("الاسم", nameof(Student.Name), 260);
            Text("الفصل", nameof(Student.Class), 60);
            Text("الرقم القومي", nameof(Student.NationalId), 140);
            Choice("النوع", nameof(Student.Gender), 80, "", "ذكر", "أنثى");
            Choice("الديانة", nameof(Student.Religion), 90, "مسلم", "مسيحي");
            Choice("حالة القيد", nameof(Student.Status), 100, "منقول", "معيد", "منقطع", "دمج");
            Text("الكود", nameof(Student.Code), 100);
            Text("ولي الأمر", nameof(Student.Guardian), 140);
            Text("العنوان", nameof(Student.Address), 180);
        }

        private void LoadStudents() => StudentsGrid.ItemsSource = _db.Students(StudentGrade.SelectedIndex + 1);

        // ---------- الرصد ----------
        private bool Dirty => _marks?.GetChanges() != null;

        private void FillSubjects()
        {
            var items = Grades.Subjects(MarkGrade.SelectedIndex + 1).Select(s => s.Name).ToList();
            if (MarkTerm.SelectedIndex < 2) items.Add(AbsenceItem);
            var index = Math.Max(0, MarkSubject.SelectedIndex);
            MarkSubject.ItemsSource = items;
            MarkSubject.SelectedIndex = Math.Min(index, items.Count - 1);
        }

        private void ChangeMarks(bool refill)
        {
            if (!SaveIfDirty())
            {
                // فشل الحفظ: ارجع للاختيار السابق حتى لا تضيع الدرجات
                _loading = true;
                MarkGrade.SelectedIndex = _markContext.Grade - 1;
                MarkTerm.SelectedIndex = _markContext.Term - 1;
                FillSubjects();
                MarkSubject.SelectedItem = _markContext.Subject?.Name ?? AbsenceItem;
                _loading = false;
                return;
            }
            if (refill) { _loading = true; FillSubjects(); _loading = false; }
            LoadMarks();
        }

        private bool SaveIfDirty()
        {
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            if (!Dirty) return true;
            if (Ui.Confirm("توجد درجات لم تحفظ. حفظها الآن؟")) return SaveMarkTable();
            _marks.RejectChanges();
            return true;
        }

        private void LoadMarks()
        {
            var grade = MarkGrade.SelectedIndex + 1;
            var term = MarkTerm.SelectedIndex + 1;
            var name = (string)MarkSubject.SelectedItem;
            var subject = Grades.Subjects(grade).FirstOrDefault(s => s.Name == name);
            _markContext = (grade, term, subject);

            if (subject != null) _marks = ExcelIO.MarksTable(_db, grade, subject, term);
            else
            {
                _marks = new DataTable();
                _marks.Columns.Add("id");
                _marks.Columns.Add("name").Caption = "الاسم";
                _marks.Columns.Add("seat").Caption = "رقم الجلوس";
                _marks.Columns.Add("days").Caption = "أيام الغياب";
                var absences = _db.Absences(grade);
                foreach (var s in _db.Students(grade))
                    _marks.Rows.Add(s.Id, s.Name, s.SeatNumber == 0 ? "" : s.SeatNumber.ToString(),
                        absences.TryGetValue((s.Id, term), out var d) ? d.ToString() : "");
            }
            _marks.AcceptChanges();

            MarksGrid.Columns.Clear();
            foreach (DataColumn column in _marks.Columns)
            {
                if (column.ColumnName == "id") continue;
                MarksGrid.Columns.Add(new DataGridTextColumn
                {
                    Header = column.Caption,
                    Binding = new Binding("[" + column.ColumnName + "]") { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
                    IsReadOnly = column.ColumnName == "name" || column.ColumnName == "seat",
                    Width = column.ColumnName == "name" ? 280 : column.ColumnName == "seat" ? 90 : DataGridLength.Auto,
                    MinWidth = 90
                });
            }
            MarksGrid.ItemsSource = _marks.DefaultView;
        }

        private bool SaveMarkTable()
        {
            if (_marks == null) return true;
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var (grade, term, subject) = _markContext;
            var errors = new List<string>();
            var pending = new List<Action>();
            var school = _db.School;
            foreach (DataRow row in _marks.Rows)
            {
                if (row.RowState != DataRowState.Modified) continue;
                var id = long.Parse(Convert.ToString(row["id"]), CultureInfo.InvariantCulture);
                if (subject == null)
                {
                    var text = Mark.NormalizeDigits(Convert.ToString(row["days"])).Trim();
                    var max = term == 1 ? school.SchoolDaysTerm1 : school.SchoolDaysTerm2;
                    if (text == "") pending.Add(() => _db.SetAbsence(id, term, null));
                    else if (int.TryParse(text, out var days) && days >= 0 && days <= max) pending.Add(() => _db.SetAbsence(id, term, days));
                    else errors.Add($"{row["name"]}: أيام الغياب من 0 إلى {max}");
                    continue;
                }
                foreach (var (key, caption) in ExcelIO.MarkColumns(subject, term))
                {
                    if (Mark.TryParse(Convert.ToString(row[key]), Components.Max(subject, term, key), out var mark, out var error))
                        pending.Add(() => _db.SetMark(id, subject.Key, term, key, mark));
                    else errors.Add($"{row["name"]} - {caption}: {error}");
                }
            }
            if (errors.Count > 0)
            {
                Ui.Error("لم يتم الحفظ. صحح الأخطاء:\n" + string.Join("\n", errors.Take(12)));
                return false;
            }
            _db.Transaction(() => { foreach (var save in pending) save(); });
            _marks.AcceptChanges();
            return true;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!SaveIfDirty()) e.Cancel = true;
            base.OnClosing(e);
        }

        // ---------- النتائج ----------
        private Period CurrentPeriod => ResultPeriod.SelectedIndex == 0 ? Period.MidYear : Period.Annual;

        private List<ResultRow> CurrentResults() => Results.Build(_db, ResultGrade.SelectedIndex + 1, CurrentPeriod);

        private void LoadResults()
        {
            var rows = CurrentResults();
            var table = Results.ToTable(ResultGrade.SelectedIndex + 1, rows);
            Show(ResultsGrid, table);
            ResultSummary.Text = $"المقيدون: {rows.Count}    ناجح: {rows.Count(r => r.Result.Outcome == Outcome.Passed)}    " +
                $"دور ثان / علاجي: {rows.Count(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial)}    " +
                $"غير مكتمل: {rows.Count(r => r.Result.Outcome == Outcome.Incomplete)}";
        }

        private static void Show(DataGrid grid, DataTable table)
        {
            grid.Columns.Clear();
            foreach (DataColumn c in table.Columns)
                grid.Columns.Add(new DataGridTextColumn
                {
                    Header = c.Caption, Binding = new Binding("[" + c.ColumnName + "]"),
                    Width = c.ColumnName == "name" ? new DataGridLength(230) : DataGridLength.Auto
                });
            grid.ItemsSource = table.DefaultView;
        }

        private void ExportResultsPdf(string kind, Func<SchoolInfo, int, Period, IReadOnlyList<ResultRow>, IDocument> create)
        {
            var grade = ResultGrade.SelectedIndex + 1;
            var rows = CurrentResults();
            var incomplete = rows.Count(r => r.Result.Outcome == Outcome.Incomplete);
            if (rows.Count == 0) { Ui.Error("لا يوجد تلاميذ"); return; }
            if (incomplete > 0 && !Ui.Confirm($"يوجد {incomplete} تلميذ رصدهم غير مكتمل. طباعة على أي حال؟")) return;
            ExportPdf($"{kind} {ResultPeriod.SelectedItem} {Grades.Name(grade)}", create(_db.School, grade, CurrentPeriod, rows));
        }

        private static void ExportPdf(string name, IDocument document)
        {
            var path = Ui.SavePath(name + ".pdf", "PDF|*.pdf");
            if (path == null) return;
            document.GeneratePdf(path);
            Ui.Open(path);
        }

        private static void ExportExcel(DataTable table, string title)
        {
            var path = Ui.SavePath(title + ".xlsx", ExcelFilter);
            if (path == null) return;
            ExcelIO.WriteTable(table, title, path);
            Ui.Open(path);
        }

        // ---------- اللجان ----------
        private List<Student> SeatedStudents()
        {
            var list = _db.Students(SeatGrade.SelectedIndex + 1);
            if (list.Count == 0 || list.Any(s => s.SeatNumber == 0)) throw new InvalidOperationException("وزع أرقام الجلوس أولاً لكل تلاميذ الصف");
            return list;
        }

        private void LoadSeats()
        {
            var table = new DataTable();
            table.Columns.Add("seat").Caption = "رقم الجلوس";
            table.Columns.Add("name").Caption = "الاسم";
            table.Columns.Add("committee").Caption = "اللجنة";
            foreach (var s in _db.Students(SeatGrade.SelectedIndex + 1))
                table.Rows.Add(s.SeatNumber == 0 ? "" : s.SeatNumber.ToString(), s.Name, s.Committee == 0 ? "" : s.Committee.ToString());
            Show(SeatsGrid, table);
        }

        private void LoadAudit()
        {
            var table = new DataTable();
            table.Columns.Add("at").Caption = "الوقت";
            table.Columns.Add("action").Caption = "العملية";
            foreach (var (at, action) in _db.AuditLog()) table.Rows.Add(at, action);
            Show(AuditGrid, table);
        }

        // ---------- الإعدادات ----------
        private void BuildSettings()
        {
            SettingsPanel.Children.Clear();
            var school = _db.School;
            TextBox Field(string label, string value)
            {
                SettingsPanel.Children.Add(Ui.Text(label));
                var box = new TextBox { Text = value };
                SettingsPanel.Children.Add(box);
                return box;
            }
            var governorate = Field("المحافظة", school.Governorate);
            var administration = Field("الإدارة التعليمية", school.Administration);
            var name = Field("اسم المدرسة", school.School);
            var manager = Field("مدير المدرسة", school.Manager);
            var head = Field("رئيس الكنترول", school.ControlHead);
            var year = Field("العام الدراسي", school.Year);
            var days1 = Field("عدد أيام الدراسة - الترم الأول", school.SchoolDaysTerm1.ToString());
            var days2 = Field("عدد أيام الدراسة - الترم الثاني", school.SchoolDaysTerm2.ToString());
            SettingsPanel.Children.Add(Ui.Button("حفظ بيانات المدرسة", () =>
            {
                if (!int.TryParse(Mark.NormalizeDigits(days1.Text), out var d1) || !int.TryParse(Mark.NormalizeDigits(days2.Text), out var d2) || d1 < 1 || d2 < 1)
                { Ui.Error("عدد أيام الدراسة غير صحيح"); return; }
                _db.School = new SchoolInfo
                {
                    Governorate = governorate.Text, Administration = administration.Text, School = name.Text, Manager = manager.Text,
                    ControlHead = head.Text, Year = year.Text, SchoolDaysTerm1 = d1, SchoolDaysTerm2 = d2
                };
                Ui.Info("تم الحفظ");
            }));
            SettingsPanel.Children.Add(Ui.Button("تغيير كلمة السر", () =>
            {
                var old = Ui.AskPassword("كلمة السر الحالية");
                if (old == null) return;
                if (!Core.Password.Verify(old, _db.Get("password"))) { Ui.Error("كلمة السر خاطئة"); return; }
                var next = Ui.AskPassword("كلمة السر الجديدة (4 حروف على الأقل)");
                if (next == null) return;
                if (next.Length < 4 || next != Ui.AskPassword("أعد كتابة كلمة السر الجديدة")) { Ui.Error("لم يتم التغيير"); return; }
                _db.Set("password", Core.Password.Hash(next));
                _db.Log("تغيير كلمة السر");
                Ui.Info("تم التغيير");
            }));
        }
    }
}
