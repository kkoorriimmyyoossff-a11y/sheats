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
            Fill(ResultPeriod, new[] { "نصف العام", "آخر العام", "الدور الثاني" });
            Fill(ReportsPeriod, new[] { "نصف العام", "آخر العام", "الدور الثاني" });
            Fill(SecretCodeModeBox, new[] { "تصاعدي", "معكوس", "بصفر بادئ" });
            DistributionGrade.SelectionChanged += (s, e) =>
            {
                if (_loadingDistribution || DistributionGrade.SelectedIndex < 0) return;
                _distributionGrade = _distributionGrades[DistributionGrade.SelectedIndex];
                RenderDistribution();
            };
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
                    Ui.Info("لا يوجد تلاميذ دور ثان (اختر آخر العام)");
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
                var preview = BuildRegisterPreview(number);
                var card = new Border
                {
                    Style = (Style)FindResource("Card"),
                    Padding = new Thickness(10),
                    Margin = new Thickness(4),
                    Width = 30 + preview.Width + 245
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(preview);
                var texts = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center };
                texts.Children.Add(new TextBlock { Text = number + ". " + name, Width = 225, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Bold, FontSize = 14 });
                var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                btnRow.Children.Add(Ui.Button("طباعة بالبيانات", () => PrintRegister(number, name, true)));
                btnRow.Children.Add(Ui.Button("طباعة مفرغ", () => PrintRegister(number, name, false)));
                texts.Children.Add(btnRow);
                row.Children.Add(texts);
                card.Child = row;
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
                var ranges = all.Where(st => st.Committee > 0).GroupBy(st => st.Committee)
                    .Select(g => (Committee: g.Key, From: g.Min(st => st.SeatNumber), To: g.Max(st => st.SeatNumber), Count: g.Count()))
                    .OrderBy(r => r.Committee).ToList();
                ExportPdf("سجل " + n + " - " + regName + " (بالبيانات)",
                    Pdf.ControlRegister(_db.School, period, n, true, all, ranges, _db.ObserverAssignment()));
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
            Click(OpenCommitteesSettings, () =>
            {
                var window = new CommitteesWindow(_db, () => { LoadSeatsTab(); LoadStudents(); }) { Owner = this };
                window.ShowDialog();
            });
            Click(ClearDistribution, () =>
            {
                if (!Ui.Confirm("سيتم مسح توزيع اللجان والأدراج وأرقام الجلوس وعدد أدراج اللجان وجلسات الصفوف نهائياً. متابعة؟")) return;
                _db.ClearSeatDistribution();
                LoadSeatsTab();
                LoadStudents();
                Notify("تم مسح التوزيع وبيانات اللجان والجلسات");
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
            void PrintCommittees()
            {
                var byGrade = Enumerable.Range(1, 6).ToDictionary(g => g, g => _db.Students(g));
                if (byGrade.Values.All(v => v.All(s => s.Committee == 0))) { Ui.Error("وزّع اللجان أولاً من زر «إعدادات اللجان وتوزيعها»"); return; }
                var gradeSession = _db.GradeSessions().Select((s, i) => new { Grade = i + 1, Session = s }).ToDictionary(x => x.Grade, x => x.Session);
                ExportPdf("كشوف المناداة", Pdf.CommitteeCallLists(_db.School, gradeSession, byGrade));
            }
            void PrintSecondPack()
            {
                var rows = Results.Build(_db, Grade, Period.Annual);
                if (!rows.Any(r => r.Result.Outcome == Outcome.SecondRound)) { Ui.Info("لا يوجد تلاميذ دور ثان"); return; }
                var desks = _db.CommitteesDesks();
                var size = desks.Count > 0 ? desks[0] * 2 : 30;
                ExportPdf($"الدور الثاني - أرقام وكشوف {Grades.Name(Grade)}", Pdf.SecondRoundPack(_db.School, Grade, rows, _db.School.SecondRoundSeatStart, size));
            }
            Click(PdfLabels, PrintLabels); Click(RepLabels, PrintLabels);
            Click(PdfCommittees, PrintCommittees); Click(RepCommittees, PrintCommittees);
            Click(PdfSecondPack, PrintSecondPack); Click(RepSecondPack, PrintSecondPack);

            Click(DistributeObservers, () =>
            {
                var committees = Enumerable.Range(1, 6).SelectMany(g => _db.Students(g))
                    .Where(st => st.Committee > 0).Select(st => st.Committee)
                    .Distinct().OrderBy(c => c).ToList();
                if (committees.Count == 0)
                { Ui.Error("لا يوجد توزيع لجان بعد — نفّذ توزيع اللجان أولاً من زر «إعدادات اللجان وتوزيعها»"); return; }
                var names = _db.School.ObserverList();
                if (names.Count == 0)
                { Ui.Error("لا توجد أسماء ملاحظين — أضف الملاحظين من «الإعدادات» (قائمة الملاحظين، كل اسم في سطر) ثم احفظ بيانات المدرسة"); return; }
                var planned = ObserverPlanner.Distribute(names, committees.Count);
                _pendingObservers = committees.Select((c, i) => new { Committee = c, Pair = planned[i + 1] })
                    .ToDictionary(x => x.Committee, x => x.Pair);
                RenderObservers(_pendingObservers, false);
                var shortOnes = ObserverPlanner.ShortCommittees(_pendingObservers);
                if (shortOnes.Count > 0)
                    Ui.Info("تنبيه: عدد الملاحظين (" + names.Count + ") لا يكفي لملاحظين اثنين لكل لجنة (" + committees.Count + " لجنة تحتاج " + committees.Count * 2 + " ملاحظاً). "
                        + "وُزّع بالمتاح، وستبقى اللجان التالية بملاحظ واحد وحده لحين حل الموضوع بين المعلمين: "
                        + string.Join("، ", shortOnes.Select(c => "لجنة " + c)) + ".");
            });
            Click(ApplyObservers, () =>
            {
                if (_pendingObservers == null)
                { Ui.Info("اضغط «توزيع الملاحظين» أولاً لتوليد توزيع جديد، ثم «طبق» لحفظه"); return; }
                _db.SetObserverAssignment(_pendingObservers);
                RenderObservers(_pendingObservers, true);
                Notify("تم حفظ توزيع الملاحظين — سيظهر في سجلات «توزيع الملاحظة» و«الغياب اليومي» و«استمارة الغياب» عند «طباعة بالبيانات»");
            });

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
        private readonly List<int> _distributionGrades = new List<int>();
        private int _distributionGrade;
        private Dictionary<int, string[]> _pendingObservers;

        // أشكال السجلات الـ27 للمعاينات التوضيحية المصغّرة داخل كروت «سجلات الكنترول»:
        // لكل صفحة (أعمدة، صفوف، نماذج في الورقة، أفقي، خط قص بمقص) — رسم توضيحي للشكل لا صورة حقيقية
        private static readonly (int Cols, int Rows, int Forms, bool Landscape, bool Cut)[][] RegisterShapes =
        {
            new[] { (5, 15, 1, false, false) },                                            // 1 تشكيل لجنة النظام والمراقبة
            new[] { (5, 10, 1, false, false) },                                            // 2 تعيين مراقبي اللجان
            new[] { (4, 10, 1, false, false) },                                            // 3 توزيع خطة العمل
            new[] { (3, 2, 1, false, false) },                                             // 4 تعيين مسئول الأمن
            new[] { (2, 11, 1, false, false) },                                            // 5 تعليمات أمن اللجنة
            new[] { (2, 12, 1, false, false), (6, 20, 1, false, false) },                  // 6 تعليمات سير الامتحان + توقيعات بالعلم
            new[] { (7, 25, 1, false, false), (2, 16, 1, false, false) },                  // 7 إقرار موانع الامتحانات + درجات القرابة
            new[] { (3, 5, 1, false, false) },                                             // 8 محضر فرز أوراق الإجابة
            new[] { (4, 15, 1, false, false) },                                            // 9 كشف المنتدبين
            new[] { (7, 20, 1, false, false) },                                            // 10 إقرار موانع المنتدبين
            new[] { (14, 10, 1, true, false) },                                            // 11 كشف حضور وانصراف المنتدبين (أفقي)
            new[] { (6, 3, 6, false, false) },                                             // 12 بيان أعداد المتقدمين (جدول لكل صف)
            new[] { (2, 3, 3, false, true) },                                              // 13 استمارة غياب (ثلاث بخط قص)
            new[] { (7, 10, 1, false, false) },                                            // 14 الغياب اليومي
            new[] { (3, 5, 1, false, false), (3, 5, 1, false, false) },                    // 15 محضر فتح وغلق حجرة الكنترول
            new[] { (3, 4, 1, false, false), (3, 4, 1, false, false) },                    // 16 محضر فتح وغلق حجرة الأسئلة
            new[] { (2, 3, 2, false, false) },                                             // 17 محضر فتح مظروف الأسئلة (نموذجان)
            new[] { (2, 3, 2, false, false) },                                             // 18 محضر فتح نموذج الإجابة (نموذجان)
            new[] { (2, 3, 2, false, false) },                                             // 19 محضر استلام أوراق الإجابة (نموذجان)
            new[] { (8, 10, 1, false, false) },                                            // 20 محضر توزيع الملاحظة
            new[] { (5, 15, 1, false, false) },                                            // 21 محضر توزيع التصحيح
            new[] { (4, 5, 1, false, false), (4, 5, 1, false, false) },                    // 22 مواعيد دق الجرس (نموذجان بصفحتين)
            new[] { (2, 2, 3, false, false) },                                             // 23 محضر الأوراق الزائدة (ثلاثة نماذج)
            new[] { (7, 15, 1, false, false) },                                            // 24 محضر مراجعة نسبة 10٪
            new[] { (6, 20, 1, false, false) },                                            // 25 دليل اللجان
            new[] { (4, 20, 1, false, false) },                                            // 26 إقرار الانتهاء من تدريس المناهج
            new[] { (1, 1, 1, false, false), (1, 1, 2, false, false) }                     // 27 أغلفة وملصقات الكنترول
        };
        private bool _loadingDistribution;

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
            Show(ResultsGrid, Results.ToTable(Grade, rows, _db.School, _db.SubjectConfigs(Grade), CurrentPeriod));
            // بطاقات الأعداد انتقلت إلى تاب «الإحصاءات والنتائج» في شاشة الطباعة (LoadReportsStats)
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

        private static void Show(DataGrid grid, DataTable table)
        {
            grid.Columns.Clear();
            foreach (DataColumn c in table.Columns)
            {
                var column = new DataGridTextColumn
                {
                    // الفرز بالترتيب المحفوظ فقط (زر «طريقة الفرز والترتيب») — النقر على رأس العمود لا يغيّر الترتيب أبداً
                    CanUserSort = false,
                    Header = c.Caption, Binding = new Binding("[" + c.ColumnName + "]"),
                    ElementStyle = Ui.CellText(c.ColumnName == "name" || c.ColumnName == "notes" || c.ColumnName == "action"),
                    Width = c.ColumnName == "seq" ? new DataGridLength(40)
                        : c.ColumnName == "name" && !table.Columns.Contains("committee") ? new DataGridLength(230)
                        : c.ColumnName == "action" || c.ColumnName == "name" ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto,
                    MinWidth = c.ColumnName == "seq" ? 30 : 76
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
            var list = _db.Students(Grade);
            if (list.Count == 0 || list.Any(s => s.SeatNumber == 0)) throw new InvalidOperationException("وزع أرقام الجلوس أولاً لكل تلاميذ الصف");
            return list;
        }

        private void LoadSeatsTab()
        {
            LoadDistributionDisplay();
            if (_pendingObservers != null) RenderObservers(_pendingObservers, false);
            else
            {
                var saved = _db.ObserverAssignment();
                if (saved.Count > 0) RenderObservers(saved, true);
            }
        }

        /// <summary>عرض من توزّع فين: كل لجنة وملاحظاها (المقترح قبل الحفظ أو المحفوظ).</summary>
        private void RenderObservers(IReadOnlyDictionary<int, string[]> assignment, bool saved)
        {
            if (assignment == null || assignment.Count == 0) { ObserversSummary.Text = ""; return; }
            var lines = assignment.OrderBy(kv => kv.Key).Select(kv =>
                "لجنة " + kv.Key + ": " + (kv.Value == null || kv.Value.Length == 0 ? "— بلا ملاحظ —" : string.Join(" - ", kv.Value)));
            ObserversSummary.Text = (saved ? "توزيع الملاحظين المحفوظ (يظهر في سجلات الطباعة بالبيانات):\n"
                : "توزيع مقترح جديد (لم يُحفظ بعد — اضغط «طبق» لحفظه):\n") + string.Join("\n", lines);
        }

        /// <summary>معاينة توضيحية مصغّرة لشكل السجل (رسم خطي: صفحات/نماذج وأعمدة وصفوف) أسفلها وصف موجز للشكل.</summary>
        private StackPanel BuildRegisterPreview(int number)
        {
            var pages = RegisterShapes[number - 1];
            var holder = new StackPanel { ToolTip = "معاينة توضيحية لشكل السجل" };
            var pagesRow = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var page in pages)
            {
                if (pagesRow.Children.Count > 0) pagesRow.Children.Add(new Border { Width = 6 });
                pagesRow.Children.Add(MiniFormPage(page.Cols, page.Rows, page.Forms, page.Landscape, page.Cut, pages.Length > 1));
            }
            holder.Children.Add(pagesRow);
            var first = pages[0];
            var caption = first.Landscape ? "ورقة أفقية"
                : pages.Length > 1 ? (pages.Length == 2 ? "صفحتان" : pages.Length + " صفحات")
                : first.Forms > 1 ? (first.Forms == 2 ? "نموذجان في الورقة" : first.Forms + " نماذج في الورقة")
                : "صفحة واحدة";
            holder.Children.Add(new TextBlock
            {
                Text = caption,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
                FontSize = 10.5,
                Foreground = (Brush)FindResource("Muted")
            });
            holder.Width = pagesRow.Children.Count == 0 ? 0 : pages.Sum(pg => pg.Landscape ? 216 : pages.Length > 1 ? 96 : 118) + (pages.Length - 1) * 6;
            return holder;
        }

        /// <summary>صفحة مصغّرة واحدة مرسومة بالخطوط: ترويسة (بيانات المدرسة يميناً وعنوان وسطاً)، جدول بالرأس المظلّل والأعمدة والصفوف، وتوقيعان أسفل كل نموذج.</summary>
        private static Canvas MiniFormPage(int cols, int rows, int forms, bool landscape, bool cutMark, bool shrink)
        {
            var w = landscape ? 216.0 : shrink ? 96.0 : 118.0;
            var h = landscape ? 96.0 : 134.0;
            var canvas = new Canvas { Width = w, Height = h };
            var ink = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x44, 0x44, 0x44));
            var headFill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD9, 0xD9, 0xD9));
            var greyFill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x99, 0x99, 0x99));

            void Rect(double x, double y, double width, double height, Brush fill, double thickness = 0.7)
            {
                if (width <= 0 || height <= 0) return;
                var r = new System.Windows.Shapes.Rectangle { Width = width, Height = height, Stroke = ink, StrokeThickness = thickness, Fill = fill };
                Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
                canvas.Children.Add(r);
            }
            void HLine(double x1, double x2, double y, bool dashed = false)
            {
                var line = new System.Windows.Shapes.Line { X1 = x1, X2 = x2, Y1 = y, Y2 = y, Stroke = ink, StrokeThickness = 0.7 };
                if (dashed) line.StrokeDashArray = new DoubleCollection { 3, 2 };
                canvas.Children.Add(line);
            }
            void VLine(double x, double y1, double y2)
            {
                canvas.Children.Add(new System.Windows.Shapes.Line { X1 = x, X2 = x, Y1 = y1, Y2 = y2, Stroke = ink, StrokeThickness = 0.7 });
            }

            Rect(0.5, 0.5, w - 1, h - 1, Brushes.White, 1);
            var pad = 6.0;
            var gap = forms > 1 ? 7.0 : 0;
            var formH = (h - 2 * pad - (forms - 1) * gap) / forms;
            var multi = forms > 1;
            var headZone = multi ? 7.5 : 14.0;
            var sigZone = multi ? 4.0 : 9.0;
            for (var f = 0; f < forms; f++)
            {
                var top = pad + f * (formH + gap);
                var bottom = top + formH;
                // ترويسة النموذج: ثلاث خطوط دقيقة لبيانات المدرسة يميناً (أول نموذج فقط) وشريط العنوان وسطاً
                if (f == 0 && !multi)
                    for (var k = 0; k < 3; k++)
                        Rect(w - pad - 30, top + 0.5 + k * 3.4, 30, 1.4, greyFill, 0);
                Rect(w / 2 - w * 0.26, top + 1, w * 0.52, multi ? 3.4 : 5, greyFill, 0);
                // جدول النموذج
                var tx = pad;
                var tw = w - 2 * pad;
                var ty = top + headZone;
                var th = formH - headZone - sigZone;
                if (th > 3)
                {
                    var hh = Math.Min(9.0, Math.Max(3.5, th * 0.12));
                    Rect(tx, ty, tw, th, Brushes.White, 0.7);
                    Rect(tx, ty, tw, hh, headFill, 0);
                    for (var c = 1; c < cols; c++) VLine(tx + tw * c / cols, ty, ty + th);
                    if (rows > 1)
                    {
                        var rh = (th - hh) / rows;
                        for (var r = 1; r < rows; r++) HLine(tx, tx + tw, ty + hh + rh * r);
                    }
                    HLine(tx, tx + tw, ty + hh);
                }
                // التوقيعان أسفل النموذج
                var sigY = bottom - 2.5;
                HLine(tx + 2, tx + tw * 0.3, sigY);
                HLine(tx + tw * 0.7, tx + tw - 2, sigY);
                // خط القص بين النماذج المكدّسة (استمارة الغياب)
                if (f < forms - 1 && cutMark)
                {
                    var y = bottom + gap / 2;
                    HLine(tx, tx + tw, y, dashed: true);
                    var scissors = new TextBlock { Text = "✂", FontSize = 9, Foreground = ink };
                    Canvas.SetLeft(scissors, tx + tw - 11);
                    Canvas.SetTop(scissors, y - 6);
                    canvas.Children.Add(scissors);
                }
            }
            return canvas;
        }

        private static string SessionWord(int session) =>
            new[] { "", "الجلسة الأولى", "الجلسة الثانية", "الجلسة الثالثة", "الجلسة الرابعة", "الجلسة الخامسة", "الجلسة السادسة" }[(session < 1 ? 1 : session > 6 ? 6 : session)];

        private void LoadDistributionDisplay()
        {
            var byGrade = Enumerable.Range(1, 6).ToDictionary(g => g, g => _db.Students(g));
            _distributionGrades.Clear();
            _distributionGrades.AddRange(byGrade.Keys.Where(g => byGrade[g].Any(s => s.Committee > 0)).OrderBy(g => g));
            _loadingDistribution = true;
            DistributionGrade.ItemsSource = _distributionGrades.Select(Grades.Name).ToList();
            DistributionGrade.SelectedIndex = _distributionGrades.Contains(_distributionGrade) ? _distributionGrades.IndexOf(_distributionGrade)
                : _distributionGrades.Contains(Grade) ? _distributionGrades.IndexOf(Grade)
                : _distributionGrades.Count > 0 ? 0 : -1;
            if (DistributionGrade.SelectedIndex >= 0) _distributionGrade = _distributionGrades[DistributionGrade.SelectedIndex];
            _loadingDistribution = false;
            RenderDistribution();
        }

        private void RenderDistribution()
        {
            DistributionPanel.Children.Clear();
            var byGrade = Enumerable.Range(1, 6).ToDictionary(g => g, g => _db.Students(g));
            var committees = _distributionGrade == 0 ? new List<int>()
                : byGrade[_distributionGrade].Where(s => s.Committee > 0).Select(s => s.Committee).Distinct().OrderBy(c => c).ToList();
            if (committees.Count == 0)
            {
                DistributionPanel.Children.Add(new TextBlock
                {
                    Text = _distributionGrades.Count == 0
                        ? "لا يوجد توزيع لجان بعد — افتح زر «إعدادات اللجان وتوزيعها» لضبط الجلسات وعدد اللجان والأدراج ثم نفّذ التوزيع."
                        : "لا توجد لجان لهذا الصف بعد — نفّذ التوزيع من زر «إعدادات اللجان وتوزيعها».",
                    Margin = new Thickness(6),
                    Foreground = (Brush)FindResource("Muted"),
                    TextWrapping = TextWrapping.Wrap
                });
                return;
            }
            var sessions = _db.GradeSessions();
            var severalSessions = byGrade.Keys.Where(g => byGrade[g].Any(s => s.Committee > 0)).Select(g => sessions[g - 1]).Distinct().Count() > 1;
            foreach (var committee in committees)
            {
                var gradesHere = byGrade.Keys.Where(g => byGrade[g].Any(s => s.Committee == committee)).OrderBy(g => g).ToList();
                // الصف المختار من القائمة المنسدلة أولاً (يميناً) ثم باقي صفوف اللجنة مرتبة
                gradesHere = gradesHere.OrderBy(g => g == _distributionGrade ? 0 : 1).ThenBy(g => g).ToList();
                var card = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 12) };
                var stack = new StackPanel();
                card.Child = stack;
                stack.Children.Add(new TextBlock
                {
                    Text = $"لجنة رقم {committee}" + (severalSessions ? $" — {SessionWord(sessions[gradesHere[0] - 1])}" : "") +
                           $"   ({gradesHere.Sum(g => byGrade[g].Count(s => s.Committee == committee))} تلميذ)",
                    FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10)
                });
                for (var gi = 0; gi < gradesHere.Count; gi += 2)
                {
                    var rowGrades = gradesHere.Skip(gi).Take(2).ToList();
                    var grid = new Grid { Margin = new Thickness(0, 0, 0, gi + 2 < gradesHere.Count ? 14 : 0) };
                    for (var i = 0; i < rowGrades.Count; i++)
                        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    if (rowGrades.Count == 1) grid.ColumnDefinitions[0].Width = new GridLength(580);
                    stack.Children.Add(grid);
                    for (var i = 0; i < rowGrades.Count; i++)
                    {
                        var g = rowGrades[i];
                        var side = new StackPanel { Margin = new Thickness(i == 0 ? 0 : 14, 0, 0, 0) };
                        Grid.SetColumn(side, i);
                        var members = byGrade[g].Where(s => s.Committee == committee).ToList(); // بترتيب الفرز المحفوظ
                        side.Children.Add(new TextBlock { Text = $"{Grades.Name(g)} ({members.Count} تلميذ)", FontWeight = FontWeights.Bold, FontSize = 13, Margin = new Thickness(0, 0, 0, 5) });
                        var table = new DataTable();
                        table.Columns.Add("seq").Caption = "م";
                        table.Columns.Add("name").Caption = "الاسم";
                        table.Columns.Add("seat").Caption = "رقم الجلوس";
                        table.Columns.Add("religion").Caption = "الديانة";
                        for (var r = 0; r < members.Count; r++)
                            table.Rows.Add((r + 1).ToString(), members[r].Name, members[r].SeatNumber.ToString(), members[r].Religion);
                        var dataGrid = new DataGrid { IsReadOnly = true, MaxHeight = 420, BorderThickness = new Thickness(0) };
                        Show(dataGrid, table);
                        side.Children.Add(dataGrid);
                        grid.Children.Add(side);
                    }
                }
                DistributionPanel.Children.Add(card);
            }
        }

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
            var observers = ListField("الملاحظون (كل اسم في سطر) — يُوزَّعون من تاب «الجلوس واللجان»", school.Observers);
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
