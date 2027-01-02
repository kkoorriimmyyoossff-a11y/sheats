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

        private int Grade => GradeBar.SelectedIndex + 1;

        public MainWindow(Database db, LicenseManager license)
        {
            _db = db;
            _license = license;
            InitializeComponent();
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = Branding.FullName + " - " + Branding.Credit;
            CreditText.Text = Branding.Credit;
            AppLogo.Source = Ui.Logo();
            WindowState = WindowState.Maximized;
            HookNavBubble();

            _loading = true;
            Fill(GradeBar, ShortGrades);
            Fill(MarkTerm, new[] { "الترم الأول", "الترم الثاني", "الدور الثاني" });
            Fill(EntryMode, new[] { "المجمع", "تفصيلي" });
            EntryMode.SelectedIndex = _db.Get("detailedEntry") == "1" ? 1 : 0;
            Fill(StudentTerm, new[] { "الفصل الأول", "الفصل الثاني" });
            Fill(ResultPeriod, new[] { "الفصل الأول", "الفصل الثاني", "الدور الثاني" });
            Fill(ReportsPeriod, new[] { "الفصل الأول", "الفصل الثاني", "الدور الثاني" });
            CommitteeCombo.SelectionChanged += OnCommitteeSelected;
            FillSubjects();
            _loading = false;

            BuildStudentColumns();
            BuildSettings();
            WireEvents();
            _toastTimer.Tick += (s, e) => { _toastTimer.Stop(); Toast.Visibility = Visibility.Collapsed; };
            // ظهور ناعم للبرنامج بعد تسجيل الدخول
            Loaded += (s, e) => Motion.Fade(this, 0, 1, 260);
            Tabs.SelectedIndex = 0;
            Nav.SelectedIndex = 0;
            RefreshTab();
        }

        /// <summary>
        /// الشريط الجانبي شريط رموز رفيع: عند مرور الماوس على أي رمز تظهر فقاعة عائمة (bubble float)
        /// جنبه فيها اسم الصفحة، بلا زر إظهار/إخفاء.
        /// </summary>
        private readonly HashSet<ListBoxItem> _bubblesHooked = new HashSet<ListBoxItem>();

        private void HookNavBubble()
        {
            Nav.ItemContainerGenerator.StatusChanged += (s, e) => AttachAllBubbles();
            Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(AttachAllBubbles), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void AttachAllBubbles()
        {
            foreach (var item in Nav.Items)
            {
                if (!(Nav.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem row)) continue;
                if (_bubblesHooked.Contains(row)) continue;
                _bubblesHooked.Add(row);
                AttachBubble(row);
            }
        }

        private void AttachBubble(ListBoxItem row)
        {
            row.MouseEnter += (s, e) =>
            {
                var text = row.Content as string ?? row.ToolTip as string;
                if (string.IsNullOrWhiteSpace(text)) return;
                NavBubbleText.Text = text;
                NavBubble.Visibility = Visibility.Visible;
                NavBubble.UpdateLayout();
                var at = row.TranslatePoint(new Point(0, 0), Root);
                var y = at.Y + row.ActualHeight / 2 - NavBubble.ActualHeight / 2;
                Canvas.SetLeft(NavBubble, SideBar.ActualWidth + 12);
                Canvas.SetTop(NavBubble, Math.Max(8, Math.Min(y, Root.ActualHeight - NavBubble.ActualHeight - 8)));
                NavBubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                var slide = new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(170))
                    { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                NavBubble.RenderTransform = new TranslateTransform();
                ((TranslateTransform)NavBubble.RenderTransform).BeginAnimation(TranslateTransform.XProperty, slide);
            };
            row.MouseLeave += (s, e) => NavBubble.Visibility = Visibility.Collapsed;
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
            StudentTerm.SelectionChanged += (s, e) =>
            {
                if (_loading) return;
                BuildStudentColumns();
                LoadStudents();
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
                var desks = _db.GradeCommittees(grade);
                var table = new DataTable();
                var term2 = StudentTermIndex == 2;
                foreach (var c in new[] { "رقم الجلوس", "الاسم", "الصف", "الفصل", "النوع", "الديانة", "حالة القيد", "الرقم القومي", "الكود", "اللجنة", "دمج" })
                    table.Columns.Add(c);
                foreach (var s in _db.Students(grade))
                    table.Rows.Add(s.SeatNumber, s.Name, Grades.Name(grade), s.Class, s.Gender, s.Religion, s.Status, s.NationalId,
                        term2 ? s.Code2 : s.Code, s.Committee, s.Merge ? "✓" : "");

                // ورقة ثانية: لجان هذا الصف وعدد تلاميذها وأدراجها (تُقرأ في تطبيق الأندرويد)
                var committeesTable = new DataTable();
                foreach (var c in new[] { "الصف", "اللجنة", "عدد التلاميذ", "الأدراج" })
                    committeesTable.Columns.Add(c);
                var students = _db.Students(grade);
                var committees = Enumerable.Range(1, Math.Max(desks.Count, students.Select(st => st.Committee).DefaultIfEmpty(0).Max()))
                    .Where(c => desks.Count >= c || students.Any(st => st.Committee == c)).ToList();
                foreach (var committee in committees)
                    committeesTable.Rows.Add(Grades.Name(grade), committee,
                        students.Count(st => st.Committee == committee), committee <= desks.Count ? desks[committee - 1] : 0);
                ExportExcel(table, "تلاميذ " + Grades.Name(grade), committeesTable);
            });
            // كل تعديل في شاشة التلاميذ يُحفظ لحظته: عند نهاية تحرير الخانة، وعند تغيير الصف، وعند مغادرة الشاشة
            StudentsGrid.RowEditEnding += (s, e) =>
            {
                if (e.EditAction != DataGridEditAction.Commit || !(e.Row.Item is Student student)) return;
                Dispatcher.BeginInvoke(new Action(() => PersistStudent(student)));
            };
            StudentsGrid.CellEditEnding += (s, e) =>
            {
                if (e.EditAction != DataGridEditAction.Commit || !(e.Row.Item is Student student)) return;
                // بعد أن يضخّم الجدول القيمة في الكائن، نحفظ فوراً (قبل الانتقال من الصف)
                Dispatcher.BeginInvoke(new Action(() => PersistStudent(student)));
            };
            StudentsGrid.CurrentCellChanged += (s, e) => Dispatcher.BeginInvoke(new Action(CommitStudentEdits));
            StudentsGrid.LostKeyboardFocus += (s, e) => CommitStudentEdits();

            SetupMarksGrid();
            Click(Term1Button, () => { ResultPeriod.SelectedIndex = 0; MarkTerm.SelectedIndex = 0; });
            Click(Term2Button, () => { ResultPeriod.SelectedIndex = 1; MarkTerm.SelectedIndex = 1; });
            Click(SaveMarks, () => SaveFromUser());
            Click(ClearAllMarks, () =>
            {
                if (!SaveIfDirty()) return;
                var (grade, term, subject) = _markContext;
                if (subject == null) { Ui.Info("نسبة الحضور تُحسب تلقائياً من المواظبة في كل المواد، فلا تُمسح من هنا"); return; }
                var what = $"درجات {subject.Name} ({(term == 3 ? "الدور الثاني" : "الترم " + term)})";
                if (!ConfirmPassword("مسح " + what + " لكل التلاميذ")) return;
                _db.AutoBackup("قبل-مسح-الدرجات");
                _db.Transaction(() =>
                {
                    foreach (var s in _db.Students(grade))
                        foreach (var (key, _) in ExcelIO.MarkColumns(subject, term))
                            _db.SetMark(s.Id, subject.Key, term, key, Mark.Empty);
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
                if (c.Subject == null) { Ui.Error("اختر مادة (تاب نسبة الحضور يُحسب تلقائياً من المواظبة)"); return; }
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
            void PrintSheet()
            {
                if (CurrentPeriod == Period.SecondRound) { ExportSecondSheet(); return; }
                ExportResultsPdf("شيت", (sc, g, p, r) => Pdf.ResultSheet(sc, g, p, r, _db.SubjectConfigs(g)));
            }
            void ExportSecondSheet()
            {
                var rows = Results.Build(_db, Grade, Period.SecondRound);
                if (rows.Count == 0) { Ui.Error("لا يوجد تلاميذ في هذا الصف"); return; }
                ExportPdf($"شيت الدور الثاني - {Grades.Name(Grade)}",
                    Pdf.SecondRoundSheet(_db.School, Grade, rows, _db.SubjectConfigs(Grade)));
            }
            void PrintCertificates()
            {
                var selected = SelectedResultRows();
                if (selected.Count == 0) { Ui.Error("حدد تلميذاً واحداً أو أكثر من جدول النتائج أولاً — لا استخراج جماعياً للشهادات"); return; }
                var incomplete = selected.Count(r => r.Result.Outcome == Outcome.Incomplete);
                if (incomplete > 0 && !Ui.Confirm($"يوجد {incomplete} من المحددين رصدهم غير مكتمل. طباعة على أي حال؟")) return;
                ExportPdf($"شهادات {Grades.Name(Grade)}", Pdf.Certificates(_db.School, Grade, CurrentPeriod, selected));
            }
            List<ResultRow> SelectedCertificateStudents()
            {
                var selected = SelectedResultRows();
                if (selected.Count == 0) { Ui.Error("حدد تلميذاً واحداً أو أكثر من جدول النتائج أولاً — لا استخراج جماعياً للشهادات"); return null; }
                var incomplete = selected.Count(r => r.Result.Outcome == Outcome.Incomplete);
                if (incomplete > 0 && !Ui.Confirm($"يوجد {incomplete} من المحددين رصدهم غير مكتمل. طباعة على أي حال؟")) return null;
                return selected;
            }
            void PrintAssessmentCertificates(Period period)
            {
                var selected = SelectedCertificateStudents();
                if (selected == null) return;
                ExportPdf($"شهادات التلاميذ {(period == Period.MidYear ? "نصف العام" : "آخر العام")} - {Grades.Name(Grade)}",
                    Pdf.AssessmentCertificates(_db.School, Grade, period, selected, _db.SubjectConfigs(Grade)));
            }
            void PrintMinisterialCertificates(Period period)
            {
                var selected = SelectedCertificateStudents();
                if (selected == null) return;
                ExportPdf($"شهادة الفصل الدراسي {(period == Period.MidYear ? "الأول" : "الثاني")} - {Grades.Name(Grade)}",
                    Pdf.MinisterialCertificates(_db.School, Grade, period, selected, _db.SubjectConfigs(Grade)));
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
            // فلتر «نتيجة التلميذ»: قائمة منسدلة + عداد بعدد الفئة المختارة (بدل زرار الفئات)
            OutcomeFilter.ItemsSource = new[] { AllCategories }.Concat(SheetLayout.OutcomeCategories).ToList();
            OutcomeFilter.SelectedIndex = 0;
            OutcomeFilter.SelectionChanged += (snd, e) => RenderSheet();
            Click(RepCertificates, PrintCertificates);
            Click(RepAssessmentMid, () => PrintAssessmentCertificates(Period.MidYear));
            Click(RepMinisterialMid, () => PrintMinisterialCertificates(Period.MidYear));
            Click(RepAssessmentAnnual, () => PrintAssessmentCertificates(Period.Annual));
            Click(RepMinisterialAnnual, () => PrintMinisterialCertificates(Period.Annual));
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
                    Pdf.ControlRegister(_db.School, period, n, true, all, ranges, new Dictionary<int, string[]>()));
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
            Click(SeatNumbersButton, () =>
            {
                var students = _db.Students(Grade);
                if (students.Count == 0) { Ui.Error("لا يوجد تلاميذ في هذا الصف بعد"); return; }
                var window = new SeatPatternWindow(Grades.Name(Grade), students.Count, _db.SeatStart(Grade), pattern =>
                {
                    try
                    {
                        _db.AssignSeatNumbers(Grade, pattern);
                        _db.SaveSeatStart(Grade, pattern[0]);
                        LoadStudents();
                        LoadSeatsTab();
                        LoadResults();
                        Notify($"تم توزيع أرقام الجلوس على {Grades.Name(Grade)} فقط");
                    }
                    catch (Exception ex) { Ui.Error(ex.Message); }
                }) { Owner = this };
                window.ShowDialog();
            });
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
            Click(SecretCodesButton, () =>
            {
                var students = _db.Students(Grade);
                if (students.Count == 0) { Ui.Error("لا يوجد تلاميذ في هذا الصف بعد"); return; }
                var window = new SecretCodesWindow(Grades.Name(Grade), students, _db.SeatStart(Grade), StudentTermIndex,
                    (term, mode, start, digits, prefix) =>
                    {
                        try
                        {
                            _db.AssignSecretCodes(Grade, mode, start, digits, prefix, term);
                            LoadStudents();
                            LoadSeatsTab();
                            LoadResults();
                            Notify($"تم توزيع أرقام {(term == 2 ? "الفصل الثاني" : "الفصل الأول")} السرية على {Grades.Name(Grade)} فقط");
                        }
                        catch (Exception ex) { Ui.Error(ex.Message); }
                    }) { Owner = this };
                window.ShowDialog();
            });
            void PrintLabels() => ExportPdf("أرقام الجلوس", Pdf.SeatLabels(_db.School, Grade, SeatedStudents()));
            void PrintCallListPdf()
            {
                CommitStudentEdits();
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
            Click(RepSecondSheet, ExportSecondSheet);
            Click(RepLabels, PrintLabels);
            Click(RepCommittees, PrintCallListPdf);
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
            Click(ExportPhoneJson, () =>
            {
                var path = Ui.SavePath($"kontrol-mobile-{DateTime.Now:yyyyMMdd-HHmm}.json", "ملف تطبيق الهاتف|*.json");
                if (path == null) return;
                try
                {
                    Core.MobileExport.Save(_db, path);
                    _db.Log("تصدير ملف JSON لتطبيق الهاتف (عرض فقط)");
                    Notify("تم إنشاء ملف الهاتف. انقله للموبايل وافتحه من «النسخ والبيانات».");
                    LoadAudit();
                }
                catch (Exception ex) { Ui.Error("تعذر إنشاء ملف الهاتف: " + ex.Message); }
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
            CommitStudentEdits();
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
                    Background = Ui.Res(done ? "Green" : "SurfaceAlt"),
                    Child = new TextBlock
                    {
                        Text = done ? "✓" : number, FontWeight = FontWeights.Bold, Foreground = Ui.Res(done ? "SelectInk" : "Ink"),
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
                var count = new TextBlock { Text = students.Count + " تلميذ", FontSize = 12, Margin = new Thickness(8, 0, 0, 0), Foreground = Ui.Res("Muted", "#687A84"), VerticalAlignment = System.Windows.VerticalAlignment.Center };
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
                    line.Children.Add(new TextBlock { Text = term == 1 ? "رصد الترم الأول" : "رصد الترم الثاني", FontSize = 12, Foreground = Ui.Res("Muted", "#687A84") });
                    panel.Children.Add(line);
                    panel.Children.Add(new ProgressBar { Value = percent });
                }
                var card = new Button { Content = panel, Margin = new Thickness(6), Padding = new Thickness(16), Foreground = Ui.Res("Ink", "#1C2B33"), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch };
                card.Click += (s, e) =>
                {
                    GradeBar.SelectedIndex = grade - 1;
                    Tabs.SelectedIndex = 2;
                };
                Cards.Children.Add(card);
            }
        }

        /// <summary>تثبيت أي تحرير معلّق في جدول التلاميذ ثم حفظه (يُنادى قبل أي إعادة تحميل أو انتقال).</summary>
        private void CommitStudentEdits()
        {
            try
            {
                var row = StudentsGrid.CurrentCell.Item as Student ?? StudentsGrid.SelectedItem as Student;
                StudentsGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                StudentsGrid.CommitEdit(DataGridEditingUnit.Row, true);
                if (row != null) PersistStudent(row);
            }
            catch { /* لا شيء: الحفظ الفعلي يتم في نهاية التحرير */ }
        }

        private bool _savingStudent;

        /// <summary>تغيير أي بيان من بيانات التلميذ في الشاشة → حفظ فوري في قاعدة البيانات.</summary>
        private void OnStudentEdited(object sender, PropertyChangedEventArgs e)
        {
            if (_savingStudent) return;
            if (!(sender is Student student)) return;
            PersistStudent(student);
        }

        /// <summary>حفظ تلميذ واحد في قاعدة البيانات بعد أي تعديل في الشاشة.</summary>
        private void PersistStudent(Student student)
        {
            if (student == null || string.IsNullOrWhiteSpace(student.Name)) return;
            if (_savingStudent) return;
            _savingStudent = true;
            try
            {
                student.NationalId = Mark.NormalizeDigits(student.NationalId).Trim();
                if (student.NationalId != "" && Student.BirthDate(student.NationalId) == null)
                    Ui.Error($"الرقم القومي غير صحيح: {student.Name}");
                if (student.Gender == "") student.Gender = Student.GenderFromNationalId(student.NationalId);
                _db.Save(student);
            }
            catch (Exception ex) { Ui.Error(ex.Message); }
            finally { _savingStudent = false; }
        }

        /// <summary>١ = نصف العام، ٢ = آخر العام (يحدد أي رقم سرى يظهر في الشاشة).</summary>
        private int StudentTermIndex => StudentTerm.SelectedIndex == 1 ? 2 : 1;

        private void BuildStudentColumns()
        {
            StudentsGrid.Columns.Clear();
            void Text(string header, string property, double width, bool readOnly = false) => StudentsGrid.Columns.Add(new DataGridTextColumn
            {
                CanUserSort = false,
                Header = header, Width = width, IsReadOnly = readOnly,
                Binding = new Binding(property) { Mode = readOnly ? BindingMode.OneWay : BindingMode.TwoWay }
            });
            // القوائم المنسدلة عنصر حقيقي داخل الخانة (لا عمود DataGridComboBoxColumn)
            // حتى يُطبَّق الاختيار ويُحفظ لحظة اختياره، مثل عمود «دمج»
            void Choice(string header, string property, double width, params string[] items)
            {
                var prop = typeof(Student).GetProperty(property);
                var combo = new FrameworkElementFactory(typeof(ComboBox));
                combo.SetBinding(Selector.SelectedItemProperty, new Binding(property)
                {
                    Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
                });
                combo.SetValue(ItemsControl.ItemsSourceProperty, items);
                combo.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
                // حشو يمين ويسار حتى لا يلمس النص سهم القائمة
                combo.SetValue(Control.PaddingProperty, new Thickness(8, 2, 6, 2));
                combo.SetValue(Control.HorizontalContentAlignmentProperty, System.Windows.HorizontalAlignment.Left);
                combo.SetValue(FrameworkElement.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
                combo.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((sender, args) =>
                {
                    // التهيئة/التمرير لا تُحفظ؛ الحفظ عند اختيار فعلي من المستخدم (العنصر في حالة تركيز)
                    if (!(sender is FrameworkElement fe) || !fe.IsKeyboardFocusWithin) return;
                    if (!(fe.DataContext is Student student) || prop == null) return;
                    var chosen = args.AddedItems.Count > 0 ? args.AddedItems[0] as string ?? "" : "";
                    prop.SetValue(student, chosen);
                    PersistStudent(student);
                }));
                StudentsGrid.Columns.Add(new DataGridTemplateColumn
                {
                    Header = header, Width = width, CanUserSort = false,
                    CellTemplate = new DataTemplate { VisualTree = combo }
                });
            }
            Text("م", nameof(Student.Seq), 40, true);
            Text("الجلوس", nameof(Student.SeatNumber), 70, true);
            Text("الاسم", nameof(Student.Name), 260);
            Text("الفصل", nameof(Student.Class), 60);
            Text("الرقم القومي", nameof(Student.NationalId), 140);
            // عرض الأعمدة يكفي النص + سهم القائمة، فلا يتداخل السهم مع النص
            Choice("النوع", nameof(Student.Gender), 104, "", "ذكر", "أنثى");
            Choice("الديانة", nameof(Student.Religion), 108, "مسلم", "مسيحي");
            Choice("حالة القيد", nameof(Student.Status), 150, "مستجد", "منقول", "محول", "معيد", "منقطع");
            // «دمج» صفة مستقلة عن حالة القيد: مربع اختيار يُحفظ لحظة الضغط عليه (لا يعتمد على إنهاء تحرير الصف)
            var mergeBox = new FrameworkElementFactory(typeof(CheckBox));
            mergeBox.SetBinding(ToggleButton.IsCheckedProperty, new Binding(nameof(Student.Merge))
            {
                Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            // ملاحظة: أسماء الأنواع مؤهَّلة بالكامل لأن النافذة نفسها لها خصائص بنفس الأسماء
            mergeBox.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
            mergeBox.SetValue(FrameworkElement.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
            // علامة الصح كانت تظهر معكوسة لأن الواجهة عربية (RTL)
            mergeBox.SetValue(FrameworkElement.FlowDirectionProperty, System.Windows.FlowDirection.LeftToRight);
            mergeBox.AddHandler(CheckBox.ClickEvent, new RoutedEventHandler((sender, args) =>
            {
                if (!(((FrameworkElement)sender)?.DataContext is Student student)) return;
                student.Merge = ((CheckBox)sender).IsChecked == true;
                _db.Save(student);
            }));
            StudentsGrid.Columns.Add(new DataGridTemplateColumn
            {
                Header = "دمج", Width = 55, CanUserSort = false,
                CellTemplate = new DataTemplate { VisualTree = mergeBox }
            });
            // رقم سري واحد فقط حسب الفصل المختار — الرقمان معاً يظهران في شيت آخر العام فقط
            Text("الرقم السرى", StudentTermIndex == 2 ? nameof(Student.Code2) : nameof(Student.Code), 110);
            Text("ولي الأمر", nameof(Student.Guardian), 140);
            Text("العنوان", nameof(Student.Address), 180);
        }

        private void LoadStudents()
        {
            CommitStudentEdits();
            LoadSeatInfo();
            var list = _db.Students(Grade);
            for (var i = 0; i < list.Count; i++) list[i].Seq = i + 1;
            // أي تعديل في بيانات تلميذ (اسم/نوع/ديانة/حالة قيد/أرقام/ولي أمر/عنوان/دمج) يُحفظ لحظته
            foreach (var student in list) student.PropertyChanged += OnStudentEdited;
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
            CommitStudentEdits();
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
            var annual = ResultPeriod.SelectedIndex == 1;
            Term1Button.Style = (Style)FindResource(mid ? "TermButtonActive" : "TermButton");
            Term2Button.Style = (Style)FindResource(annual ? "TermButtonActive" : "TermButton");
            // الدور الثاني: زرار شاشة النتائج يطبع شيت الدور الثاني المدمج مباشرة
            PdfSheet.Content = ResultPeriod.SelectedIndex == 2 ? "طباعة شيت الدور الثاني" : "طباعة الشيت PDF";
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
        private int _selectedCommittee;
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


        /// <summary>
        /// أزرار الشهادات حسب الشريط والصف والفترة: «شهادات التلاميذ نصف العام» للصفوف ١–٥
        /// (وللصفوف ٤–٥ بترتيب مواد المجموع الكلي ١١ مادة و٥٠٠ درجة كما في صورة الصف الخامس)،
        /// و«شهادات التلاميذ آخر العام» وشهادتا الفصل الوزاريتان للصفوف ١–٣ حالياً.
        /// </summary>
        private void SyncCertificateButtons()
        {
            Visibility V(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
            var lower = Grade <= 3;
            var upper = Grade == 4 || Grade == 5;
            var mid = CurrentPeriod == Period.MidYear;
            var annual = CurrentPeriod == Period.Annual;
            var studentMid = (lower || upper) && mid;
            var studentAnnual = lower && annual; // بانتظار سكرين شوت آخر العام للصفوف ٤–٥
            CertificateKindsCard.Visibility = V(studentMid || studentAnnual);
            RepAssessmentMid.Visibility = V(studentMid);
            RepAssessmentAnnual.Visibility = V(studentAnnual);
            RepMinisterialMid.Visibility = V(lower && mid);
            RepMinisterialAnnual.Visibility = V(lower && annual);
        }

        private void LoadResults()
        {
            RepPrep.Visibility = Grade == 6 ? Visibility.Visible : Visibility.Collapsed;
            SyncCertificateButtons();
            var rows = CurrentResults();
            _lastResults = rows;
            SyncTermButtons();
            // ترويسة الشيت في الشاشة: نفس تعريف أعمدة الـPDF بالحرف، وأعمدة ثابتة العرض تتزامن معها
            // الترويسة الشريطية عند التمرير الأفقي (ColumnHeaderHeight=0 في XAML)
            if (CurrentPeriod == Period.MidYear || CurrentPeriod == Period.Annual || CurrentPeriod == Period.SecondRound)
            {
                // شيت نصف العام وشيت آخر العام: تعريف واحد للأعمدة يطبعه الـPDF وتعرضه الشاشة — لا يمكن أن يختلفا
                // شيت آخر العام يعرض الفصلين معاً: نصف العام + آخر العام + مجموع الفصلين + متوسطهما + التقدير والإجراء
                var cols = CurrentPeriod == Period.MidYear
                    ? SheetLayout.Mid(_db.School, Grade, _db.SubjectConfigs(Grade))
                    : CurrentPeriod == Period.Annual
                        ? Pdf.AnnualColumns(_db.School, Grade, _db.SubjectConfigs(Grade))
                        : SheetLayout.SecondRound(_db.School, Grade, _db.SubjectConfigs(Grade));
                // نفس منطق المطبوع: عرض كل خانة محسوب من نصها (لا فراغ زائد) بمقياس أوضح للشاشة
                _sheetCols = cols;
                _sheetWidths = SheetLayout.ContentEm(cols, rows).Select(SheetColumnWidth).ToArray();
                // عمود «الفصل» أُلغي: مساحته تُوزَّع على «م» والديانة وحالة القيد وتاريخ الميلاد
                if (CurrentPeriod != Period.SecondRound)
                    for (var i = 0; i < _sheetCols.Count && i < _sheetWidths.Length; i++)
                        if (_sheetCols[i].Title == "م" || _sheetCols[i].Title == "الديانة"
                            || _sheetCols[i].Title == "حالة القيد" || _sheetCols[i].Title == "تاريخ الميلاد")
                            _sheetWidths[i] += 15;
                // قيم «نتيجة التلميذ»/«التقدير العام» بخط أصغر: عرضها يُقاس بخطها هي لا بخط البيانات
                for (var i = 0; i < _sheetCols.Count && i < _sheetWidths.Length; i++)
                {
                    if (!_sheetCols[i].TinyValues) continue;
                    var longest = 0f;
                    foreach (var r in rows)
                        longest = Math.Max(longest, SheetLayout.EmWidth(_sheetCols[i].Value?.Invoke(r, 1) ?? ""));
                    // ٠٫٨٨ هامش أمان العربي في EmWidth: يُلغى عند القياس بخط ٩٫٥ الفعلي
                    _sheetWidths[i] = Math.Max(_sheetWidths[i], longest / 0.88 * 9.5 + 8);
                }
                // خانات السن الثلاث بعرض واحد متناسق، و«يوم» أوسع حاجة بسيطة تكفي رقمين (٢٤، ٢٩…)
                if (CurrentPeriod != Period.SecondRound)
                {
                    var age = new[] { "يوم", "شهر", "سنة" };
                    for (var i = 0; i < _sheetCols.Count && i < _sheetWidths.Length; i++)
                        if (age.Contains(_sheetCols[i].Title)) _sheetWidths[i] = AgeColumnWidth;
                }
                // تاب «الدور الثاني» في الواجهة فقط: «م» تتسع لرقمين بلا كسر، و«حالة القيد» أوسع قليلاً،
                // والزيادتان تُخصمان من «اسم التلميذ» (فيه مساحة كافية). تعريف الشيت والـPDF لا يمسان.
                if (CurrentPeriod == Period.SecondRound) WidenSecondRoundScreen();
                // عمود الاسم يُقاس من أطول اسم فعلي (رباعي) بلا قيمة ثابتة تقصّ الأسماء الطويلة
                RenderSheet();
            }
            else
            {
                // شاشات لا تعرض الشيت: إيقاف فلتر الفئات حتى لا يعيد رسم جدول قديم
                _sheetCols = new List<SheetColumn>();
                OutcomeCount.Text = "—";
                var header = Results.SheetScreenHeader(Grade, _db.School, _db.SubjectConfigs(Grade), CurrentPeriod);
                // عمود «ملاحظات» أُلغي من الشيت ليطابق المطبوع المستخرج
                if (header.Count > 0 && header[header.Count - 1].Subs.Count == 1 && header[header.Count - 1].Subs[0].Text == "ملاحظات")
                    header.RemoveAt(header.Count - 1);
                var flat = header.SelectMany(g => g.Subs).Select(s => s.Text).ToList();
                var widths = flat.Select(SheetSubWidth).ToArray();
                // عمود الاسم في هذه الشاشات أيضاً على قد أطول اسم رباعي فعلي
                var nameEm = rows.Count == 0 ? 5.4f : rows.Max(r => SheetLayout.EmWidth(r.Student.Name));
                for (var i = 0; i < widths.Length && i < flat.Count; i++)
                    if (flat[i] == "الاسم") widths[i] = Math.Max(130, SheetColumnWidth(nameEm));
                var table = Results.ToTable(Grade, rows, _db.School, _db.SubjectConfigs(Grade), CurrentPeriod);
                Show(ResultsGrid, table, widths);
                for (var i = 0; i < ResultsGrid.Columns.Count && i < flat.Count; i++)
                    ResultsGrid.Columns[i].Header = flat[i];
                ResultsGrid.ColumnHeaderHeight = 0;
                if (table.Columns.Contains("notes") && ResultsGrid.Columns.Count > flat.Count)
                    ResultsGrid.Columns[ResultsGrid.Columns.Count - 1].Visibility = Visibility.Collapsed;
                BuildSheetStrip(header, widths);
            }
            if (!_sheetStripWired)
            {
                _sheetStripWired = true;
                ResultsGrid.Loaded += (snd, e) => HookSheetScroll();
            }
            // بطاقات الأعداد انتقلت إلى تاب «الإحصاءات والنتائج» في شاشة الطباعة (LoadReportsStats)
        }

        /// <summary>توسيع شاشة الدور الثاني فقط: +١٦ لـ«م» و+٢٠ لـ«حالة القيد» من «اسم التلميذ».</summary>
        private void WidenSecondRoundScreen()
        {
            const double seqExtra = 16;
            const double statusExtra = 20;
            var seq = -1;
            var status = -1;
            var name = -1;
            for (var i = 0; i < _sheetCols.Count && i < _sheetWidths.Length; i++)
            {
                if (_sheetCols[i].Key == "sr_seq") seq = i;
                else if (_sheetCols[i].Key == "sr_status") status = i;
                else if (_sheetCols[i].Key == "sr_name") name = i;
            }
            if (seq < 0 || status < 0 || name < 0) return;
            _sheetWidths[seq] += seqExtra;
            _sheetWidths[status] += statusExtra;
            // حد أدنى يحفظ الأسماء الرباعية في سطر واحد، فلا يُقصّ الاسم مقابل توسيع الخانتين
            _sheetWidths[name] = Math.Max(96, _sheetWidths[name] - seqExtra - statusExtra);
        }

        private const string AllCategories = "كل الفئات";
        private List<SheetColumn> _sheetCols = new List<SheetColumn>();
        private double[] _sheetWidths = Array.Empty<double>();

        /// <summary>فئة «نتيجة التلميذ» المختارة في القائمة المنسدلة (أو «كل الفئات»).</summary>
        private string SelectedCategory => OutcomeFilter.SelectedItem as string ?? AllCategories;

        /// <summary>
        /// عرض الشيت في الشاشة حسب فلتر «نتيجة التلميذ»: نفس الأعمدة ونفس الترويسة،
        /// والعداد جنب القائمة يوضح عدد التلاميذ في الفئة المختارة.
        /// </summary>
        private void RenderSheet()
        {
            if (_sheetCols.Count == 0) return;
            var category = SelectedCategory;
            var all = category == AllCategories;
            var rows = all
                ? _lastResults
                : _lastResults.Where(r => SheetLayout.OutcomeCategory(r.Result) == category).ToList();
            OutcomeCount.Text = rows.Count.ToString();
            Show(ResultsGrid, Results.SheetTable(_sheetCols, rows), _sheetWidths, _sheetCols);
            ResultsGrid.ColumnHeaderHeight = 0;
            // صفوف الشيت تتمدد مع النص بدل قصّه عند ارتفاع ثابت
            ResultsGrid.RowHeight = double.NaN;
            // ترويسة الشاشة = ترويسة الـPDF نفسها: نفس البناء ونفس الدمج والألوان والمسميات المدوّرة
            BuildSheetStrip(SheetHeader.Build(_sheetCols), _sheetWidths);
        }

        /// <summary>عرض العمود الفرعي في شاشة الشيت حسب نوعه: الأسماء والإجراءات أوسع، والدرجات مضبوطة على قدرها.</summary>
        private static double SheetSubWidth(string sub)
        {
            if (sub == "م") return 46;
            if (sub == "الاسم") return 130;   // مساحة الاسم المطلوبة في كل الشيتات
            if (sub == "رقم الجلوس") return 96;
            if (sub.Contains("الإجراء")) return 154;
            if (sub.Contains("التقدير")) return 100;
            if (sub == "ملاحظات") return 210;
            if (sub == "النتيجة") return 104;
            if (sub == "الترتيب") return 78;
            if (sub.StartsWith("المجموع\n")) return 106;
            return 86;
        }

        // ارتفاع ترويسة شاشة الشيت: يكفي لالتفاف العناوين بعد تضييق الخانات على قد نصها
        private const double SheetStripHeight = 118;
        /// <summary>خانات السن (يوم/شهر/سنة) بعرض واحد متناسق يكفي رقمين كبار بلا قصّ ولا فراغ زائد.</summary>
        private const double AgeColumnWidth = 45;

        /// <summary>عرض خانة الشاشة = عرض نصها (نفس SheetLayout.ContentEm) بزيادة أمان صغيرة،
        /// مضروباً في حجم خط الشاشة — لا فراغ يمين وشمال، ولا قصّ للأرقام ولا للأسماء الرباعية.</summary>
        private static double SheetColumnWidth(float em) => Math.Max(32, em * 15.0 * 1.06 + 8);

        /// <summary>عرض عمود الاسم حين لا يوجد عرض محسوب: يُقاس من أطول اسم في الجدول نفسه.</summary>
        private static double SheetNameWidth(DataTable table, string key)
        {
            var em = 5.4f;
            if (table.Columns.Contains(key))
                foreach (DataRow row in table.Rows)
                    em = Math.Max(em, SheetLayout.EmWidth(Convert.ToString(row[key]) ?? ""));
            return Math.Max(130, SheetColumnWidth(em));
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
                Foreground = band ? Brushes.White : Ui.Res("Ink", "#16323F"),
                LineHeight = 13
            };
            tb.Margin = new Thickness(0);
            return new Border
            {
                Child = tb,
                BorderThickness = new Thickness(0.6),
                BorderBrush = Ui.Res("Line", "#9FB6C4"),
                Background = band ? Ui.Res("Primary") : Ui.Res("PrimarySoft", "#E9F1F6")
            };
        }

        /// <summary>
        /// ترويسة شاشة الشيت — نفس ترويسة الـPDF حرفاً بحرف لأن الاثنين يقرآن نفس البناء
        /// (<see cref="SheetHeader.Build"/>): ٦ صفوف (الشريط ← المادة ← الفصل ← نوع الدرجة ← النهاية العظمى ← الصغرى)،
        /// بنفس الدمج ونفس الألوان ونفس المسميات، والمسميات الرأسية مدوَّرة ٩٠° من أعلى لأسفل كنص متصل.
        /// العمودان الأولان (م / اسم التلميذ) مجمدان، والباقي يتحرك مع التمرير الأفقي.
        /// </summary>
        private void BuildSheetStrip(IReadOnlyList<SheetHeaderCell> cells, double[] widths)
        {
            var labelSize = SheetLabelFontSize;
            var heights = StripRowHeights(cells, widths, labelSize);
            var stripHeight = heights.Sum() + 1;

            var outer = new Grid();
            var frozenW = widths.Length > 1 ? widths[0] + widths[1] : 0;
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frozenW) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(stripHeight) });

            // العمودان المجمدان (م / اسم التلميذ) — نفس صفوف الترويسة وارتفاعاتها
            var frozenGrid = new Grid();
            for (var i = 0; i < 2 && i < widths.Length; i++)
                frozenGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]) });
            foreach (var h in heights) frozenGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
            Grid.SetColumn(frozenGrid, 0);
            outer.Children.Add(frozenGrid);

            // منطقة تمرير تتحرك أفقياً مع الجريد بنفس الإزاحة
            var scrollViewer = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false
            };
            Grid.SetColumn(scrollViewer, 1);
            outer.Children.Add(scrollViewer);
            _sheetStripViewer = scrollViewer;

            var scrollGrid = new Grid { Height = stripHeight, Width = Math.Max(0, widths.Skip(2).Sum()) };
            for (var i = 2; i < widths.Length; i++)
                scrollGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]) });
            foreach (var h in heights) scrollGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
            scrollViewer.Content = scrollGrid;

            SheetHeaderHost.Child = outer;
            SheetHeaderHost.Height = stripHeight;

            // اسم الشريط نص واحد في وسط خانة الشريط الداكن نفسها: يتحرك مع الشريط عند السكرول
            // ولا يبقى معلقاً في طبقة ثابتة على الشاشة فوق خلفية فاتحة
            // كل خانة تُرسم في الشبكة التي تقع فيها، وتُقسم على الشبكتين إن امتدت عبر الحد الفاصل
            foreach (var cell in cells)
            {
                PlaceStripCell(frozenGrid, cell, 0, 1, labelSize);
                PlaceStripCell(scrollGrid, cell, 2, widths.Length - 1, labelSize);
            }
            HookSheetScroll();
        }


        /// <summary>حجم خط مسميات الترويسة في الشاشة (أصغر من خط البيانات كما في المطبوع).</summary>
        private const double SheetLabelFontSize = 12;

        /// <summary>قياس عرض نص الترويسة بخط البرنامج الرسمي (Tajawal) بنفس الحجم والوزن المرسوم به.</summary>
        private double MeasureStripText(string text, double size, System.Windows.FontWeight weight)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            var family = TryFindResource("AppFont") as FontFamily ?? new FontFamily("Tahoma");
            var typeface = new Typeface(family, System.Windows.FontStyles.Normal, weight, System.Windows.FontStretches.Normal);
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.RightToLeft,
                typeface, size, Brushes.Black, dpi);
            return formatted.WidthIncludingTrailingWhitespace;
        }

        /// <summary>
        /// ارتفاع كل صف من صفوف ترويسة الشاشة بقياس حقيقي لنصها:
        /// المسمّى الرأسي يحتاج ارتفاعاً بقدر طوله الأفقي (لأنه يُدار ٩٠°)، والنص الأفقي يحتاج أسطراً بقدر اتساع أعمدته.
        /// القياس على خط البرنامج نفسه، فلا يُقص أي مسمّى ولا يبقى فراغ زائد.
        /// </summary>
        private double[] StripRowHeights(IReadOnlyList<SheetHeaderCell> cells, double[] widths, double labelSize)
        {
            // أدنى ارتفاع لكل صف داخل الشاشة (الشريط والمادة يحتاجان سطراً كاملاً بالخط الغامق)
            // الخانة على قد النص بالظبط: أقل ارتفاع يكفي سطر النص، ثم يتمدد الصفوف فقط للنص المدوّر
            var minimum = new[] { 16.0, 16.0, 16.0, 16.0, 13.0, 13.0 };
            var heights = new double[SheetHeader.Rows];
            for (var r = 0; r < heights.Length; r++) heights[r] = minimum[r];
            foreach (var cell in cells.OrderBy(c => c.RowSpan))
            {
                double need;
                var weight = System.Windows.FontWeights.Bold;
                var size = cell.FillRow >= SheetHeader.MaxRow ? labelSize * 0.92 : labelSize;
                var text = MeasureStripText(cell.Text, size, weight);
                if (cell.Slant)
                {
                    // بعد الدوران: ارتفاع الخانة = طول النص بالظبط (بلا فراغ قبل النص ولا بعده)
                    need = text + 2;
                }
                else
                {
                    // النص الأفقي يلتف داخل عرض خاناته المدموجة بدل أن يُقصّ: سطر لكل قدر عرضه
                    var available = 0.0;
                    for (var c = cell.Col; c <= cell.ColEnd && c < widths.Length; c++) available += widths[c];
                    var lines = Math.Max(1, (int)Math.Ceiling(text / Math.Max(available - 4, 1)));
                    need = lines * size * 1.12 + 2;
                }
                var have = 0.0;
                for (var r = cell.Row; r <= Math.Min(cell.RowEnd, SheetHeader.Rows - 1); r++) have += heights[r];
                if (need <= have) continue;
                var extra = (need - have) / cell.RowSpan;
                for (var r = cell.Row; r <= Math.Min(cell.RowEnd, SheetHeader.Rows - 1); r++) heights[r] += extra;
            }
            return heights;
        }

        private static readonly Dictionary<string, Brush> _headBrushes = new Dictionary<string, Brush>();

        /// <summary>لون خلفية الترويسة من نصه (‎#RRGGBB): نفس ألوان المطبوع في النهاري، وكحلي في الليلي.</summary>
        private static Brush HeadBrush(string hex)
        {
            var key = hex ?? "";
            if (_headBrushes.TryGetValue(key, out var brush)) return brush;
            brush = Ui.HeadBrush(key);
            _headBrushes[key] = brush;
            return brush;
        }

        /// <summary>
        /// رسم خانة ترويسة واحدة داخل شبكة: الدمج الأفقي والرأسي كما في المطبوع، والنص الرأسي مدوَّر ٩٠°
        /// من أعلى لأسفل عبر LayoutTransform (نص واحد متصل — لا تفكيك حروف).
        /// </summary>
        private static void PlaceStripCell(Grid grid, SheetHeaderCell cell, int fromCol, int toCol, double labelSize)
        {
            if (toCol < fromCol) return;
            var left = Math.Max(cell.Col, fromCol);
            var right = Math.Min(cell.ColEnd, toCol);
            if (right < left) return;

            var text = new TextBlock
            {
                Text = cell.Text,
                // المسمّى الأفقي يلتف داخل خانته، والمدوّر واسم الشريط يبقيان سطراً واحداً
                TextWrapping = cell.Slant || cell.WhiteText ? TextWrapping.NoWrap : TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                FontSize = cell.FillRow >= SheetHeader.MaxRow ? labelSize * 0.92 : labelSize,
                // نفس وزن المطبوع: كل مسميات الترويسة Bold بخط Tajawal الرسمي
                FontWeight = FontWeights.Bold,
                Foreground = cell.WhiteText ? Brushes.White : Ui.Res("Ink", "#16323F")
            };
            if (cell.Slant)
            {
                // الدوران يحدث في التخطيط (LayoutTransform) بنفس اتجاه المطبوع تماماً
                text.LayoutTransform = new System.Windows.Media.RotateTransform(90);
            }
            text.Margin = new Thickness(0);
            var border = new Border
            {
                // شريط النوع خانة واحدة عريضة فوق كل مواده: اسمه في وسطها مرة واحدة،
                // داخل الشريط نفسه فيتحرك معه ولا يظهر أبيض على خلفية فاتحة
                Child = text,
                Background = HeadBrush(cell.Background),
                BorderBrush = Ui.Res("Line", "#9FB6C4"),
                BorderThickness = new Thickness(0.6, 0.6, cell.Strong ? 2.4 : 0.6, 0.6)
            };
            Grid.SetColumn(border, left - fromCol);
            Grid.SetColumnSpan(border, right - left + 1);
            Grid.SetRow(border, cell.Row);
            Grid.SetRowSpan(border, Math.Min(cell.RowSpan, SheetHeader.Rows - cell.Row));
            grid.Children.Add(border);
        }

        /// <summary>بناء الترويسة الشريطية فوق الشيت: المجمدان (م والاسم) ثابتان يميناً، وباقي الأعمدة في شبكة تمرير
        /// مقصوصة تتحرك مع تمرير الجريد أفقياً — اسم المادة خلية كبيرة ممتدة فوق خلاياها الفرعية في الصف الثاني،
        /// والأعمدة المفردة ممتدة بالصفين.</summary>
        private void BuildSheetStrip(IReadOnlyList<Results.SheetHeaderGroup> header, double[] widths)
        {
            // في هذا النمط من الترويسة اسم المجموعة داخل الخانة نفسها
            // ارتفاع كل صف على قد عدد أسطر نصه بالظبط: لا فراغ قبل النص ولا بعده
            double RowHeight(IEnumerable<string> labels) =>
                labels.Select(t => (t ?? "").Split('\n').Length).DefaultIfEmpty(1).Max() * 13.5 + 2;
            var rowHeights = new[]
            {
                RowHeight(header.Select(g => g.Title)),
                RowHeight(header.SelectMany(g => g.Subs).Select(x => x.Group)),
                RowHeight(header.SelectMany(g => g.Subs).Select(x => x.Text))
            };
            var stripHeight = rowHeights.Sum();
            var frozenW = widths.Length > 1 ? widths[0] + widths[1] : 0;
            var outer = new Grid();
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(frozenW) });
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(stripHeight) });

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
            var scrollGrid = new Grid { Height = stripHeight, Width = widths.Skip(2).Sum() };
            for (var i = 2; i < widths.Length; i++)
                scrollGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(widths[i]) });
            foreach (var h in rowHeights) scrollGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(h) });
            scrollViewer.Content = scrollGrid;
            SheetHeaderHost.Child = outer;
            SheetHeaderHost.Height = stripHeight;

            var col = 0;
            foreach (var g in header)
            {
                if (col < 2)
                {
                    var cell = StripCell(g.Subs[0].Text, false);
                    cell.Background = Ui.Res("PrimarySoft", "#DCE8F0");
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
            var sv = FindScrollViewer(ResultsGrid);
            if (_sheetScrollHooked || _sheetStripViewer == null) return;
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
                panel.Children.Add(new TextBlock { Text = value.ToString(), FontSize = 26, FontWeight = FontWeights.Bold, Foreground = Ui.Res(color), Margin = new Thickness(0, 0, 10, 0) });
                panel.Children.Add(new TextBlock { Text = title, VerticalAlignment = System.Windows.VerticalAlignment.Center, Foreground = Ui.Res("Muted", "#687A84") });
                ReportsStats.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 6, 16, 6), Margin = new Thickness(6, 0, 6, 0), Child = panel });
            }
            Stat("المقيدون", rows.Count, "StatInk");
            Stat("ناجح", rows.Count(r => r.Result.Outcome == Outcome.Passed), "StatPass");
            Stat("دور ثان / علاجي", rows.Count(r => r.Result.Outcome == Outcome.SecondRound || r.Result.Outcome == Outcome.Remedial), "StatWarn");
            Stat("رصد غير مكتمل", rows.Count(r => r.Result.Outcome == Outcome.Incomplete), "StatDim");
        }

        private static void Show(DataGrid grid, DataTable table, double[] widths = null, IReadOnlyList<SheetColumn> cols = null)
        {
            grid.Columns.Clear();
            var colIndex = 0;
            foreach (DataColumn c in table.Columns)
            {
                // أعمدة إشارة السقوط مخفية: مهمتها فقط رسم دائرة حول درجة المادة التي رسب فيها التلميذ
                if (c.ColumnName.EndsWith(Results.AlarmSuffix)) continue;
                var fixedWidth = widths != null && colIndex < widths.Length ? widths[colIndex] : 0;
                var sheetColumn = cols?.FirstOrDefault(x => x.Key == c.ColumnName);
                // عمود اسم التلميذ: مفتاحه «name» في شيتات الإكسل و«y1» في شيت آخر العام (تعريف أعمدة الـPDF)،
                // فنعرفه من عنوانه أيضاً حتى يُفرَد الاسم في سطر واحد في كل الشاشات
                var nameColumn = c.ColumnName == "name" || sheetColumn?.Title == "اسم التلميذ" || c.Caption == "اسم التلميذ";
                var nameWidth = nameColumn ? SheetNameWidth(table, c.ColumnName) : 0;
                colIndex++;
                var column = new DataGridTextColumn
                {
                    // الفرز بالترتيب المحفوظ فقط (زر «طريقة الفرز والترتيب») — النقر على رأس العمود لا يغيّر الترتيب أبداً
                    CanUserSort = false,
                    Header = c.Caption, Binding = new Binding("[" + c.ColumnName + "]"),
                    ElementStyle = Ui.CellText(nameColumn || c.ColumnName == "notes" || c.ColumnName == "action"),
                    Width = fixedWidth > 0 ? new DataGridLength(fixedWidth)
                        : c.ColumnName == "seq" ? new DataGridLength(40)
                        : nameColumn && !table.Columns.Contains("committee") ? new DataGridLength(nameWidth)
                        : c.ColumnName == "action" || nameColumn ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto,
                    MinWidth = fixedWidth > 0 ? fixedWidth * 0.9 : c.ColumnName == "seq" ? 30 : nameColumn ? nameWidth : 76
                };
                if (nameColumn)
                {
                    // اسم التلميذ مفرود على سطر واحد دائماً (لا يلتف لسطرين)
                    var flat = new Style(typeof(TextBlock));
                    flat.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.NoWrap));
                    flat.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));
                    flat.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center));
                    flat.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(4, 2, 4, 2)));
                    column.ElementStyle = flat;
                }
                if (sheetColumn != null && sheetColumn.TinyValues)
                {
                    // النتيجة/التقدير/الإجراء: خط صغير جداً فما يكبّرش الصف ولا يلتف
                    var tiny = new Style(typeof(TextBlock));
                    tiny.Setters.Add(new Setter(TextBlock.FontSizeProperty, 9.5));
                    tiny.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.Bold));
                    tiny.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.NoWrap));
                    tiny.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, System.Windows.TextAlignment.Center));
                    tiny.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center));
                    column.ElementStyle = tiny;
                }
                if (table.Columns.Contains(c.ColumnName + Results.AlarmSuffix))
                {
                    // دائرة صغيرة حول درجة المادة التي رسب فيها التلميذ (تُطبَّق على صفوف السقوط فقط)
                    var style = new Style(typeof(DataGridCell));
                    var circle = new ControlTemplate(typeof(DataGridCell));
                    var border = new FrameworkElementFactory(typeof(Border));
                    border.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
                    border.SetResourceReference(Border.BorderBrushProperty, "Danger");
                    border.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
                    border.SetValue(Border.PaddingProperty, new Thickness(5, 0, 5, 0));
                    border.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
                    border.SetValue(FrameworkElement.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
                    var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
                    presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
                    presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
                    border.AppendChild(presenter);
                    circle.VisualTree = border;
                    var trigger = new DataTrigger { Binding = new Binding("[" + c.ColumnName + Results.AlarmSuffix + "]"), Value = "1" };
                    trigger.Setters.Add(new Setter(Control.TemplateProperty, circle));
                    trigger.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Danger")));
                    trigger.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
                    style.Triggers.Add(trigger);
                    column.CellStyle = style;
                }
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

        /// <summary>
        /// تصدير PDF آمن: يُولَّد الملف في مجلد مؤقت أولاً، ولو فشل تنسيق الصفحة يُعاد التوليد
        /// بمقاس أصغر (بدل أن يتوقف البرنامج). لا يُنشئ الملف النهائي إلا بعد نجاح التوليد،
        /// وأي خطأ يظهر برسالة عربية مفهومة مع تسجيله في السجل.
        /// </summary>
        private static void ExportPdf(string name, IDocument document)
        {
            var path = Ui.SavePath(name + ".pdf", "PDF|*.pdf");
            if (path == null) return;
            var temp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kontrol-" + Guid.NewGuid().ToString("N") + ".pdf");
            Exception failure = null;
            try
            {
                foreach (var scale in new[] { 1f, 0.85f, 0.7f, 0.55f })
                {
                    try
                    {
                        Pdf.SafetyScale = scale;
                        document.GeneratePdf(temp);
                        failure = null;
                        break;
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                        try { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); } catch { }
                    }
                }
            }
            finally
            {
                Pdf.SafetyScale = 1f;
            }
            if (failure != null)
            {
                Ui.WriteCrashLog("فشل توليد PDF: " + name, failure);
                Ui.Error("مقدرتش أطلع ملف («" + name + "»)." + Environment.NewLine + Environment.NewLine +
                         "كل البيانات سليمة ولم يتأثر أي شيء. جرّب تقليل عدد الأدراج في اللجنة أو أعد المحاولة، " +
                         "ولو استمرت المشكلة ابعتلي التفاصيل من ملف السجل." + Environment.NewLine + Environment.NewLine +
                         "التفاصيل: " + failure.Message);
                return;
            }
            try
            {
                System.IO.File.Copy(temp, path, true);
                Ui.Open(path);
            }
            catch (Exception ex)
            {
                Ui.WriteCrashLog("فشل حفظ ملف PDF: " + path, ex);
                Ui.Error("اتولد الملف لكن مقدرتش أحفظه في المكان المختار: " + ex.Message);
            }
            finally
            {
                try { if (System.IO.File.Exists(temp)) System.IO.File.Delete(temp); } catch { }
            }
        }


        private static void ExportExcel(DataTable table, string title, DataTable extraSheet = null)
        {
            var path = Ui.SavePath(title + ".xlsx", ExcelFilter);
            if (path == null) return;
            var sheets = new List<ExcelIO.ExportSheet> { new ExcelIO.ExportSheet { Name = "البيانات", Title = title, Table = table } };
            if (extraSheet != null)
                sheets.Add(new ExcelIO.ExportSheet { Name = "اللجان", Title = "لجان الصف — " + title, Table = extraSheet });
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
            var gradeDesks = _db.GradeCommittees(Grade);
            _loading = true;
            CommitteeCountBox.Text = (gradeDesks.Count > 0 ? gradeDesks.Count : 9).ToString();
            DesksBox.Text = (gradeDesks.Count > 0 ? gradeDesks[0] : 20).ToString();
            _loading = false;
            RenderCommitteeList();
            RenderCommitteeDetails();
        }

        private void OnCommitteeSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressCommitteeSelection) return;
            var index = CommitteeCombo.SelectedIndex;
            if (index < 0 || index >= _committeeNumbers.Count) return;
            var committee = _committeeNumbers[index];
            if (committee == _selectedCommittee) return;
            _selectedCommittee = committee;
            RenderCommitteeDetails();
        }

        private readonly List<int> _committeeNumbers = new List<int>();

        private void RenderCommitteeList()
        {
            var committees = CommitteeNumbers();
            var counts = _db.Students(Grade).Where(st => st.Committee > 0)
                .GroupBy(st => st.Committee).ToDictionary(grp => grp.Key, grp => grp.Count());
            _suppressCommitteeSelection = true;
            _committeeNumbers.Clear();
            CommitteeCombo.Items.Clear();
            if (committees.Count == 0)
            {
                CommitteeCombo.IsEnabled = false;
                _suppressCommitteeSelection = false;
                return;
            }
            CommitteeCombo.IsEnabled = true;
            foreach (var committee in committees)
            {
                _committeeNumbers.Add(committee);
                CommitteeCombo.Items.Add(CommitteeItemText(committee, counts.ContainsKey(committee) ? counts[committee] : 0));
            }
            var index = Math.Max(0, _committeeNumbers.IndexOf(_selectedCommittee));
            _selectedCommittee = _committeeNumbers[index];
            CommitteeCombo.SelectedIndex = index;
            _suppressCommitteeSelection = false;
        }

        private string CommitteeItemText(int committee, int studentsCount) => $"لجنة {committee} — {studentsCount} تلميذ";

        private void UpdateCommitteeListItem(int committee)
        {
            var index = _committeeNumbers.IndexOf(committee);
            if (index < 0 || index >= CommitteeCombo.Items.Count) return;
            var count = _db.Students(Grade).Count(st => st.Committee == committee);
            CommitteeCombo.Items[index] = CommitteeItemText(committee, count);
        }

        /// <summary>خانة أول رقم جلوس للصف المفتوح: تُقرأ من الإعدادات، ولو مش محددة تُملأ ببداية افتراضية وتُحفظ.</summary>
        /// <summary>ملخص أرقام الجلوس والأرقام السرية للصف المفتوح تحت أزرار التوزيع.</summary>
        private void LoadSeatInfo()
        {
            if (SeatInfoText == null) return;
            var start = _db.SeatStart(Grade);
            if (start < 1)
            {
                start = Grade * 1000 + 1;
                _db.SaveSeatStart(Grade, start);
            }
            var students = _db.Students(Grade);
            var seats = students.Where(s => s.SeatNumber > 0).Select(s => s.SeatNumber).ToList();
            var codes = students.Count(s => !string.IsNullOrWhiteSpace(s.Code));
            var range = seats.Count == 0 ? "لم تُوزَّع بعد" : $"من {seats.Min()} إلى {seats.Max()} ({seats.Count} تلميذ)";
            SeatInfoText.Text = $"{Grades.Name(Grade)}: أرقام الجلوس {range} — أرقام سرية: {codes} من {students.Count}";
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
                    Text = $"وزّع لجان {Grades.Name(Grade)} أولاً من زر «توزيع» فوق، بعدها تظهر كل لجنة هنا بطلابها.",
                    Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6)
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
                Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10)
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
            var headerStyle = new Style(typeof(DataGridColumnHeader), (Style)FindResource(typeof(DataGridColumnHeader)));
            headerStyle.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0.0));
            headerStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 5, 6, 5)));
            headerStyle.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, System.Windows.VerticalAlignment.Center));
            var grid = new DataGrid
            {
                IsReadOnly = true, MaxHeight = 460, BorderThickness = new Thickness(0),
                ColumnHeaderHeight = 34, ColumnHeaderStyle = headerStyle
            };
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
        /// <summary>
        /// شاشة الإعدادات مرتبة في مجموعات (بيانات المدرسة / فريق الكنترول / الأسماء / الدرجات والدور الثاني / المواد)
        /// على شبكة تمتد بعرض الشاشة كله: قيم متجاورة بلا تشتت ولا سكرول طويل، وأزرار الحفظ في أول الشاشة.
        /// </summary>
        private void BuildSettings()
        {
            SettingsPanel.Children.Clear();
            var school = _db.School;
            var root = new StackPanel();
            SettingsPanel.Children.Add(root);

            UniformGrid Fields(int columns) => new UniformGrid { Columns = columns };
            TextBox Field(UniformGrid grid, string label, string value)
            {
                var holder = new StackPanel { Margin = new Thickness(4) };
                holder.Children.Add(new TextBlock { Text = label, Margin = new Thickness(4, 0, 4, 0), FontSize = 12, Foreground = Ui.Res("Muted") });
                var box = new TextBox { Text = value };
                holder.Children.Add(box);
                grid.Children.Add(holder);
                return box;
            }
            TextBox ListField(UniformGrid grid, string label, string value)
            {
                var holder = new StackPanel { Margin = new Thickness(4) };
                holder.Children.Add(new TextBlock { Text = label, Margin = new Thickness(4, 0, 4, 0), FontSize = 12, Foreground = Ui.Res("Muted") });
                var box = new TextBox
                {
                    Text = value, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 72,
                    VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto
                };
                holder.Children.Add(box);
                grid.Children.Add(holder);
                return box;
            }
            Border Card(string title, UIElement body)
            {
                var stack = new StackPanel();
                stack.Children.Add(new TextBlock
                {
                    Text = title, FontSize = 15, FontWeight = FontWeights.Bold,
                    Margin = new Thickness(4, 0, 4, 8), Foreground = Ui.Res("Primary")
                });
                stack.Children.Add(body);
                return new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(6), Padding = new Thickness(12), Child = stack };
            }
            void Pair(UIElement left, UIElement right)
            {
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(left, 0);
                Grid.SetColumn(right, 1);
                grid.Children.Add(left);
                grid.Children.Add(right);
                root.Children.Add(grid);
            }

            // شريط الأوامر في الأعلى: الحفظ والثيم وكلمة السر في متناول اليد بلا سكرول
            var buttons = new WrapPanel { Margin = new Thickness(2, 0, 2, 4) };
            root.Children.Add(buttons);

            // ١) بيانات المدرسة و٢) فريق الكنترول
            var schoolGrid = Fields(2);
            var governorate = Field(schoolGrid, "المحافظة", school.Governorate);
            var administration = Field(schoolGrid, "الإدارة التعليمية", school.Administration);
            var directorate = Field(schoolGrid, "مديرية التربية والتعليم", school.Directorate);
            var name = Field(schoolGrid, "اسم المدرسة", school.School);
            var year = Field(schoolGrid, "العام الدراسي", school.Year);
            var manager = Field(schoolGrid, "مدير المدرسة", school.Manager);
            var teamGrid = Fields(2);
            var head = Field(teamGrid, "رئيس الكنترول", school.ControlHead);
            var computer = Field(teamGrid, "مسئول الحاسب الآلي", school.ComputerTeacher);
            var committeesHead = Field(teamGrid, "رئيس اللجان", school.CommitteesHead);
            var security = Field(teamGrid, "مسئول الأمن", school.SecurityOfficer);
            var nightGuard = Field(teamGrid, "النوبتجي", school.NightGuard);
            Pair(Card("بيانات المدرسة", schoolGrid), Card("فريق الكنترول", teamGrid));

            // ٣) القوائم متعددة الأسماء: ثلاثة أعمدة على عرض الشاشة بدل سطر لكل قائمة
            var listsGrid = Fields(3);
            var controlMembers = ListField(listsGrid, "أعضاء لجنة الكنترول (كل اسم في سطر)", school.ControlMembers);
            var observers = ListField(listsGrid, "أسماء المعلمين (كل اسم في سطر) — تُستخدم في سجلات الكنترول", school.Observers);
            var floorSupervisors = ListField(listsGrid, "مراقبو الأدوار (كل اسم في سطر)", school.FloorSupervisors);
            root.Children.Add(Card("الأسماء والقوائم", listsGrid));

            // ٤) الدرجات والدور الثاني
            var marksGrid = Fields(2);
            var opt1 = Field(marksGrid, "المادة الاختيارية الأولى (فارغ = لا توجد)", school.Optional1Name);
            var opt2 = Field(marksGrid, "المادة الاختيارية الثانية (فارغ = لا توجد)", school.Optional2Name);
            var location = Field(marksGrid, "مقر اللجنة", school.CommitteeLocation);
            var srSeat = Field(marksGrid, "أول رقم جلوس للدور الثاني (فارغ = 1)", school.SecondRoundSeatStart == 0 ? "" : school.SecondRoundSeatStart.ToString());
            var srDate = Field(marksGrid, "تاريخ بداية الدور الثاني (مثال: 2026-09-01)", school.SecondRoundDate.ToString("yyyy-MM-dd"));
            var marksCard = Card("الدرجات والدور الثاني", marksGrid);

            // ٥) إعدادات المواد: شبكة مدمجة من صفّين بدل عمود واحد طويل (النهاية العظمى لكل مادة لكل الصفوف)
            var subjBody = new StackPanel();
            subjBody.Children.Add(new TextBlock
            {
                Text = "النهاية العظمى لكل مادة (على كامل البرنامج — تُطبق على كل الصفوف)",
                FontSize = 12, Margin = new Thickness(4, 0, 4, 6), Foreground = Ui.Res("Muted")
            });
            var subjGrid = Fields(2);
            var cfg0 = _db.SubjectConfigs(Grade).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
            var rowsCfg = new List<(SubjectConfig Cfg, TextBox Max)>();
            var allSubjects = Enumerable.Range(1, 6)
                .SelectMany(g => Grades.SubjectsFor(g, school, null))
                .GroupBy(x => x.Key).Select(g => g.First()).ToList();
            foreach (var subject in allSubjects)
            {
                cfg0.TryGetValue(subject.Key, out var c0);
                var row = new DockPanel { Margin = new Thickness(4, 2, 4, 2) };
                var maxBox = new TextBox
                {
                    Text = (c0?.MaxTotal ?? 100m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
                    Width = 58, FontSize = 12, VerticalAlignment = System.Windows.VerticalAlignment.Center
                };
                DockPanel.SetDock(maxBox, Dock.Left);
                row.Children.Add(maxBox);
                row.Children.Add(new TextBlock
                {
                    Text = subject.Name, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                subjGrid.Children.Add(row);
                rowsCfg.Add((new SubjectConfig { Key = subject.Key }, maxBox));
            }
            subjBody.Children.Add(subjGrid);
            subjBody.Children.Add(Ui.Button("حفظ إعدادات المواد", () =>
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
            Pair(marksCard, Card("إعدادات المواد", subjBody));

            buttons.Children.Add(Ui.Button("حفظ بيانات المدرسة", () =>
            {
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
                    Optional1Name = opt1.Text.Trim(), Optional2Name = opt2.Text.Trim(), CommitteeLocation = location.Text.Trim(),
                    SecondRoundSeatStart = srSeatText == "" ? 0 : int.Parse(srSeatText), SecondRoundDate = srDateValue
                };
                Notify("تم حفظ بيانات المدرسة");
                SchoolName.Text = "مدرسة " + name.Text + " • " + year.Text;
            }, "PrimaryButton"));
            buttons.Children.Add(Ui.Button(Theme.Current == Theme.Night ? "☀ الثيم المريح (نهاري)" : "🌙 الثيم الليلي", () =>
            {
                Theme.Apply(Theme.Current == Theme.Night ? Theme.Comfort : Theme.Night);
                BuildSettings();
                Notify(Theme.Current == Theme.Night ? "تم تفعيل الثيم الليلي" : "تم تفعيل الثيم المريح");
            }));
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
