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
    /// شاشة إعدادات اللجان وتوزيعها: عدد جلسات الامتحان وجلسة كل صف، وعدد اللجان وأدراج كل لجنة
    /// (مع تعميم عدد واحد على الكل)، وأول رقم جلوس، ثم تنفيذ التوزيع أو مسحه كاملاً.
    /// </summary>
    public sealed class CommitteesWindow : Window
    {
        private static readonly string[] SessionWords =
            { "الجلسة الأولى", "الجلسة الثانية", "الجلسة الثالثة", "الجلسة الرابعة", "الجلسة الخامسة", "الجلسة السادسة" };

        private static int ClampSession(int v) => v < 1 ? 1 : v > 6 ? 6 : v;

        private readonly Database _db;
        private readonly Action _onChanged;
        private readonly TextBox _seatStart = new TextBox { Width = 90, Text = "1001" };
        private readonly TextBox _committeesCount = new TextBox { Width = 70, Text = "4" };
        private readonly TextBox _desksDefault = new TextBox { Width = 80, Text = "20" };
        private readonly WrapPanel _desksPanel = new WrapPanel();
        private readonly List<TextBox> _deskBoxes = new List<TextBox>();
        private readonly ComboBox _sessionsCount = new ComboBox { Width = 170 };
        private readonly WrapPanel _gradesPanel = new WrapPanel();
        private readonly List<ComboBox> _gradeBoxes = new List<ComboBox>();
        private int[] _gradeSessions = Enumerable.Repeat(1, 6).ToArray();
        private int _sessions = 1;

        public CommitteesWindow(Database db, Action onChanged)
        {
            _db = db;
            _onChanged = onChanged;
            Title = "إعدادات اللجان وتوزيعها";
            Width = 720;
            Height = 660;
            FlowDirection = FlowDirection.RightToLeft;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Style = (Style)Application.Current.FindResource("AppWindow");

            var root = new StackPanel { Margin = new Thickness(16) };
            root.Children.Add(new TextBlock { Text = "إعدادات اللجان وتوزيعها", FontSize = 16, FontWeight = FontWeights.Bold });
            root.Children.Add(new TextBlock
            {
                Text = "حدّد عدد جلسات الامتحان وجلسة كل صف (الصفان في الجلسة نفسها يجلسان معاً في اللجنة — جدولان جنباً إلى جنب، والدرج الواحد لتلميذين من الصفين)، ثم عدد اللجان وأدراج كل لجنة، ثم «تنفيذ التوزيع».",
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
            };
            applyAllButton.VerticalAlignment = VerticalAlignment.Bottom;
            committeesRow.Children.Add(applyAllButton);
            root.Children.Add(committeesRow);
            _desksPanel.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(_desksPanel);

            var seatRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            seatRow.Children.Add(new TextBlock { Text = "أول رقم جلوس:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            seatRow.Children.Add(_seatStart);
            root.Children.Add(seatRow);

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
            _committeesCount.Text = (desks.Count > 0 ? desks.Count : 4).ToString();
            _desksDefault.Text = (desks.Count > 0 ? desks[0] : 20).ToString();
            RebuildDesks(desks);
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
                _gradeBoxes.Add(box);
                var chip = new StackPanel { Margin = new Thickness(0, 0, 12, 6) };
                chip.Children.Add(new TextBlock { Text = Grades.Name(g), FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
                chip.Children.Add(box);
                _gradesPanel.Children.Add(chip);
            }
        }

        private List<int> CurrentDeskValues()
        {
            var values = new List<int>();
            foreach (var box in _deskBoxes)
                values.Add(int.TryParse(Mark.NormalizeDigits(box.Text), out var n) ? n : 0);
            return values;
        }

        private void RebuildDesks(IList<int> existing = null)
        {
            if (!int.TryParse(Mark.NormalizeDigits(_committeesCount.Text), out var count) || count < 1 || count > 60)
                count = _deskBoxes.Count > 0 ? _deskBoxes.Count : 4;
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
                _deskBoxes.Add(box);
                var chip = new StackPanel { Margin = new Thickness(0, 0, 10, 6) };
                chip.Children.Add(new TextBlock { Text = $"لجنة {i}", FontSize = 12, Margin = new Thickness(4, 0, 0, 0) });
                chip.Children.Add(box);
                _desksPanel.Children.Add(chip);
            }
        }

        private void Execute()
        {
            if (!int.TryParse(Mark.NormalizeDigits(_seatStart.Text), out var start) || start < 1)
            { Ui.Error("أدخل أول رقم جلوس صحيحاً"); return; }
            if (!int.TryParse(Mark.NormalizeDigits(_committeesCount.Text), out var count) || count < 1 || count > 60)
            { Ui.Error("أدخل عدد اللجان (1–60)"); return; }
            if (_deskBoxes.Count != count) RebuildDesks();
            var desks = new List<int>();
            for (var i = 0; i < count; i++)
            {
                if (!int.TryParse(Mark.NormalizeDigits(_deskBoxes[i].Text), out var n) || n < 1)
                { Ui.Error($"عدد أدراج اللجنة {i + 1} غير صحيح — أدخل رقماً موجباً"); return; }
                desks.Add(n);
            }
            var gradeSessions = CurrentGradeSessions();
            var sessions = ClampSession(_sessionsCount.SelectedIndex + 1);
            if (Enumerable.Range(1, 6).All(g => _db.Students(g).Count == 0))
            { Ui.Info("لا يوجد تلاميذ مسجلون"); return; }
            if (!Ui.Confirm("سيُعاد توزيع أرقام الجلوس واللجان على المدرسة كلها: الصفان في الجلسة نفسها معاً في اللجنة (جدولان جنباً إلى جنب)، والدرج الواحد لتلميذين من الصفين المختلفين. متابعة؟")) return;
            try
            {
                _db.SaveExamSessions(sessions);
                _db.SaveGradeSessions(gradeSessions);
                _db.SaveCommitteesDesks(desks);
                var pairs = _db.AssignCommittees(start, desks, gradeSessions);
                _onChanged?.Invoke();
                Ui.Info("تم توزيع اللجان والأدراج: " + string.Join("، ", pairs.Select(p => p.B == 0 ? Grades.Name(p.A) : Grades.Name(p.A) + " + " + Grades.Name(p.B))));
                Close();
            }
            catch (Exception ex) { Ui.Error(ex.Message); }
        }

        private void Clear()
        {
            if (!Ui.Confirm("سيتم مسح توزيع اللجان والأدراج وأرقام الجلوس وعدد أدراج اللجان وجلسات الصفوف نهائياً. متابعة؟")) return;
            _db.ClearSeatDistribution();
            _onChanged?.Invoke();
            _sessions = 1;
            _gradeSessions = Enumerable.Repeat(1, 6).ToArray();
            _sessionsCount.SelectedIndex = 0;
            RebuildGradesPanel();
            _committeesCount.Text = "4";
            _desksDefault.Text = "20";
            _seatStart.Text = "1001";
            RebuildDesks(new List<int>());
            Ui.Info("تم مسح التوزيع وبيانات اللجان والجلسات");
        }
    }
}
