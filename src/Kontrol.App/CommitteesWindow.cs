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
    /// شاشة إعدادات اللجان وتوزيعها: عدد جلسات الامتحان وجلسة كل صف، وعدد اللجان وأدراج كل لجنة،
    /// وأول رقم جلوس لكل صف، مع معاينة فورية توضّح هل الأدراج تكفي قبل التنفيذ.
    /// </summary>
    public sealed class CommitteesWindow : Window
    {
        private static readonly string[] SessionWords = SeatingMath.SessionWords;

        private static int ClampSession(int v) => v < 1 ? 1 : v > 6 ? 6 : v;

        private readonly Database _db;
        private readonly Action _onChanged;
        private readonly TextBox _committeesCount = new TextBox { Width = 70, Text = "9" };
        private readonly TextBox _desksDefault = new TextBox { Width = 80, Text = "20" };
        private readonly WrapPanel _desksPanel = new WrapPanel();
        private readonly List<TextBox> _deskBoxes = new List<TextBox>();
        private readonly ComboBox _sessionsCount = new ComboBox { Width = 170 };
        private readonly WrapPanel _gradesPanel = new WrapPanel();
        private readonly List<ComboBox> _gradeBoxes = new List<ComboBox>();
        private readonly WrapPanel _seatPanel = new WrapPanel();
        private readonly List<TextBox> _seatBoxes = new List<TextBox>();
        private readonly StackPanel _planPanel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        private int[] _gradeSessions = Enumerable.Repeat(1, 6).ToArray();
        private int _sessions = 1;
        private bool _refreshing;

        public CommitteesWindow(Database db, Action onChanged)
        {
            _db = db;
            _onChanged = onChanged;
            Title = "إعدادات اللجان وتوزيعها";
            Width = 760;
            Height = 740;
            FlowDirection = FlowDirection.RightToLeft;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Style = (Style)Application.Current.FindResource("AppWindow");

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock { Text = "إعدادات اللجان وتوزيعها", FontSize = 16, FontWeight = FontWeights.Bold });
            root.Children.Add(new TextBlock
            {
                Text = "كل جلسة تُوزَّع على نفس اللجان (لجنة 1…9 تُستخدم في كل الجلسات)، والصفّان الممتحنان في الجلسة نفسها مختلطان في كل لجنة: الدرج الواحد يجلس عليه تلميذ من كل صف. وأرقام الجلوس لكل صف تبدأ من الرقم الذي تكتبه أنت.",
                Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });

            root.Children.Add(SectionTitle("جلسات الامتحان"));
            var sessionsRow = new StackPanel { Orientation = Orientation.Horizontal };
            sessionsRow.Children.Add(new TextBlock { Text = "عدد جلسات الامتحان:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            for (var i = 1; i <= 6; i++) _sessionsCount.Items.Add(i == 1 ? "جلسة واحدة" : $"{i} جلسات");
            _sessionsCount.SelectionChanged += (s, e) => RebuildGradesPanel();
            sessionsRow.Children.Add(_sessionsCount);
            root.Children.Add(sessionsRow);
            _gradesPanel.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(_gradesPanel);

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

            root.Children.Add(SectionTitle("أول رقم جلوس لكل صف"));
            _seatPanel.Margin = new Thickness(0, 0, 0, 0);
            root.Children.Add(_seatPanel);
            root.Children.Add(new TextBlock
            {
                Text = "أرقام جلوس الصف تكمل بالتسلسل من البداية اللي تكتبها (مثال: الأول 1001 وطلابه 160 ← ينتهي عند 1160). لازم بدايات الصفوف ماتتقاطعش.",
                Foreground = (Brush)FindResource("Muted"), FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
            });

            root.Children.Add(SectionTitle("هل الأدراج تكفي؟ (حساب قبل التنفيذ)"));
            root.Children.Add(_planPanel);

            var buttonsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var executeButton = Button("تنفيذ التوزيع", "AccentButton");
            executeButton.Click += (s, e) => Execute();
            buttonsRow.Children.Add(executeButton);
            var clearButton = Button("مسح التوزيع والبيانات", "DangerButton");
            clearButton.Click += (s, e) => Clear();
            buttonsRow.Children.Add(clearButton);
            var closeButton = Button("إغلاق", null);
            closeButton.Click += (s, e) => Close();
            buttonsRow.Children.Add(closeButton);
            root.Children.Add(buttonsRow);

            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

            LoadSettings();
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

        private void LoadSettings()
        {
            _sessions = _db.ExamSessions();
            _gradeSessions = _db.GradeSessions();
            _sessionsCount.SelectedIndex = _sessions - 1;
            RebuildGradesPanel();
            var desks = _db.CommitteesDesks();
            _committeesCount.Text = (desks.Count > 0 ? desks.Count : 9).ToString();
            _desksDefault.Text = (desks.Count > 0 ? desks[0] : 20).ToString();
            RebuildDesks(desks);
            RebuildSeatStarts(_db.SeatStarts());
            _committeesCount.TextChanged += (s, e) => RefreshPlan();
            _desksDefault.TextChanged += (s, e) => RefreshPlan();
            RefreshPlan();
        }

        private int[] CurrentGradeSessions()
        {
            if (_gradeBoxes.Count != 6) return _gradeSessions;
            return _gradeBoxes.Select(b => ClampSession(b.SelectedIndex + 1)).ToArray();
        }

        private void RebuildGradesPanel()
        {
            var current = CurrentGradeSessions();
            _sessions = ClampSession(_sessionsCount.SelectedIndex + 1);
            _gradesPanel.Children.Clear();
            _gradeBoxes.Clear();
            for (var g = 1; g <= 6; g++)
            {
                var box = new ComboBox { Width = 140 };
                for (var s = 1; s <= _sessions; s++) box.Items.Add(SessionWords[s - 1]);
                box.SelectedIndex = Math.Min(Math.Max(current[g - 1], 1), _sessions) - 1;
                box.SelectionChanged += (s, e) => RefreshPlan();
                _gradeBoxes.Add(box);
                var chip = new StackPanel { Margin = new Thickness(0, 0, 12, 6) };
                chip.Children.Add(new TextBlock { Text = Grades.Name(g), FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
                chip.Children.Add(box);
                _gradesPanel.Children.Add(chip);
            }
            RefreshPlan();
        }

        private void RebuildSeatStarts(IList<int> existing)
        {
            _seatPanel.Children.Clear();
            _seatBoxes.Clear();
            for (var g = 1; g <= 6; g++)
            {
                var fallback = 1000 * g + 1;
                var value = existing != null && g - 1 < existing.Count && existing[g - 1] > 0 ? existing[g - 1] : fallback;
                var box = new TextBox { Width = 80, Text = value.ToString() };
                box.TextChanged += (s, e) => RefreshPlan();
                _seatBoxes.Add(box);
                var chip = new StackPanel { Margin = new Thickness(0, 0, 10, 6) };
                chip.Children.Add(new TextBlock { Text = Grades.Name(g), FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
                chip.Children.Add(box);
                _seatPanel.Children.Add(chip);
            }
        }

        private List<int> CurrentDeskValues()
        {
            var values = new List<int>();
            foreach (var box in _deskBoxes)
                values.Add(int.TryParse(Mark.NormalizeDigits(box.Text), out var n) ? n : 0);
            return values;
        }

        private List<int> CurrentSeatStarts()
        {
            var values = new List<int>();
            foreach (var box in _seatBoxes)
                values.Add(int.TryParse(Mark.NormalizeDigits(box.Text), out var n) ? n : 0);
            return values;
        }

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

        /// <summary>حساب التوزيع وعرض النتيجة قبل التنفيذ: هل الأدراج تكفي؟</summary>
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
                var plan = _db.PlanSeating(desks, CurrentGradeSessions(), CurrentSeatStarts());
                foreach (var session in plan.Sessions)
                {
                    var ok = session.Problems.Count == 0;
                    var head = $"{SeatingMath.SessionWord(session.Session)} — {session.GradesText}: {session.Students} تلميذ على {plan.Committees} لجنة " +
                               $"= {string.Join("، ", session.PerCommittee.Distinct().OrderByDescending(n => n).Select(n => n.ToString()))} لكل لجنة، " +
                               $"محتاجة {session.NeededDesks} درج في اللجنة (المتاح {session.ShortestCommittee})";
                    _planPanel.Children.Add(Line((ok ? "✔ " : "✖ ") + head, ok ? Brushes.SeaGreen : Brushes.OrangeRed));
                    foreach (var problem in session.Problems)
                        _planPanel.Children.Add(Line("     • " + problem, Brushes.OrangeRed));
                }
                var sessionProblems = plan.Sessions.Sum(x => x.Problems.Count);
                var blocking = plan.Problems.Take(Math.Max(0, plan.Problems.Count - sessionProblems));
                foreach (var problem in blocking)
                    _planPanel.Children.Add(Line("✖ " + problem, Brushes.OrangeRed));
                _planPanel.Children.Add(Line(plan.Fits
                    ? "النتيجة: الأدراج تكفي — اضغط «تنفيذ التوزيع»."
                    : "النتيجة: الأدراج لا تكفي — زوّد الأدراج أو اللجان قبل التنفيذ.", plan.Fits ? Brushes.SeaGreen : Brushes.OrangeRed));
            }
            catch (Exception ex)
            {
                _planPanel.Children.Add(Line("تعذر الحساب: " + ex.Message, Brushes.OrangeRed));
            }
            finally { _refreshing = false; }
        }

        private static TextBlock Line(string text, Brush brush) => new TextBlock
        {
            Text = text, Foreground = brush, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1)
        };

        private void Execute()
        {
            var desks = CurrentDeskValues();
            if (desks.Count == 0 || desks.Any(d => d < 1))
            { Ui.Error("أدخل عدد أدراج صحيحاً لكل لجنة"); return; }
            var starts = CurrentSeatStarts();
            if (starts.Count != 6 || starts.Any(s => s < 1))
            { Ui.Error("اكتب أول رقم جلوس لكل صف (أكبر من صفر)"); return; }
            var gradeSessions = CurrentGradeSessions();
            var sessions = ClampSession(_sessionsCount.SelectedIndex + 1);

            var plan = _db.PlanSeating(desks, gradeSessions, starts);
            if (!plan.Fits)
            {
                Ui.Error("التوزيع غير ممكن بالأعداد الحالية:" + Environment.NewLine + string.Join(Environment.NewLine, plan.Problems));
                return;
            }
            var summary = string.Join(Environment.NewLine, plan.Sessions.Select(s =>
                $"{SeatingMath.SessionWord(s.Session)} — {s.GradesText}: {s.Students} تلميذ على {plan.Committees} لجنة ({s.NeededDesks} درج لكل لجنة)"));
            if (!Ui.Confirm("سيُعاد توزيع اللجان وأرقام الجلوس:" + Environment.NewLine + summary + Environment.NewLine +
                             "اللجان نفسها تُستخدم في كل الجلسات. متابعة؟")) return;
            try
            {
                _db.SaveExamSessions(sessions);
                _db.SaveGradeSessions(gradeSessions);
                _db.SaveCommitteesDesks(desks);
                _db.SaveSeatStarts(starts);
                var applied = _db.AssignCommittees(starts, desks, gradeSessions);
                _onChanged?.Invoke();
                Ui.Info("تم التوزيع: " + string.Join("، ", applied.Sessions.Select(s =>
                    SeatingMath.SessionWord(s.Session) + " " + s.GradesText + " على " + applied.Committees + " لجنة")));
                Close();
            }
            catch (Exception ex) { Ui.Error(ex.Message); }
        }

        private void Clear()
        {
            if (!Ui.Confirm("سيتم مسح توزيع اللجان والأدراج وأرقام الجلوس وعدد أدراج اللجان وجلسات الصفوف وبدايات أرقام الجلوس نهائياً. متابعة؟")) return;
            _db.ClearSeatDistribution();
            _onChanged?.Invoke();
            _sessions = 1;
            _gradeSessions = Enumerable.Repeat(1, 6).ToArray();
            _sessionsCount.SelectedIndex = 0;
            RebuildGradesPanel();
            _committeesCount.Text = "9";
            _desksDefault.Text = "20";
            RebuildDesks(new List<int>());
            RebuildSeatStarts(new List<int>());
            RefreshPlan();
            Ui.Info("تم مسح التوزيع وبيانات اللجان والجلسات");
        }
    }
}
