using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kontrol.Core;

namespace Kontrol.App
{
    /// <summary>
    /// شاشة إعدادات اللجان وتوزيعها لصف واحد: الصف المفتوح مستقل تماماً — له عدد لجانه وأدراجه
    /// وأول رقم جلوس خاص به، ومعاينة فورية توضّح هل الأدراج تكفي قبل التنفيذ.
    /// </summary>
    public sealed class CommitteesWindow : Window
    {
        private readonly Database _db;
        private readonly Action _onChanged;
        private readonly ComboBox _gradeBox = new ComboBox { Width = 150 };
        private readonly TextBox _committeesCount = new TextBox { Width = 70, Text = "9" };
        private readonly TextBox _desksDefault = new TextBox { Width = 80, Text = "20" };
        private readonly TextBox _seatStart = new TextBox { Width = 90 };
        private readonly WrapPanel _desksPanel = new WrapPanel();
        private readonly List<TextBox> _deskBoxes = new List<TextBox>();
        private readonly StackPanel _planPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        private bool _refreshing;
        private int _grade;

        public CommitteesWindow(Database db, Action onChanged, int grade = 1)
        {
            _db = db;
            _onChanged = onChanged;
            _grade = grade < 1 ? 1 : grade > 6 ? 6 : grade;
            Title = "إعدادات اللجان وتوزيعها";
            Width = 760;
            Height = 720;
            FlowDirection = FlowDirection.RightToLeft;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Style = (Style)Application.Current.FindResource("AppWindow");

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock { Text = "إعدادات اللجان وتوزيعها", FontSize = 16, FontWeight = FontWeights.Bold });
            root.Children.Add(new TextBlock
            {
                Text = "كل صف مستقل تماماً: له لجانه وأدراجه وأول رقم جلوس خاص به، ولا علاقة بين لجنة 1 في الصف الأول ولجنة 1 في أي صف آخر. اختر الصف، اضبط عدد لجانه وأدراجها ورقم بداية الجلوس، ثم «تنفيذ التوزيع».",
                Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });

            root.Children.Add(SectionTitle("الصف"));
            var gradeRow = new WrapPanel();
            for (var g = 1; g <= 6; g++) _gradeBox.Items.Add(Grades.Name(g));
            _gradeBox.SelectedIndex = _grade - 1;
            _gradeBox.SelectionChanged += (s, e) => SwitchGrade(_gradeBox.SelectedIndex + 1);
            gradeRow.Children.Add(Labeled("الصف المفتوح", _gradeBox));
            root.Children.Add(gradeRow);

            root.Children.Add(SectionTitle("اللجان والأدراج"));
            var committeesRow = new WrapPanel();
            committeesRow.Children.Add(Labeled("عدد اللجان", _committeesCount));
            committeesRow.Children.Add(Labeled("عدد الأدراج (افتراضي لكل لجنة)", _desksDefault));
            var createButton = Button("إنشاء اللجان", null);
            createButton.Click += (s, e) =>
            {
                if (!int.TryParse(Mark.NormalizeDigits(_committeesCount.Text), out var count) || count < 1 || count > 60)
                { Ui.Error("أدخل عدد اللجان (1–60)"); return; }
                RebuildDesks();
                RefreshPlan();
            };
            createButton.VerticalAlignment = VerticalAlignment.Bottom;
            committeesRow.Children.Add(createButton);
            var applyAllButton = Button("تعميم العدد على كل اللجان", null);
            applyAllButton.Click += (s, e) =>
            {
                if (!int.TryParse(Mark.NormalizeDigits(_desksDefault.Text), out var def) || def < 1)
                { Ui.Error("أدخل عدد الأدراج الافتراضي الصحيح أولاً"); return; }
                if (_deskBoxes.Count == 0) RebuildDesks();
                foreach (var box in _deskBoxes) box.Text = def.ToString();
                RefreshPlan();
            };
            applyAllButton.VerticalAlignment = VerticalAlignment.Bottom;
            committeesRow.Children.Add(applyAllButton);
            root.Children.Add(committeesRow);
            _desksPanel.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(_desksPanel);

            root.Children.Add(SectionTitle("أرقام الجلوس"));
            var seatRow = new WrapPanel();
            seatRow.Children.Add(Labeled("أول رقم جلوس لهذا الصف", _seatStart));
            root.Children.Add(seatRow);
            root.Children.Add(new TextBlock
            {
                Text = "التلاميذ يُملَؤون لجنة لجنة: لجنة 1 لآخر مقعد فيها ثم لجنة 2، وآخر لجنة هي الناقصة. وأرقام الجلوس تكمل بالتسلسل من هذا الرقم بترتيب اللجان.",
                Foreground = (Brush)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });

            root.Children.Add(SectionTitle("هل الأدراج تكفي؟ (حساب قبل التنفيذ)"));
            root.Children.Add(_planPanel);

            var buttonsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var executeButton = Button("تنفيذ توزيع هذا الصف", "AccentButton");
            executeButton.Click += (s, e) => Execute();
            buttonsRow.Children.Add(executeButton);
            var clearButton = Button("مسح توزيع هذا الصف", "DangerButton");
            clearButton.Click += (s, e) => Clear();
            buttonsRow.Children.Add(clearButton);
            var closeButton = Button("إغلاق", null);
            closeButton.Click += (s, e) => Close();
            buttonsRow.Children.Add(closeButton);
            root.Children.Add(buttonsRow);

            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            _committeesCount.TextChanged += (s, e) => RefreshPlan();
            _desksDefault.TextChanged += (s, e) => RefreshPlan();
            _seatStart.TextChanged += (s, e) => RefreshPlan();
            LoadGrade(_grade);
        }

        private static TextBlock SectionTitle(string text) =>
            new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 16, 0, 6) };

        private static StackPanel Labeled(string label, Control control)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            stack.Children.Add(new TextBlock { Text = label, FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
            stack.Children.Add(control);
            return stack;
        }

        private static Button Button(string content, string styleKey)
        {
            var button = new Button { Content = content, Margin = new Thickness(0, 0, 8, 0) };
            if (styleKey != null) button.Style = (Style)Application.Current.FindResource(styleKey);
            return button;
        }

        private void SwitchGrade(int grade)
        {
            if (grade < 1 || grade > 6 || grade == _grade) return;
            _grade = grade;
            LoadGrade(grade);
        }

        /// <summary>تحميل إعدادات الصف المحدد فقط (لجانه وأدراجه وبداية أرقامه).</summary>
        private void LoadGrade(int grade)
        {
            _refreshing = true;
            var desks = _db.GradeCommittees(grade);
            _committeesCount.Text = (desks.Count > 0 ? desks.Count : 9).ToString();
            _desksDefault.Text = (desks.Count > 0 ? desks[0] : 20).ToString();
            var start = _db.SeatStart(grade);
            _seatStart.Text = (start > 0 ? start : grade * 1000 + 1).ToString();
            _refreshing = false;
            RebuildDesks(desks);
            RefreshPlan();
        }

        private List<int> CurrentDeskValues()
        {
            var values = new List<int>();
            foreach (var box in _deskBoxes)
                values.Add(int.TryParse(Mark.NormalizeDigits(box.Text), out var n) ? n : 0);
            return values;
        }

        private int CurrentSeatStart() =>
            int.TryParse(Mark.NormalizeDigits(_seatStart.Text), out var n) ? n : 0;

        private void RebuildDesks(IList<int> existing = null)
        {
            if (!int.TryParse(Mark.NormalizeDigits(_committeesCount.Text), out var count) || count < 1 || count > 60)
                count = _deskBoxes.Count > 0 ? _deskBoxes.Count : 9;
            var def = int.TryParse(Mark.NormalizeDigits(_desksDefault.Text), out var d) && d > 0 ? d : 20;
            var previous = existing ?? CurrentDeskValues();
            _desksPanel.Children.Clear();
            _deskBoxes.Clear();
            for (var i = 1; i <= count; i++)
            {
                var box = new TextBox
                {
                    Width = 64,
                    Text = (i - 1 < previous.Count && previous[i - 1] > 0 ? previous[i - 1] : def).ToString()
                };
                box.TextChanged += (s, e) => RefreshPlan();
                _deskBoxes.Add(box);
                var chip = new StackPanel { Margin = new Thickness(0, 0, 10, 6) };
                chip.Children.Add(new TextBlock { Text = $"لجنة {i}", FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
                chip.Children.Add(box);
                _desksPanel.Children.Add(chip);
            }
        }

        /// <summary>حساب توزيع هذا الصف وعرض النتيجة قبل التنفيذ: هل الأدراج تكفي؟</summary>
        private void RefreshPlan()
        {
            if (_refreshing || _planPanel == null) return;
            _refreshing = true;
            try
            {
                _planPanel.Children.Clear();
                var desks = CurrentDeskValues();
                if (desks.Count == 0 || desks.Any(d => d < 1))
                {
                    _planPanel.Children.Add(Line("اكتب عدد الأدراج لكل لجنة (رقم موجب) لعرض الحساب.", Brushes.DarkOrange));
                    return;
                }
                var start = CurrentSeatStart();
                var plan = _db.PlanSeating(_grade, start, desks);
                var detail = string.Join("، ", plan.PerCommittee.Select((count, i) => $"لجنة {i + 1}: {count}"));
                var head = $"{Grades.Name(_grade)}: {plan.Students} تلميذ على {plan.Committees} لجنة (تعبئة لجنة لجنة) — " +
                           $"السعة {plan.Capacity} مقعد";
                _planPanel.Children.Add(Line((plan.Fits ? "✔ " : "✖ ") + head, plan.Fits ? Brushes.SeaGreen : Brushes.OrangeRed));
                _planPanel.Children.Add(Line("     " + detail, (Brush)FindResource("Muted")));
                foreach (var problem in plan.Problems)
                    _planPanel.Children.Add(Line("     • " + problem, Brushes.OrangeRed));
                if (plan.Fits)
                    _planPanel.Children.Add(Line($"     أرقام الجلوس: {plan.SeatFrom} – {plan.SeatTo}", (Brush)FindResource("Muted")));
                _planPanel.Children.Add(Line(plan.Fits
                    ? "النتيجة: السعة تكفي — اضغط «تنفيذ توزيع هذا الصف»."
                    : "النتيجة: السعة لا تكفي — زوّد الأدراج أو اللجان.", plan.Fits ? Brushes.SeaGreen : Brushes.OrangeRed));
            }
            catch (Exception ex)
            {
                _planPanel.Children.Add(Line("تعذر الحساب: " + ex.Message, Brushes.OrangeRed));
            }
            finally { _refreshing = false; }
        }

        private TextBlock Line(string text, Brush brush) => new TextBlock
        {
            Text = text, Foreground = brush, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1)
        };

        private void Execute()
        {
            var desks = CurrentDeskValues();
            if (desks.Count == 0 || desks.Any(d => d < 1))
            { Ui.Error("أدخل عدد أدراج صحيحاً لكل لجنة"); return; }
            var start = CurrentSeatStart();
            if (start < 1) { Ui.Error("اكتب أول رقم جلوس لهذا الصف (أكبر من صفر)"); return; }

            var plan = _db.PlanSeating(_grade, start, desks);
            if (!plan.Fits)
            {
                Ui.Error($"توزيع {Grades.Name(_grade)} غير ممكن بالأعداد الحالية:" + Environment.NewLine +
                         string.Join(Environment.NewLine, plan.Problems));
                return;
            }
            if (!Ui.Confirm($"سيُوزَّع {Grades.Name(_grade)}: {plan.Students} تلميذ على {plan.Committees} لجنة بالترتيب (" +
                            string.Join("، ", plan.PerCommittee.Select((count, i) => $"لجنة {i + 1}: {count}")) + ")، " +
                            $"وأرقام الجلوس من {plan.SeatFrom} إلى {plan.SeatTo}." + Environment.NewLine +
                            "لجان باقي الصفوف لن تتأثر. متابعة؟")) return;
            try
            {
                _db.SaveGradeCommittees(_grade, desks);
                _db.SaveSeatStart(_grade, start);
                var applied = _db.AssignCommittees(_grade, start, desks);
                _onChanged?.Invoke();
                Ui.Info($"تم توزيع {Grades.Name(_grade)}: {applied.Committees} لجنة من {applied.SeatFrom} إلى {applied.SeatTo}");
                Close();
            }
            catch (Exception ex) { Ui.Error(ex.Message); }
        }

        private void Clear()
        {
            if (!Ui.Confirm($"سيتم مسح توزيع لجان {Grades.Name(_grade)} وأرقام جلوسه وملاحظيه نهائياً. متابعة؟")) return;
            _db.ClearSeatDistribution(_grade);
            _onChanged?.Invoke();
            LoadGrade(_grade);
            Ui.Info($"تم مسح توزيع {Grades.Name(_grade)}");
        }
    }
}
