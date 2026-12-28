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
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Kontrol.Core;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using LicenseManager = Kontrol.Core.LicenseManager;

namespace Kontrol.App
{
    public partial class MainWindow : Window
    {
        private const string ExcelFilter = "Excel|*.xlsx;*.xlsm";
        private static readonly string[] ShortGrades = { "الأول", "الثاني", "الثالث", "الرابع", "الخامس", "السادس" };
        private static readonly (string Title, string Hint)[] Pages =
        {
            ("الرئيسية", "تابع تقدم الرصد وابدأ من هنا"),
            ("التلاميذ", "عدّل أي خانة مباشرة، ويحفظ التعديل عند الانتقال لصف آخر في الجدول"),
            ("رصد الدرجات", "اختر المادة من القائمة ثم اكتب الدرجات"),
            ("الشيت", "جدول النتائج وطباعة الشيت PDF"),
            ("الطباعة", "الإحصاءات والنتائج وسجلات الكنترول"),
            ("الجلوس واللجان", "وزع الأرقام مرة واحدة ثم اطبع"),
            ("النسخ والبيانات", "احم بياناتك من الضياع"),
            ("الإعدادات", "تظهر هذه البيانات في رأس كل مطبوعة"),
            ("التفعيل والدعم", "تواصل مع المطور")
        };

        private readonly Database _db;
        private readonly LicenseManager _license;
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        private DataTable _marks;
        private (int Grade, int Term, Subject Subject) _markContext;
        private bool _loading;
        private bool _sidebarOpen = true;

        private int Grade => GradeBar.SelectedIndex + 1;

        public MainWindow(Database db, LicenseManager license)
        {
            _db = db;
            _license = license;
            InitializeComponent();
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = Branding.AppName + " - " + Branding.Credit;
            CreditText.Text = Branding.Credit;

            // استعادة حالة القائمة الجانبية (مخفية/ظاهرة) من المرة السابقة دون وميض
            if (_db.Get("sidebarCollapsed") == "1")
            {
                _sidebarOpen = false;
                SideBar.Width = 0;
                SideContent.Opacity = 0;
                Canvas.SetLeft(IslandButton, 10);
                IslandButton.ToolTip = "إظهار القائمة الجانبية";
                IslandButton.Loaded += (s, e) => ApplySidebar(false, false);
            }
            Click(IslandButton, ToggleSidebar);
            // إحساس لمسي سلس: تكبر قليلاً عند الوقوف عليها وتنكمش لحظة الضغط
            IslandButton.MouseEnter += (s, e) => AnimateIslandScale(1.07);
            IslandButton.MouseLeave += (s, e) => AnimateIslandScale(1);
            IslandButton.MouseDown += (s, e) => AnimateIslandScale(0.95);
            IslandButton.MouseUp += (s, e) => AnimateIslandScale(1.07);

            _loading = true;
            Fill(GradeBar, ShortGrades);
            Fill(MarkTerm, new[] { "الترم الأول", "الترم الثاني", "الدور الثاني" });
            Fill(EntryMode, new[] { "المجمع", "تفصيلي" });
            EntryMode.SelectedIndex = _db.Get("detailedEntry") == "1" ? 1 : 0;
            Fill(ResultPeriod, new[] { "الفصل الأول", "الفصل الثاني", "الدور الثاني" });
            Fill(ReportsPeriod, new[] { "الفصل الأول", "الفصل الثاني", "الدور الثاني" });
            Fill(SecretCodeModeBox, new[] { "تصاعدي", "معكوس", "بصفر بادئ" });
            CommitteeCombo.SelectionChanged += OnCommitteeSelected;
            _observerSaveTimer.Interval = TimeSpan.FromMilliseconds(600);
            _observerSaveTimer.Tick += (s, e) => SaveObserversNow();
            Closed += (s, e) => SaveObserversNow();
            FillSubjects();
            _loading = false;

            BuildStudentColumns();
            BuildSettings();
            WireEvents();
            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); Toast.Visibility = Visibility.Collapsed; };
            Tabs.SelectedIndex = 0;
            Nav.SelectedIndex = 0;
            RefreshTab();
        }

        private void AnimateIslandScale(double value)
        {
            var anim = new DoubleAnimation(value, TimeSpan.FromMilliseconds(160))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            IslandScale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
            IslandScale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
        }

        // طيّ/إظهار القائمة الجانبية بحركة انسيابية، مع بقاء كبسولة Dynamic Island عائمة فوق الحافة
        private void ToggleSidebar()
        {
            _sidebarOpen = !_sidebarOpen;
            // الحفظ اختياري: أي عطل فيه لا يجب أن يمنع الطيّ نفسه
            try { _db.Set("sidebarCollapsed", _sidebarOpen ? "0" : "1"); } catch { }
            ApplySidebar(_sidebarOpen, true);
        }

        private void ApplySidebar(bool open, bool animate)
        {
            _sidebarOpen = open;
            IslandButton.ToolTip = open ? "إخفاء القائمة الجانبية" : "إظهار القائمة الجانبية";
            var spin = IslandButton.Template?.FindName("IslandSpin", IslandButton) as RotateTransform;
            if (!animate)
            {
                SideBar.Width = open ? 196 : 0;
                SideContent.Opacity = open ? 1 : 0;
                Canvas.SetLeft(IslandButton, open ? 164 : 10);
                if (spin != null) spin.Angle = open ? 0 : -180;
                return;
            }
            var slide = TimeSpan.FromMilliseconds(380);
            SideBar.BeginAnimation(WidthProperty, new DoubleAnimation(open ? 196 : 0, slide)
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            // زنبرك خفيف لحركة الكبسولة يعطي إحساس الـDynamic Island
            IslandButton.BeginAnimation(Canvas.LeftProperty, new DoubleAnimation(open ? 164 : 10, slide)
                { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 } });
            SideContent.BeginAnimation(OpacityProperty, new DoubleAnimation(open ? 1 : 0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                BeginTime = open ? TimeSpan.FromMilliseconds(110) : TimeSpan.Zero
            });
            // السهم يلفّ من تحت (زاوية سالبة) لا من فوق، ومدته متزامنة مع الانزلاق لنعومة كاملة
            spin?.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(open ? 0 : -180, slide)
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        }

        private static void Fill(ListBox box, IEnumerable<string> items)
        {
            box.ItemsSource = items.ToList();
            box.SelectedIndex = 0;
        }

        private void Notify(string text)
        {
            ToastText.Text = "✓ " + text;
            Toast.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private static void Click(Button button, Action action) => button.Click += (s, e) =>
        {
            try { action(); }
            catch (Exception ex) { Ui.Error(ex.Message); }
        };

        private void WireEvents()
        {
            Tabs.SelectionChanged += (s, e) =>
            {
                if (e.Source != Tabs) return;
                Nav.SelectedIndex = Tabs.SelectedIndex;
                RefreshTab();
            };
            Nav.SelectionChanged += (s, e) => { if (Nav.SelectedIndex >= 0) Tabs.SelectedIndex = Nav.SelectedIndex; };
            GradeBar.SelectionChanged += (s, e) => { if (!_loading) ChangeGrade(); };
            ResultPeriod.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                if (ReportsPeriod.SelectedIndex != ResultPeriod.SelectedIndex) ReportsPeriod.SelectedIndex = ResultPeriod.SelectedIndex;
                LoadResults();
            };
            ReportsPeriod.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                if (ReportsPeriod.SelectedIndex != ResultPeriod.SelectedIndex) ResultPeriod.SelectedIndex = ReportsPeriod.SelectedIndex;
                LoadReportsStats();
            };
            MarkTerm.SelectionChanged += (s, e) => { if (!_loading) { ChangeMarks(true); SyncTermButtons(); } };
            MarkSubject.SelectionChanged += (s, e) => { if (!_loading && MarkSubject.SelectedItem != null) ChangeMarks(false); };
            EntryMode.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                _db.Set("detailedEntry", EntryMode.SelectedIndex.ToString());
                ChangeMarks(false);
            };
            StudentSearch.TextChanged += (s, e) => FilterStudents();
            MarkSearch.TextChanged += (s, e) => FilterMarks();

            Click(AddStudent, () =>
            {
                var s = new Student { Grade = Grade, Name = "تلميذ جديد" };
                _db.Save(s);
                StudentSearch.Text = "";
                LoadStudents();
                var added = ((List<Student>)StudentsGrid.ItemsSource).First(x => x.Id == s.Id);
                StudentsGrid.SelectedItem = added;
                StudentsGrid.ScrollIntoView(added);
            });
            Click(DeleteStudent, () =>
            {
                var selected = StudentsGrid.SelectedItems.OfType<Student>().ToList();
                if (selected.Count == 0 || !Ui.Confirm($"حذف {selected.Count} تلميذ وكل درجاتهم؟")) return;
                if (!ConfirmPassword($"حذف {selected.Count} تلميذ وكل درجاتهم")) return;
                _db.AutoBackup("قبل-الحذف");
                foreach (var s in selected) _db.Delete(s);
                LoadStudents();
            });
            Click(ImportStudents, () =>
            {
                var path = Ui.OpenPath(ExcelFilter);
                if (path == null) return;
                var students = ExcelIO.ReadStudents(path, Grade);
                if (students.Count == 0) { Ui.Error("لم أجد عموداً بعنوان (الاسم) أو (اسم التلميذ)"); return; }
                var summary = string.Join("\n", students.GroupBy(s => s.Grade).OrderBy(g => g.Key).Select(g => $"{Grades.Name(g.Key)}: {g.Count()}"));
                if (!Ui.Confirm("سيتم استيراد:\n" + summary + "\n\nمتابعة؟")) return;
                _db.AutoBackup("قبل-الاستيراد");
                var (added, skipped) = ExcelIO.Import(_db, students);
                Notify($"تمت إضافة {added} تلميذ، وتخطي {skipped} مكرر");
                LoadStudents();
            });
            Click(StudentsTemplate, () =>
            {
                var path = Ui.SavePath($"قالب تلاميذ {Grades.Name(Grade)}.xlsx", ExcelFilter);
                if (path == null) return;
                ExcelIO.WriteStudentsTemplate(Grade, path);
                Ui.Open(path);
            });
            Click(ExportStudents, () =>
            {
                var grade = Grade;
                var observers = _db.GradeObservers(grade);
                var desks = _db.GradeCommittees(grade);
                var table = new DataTable();
                foreach (var c in new[] { "رقم الجلوس", "الاسم", "الصف", "الفصل", "النوع", "الديانة", "حالة القيد", "الرقم القومي", "الكود", "اللجنة", "الملاحظ الأول", "الملاحظ الثاني" })
                    table.Columns.Add(c);
                foreach (var s in _db.Students(grade))
                {
                    var pair = s.Committee > 0 && observers.ContainsKey(s.Committee) ? observers[s.Committee] : new string[0];
                    table.Rows.Add(s.SeatNumber, s.Name, Grades.Name(grade), s.Class, s.Gender, s.Religion, s.Status, s.NationalId, s.Code, s.Committee,
                        pair.ElementAtOrDefault(0) ?? "", pair.ElementAtOrDefault(1) ?? "");
                }

                // ورقة ثانية: لجان هذا الصف وملاحظوها (تُقرأ في تطبيق الأندرويد)
                var committeesTable = new DataTable();
                foreach (var c in new[] { "الصف", "اللجنة", "الملاحظ الأول", "الملاحظ الثاني", "عدد التلاميذ", "الأدراج" })
                    committeesTable.Columns.Add(c);
                var students = _db.Students(grade);
                var committees = Enumerable.Range(1, Math.Max(desks.Count, students.Select(st => st.Committee).DefaultIfEmpty(0).Max()))
                    .Where(c => desks.Count >= c || students.Any(st => st.Committee == c)).ToList();
                foreach (var committee in committees)
                {
                    var pair = observers.ContainsKey(committee) ? observers[committee] : new string[0];
                    committeesTable.Rows.Add(Grades.Name(grade), committee, pair.ElementAtOrDefault(0) ?? "", pair.ElementAtOrDefault(1) ?? "",
                        students.Count(st => st.Committee == committee), committee <= desks.Count ? desks[committee - 1] : 0);
                }
                ExportExcel(table, "تلاميذ " + Grades.Name(grade), committeesTable);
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

            SetupMarksGrid();
            Click(Term1Button, () => { ResultPeriod.SelectedIndex = 0; MarkTerm.SelectedIndex = 0; });
            Click(Term2Button, () => { ResultPeriod.SelectedIndex = 1; MarkTerm.SelectedIndex = 1; });
            Click(SaveMarks, () => SaveFromUser());
            Click(ClearAllMarks, () =>
            {
                if (!SaveIfDirty()) return;
                var (grade, term, subject) = _markContext;
                var what = subject == null ? "أيام غياب الترم" : $"درجات {subject.Name} ({(term == 3 ? "الدور الثاني" : "الترم " + term)})";
                if (!ConfirmPassword("مسح " + what + " لكل التلاميذ")) return;
                _db.AutoBackup("قبل-مسح-الدرجات");
                _db.Transaction(() =>
                {
                    foreach (var s in _db.Students(grade))
                    {
                        if (subject == null) _db.SetAbsence(s.Id, term, null);
                        else foreach (var (key, _) in ExcelIO.MarkColumns(subject, term))
                            _db.SetMark(s.Id, subject.Key, term, key, Mark.Empty);
                    }
                });
                _db.Log("مسح " + what);
                ReloadMarks();
                Notify("تم المسح");
            });
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control || Tabs.SelectedIndex != 2) return;
                e.Handled = true;
                SaveFromUser();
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
                Notify($"تم استيراد رصد {ExcelIO.ImportMarks(_db, path, _markContext.Subject?.Key)} تلميذ");
                ReloadMarks();
            });

            // الشيت يُطبع من شاشته، وبقية المطبوعات من شاشة «الطباعة» (الإحصاءات/سجلات الكنترول)
            void PrintSheet() => ExportResultsPdf("شيت", (sc, g, p, r) => Pdf.ResultSheet(sc, g, p, r, _db.SubjectConfigs(g)));
            void PrintCertificates()
            {
                var selected = SelectedResultRows();
                if (selected.Count == 0) { Ui.Error("حدد تلميذاً واحداً أو أكثر من جدول النتائج أولاً — لا استخراج جماعياً للشهادات"); return; }
                var incomplete = selected.Count(r => r.Result.Outcome == Outcome.Incomplete);
                if (incomplete > 0 && !Ui.Confirm($"يوجد {incomplete} من المحددين رصدهم غير مكتمل. طباعة على أي حال؟")) return;
                ExportPdf($"شهادات {Grades.Name(Grade)}", Pdf.Certificates(_db.School, Grade, CurrentPeriod, selected));
            }
            void PrintStatistics() => ExportResultsPdf("إحصاء", Pdf.Statistics);
            void PrintSubjectLevels() => ExportResultsPdf("إحصاء مستويات المواد", (sc, g, p, r) => Pdf.SubjectLevels(sc, g, p, r, _db.SubjectConfigs(g)));
            void PrintTop() => ExportResultsPdf("أوائل", Pdf.TopTen);
            void PrintSuccess() => ExportResultsPdf("بيان النجاح", Pdf.SuccessStatement);
            void Print65() => ExportResultsPdf("توزيع الامتحان", Pdf.ExamDistribution);
            void PrintPrep()
            {
                if (Grade != 6) { Ui.Info("كشف تنسيق الإعدادية خاص بالصف السادس فقط"); return; }
                var rows = Results.Build(_db, 6, Period.Annual);
                if (rows.Count == 0) { Ui.Error("لا يوجد تلاميذ"); return; }
                ExportPdf("كشف تنسيق إعدادي", Pdf.PreparatoryList(_db.School, 6, rows));
            }
            void PrintSecondRound()
            {
                if (!CurrentResults().Any(r => r.Result.Outcome == Outcome.SecondRound))
                {
                    Ui.Info("لا يوجد تلاميذ دور ثان (اختر الفصل الثاني)");
                    return;
                }
                ExportResultsPdf("الدور الثاني", Pdf.SecondRoundList);
            }
            void PrintExcelResults()
            {
                var grade = Grade;
                ExportExcel(Results.ToTable(grade, CurrentResults(), _db.School, _db.SubjectConfigs(grade), CurrentPeriod), $"نتيجة {ResultPeriod.SelectedItem} {Grades.Name(grade)}");
            }
            Click(PdfSheet, PrintSheet);
            Click(RepCertificates, PrintCertificates);
            Click(RepStatistics, PrintStatistics);
            Click(RepSubjectLevels, PrintSubjectLevels);
            Click(RepTop, PrintTop);
            Click(RepSuccess, PrintSuccess);
            Click(Rep65, Print65);
            Click(RepPrep, PrintPrep);
            Click(RepSecondRound, PrintSecondRound);
            Click(RepExcel, PrintExcelResults);

            // سجلات الكنترول الـ27 من ملفات إكسل الصفوف الستة: لكل سجل زران — «طباعة بالبيانات» يملأ من بيانات المدرسة وتوزيع الملاحظين المحفوظ، و«طباعة مفرغ» قالب فارغ يُملأ يدوياً
            var registerNames = new[]
            {
                "محضر تشكيل لجنة النظام والمراقبة", "تعيين مراقبي اللجان", "توزيع خطة العمل داخل الكنترول",
                "تعيين مسئول الأمن", "تعليمات أمن اللجنة", "تعليمات سير الامتحان", "إقرار موانع الامتحانات",
                "محضر فرز أوراق الإجابة", "كشف المنتدبين", "إقرار موانع المنتدبين", "كشف حضور وانصراف المنتدبين",
                "بيان أعداد التلاميذ المتقدمين", "استمارة غياب", "الغياب اليومي", "محضر فتح وغلق حجرة الكنترول",
                "محضر فتح وغلق حجرة الأسئلة", "محضر فتح مظاريف الأسئلة", "محضر فتح نموذج الإجابة",
                "محضر استلام أوراق الإجابة للتصحيح", "محضر توزيع الملاحظة", "محضر توزيع التصحيح", "مواعيد دق الجرس",
                "محضر الأوراق الزائدة", "محضر مراجعة نسبة 10٪", "دليل اللجان", "إقرار الانتهاء من تدريس المناهج",
                "أغلفة وملصقات الكنترول"
            };
            for (var i = 0; i < registerNames.Length; i++)
            {
                var number = i + 1;
                var name = registerNames[i];
                var card = new Border
                {
                    Style = (Style)FindResource("Card"),
                    Padding = new Thickness(10),
                    Margin = new Thickness(4),
                    Width = 315
                };
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock { Text = number + ". " + name, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold, FontSize = 14 });
                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                btnRow.Children.Add(Ui.Button("طباعة بالبيانات", () => PrintRegister(number, name, true)));
                btnRow.Children.Add(Ui.Button("طباعة مفرغ", () => PrintRegister(number, name, false)));
                stack.Children.Add(btnRow);
                card.Child = stack;
                RegistersPanel.Children.Add(card);
            }
            void PrintRegister(int n, string regName, bool filled)
            {
                var period = ReportsPeriod.SelectedIndex switch { 0 => Period.MidYear, 2 => Period.SecondRound, _ => Period.Annual };
                if (!filled)
                {
                    ExportPdf("سجل " + n + " - " + regName + " (مفرغ)", Pdf.ControlRegister(_db.School, period, n));
                    return;
                }
                var all = Enumerable.Range(1, 6).SelectMany(g => _db.Students(g)).ToList();
                var gradeStudents = _db.Students(Grade);
                var ranges = gradeStudents.Where(st => st.Committee > 0).GroupBy(st => st.Committee)
                    .Select(g => (Committee: g.Key, From: g.Min(st => st.SeatNumber), To: g.Max(st => st.SeatNumber), Count: g.Count()))
                    .OrderBy(r => r.Committee).ToList();
                ExportPdf("سجل " + n + " - " + regName + " (بالبيانات)",
                    Pdf.ControlRegister(_db.School, period, n, true, all, ranges, _db.GradeObservers(Grade)));
            }

            Click(StudentSort, () =>
            {
                var window = new StudentSortWindow(_db.StudentSort(), mode =>
                {
                    _db.SaveStudentSort(mode);
                    LoadStudents();
                    LoadResults();
                    LoadSeatsTab();
                    Notify("طُبِّقت طريقة الفرز على كل الشاشات والمطبوعات");
                }) { Owner = this };
                window.ShowDialog();
            });
            SeatStartBox.TextChanged += (s, e) =>
            {
                if (_loading) return;
                if (!int.TryParse(Mark.NormalizeDigits(SeatStartBox.Text), out var start) || start < 1) return;
                _db.SaveSeatStart(Grade, start);
                SeatingHint.Text = $"أول رقم جلوس للصف: {start} (يتحدد من تاب «التلاميذ») • درج واحد: تلميذ من هذا الصف وتلميذ من الصف المتزاوج، وآخر لجنة هي الناقصة.";
            };
            Click(DistributeNow, () =>
            {
                if (!int.TryParse(Mark.NormalizeDigits(CommitteeCountBox.Text), out var count) || count < 1 || count > 60)
                { Ui.Error("أدخل عدد لجان الصف (1–60)"); return; }
                if (!int.TryParse(Mark.NormalizeDigits(DesksBox.Text), out var desks) || desks < 1 || desks > 300)
                { Ui.Error("أدخل عدد الأدراج في كل لجنة (رقم موجب)"); return; }
                var startSeat = _db.SeatStart(Grade);
                if (startSeat < 1)
                { Ui.Error("اكتب أول رقم جلوس لهذا الصف من تاب «التلاميذ» أولاً"); return; }
                var list = Enumerable.Repeat(desks, count).ToList();
                var plan = _db.PlanSeating(Grade, startSeat, list);
                if (!plan.Fits)
                {
                    Ui.Error($"توزيع {Grades.Name(Grade)} غير ممكن:" + Environment.NewLine +
                             string.Join(Environment.NewLine, plan.Problems));
                    return;
                }
                if (!Ui.Confirm($"سيُوزَّع {Grades.Name(Grade)}: {plan.Students} تلميذ على {plan.Committees} لجنة بالترتيب (" +
                                string.Join("، ", plan.PerCommittee.Select((c, i) => $"لجنة {i + 1}: {c}")) +
                                $")، وأرقام الجلوس من {plan.SeatFrom} إلى {plan.SeatTo}." + Environment.NewLine +
                                "لجان باقي الصفوف لن تتأثر. متابعة؟")) return;
                try
                {
                    _db.SaveGradeCommittees(Grade, list);
                    _db.AssignCommittees(Grade, startSeat, list);
                    LoadSeatsTab();
                    LoadStudents();
                    Notify($"تم توزيع لجان {Grades.Name(Grade)}");
                }
                catch (Exception ex) { Ui.Error(ex.Message); }
            });
            Click(AssignSecretCodes, () =>
            {
                if (!int.TryParse(Mark.NormalizeDigits(SecretStart.Text), out var start) || start < 0)
                { Ui.Error("أدخل بداية الرقم السري (رقم موجب)"); return; }
                var mode = SecretCodeModeBox.SelectedIndex == 1 ? SecretCodeMode.Descending
                    : SecretCodeModeBox.SelectedIndex == 2 ? SecretCodeMode.ZeroPadded : SecretCodeMode.Ascending;
                if (!Ui.Confirm($"سيُعاد توزيع الأرقام السرية لتلاميذ {Grades.Name(Grade)} ({SecretCodeModeBox.SelectedItem}) من {start}. متابعة؟")) return;
                _db.AssignSecretCodes(Grade, start, mode);
                LoadStudents();
                Notify("تم توزيع الأرقام السرية");
            });
            void PrintLabels() => ExportPdf("أرقام الجلوس", Pdf.SeatLabels(_db.School, Grade, SeatedStudents()));
            void PrintCallListPdf()
            {
                var byGrade = Enumerable.Range(1, 6).ToDictionary(g => g, g => _db.Students(g));
                var ungraded = Pdf.UngradedSeating(byGrade);
                if (ungraded.Count > 0)
                {
                    Ui.Error("لازم توزّع لجان كل الصفوف الأول قبل طباعة الكشوف. لسه بدون توزيع: " +
                             string.Join("، ", ungraded.Select(Grades.Name)));
                    return;
                }
                ExportPdf("كشوف المناداة", Pdf.CommitteeCallLists(_db.School, byGrade));
            }
            void PrintSecondPack()
            {
                var rows = Results.Build(_db, Grade, Period.Annual);
                if (!rows.Any(r => r.Result.Outcome == Outcome.SecondRound)) { Ui.Info("لا يوجد تلاميذ دور ثان"); return; }
                var desks = _db.GradeCommittees(Grade);
                var size = desks.Count > 0 ? desks[0] : 30;
                ExportPdf($"الدور الثاني - أرقام وكشوف {Grades.Name(Grade)}", Pdf.SecondRoundPack(_db.School, Grade, rows, _db.School.SecondRoundSeatStart, size));
            }
            Click(RepLabels, PrintLabels);
            Click(RepCommittees, PrintCallListPdf);
            Click(PrintCallLists, PrintCallListPdf);
            Click(RepSecondPack, PrintSecondPack);

            Click(Backup, () =>
            {
                var path = Ui.SavePath($"kontrol-{DateTime.Now:yyyyMMdd-HHmm}.ctlbak", "نسخة احتياطية|*.ctlbak");
                if (path == null) return;
                _db.BackupTo(path);
                _db.Log("حفظ نسخة احتياطية");
                Notify("تم حفظ النسخة. يفضل نقلها على فلاشة.");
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
                if (!Core.Password.Verify(password, _db.Get("password"))) { Ui.Error("كلمة السر خاطئة"); return; }
                if (Ui.Confirm("هل تريد حفظ نسخة احتياطية من البيانات الحالية قبل المسح؟"))
                {
                    var backup = Ui.SavePath($"نسخة-قبل-المسح-{DateTime.Now:yyyyMMdd-HHmm}.ctlbak", "نسخة احتياطية|*.ctlbak");
                    if (backup != null) { _db.BackupTo(backup); _db.Log("نسخة احتياطية قبل مسح كل البيانات"); }
                }
                if (!_db.WipeAll(password)) { Ui.Error("كلمة السر خاطئة"); return; }
                _marks = null;
                Notify("تم المسح. توجد نسخة احتياطية تلقائية في مجلد النسخ.");
                LoadAudit();
            });
        }

        private void ChangeGrade()
        {
            StudentsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            if (_marks != null && _markContext.Grade != Grade && !SaveIfDirty())
            {
                _loading = true;
                GradeBar.SelectedIndex = _markContext.Grade - 1;
                _loading = false;
                return;
            }
            _loading = true;
            FillSubjects();
            _loading = false;
            _marks = null;
            RefreshTab();
        }

        private void RefreshTab()
        {
            var tab = Math.Max(0, Tabs.SelectedIndex);
            PageTitle.Text = Pages[tab].Title;
            PageHint.Text = Pages[tab].Hint;
            GradeBar.Visibility = tab >= 1 && tab <= 5 ? Visibility.Visible : Visibility.Collapsed;
            var school = _db.School;
            SchoolName.Text = school.School == "" ? "" : "مدرسة " + school.School + " • " + school.Year;
            switch (tab)
            {
                case 0: LoadHome(); break;
                case 1: LoadStudents(); break;
                case 2: if (_marks == null || !Dirty) ReloadMarks(); break;
                case 3: LoadResults(); break;
                case 4: LoadResults(); LoadReportsStats(); break;
                case 5: LoadSeatsTab(); break;
                case 6: LoadAudit(); break;
                case 8: About.Content = ActivationWindow.Panel(_license, _db, RefreshTab); break;
            }
            var status = _license.Check(DateTime.UtcNow);
            LicenseText.Text = status.State == LicenseState.Licensed ? "✓ نسخة مفعلة"
                : $"نسخة تجريبية\nباقي {Math.Ceiling(Math.Max(0, status.Remaining.TotalHours)):0} ساعة";
        }

        // ---------- الرئيسية ----------
        private void LoadHome()
        {
            var school = _db.School;
            var counts = Enumerable.Range(1, 6).Select(g => _db.Students(g)).ToList();
            var steps = new[]
            {
                ("١", "بيانات المدرسة", school.School != "", 7),
                ("٢", "أسماء التلاميذ", counts.Any(c => c.Count > 0), 1),
                ("٣", "أرقام الجلوس", counts.Any(c => c.Any(x => x.SeatNumber > 0)), 5),
                ("٤", "رصد الدرجات", false, 2),
                ("٥", "الشيت", false, 3)
            };
            Steps.Children.Clear();
            foreach (var (number, title, done, tab) in steps)
            {
                var row = new StackPanel();
                row.Children.Add(new Border
                {
                    Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 0, 6),
                    Background = Ui.Brush(done ? "#2E8B6A" : "#E6F1F3"),
                    Child = new TextBlock
                    {
                        Text = done ? "✓" : number, FontWeight = FontWeights.Bold, Foreground = Ui.Brush(done ? "#FFFFFF" : "#0F4C5C"),
                        HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = System.Windows.VerticalAlignment.Center
                    }
                });
                row.Children.Add(new TextBlock { Text = title, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold });
                var button = new Button { Content = row, Margin = new Thickness(6), Padding = new Thickness(8, 10, 8, 10) };
                button.Click += (s, e) => Tabs.SelectedIndex = tab;
                Steps.Children.Add(button);
            }

            Cards.Children.Clear();
            for (var g = 1; g <= 6; g++)
            {
                var grade = g;
                var students = counts[g - 1];
                var scores = _db.Scores(g);
                var panel = new StackPanel();
                var head = new DockPanel();
                var count = new TextBlock { Text = students.Count + " تلميذ", FontSize = 12, Margin = new Thickness(8, 0, 0, 0), Foreground = Ui.Brush("#687A84"), VerticalAlignment = System.Windows.VerticalAlignment.Center };
                DockPanel.SetDock(count, Dock.Right);
                head.Children.Add(count);
                head.Children.Add(new TextBlock { Text = Grades.Name(g), FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.Bold });
                panel.Children.Add(head);
                for (var term = 1; term <= 2; term++)
                {
                    var subjects = Grades.SubjectsFor(g, school, null);
                    var total = students.Count * subjects.Count;
                    var done = students.Sum(x => scores.TryGetValue(x.Id, out var set) ? subjects.Count(y => GradeEngine.Term(y, set, term).Complete) : 0);
                    var percent = total == 0 ? 0 : done * 100.0 / total;
                    var line = new DockPanel { Margin = new Thickness(0, 10, 0, 3) };
                    var value = new TextBlock { Text = Math.Floor(percent) + "%", FlowDirection = FlowDirection.LeftToRight, FontSize = 12, FontWeight = FontWeights.Bold };
                    DockPanel.SetDock(value, Dock.Right);
                    line.Children.Add(value);
                    line.Children.Add(new TextBlock { Text = term == 1 ? "رصد الترم الأول" : "رصد الترم الثاني", FontSize = 12, Foreground = Ui.Brush("#687A84") });
                    panel.Children.Add(line);
                    panel.Children.Add(new ProgressBar { Value = percent });
                }
                var card = new Button { Content = panel, Margin = new Thickness(6), Padding = new Thickness(16), Foreground = Ui.Brush("#1C2B33"), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch };
                card.Click += (s, e) =>
                {
                    GradeBar.SelectedIndex = grade - 1;
                    Tabs.SelectedIndex = 2;
                };
                Cards.Children.Add(card);
            }
        }

        private void BuildStudentColumns()
        {
            void Text(string header, string property, double width, bool readOnly = false) => StudentsGrid.Columns.Add(new DataGridTextColumn
            {
                CanUserSort = false,
                Header = header, Width = width, IsReadOnly = readOnly,
                Binding = new Binding(property) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay }
            });
            void Choice(string header, string property, double width, params string[] items) => StudentsGrid.Columns.Add(new DataGridComboBoxColumn
            {
                CanUserSort = false,
                Header = header, Width = width, ItemsSource = items, SelectedItemBinding = new Binding(property)
            });
            Text("م", nameof(Student.Seq), 40, true);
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

        private void LoadStudents()
        {
            LoadSeatStartBox();
            var list = _db.Students(Grade);
            for (var i = 0; i < list.Count; i++) list[i].Seq = i + 1;
            StudentsGrid.ItemsSource = list;
            StudentsEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            FilterStudents();
        }

        private void FilterStudents()
        {
            StudentSearchHint.Visibility = StudentSearch.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            if (!(StudentsGrid.ItemsSource is List<Student> list)) return;
            StudentsGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var find = Ui.SearchKey(StudentSearch.Text);
            var view = CollectionViewSource.GetDefaultView(list);
            view.Filter = find == "" ? (Predicate<object>)null
                : o => Ui.SearchKey(((Student)o).Name).Contains(find) || ((Student)o).SeatNumber.ToString().StartsWith(find);
            StudentCount.Text = find == "" ? $"{list.Count} تلميذ" : $"{view.Cast<object>().Count()} من {list.Count}";
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!SaveIfDirty()) e.Cancel = true;
            base.OnClosing(e);
        }

        // ---------- النتائج ----------
        private Period CurrentPeriod => ResultPeriod.SelectedIndex switch
        {
            0 => Period.MidYear,
            2 => Period.SecondRound,
            _ => Period.Annual
        };

        /// <summary>زران بارزان أعلى الشاشة للفصلين بلونين مختلفين كي لا يختلطا على المستخدم.</summary>
        private void SyncTermButtons()
        {
            var mid = ResultPeriod.SelectedIndex == 0;
            var annual = ResultPeriod.SelectedIndex != 0 && ResultPeriod.SelectedIndex != 2;
            Term1Button.Background = Ui.Brush(mid ? "#0F4C5C" : "#E3EEF1");
            Term1Button.Foreground = Ui.Brush(mid ? "#FFFFFF" : "#0F4C5C");
            Term2Button.Background = Ui.Brush(annual ? "#C56A00" : "#FBEEDC");
            Term2Button.Foreground = Ui.Brush(annual ? "#FFFFFF" : "#8A4A00");
        }

        /// <summary>تأكيد كلمة السر قبل أي عملية مسح أو حذف.</summary>
        private bool ConfirmPassword(string what)
        {
            var entered = Ui.AskPassword(what + ". أدخل كلمة السر للتأكيد:");
            if (entered == null) return false;
            if (!Core.Password.Verify(entered, _db.Get("password")))
            {
                _db.Log("محاولة مسح بكلمة سر خاطئة: " + what);
                Ui.Error("كلمة السر خاطئة — أُلغي المسح");
                return false;
            }
            return true;
        }

        private List<ResultRow> _lastResults = new List<ResultRow>();
        private readonly System.Windows.Threading.DispatcherTimer _observerSaveTimer = new System.Windows.Threading.DispatcherTimer();
        private int _observersGrade;
        private Dictionary<int, string[]> _observersDraft = new Dictionary<int, string[]>();
        private int _selectedCommittee;
        private bool _observersDirty;
        private bool _suppressCommitteeSelection;

        /// <summary>الصفوف المحددة في جدول النتائج (تُستخدم لاستخراج الشهادات للتلاميذ المحددين فقط).</summary>
        private List<ResultRow> SelectedResultRows()
        {
            if (!(ResultsGrid.ItemsSource is System.Collections.IList view)) return new List<ResultRow>();
            var result = new List<ResultRow>();
            foreach (var item in ResultsGrid.SelectedItems)
            {
                var idx = view.IndexOf(item);
                if (idx >= 0 && idx < _lastResults.Count) result.Add(_lastResults[idx]);
            }
            return result;
        }

        private List<ResultRow> CurrentResults() => Results.Build(_db, Grade, CurrentPeriod);

        private void LoadResults()
        {
            RepPrep.Visibility = Grade == 6 ? Visibility.Visible : Visibility.Collapsed;
            var rows = CurrentResults();
            _lastResults = rows;
            SyncTermButtons();
            // ترويسة الشيت في الشاشة: خلية كبيرة واحدة فيها اسم المادة فوق خلاياها الفرعية مباشرة،
            // وأعمدة ثابتة العرض تتزامن معها الترويسة الشريطية عند التمرير الأفقي (ColumnHeaderHeight=0 في XAML)
            var header = Results.SheetScreenHeader(Grade, _db.School, _db.SubjectConfigs(Grade), CurrentPeriod);
            var flat = header.SelectMany(g => g.Subs).Select(s => s.Text).ToList();
            var widths = flat.Select(SheetSubWidth).ToArray();
            Show(ResultsGrid, Results.ToTable(Grade, rows, _db.School, _db.SubjectConfigs(Grade), CurrentPeriod), widths);
            for (var i = 0; i < ResultsGrid.Columns.Count && i < flat.Count; i++)
                ResultsGrid.Columns[i].Header = flat[i];
            ResultsGrid.ColumnHeaderHeight = 0;
            BuildSheetStrip(header, widths);
            if (!_sheetStripWired)
            {
                _sheetStripWired = true;
                ResultsGrid.Loaded += (snd, e) => HookSheetScroll();
            }
            // بطاقات الأعداد انتقلت إلى تاب «الإحصاءات والنتائج» في شاشة الطباعة (LoadReportsStats)
        }

        /// <summary>عرض العمود الفرعي في شاشة الشيت حسب نوعه: الأسماء والإجراءات أوسع، والدرجات مضبوطة على قدرها.</summary>
        private static double SheetSubWidth(string sub)
        {
            if (sub == "م") return 46;
            if (sub == "الاسم") return 235;
            if (sub == "رقم الجلوس") return 96;
            if (sub.Contains("الإجراء")) return 154;
            if (sub.Contains("التقدير")) return 100;
            if (sub == "ملاحظات") return 210;
            if (sub == "النتيجة") return 104;
            if (sub == "الترتيب") return 78;
            if (sub.StartsWith("المجموع\n")) return 106;
            return 86;
        }

        // حالة الترويسة الشريطية لشاشة الشيت (شبكة: العمودان المجمدان يميناً ومنطقة تمرير بجانبهما تتزامن مع تمرير الجريد)
        private ScrollViewer _sheetStripViewer;
        private bool _sheetStripWired;
        private bool _sheetScrollHooked;

        private Border StripCell(string text, bool band)
        {
            var tb = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                FontSize = band ? 12 : 11.5,
                FontWeight = band ? FontWeights.Bold : FontWeights.SemiBold,
                Foreground = band ? Brushes.White : Ui.Brush("#16323F"),
                LineHeight = 14
            };
            tb.Margin = new Thickness(2, 0, 2, 0);
            return new Border
            {
                Child = tb,
                BorderThickness = new Thickness(0.6),
                BorderBrush = Ui.Brush("#9FB6C4"),
                Background = band ? (Brush)FindResource("Primary") : Ui.Brush("#E9F1F6")
            };
        }

        /// <summary>بناء الترويسة الشريطية فوق الشيت: المجمدان (م والاسم) ثابتان يميناً، وباقي الأعمدة في شبكة تمرير
        /// مقصوصة تتحرك مع تمرير الجريد أفقياً — اسم المادة خلية كبيرة ممتدة فوق خلاياها الفرعية في الصف الثاني،
        /// والأعمدة المفردة ممتدة بالصفين.</summary>
        private void BuildSheetStrip(IReadOnlyList<Results.SheetHeaderGroup> header, double[] widths)
        {
            var frozenW = widths.Length > 1 ? widths[0] + widths[1] : 0;
            var outer = new Grid();
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frozenW) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(66) });

            var frozenGrid = new Grid();
            if (widths.Length > 0) frozenGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[0]) });
            if (widths.Length > 1) frozenGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[1]) });
            Grid.SetColumn(frozenGrid, 0);
            outer.Children.Add(frozenGrid);

            // منطقة تمرير للترويسة تتزامن إزاحتها مع تمرير الجريد الأفقي (نفس قيمة الإزاحة في الاتجاهين)
            var scrollViewer = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false
            };
            Grid.SetColumn(scrollViewer, 1);
            outer.Children.Add(scrollViewer);
            _sheetStripViewer = scrollViewer;
            var scrollGrid = new Grid { Height = 66, Width = widths.Skip(2).Sum() };
            for (var i = 2; i < widths.Length; i++)
                scrollGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]) });
            scrollGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
            scrollGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            scrollGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            scrollViewer.Content = scrollGrid;
            SheetHeaderHost.Child = outer;

            var col = 0;
            foreach (var g in header)
            {
                if (col < 2)
                {
                    var cell = StripCell(g.Subs[0].Text, false);
                    cell.Background = Ui.Brush("#DCE8F0");
                    Grid.SetColumn(cell, col);
                    frozenGrid.Children.Add(cell);
                    col++;
                    continue;
                }
                var sc = col - 2;
                if (g.Title != "")
                {
                    var band = StripCell(g.Title, true);
                    Grid.SetRow(band, 0);
                    Grid.SetColumn(band, sc);
                    Grid.SetColumnSpan(band, g.Subs.Count);
                    scrollGrid.Children.Add(band);
                    // صف مجموعة الفترة (ثانٍ): الفصل الأول/الثاني ممتد فوق أعمدته،
                    // ومجموع الفصلين ومتوسطهما ممتدان بالصفين الثاني والثالث معاً
                    for (var k = 0; k < g.Subs.Count;)
                    {
                        var grp = g.Subs[k].Group;
                        var run = 1;
                        while (k + run < g.Subs.Count && g.Subs[k + run].Group == grp) run++;
                        var hasSub = g.Subs[k].Text.Split('\n')[0] != "";
                        var cell = StripCell(grp, false);
                        Grid.SetRow(cell, 1);
                        Grid.SetColumn(cell, sc + k);
                        Grid.SetColumnSpan(cell, run);
                        if (grp != "" && !hasSub) Grid.SetRowSpan(cell, 2);
                        scrollGrid.Children.Add(cell);
                        k += run;
                    }
                    for (var k = 0; k < g.Subs.Count; k++)
                    {
                        // ما له عنوان فرعي يُرسم في الصف الثالث؛ وما عداه مغطى بخلية الفترة الممتدة بالصفين
                        if (g.Subs[k].Text.Split('\n')[0] == "") continue;
                        var cell = StripCell(g.Subs[k].Text, false);
                        Grid.SetRow(cell, 2);
                        Grid.SetColumn(cell, sc + k);
                        scrollGrid.Children.Add(cell);
                    }
                }
                else
                {
                    var cell = StripCell(g.Subs[0].Text, false);
                    Grid.SetRowSpan(cell, 3);
                    Grid.SetColumn(cell, sc);
                    scrollGrid.Children.Add(cell);
                }
                col += g.Subs.Count;
            }
            HookSheetScroll();
        }

        /// <summary>مزامنة تمرير الترويسة الشريطية مع تمرير الجريد الأفقي مرة واحدة عند توفر عارضي التمرير.</summary>
        private void HookSheetScroll()
        {
            if (_sheetScrollHooked || _sheetStripViewer == null) return;
            var sv = FindScrollViewer(ResultsGrid);
            if (sv == null) return;
            _sheetScrollHooked = true;
            sv.ScrollChanged += (snd, e) => _sheetStripViewer?.ScrollToHorizontalOffset(e.HorizontalOffset);
            _sheetStripViewer.ScrollToHorizontalOffset(sv.HorizontalOffset);
        }

        private static ScrollViewer FindScrollViewer(DependencyObject root)
        {
            if (root == null) return null;
            if (root is ScrollViewer sv) return sv;
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
                if (found != null) return found;
            }
            return null;
        }

        private void LoadReportsStats()
        {
            ReportsStats.Children.Clear();
            var period = ReportsPeriod.SelectedIndex switch { 0 => Period.MidYear, 2 => Period.SecondRound, _ => Period.Annual };
            var rows = Results.Build(_db, Grade, period);
            void Stat(string title, int value, string color)
            {
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                panel.Children.Add(new TextBlock { Text = value.ToString(), FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Ui.Brush(color), Margin = new Thickness(0, 0, 10, 0) });
                panel.Children.Add(new TextBlock { Text = title, VerticalAlignment = System.Windows.VerticalAlignment.Center, Foreground = Ui.Brush("#687A84") });
                ReportsStats.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(6, 0, 6, 0), Child = panel });
            }
            Stat("المقيدون", rows.Count, "#0F4C5C");
            Stat("ناجح", rows.Count(r => r.Result.Outcome == Outcome.Passed), "#2E8B6A");
            Stat("دور ثان / علاجي", rows.Count(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial), "#D9731A");
            Stat("رصد غير مكتمل", rows.Count(r => r.Result.Outcome == Outcome.Incomplete), "#8A99A1");
        }

        private static void Show(DataGrid grid, DataTable table, double[] widths = null)
        {
            grid.Columns.Clear();
            var colIndex = 0;
            foreach (DataColumn c in table.Columns)
            {
                var fixedWidth = widths != null && colIndex < widths.Length ? widths[colIndex] : 0;
                colIndex++;
                var column = new DataGridTextColumn
                {
                    // الفرز بالترتيب المحفوظ فقط (زر «طريقة الفرز والترتيب») — النقر على رأس العمود لا يغيّر الترتيب أبداً
                    CanUserSort = false,
                    Header = c.Caption, Binding = new Binding("[" + c.ColumnName + "]"),
                    ElementStyle = Ui.CellText(c.ColumnName == "name" || c.ColumnName == "notes" || c.ColumnName == "action"),
                    Width = fixedWidth > 0 ? new DataGridLength(fixedWidth)
                        : c.ColumnName == "seq" ? new DataGridLength(40)
                        : c.ColumnName == "name" && !table.Columns.Contains("committee") ? new DataGridLength(230)
                        : c.ColumnName == "action" || c.ColumnName == "name" ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto,
                    MinWidth = fixedWidth > 0 ? fixedWidth * 0.9 : c.ColumnName == "seq" ? 30 : 76
                };
                if (c.ColumnName == "outcome")
                {
                    var style = new Style(typeof(DataGridCell), (Style)Application.Current.FindResource(typeof(DataGridCell)));
                    style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
                    style.Setters.Add(new Setter(Control.ForegroundProperty, new Binding("[outcome]") { Converter = new OutcomeColor() }));
                    column.CellStyle = style;
                }
                grid.Columns.Add(column);
            }
            grid.ItemsSource = table.DefaultView;
        }

        private void ExportResultsPdf(string kind, Func<SchoolInfo, int, Period, IReadOnlyList<ResultRow>, IDocument> create)
        {
            var grade = Grade;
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

        private static void ExportExcel(DataTable table, string title, DataTable extraSheet = null)
        {
            var path = Ui.SavePath(title + ".xlsx", ExcelFilter);
            if (path == null) return;
            var sheets = new List<ExcelIO.ExportSheet> { new ExcelIO.ExportSheet { Name = "البيانات", Title = title, Table = table } };
            if (extraSheet != null)
                sheets.Add(new ExcelIO.ExportSheet { Name = "الملاحظون", Title = "ملاحظو اللجان (يدوي) — " + title, Table = extraSheet });
            ExcelIO.WriteTables(sheets, path);
            Ui.Open(path);
        }

        // ---------- اللجان ----------
        private List<Student> SeatedStudents()
        {
            var list = _db.Students(Grade);
            if (list.Count == 0 || list.Any(s => s.SeatNumber == 0)) throw new InvalidOperationException("وزع أرقام الجلوس أولاً لكل تلاميذ الصف");
            return list;
        }

        // ---------- اللجان: لجان الصف المفتوح فقط، قائمة على اليمين + تفاصيل اللجنة على الشمال ----------

        /// <summary>أرقام لجان الصف المفتوح (كل صف له لجانه المستقلة).</summary>
        private List<int> CommitteeNumbers()
        {
            var desks = _db.GradeCommittees(Grade);
            if (desks.Count > 0) return Enumerable.Range(1, desks.Count).ToList();
            return _db.Students(Grade).Where(st => st.Committee > 0)
                .Select(st => st.Committee).Distinct().OrderBy(c => c).ToList();
        }

        private void LoadSeatsTab()
        {
            SaveObserversNow();
            var gradeDesks = _db.GradeCommittees(Grade);
            _loading = true;
            CommitteeCountBox.Text = (gradeDesks.Count > 0 ? gradeDesks.Count : 9).ToString();
            DesksBox.Text = (gradeDesks.Count > 0 ? gradeDesks[0] : 20).ToString();
            var seatStart = _db.SeatStart(Grade);
            SeatingHint.Text = seatStart > 0
                ? $"أول رقم جلوس للصف: {seatStart} (يتحدد من تاب «التلاميذ») • درج واحد: تلميذ من هذا الصف وتلميذ من الصف المتزاوج، وآخر لجنة هي الناقصة."
                : "اكتب أول رقم جلوس للصف من تاب «التلاميذ» قبل التوزيع.";
            _loading = false;
            _observersGrade = Grade;
            _observersDraft = _db.GradeObservers(Grade);
            _observersDirty = false;
            RenderCommitteeList();
            RenderCommitteeDetails();
            UpdateObserversProgress();
        }

        private void OnCommitteeSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCommitteeSelection) return;
            if (!(CommitteeCombo.SelectedItem is ComboBoxItem item)) return;
            if (!(item.Tag is int committee) || committee == _selectedCommittee) return;
            SaveObserversNow();
            _selectedCommittee = committee;
            RenderCommitteeDetails();
        }

        private static string ObserverPairText(IReadOnlyDictionary<int, string[]> map, int committee)
        {
            if (map == null || !map.TryGetValue(committee, out var names) || names == null) return "";
            return string.Join(" - ", names.Where(n => !string.IsNullOrWhiteSpace(n)));
        }

        private void UpdateObserversProgress()
        {
            var committees = CommitteeNumbers();
            if (committees.Count == 0) { ObserversProgress.Text = $"لا يوجد توزيع لجان لـ{Grades.Name(Grade)} بعد"; return; }
            var complete = committees.Count(c => _observersDraft.ContainsKey(c) &&
                _observersDraft[c].Count(n => !string.IsNullOrWhiteSpace(n)) >= 2);
            var started = committees.Count(c => _observersDraft.ContainsKey(c) &&
                _observersDraft[c].Any(n => !string.IsNullOrWhiteSpace(n)));
            ObserversProgress.Text = $"{Grades.Name(Grade)}: {complete} لجنة مكتملة من {committees.Count} — بدأ التسجيل في {started}";
        }

        private void RenderCommitteeList()
        {
            var committees = CommitteeNumbers();
            var counts = _db.Students(Grade).Where(st => st.Committee > 0)
                .GroupBy(st => st.Committee).ToDictionary(grp => grp.Key, grp => grp.Count());
            _suppressCommitteeSelection = true;
            CommitteeCombo.Items.Clear();
            if (committees.Count == 0)
            {
                CommitteeCombo.IsEnabled = false;
                CommitteesHint.Text = $"لا يوجد توزيع لجان لـ{Grades.Name(Grade)} بعد — اضبط عدد اللجان والأدراج من الخانتين فوق واضغط «توزيع».";
                _suppressCommitteeSelection = false;
                return;
            }
            CommitteeCombo.IsEnabled = true;
            CommitteesHint.Text = $"{committees.Count} لجنة في {Grades.Name(Grade)} — اختر اللجنة لعرض طلابها وكتابة ملاحظيها.";
            foreach (var committee in committees)
                CommitteeCombo.Items.Add(new ComboBoxItem
                {
                    Content = CommitteeListItem(committee, counts.ContainsKey(committee) ? counts[committee] : 0),
                    Tag = committee
                });
            var items = CommitteeCombo.Items.Cast<ComboBoxItem>().ToList();
            var target = items.FirstOrDefault(i => (int)i.Tag == _selectedCommittee) ?? items.FirstOrDefault();
            if (target != null)
            {
                _selectedCommittee = (int)target.Tag;
                CommitteeCombo.SelectedItem = target;
            }
            _suppressCommitteeSelection = false;
        }

        private StackPanel CommitteeListItem(int committee, int studentsCount)
        {
            var names = _observersDraft.ContainsKey(committee) ? _observersDraft[committee] : new string[0];
            var filled = names.Count(n => !string.IsNullOrWhiteSpace(n));
            var pair = ObserverPairText(_observersDraft, committee);
            var status = filled >= 2 ? "ملاحظان ✓" : filled == 1 ? "ملاحظ واحد" : "بلا ملاحظين";
            var panel = new StackPanel { Margin = new Thickness(2, 1, 2, 1) };
            panel.Children.Add(new TextBlock
            {
                Text = $"لجنة {committee} — {studentsCount} تلميذ — {status}",
                FontWeight = FontWeights.Bold,
                FontSize = 12
            });
            if (pair != "")
                panel.Children.Add(new TextBlock
                {
                    Text = pair,
                    FontSize = 11,
                    Foreground = (Brush)FindResource("Muted"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            return panel;
        }

        private void UpdateCommitteeListItem(int committee)
        {
            var count = _db.Students(Grade).Count(st => st.Committee == committee);
            foreach (var item in CommitteeCombo.Items.Cast<ComboBoxItem>())
                if (item.Tag is int number && number == committee)
                {
                    item.Content = CommitteeListItem(committee, count);
                    break;
                }
        }

        /// <summary>خانة أول رقم جلوس للصف المفتوح: تُقرأ من الإعدادات، ولو مش محددة تُملأ ببداية افتراضية وتُحفظ.</summary>
        private void LoadSeatStartBox()
        {
            if (SeatStartBox == null) return;
            _loading = true;
            var start = _db.SeatStart(Grade);
            if (start < 1)
            {
                start = Grade * 1000 + 1;
                _db.SaveSeatStart(Grade, start);
            }
            SeatStartBox.Text = start.ToString();
            _loading = false;
        }

        /// <summary>حفظ كل الأسماء المكتوبة (تلقائي بعد توقف الكتابة وعند مغادرة اللجنة).</summary>
        private void SaveObserversNow()
        {
            if (!_observersDirty) return;
            _observerSaveTimer.Stop();
            var grade = _observersGrade >= 1 ? _observersGrade : Grade;
            var stored = _db.GradeObservers(grade);
            foreach (var committee in stored.Keys.Union(_observersDraft.Keys).ToList())
            {
                var clean = (_observersDraft.ContainsKey(committee) ? _observersDraft[committee] : new string[0])
                    .Select(n => (n ?? "").Trim()).Where(n => n != "").Take(2).ToArray();
                var before = stored.ContainsKey(committee) ? stored[committee].Select(n => (n ?? "").Trim()).Where(n => n != "").Take(2).ToArray() : new string[0];
                if (!clean.SequenceEqual(before)) _db.SetGradeObservers(grade, committee, clean);
            }
            _observersDirty = false;
            if (grade == Grade)
            {
                UpdateCommitteeListItem(_selectedCommittee);
                UpdateObserversProgress();
            }
        }

        private void SetObserverSlot(int committee, int slot, string value)
        {
            var names = _observersDraft.ContainsKey(committee) ? _observersDraft[committee].ToList() : new List<string>();
            while (names.Count <= slot) names.Add("");
            names[slot] = (value ?? "").Trim();
            _observersDraft[committee] = names.ToArray();
            _observersDirty = true;
            _observerSaveTimer.Stop();
            _observerSaveTimer.Start();
        }

        /// <summary>تفاصيل اللجنة المختارة من لجان الصف المفتوح: المعلومات + الملاحظان + جدول الطلاب.</summary>
        private void RenderCommitteeDetails()
        {
            CommitteeDetails.Children.Clear();
            var committees = CommitteeNumbers();
            if (committees.Count == 0)
            {
                CommitteeDetails.Children.Add(new TextBlock
                {
                    Text = $"وزّع لجان {Grades.Name(Grade)} أولاً من زر «توزيع» فوق، بعدها تظهر كل لجنة هنا بطلابها وملاحظيها.",
                    Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6)
                });
                return;
            }
            if (!committees.Contains(_selectedCommittee)) _selectedCommittee = committees[0];
            var committee = _selectedCommittee;

            var desks = _db.GradeCommittees(Grade);
            var members = _db.Students(Grade).Where(st => st.Committee == committee)
                .OrderBy(st => st.SeatNumber).ThenBy(st => st.Name).ToList();
            var desksCount = committee - 1 < desks.Count ? desks[committee - 1] : 0;

            CommitteeDetails.Children.Add(new TextBlock { Text = $"لجنة {committee} — {Grades.Name(Grade)}", FontSize = 17, FontWeight = FontWeights.Bold });
            CommitteeDetails.Children.Add(new TextBlock
            {
                Text = $"الأدراج: {desksCount} (درج لتلميذ من هذا الصف + تلميذ من الصف المتزاوج)    •    التلاميذ: {members.Count}" +
                       (members.Count > 0 ? $"    •    أرقام الجلوس: {members.Min(st => st.SeatNumber)} – {members.Max(st => st.SeatNumber)}" : ""),
                Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10)
            });

            CommitteeDetails.Children.Add(InlineTitle("الملاحظون — ملاحظان لهذه اللجنة"));
            var names = _observersDraft.ContainsKey(committee) ? _observersDraft[committee] : new string[0];
            var teachers = _db.School.ObserverList();
            var slots = new WrapPanel();
            for (var slot = 0; slot < 2; slot++)
            {
                var index = slot;
                var card = new StackPanel { Margin = new Thickness(0, 0, 14, 8), Width = 320 };
                card.Children.Add(new TextBlock { Text = slot == 0 ? "الملاحظ الأول" : "الملاحظ الثاني", FontSize = 12, Margin = new Thickness(4, 0, 0, 2) });
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var text = new TextBox { Width = 190, Text = slot < names.Length ? names[slot] : "" };
                text.TextChanged += (s, e) => SetObserverSlot(committee, index, text.Text);
                row.Children.Add(text);
                var pick = new ComboBox { Width = 120, Margin = new Thickness(6, 0, 0, 0), ItemsSource = teachers, ToolTip = "اختر من قائمة أسماء المعلمين المحفوظة" };
                pick.SelectionChanged += (s, e) => { if (pick.SelectedItem is string picked) text.Text = picked; };
                row.Children.Add(pick);
                card.Children.Add(row);
                slots.Children.Add(card);
            }
            CommitteeDetails.Children.Add(slots);
            CommitteeDetails.Children.Add(new TextBlock
            {
                Text = teachers.Count == 0
                    ? "قائمة أسماء المعلمين في «الإعدادات» فاضية — اكتب الأسماء هنا مباشرة، أو أضف القائمة لتظهر كاقتراحات في القائمة المنسدلة."
                    : "الحفظ تلقائي أثناء الكتابة. هذه الأسماء خاصة بلجان هذا الصف، وتظهر في سجلات «توزيع الملاحظة» و«الغياب اليومي» و«استمارة الغياب»، وتُصدَّر في ملف Excel للأندرويد.",
                Foreground = (Brush)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
            });

            CommitteeDetails.Children.Add(InlineTitle($"طلاب اللجنة ({members.Count})"));
            var table = new DataTable();
            table.Columns.Add("seq").Caption = "م";
            table.Columns.Add("name").Caption = "الاسم";
            table.Columns.Add("seat").Caption = "رقم الجلوس";
            table.Columns.Add("desk").Caption = "الدرج";
            table.Columns.Add("class").Caption = "الفصل";
            table.Columns.Add("religion").Caption = "الديانة";
            for (var i = 0; i < members.Count; i++)
                table.Rows.Add((i + 1).ToString(), members[i].Name, members[i].SeatNumber.ToString(),
                    members[i].Desk.ToString(), members[i].Class, members[i].Religion);
            var grid = new DataGrid { IsReadOnly = true, MaxHeight = 460, BorderThickness = new Thickness(0) };
            Show(grid, table);
            CommitteeDetails.Children.Add(grid);
        }

        private static TextBlock InlineTitle(string text) =>
            new TextBlock { Text = text, FontSize = 13, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 4) };

        private void LoadAudit()
        {
            var table = new DataTable();
            table.Columns.Add("seq").Caption = "م";
            table.Columns.Add("at").Caption = "الوقت";
            table.Columns.Add("action").Caption = "العملية";
            var log = _db.AuditLog();
            for (var i = 0; i < log.Count; i++) table.Rows.Add((i + 1).ToString(), log[i].At, log[i].Action);
            Show(AuditGrid, table);
        }

        // ---------- الإعدادات ----------
        private void BuildSettings()
        {
            SettingsPanel.Children.Clear();
            var school = _db.School;
            var fields = new UniformGrid { Columns = 2, Width = 700 };
            TextBox Field(string label, string value)
            {
                var holder = new StackPanel { Margin = new Thickness(6) };
                holder.Children.Add(new TextBlock { Text = label, Margin = new Thickness(4, 0, 4, 0), FontSize = 12 });
                var box = new TextBox { Text = value };
                holder.Children.Add(box);
                fields.Children.Add(holder);
                return box;
            }
            var governorate = Field("المحافظة", school.Governorate);
            var administration = Field("الإدارة التعليمية", school.Administration);
            var directorate = Field("مديرية التعليم", school.Directorate);
            var name = Field("اسم المدرسة", school.School);
            var year = Field("العام الدراسي", school.Year);
            var manager = Field("مدير المدرسة", school.Manager);
            var head = Field("رئيس الكنترول", school.ControlHead);
            var computer = Field("مسئول الحاسب الآلي", school.ComputerTeacher);
            var committeesHead = Field("رئيس اللجان", school.CommitteesHead);
            var security = Field("مسئول الأمن", school.SecurityOfficer);
            var nightGuard = Field("النوبتجي", school.NightGuard);
            TextBox ListField(string label, string value)
            {
                var holder = new StackPanel { Margin = new Thickness(6) };
                holder.Children.Add(new TextBlock { Text = label, Margin = new Thickness(4, 0, 4, 0), FontSize = 12 });
                var box = new TextBox { Text = value, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 72, VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto };
                holder.Children.Add(box);
                fields.Children.Add(holder);
                return box;
            }
            var controlMembers = ListField("أعضاء لجنة الكنترول (كل اسم في سطر)", school.ControlMembers);
            var observers = ListField("أسماء المعلمين (كل اسم في سطر) — تظهر كاقتراحات عند كتابة ملاحظي كل لجنة يدوياً", school.Observers);
            var floorSupervisors = ListField("مراقبو الأدوار (كل اسم في سطر)", school.FloorSupervisors);
            var days1 = Field("عدد أيام الدراسة - الترم الأول", school.SchoolDaysTerm1.ToString());
            var days2 = Field("عدد أيام الدراسة - الترم الثاني", school.SchoolDaysTerm2.ToString());
            var opt1 = Field("المادة الاختيارية الأولى (فارغ = لا توجد)", school.Optional1Name);
            var opt2 = Field("المادة الاختيارية الثانية (فارغ = لا توجد)", school.Optional2Name);
            var location = Field("مقر اللجنة", school.CommitteeLocation);
            var srSeat = Field("أول رقم جلوس للدور الثاني (فارغ = 1)", school.SecondRoundSeatStart == 0 ? "" : school.SecondRoundSeatStart.ToString());
            var srDate = Field("تاريخ بداية الدور الثاني (مثال: 2026-09-01)", school.SecondRoundDate.ToString("yyyy-MM-dd"));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 10, 6, 0) };
            var form = new StackPanel();
            form.Children.Add(fields);
            form.Children.Add(buttons);
            // إعدادات المواد على كامل البرنامج: النهاية العظمى لكل مادة لكل الصفوف (لا إخفاء/إظهار — كل المواد تظهر دائماً)
            var subjPanel = new StackPanel { Margin = new Thickness(6, 14, 6, 0) };
            subjPanel.Children.Add(new TextBlock { Text = "إعدادات المواد (على كامل البرنامج — تُطبق على كل الصفوف)", FontWeight = FontWeights.Bold, FontSize = 14, Margin = new Thickness(4, 0, 4, 6) });
            var cfg0 = _db.SubjectConfigs(Grade).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
            var rowsCfg = new List<(SubjectConfig Cfg, TextBox Max)>();
            var allSubjects = Enumerable.Range(1, 6)
                .SelectMany(g => Grades.SubjectsFor(g, school, null))
                .GroupBy(s => s.Key).Select(g => g.First()).ToList();
            foreach (var s in allSubjects)
            {
                cfg0.TryGetValue(s.Key, out var c0);
                var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 2, 4, 2) };
                row.Children.Add(new TextBlock { Text = s.Name, Width = 200, VerticalAlignment = System.Windows.VerticalAlignment.Center });
                var maxBox = new TextBox { Text = (c0?.MaxTotal ?? 100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), Width = 80, VerticalAlignment = System.Windows.VerticalAlignment.Center };
                row.Children.Add(new TextBlock { Text = "النهاية العظمى:", VerticalAlignment = System.Windows.VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) });
                row.Children.Add(maxBox);
                subjPanel.Children.Add(row);
                rowsCfg.Add((new SubjectConfig { Key = s.Key }, maxBox));
            }
            subjPanel.Children.Add(Ui.Button("حفظ إعدادات المواد", () =>
            {
                var list = new List<SubjectConfig>();
                foreach (var (cfg, maxBox) in rowsCfg)
                {
                    if (!decimal.TryParse(Mark.NormalizeDigits(maxBox.Text), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var mx) || mx <= 0)
                    { Ui.Error("النهاية العظمى غير صحيحة في مادة: " + cfg.Key); return; }
                    cfg.MaxTotal = mx;
                    list.Add(cfg);
                }
                _db.SaveSubjectConfigs(Grade, list);
                Notify("تم حفظ إعدادات المواد — حدّثت الشاشات");
                ReloadMarks();
                LoadResults();
            }, "PrimaryButton"));
            form.Children.Add(subjPanel);
            SettingsPanel.Children.Add(new Border { Style = (Style)FindResource("Card"), Child = form, Padding = new Thickness(10, 12, 10, 12) });
            buttons.Children.Add(Ui.Button("حفظ بيانات المدرسة", () =>
            {
                if (!int.TryParse(Mark.NormalizeDigits(days1.Text), out var d1) || !int.TryParse(Mark.NormalizeDigits(days2.Text), out var d2) || d1 < 1 || d2 < 1)
                { Ui.Error("عدد أيام الدراسة غير صحيح"); return; }
                var srSeatText = Mark.NormalizeDigits(srSeat.Text).Trim();
                if (srSeatText != "" && (!int.TryParse(srSeatText, out var srSeatNo) || srSeatNo < 1))
                { Ui.Error("أول رقم جلوس للدور الثاني غير صحيح"); return; }
                if (!DateTime.TryParseExact(Mark.NormalizeDigits(srDate.Text).Trim(), "yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var srDateValue))
                { Ui.Error("تاريخ بداية الدور الثاني غير صحيح (اكتبه بصيغة 2026-09-01)"); return; }
                _db.School = new SchoolInfo
                {
                    Governorate = governorate.Text, Directorate = directorate.Text, Administration = administration.Text, School = name.Text, Manager = manager.Text,
                    ControlHead = head.Text, ComputerTeacher = computer.Text, Year = year.Text,
                    CommitteesHead = committeesHead.Text.Trim(), SecurityOfficer = security.Text.Trim(), NightGuard = nightGuard.Text.Trim(),
                    ControlMembers = controlMembers.Text, Observers = observers.Text, FloorSupervisors = floorSupervisors.Text,
                    SchoolDaysTerm1 = d1, SchoolDaysTerm2 = d2,
                    Optional1Name = opt1.Text.Trim(), Optional2Name = opt2.Text.Trim(), CommitteeLocation = location.Text.Trim(),
                    SecondRoundSeatStart = srSeatText == "" ? 0 : int.Parse(srSeatText), SecondRoundDate = srDateValue
                };
                Notify("تم حفظ بيانات المدرسة");
                SchoolName.Text = "مدرسة " + name.Text + " • " + year.Text;
            }, "PrimaryButton"));
            buttons.Children.Add(Ui.Button("تغيير كلمة السر", () =>
            {
                var old = Ui.AskPassword("كلمة السر الحالية");
                if (old == null) return;
                if (!Core.Password.Verify(old, _db.Get("password"))) { Ui.Error("كلمة السر خاطئة"); return; }
                var next = Ui.AskPassword("كلمة السر الجديدة (4 حروف على الأقل)");
                if (next == null) return;
                if (next.Length < 4 || next != Ui.AskPassword("أعد كتابة كلمة السر الجديدة")) { Ui.Error("لم يتم التغيير"); return; }
                _db.Set("password", Core.Password.Hash(next));
                _db.Log("تغيير كلمة السر");
                Notify("تم تغيير كلمة السر");
            }));
        }
    }
}
