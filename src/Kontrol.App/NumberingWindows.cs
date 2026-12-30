using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Kontrol.Core;

namespace Kontrol.App
{
    /// <summary>
    /// نافذة أرقام الجلوس لصف واحد: المستخدم يكتب النمط (1,2,3,4 أو 10,20,30,40)
    /// ويشوف المعاينة الفورية، والتطبيق يخص الصف المفتوح فقط ولا يمس أي صف آخر.
    /// </summary>
    public sealed class SeatPatternWindow : Window
    {
        private readonly int _count;
        private readonly string _gradeName;
        private readonly Action<List<int>> _apply;
        private readonly TextBox _pattern = new TextBox { Text = "1,2,3,4", FontSize = 16, Padding = new Thickness(8, 6, 8, 6) };
        private readonly TextBlock _preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), FontSize = 13 };

        public SeatPatternWindow(string gradeName, int studentCount, int currentStart, Action<List<int>> apply)
        {
            _count = studentCount;
            _gradeName = gradeName;
            _apply = apply;
            Title = "أرقام الجلوس — " + gradeName;
            Width = 540;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock
            {
                Text = $"أرقام الجلوس — {gradeName} ({studentCount} تلميذ)",
                FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10)
            });
            panel.Children.Add(new TextBlock
            {
                Text = "اكتب الأرقام بالترتيب مفصولة بفاصلة، والبرنامج يكمّل بنفس الفرق بين آخر رقمين:\n" +
                       "1,2,3,4  ←  1، 2، 3، 4، 5، 6 …\n" +
                       "10,20,30,40  ←  10، 20، 30، 40، 50، 60 …",
                TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.Res("Muted", "#5C707A"),
                Margin = new Thickness(0, 0, 0, 12)
            });
            panel.Children.Add(new TextBlock { Text = "النمط", FontSize = 12.5, Margin = new Thickness(2, 0, 2, 4) });
            panel.Children.Add(_pattern);
            panel.Children.Add(_preview);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            var ok = new Button { Content = "توزيع", MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            ok.Style = (Style)Application.Current.FindResource("AccentButton");
            ok.Click += (s, e) => Apply();
            var cancel = new Button { Content = "إلغاء", MinWidth = 90 };
            cancel.Click += (s, e) => Close();
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);

            Content = panel;
            if (currentStart > 0 && currentStart != 1)
                _pattern.Text = $"{currentStart},{currentStart + 1},{currentStart + 2},{currentStart + 3}";
            _pattern.TextChanged += (s, e) => UpdatePreview();
            UpdatePreview();
        }

        private void Apply()
        {
            var pattern = ParsePattern(_pattern.Text);
            if (pattern.Count == 0) { Ui.Error("اكتب أرقام الجلوس أولاً، مثال: 1,2,3,4"); return; }
            if (pattern.Where((value, index) => index > 0 && value <= pattern[index - 1]).Any())
            {
                Ui.Error("الأرقام لازم تكون مرتبة تصاعدياً وبدون تكرار");
                return;
            }
            var sequence = Database.ExpandSeatPattern(pattern, _count);
            if (!Ui.Confirm($"سيُوزَّع على {_gradeName} فقط: {sequence.First()} إلى {sequence.Last()} ({_count} تلميذاً).\n" +
                            "أرقام جلوس باقي الصفوف لن تتأثر. متابعة؟")) return;
            _apply?.Invoke(pattern);
            Close();
        }

        private void UpdatePreview()
        {
            var pattern = ParsePattern(_pattern.Text);
            if (pattern.Count == 0)
            {
                _preview.Text = "اكتب الأرقام…";
                _preview.Foreground = Ui.Res("Muted", "#5C707A");
                return;
            }
            if (pattern.Where((value, index) => index > 0 && value <= pattern[index - 1]).Any())
            {
                _preview.Text = "الأرقام لازم تكون مرتبة تصاعدياً وبدون تكرار";
                _preview.Foreground = Ui.Res("Danger", "#B3261E");
                return;
            }
            var sequence = Database.ExpandSeatPattern(pattern, Math.Max(_count, pattern.Count));
            var head = string.Join("، ", sequence.Take(12));
            _preview.Foreground = Ui.Res("Ink", "#18272F");
            _preview.Text = $"هيوزّع بالشكل ده: {head}{(sequence.Count > 12 ? " …" : "")}\n" +
                            $"عدد التلاميذ: {_count}  —  أول رقم: {sequence.First()}  —  آخر رقم: {sequence.Last()}";
        }

        /// <summary>
        /// يقرأ النمط المكتوب ويدعم الأرقام العربية والفواصل العربية.
        /// (لا نستخدم Mark.NormalizeDigits هنا لأنه يحوّل الفاصلة إلى نقطة عشرة، والفاصلة عندنا فاصل بين أرقام).
        /// </summary>
        public static List<int> ParsePattern(string text)
        {
            var normalized = ToAsciiDigits(text ?? "");
            var result = new List<int>();
            foreach (var part in normalized.Split(new[] { ',', '،', ';', '؛', ' ', '|', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part.Trim(), out var value) && value > 0) result.Add(value);
            return result;
        }

        /// <summary>تحويل الأرقام الهندية/الفارسية إلى أرقام إنجليزية مع ترك باقي الحروف كما هي.</summary>
        private static string ToAsciiDigits(string text)
        {
            var builder = new System.Text.StringBuilder(text.Length);
            foreach (var ch in text)
            {
                if (ch >= '٠' && ch <= '٩') builder.Append((char)('0' + ch - '٠'));
                else if (ch >= '۰' && ch <= '۹') builder.Append((char)('0' + ch - '۰'));
                else builder.Append(ch);
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// نافذة الأرقام السرية لصف واحد: عدة طرق مع معاينة فورية، والتطبيق يخص الصف المفتوح فقط.
    /// </summary>
    public sealed class SecretCodesWindow : Window
    {
        private readonly List<Student> _students;
        private readonly Action<int, SecretCodeMode, int, int, string> _apply;
        private readonly ComboBox _term = new ComboBox { MinWidth = 300 };
        private readonly ComboBox _mode = new ComboBox { MinWidth = 300 };
        private readonly TextBox _start = new TextBox { Text = "1", Width = 110 };
        private readonly TextBox _digits = new TextBox { Text = "4", Width = 110 };
        private readonly TextBox _prefix = new TextBox { Text = "0", Width = 110 };
        private readonly TextBlock _preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0), FontSize = 13 };
        private readonly StackPanel _startRow;
        private readonly StackPanel _digitsRow;
        private readonly StackPanel _prefixRow;

        public SecretCodesWindow(string gradeName, List<Student> students, int seatStart, int term, Action<int, SecretCodeMode, int, int, string> apply)
        {
            // الفصل الأول والثاني رقمان سريان منفصلان، ولكل واحد إعداداته وتوزيعه المستقل
            _term.Items.Add("الفصل الأول (نصف العام)");
            _term.Items.Add("الفصل الثاني (آخر العام)");
            _term.SelectedIndex = term == 2 ? 1 : 0;
            _students = students;
            _apply = apply;
            Title = "الأرقام السرية — " + gradeName;
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            foreach (var text in new[]
            {
                "تسلسلي تصاعدي من رقم البداية",
                "تسلسلي تنازلي",
                "تصاعدي بعدد خانات ثابت (01، 02، 03…)",
                "أرقام عشوائية فريدة بعدد خانات",
                "بادئة + رقم الجلوس (مثال: 0 + 4001 = 04001)"
            })
                _mode.Items.Add(text);
            _mode.SelectedIndex = 0;
            if (seatStart > 0) _start.Text = seatStart.ToString();

            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(new TextBlock
            {
                Text = $"الأرقام السرية — {gradeName} ({students.Count} تلميذ)",
                FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10)
            });
            panel.Children.Add(new TextBlock
            {
                Text = "اختر الطريقة، وكل طريقة لها إعداداتها وظاهرة أمامك قبل التطبيق.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = Ui.Res("Muted", "#5C707A"),
                Margin = new Thickness(0, 0, 0, 12)
            });
            panel.Children.Add(Row("الفصل", _term));
            panel.Children.Add(Row("الطريقة", _mode));
            _startRow = Row("رقم البداية", _start);
            _digitsRow = Row("عدد الخانات", _digits);
            _prefixRow = Row("البادئة قبل رقم الجلوس", _prefix);
            panel.Children.Add(_startRow);
            panel.Children.Add(_digitsRow);
            panel.Children.Add(_prefixRow);
            panel.Children.Add(_preview);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            var ok = new Button { Content = "توزيع", MinWidth = 110, Margin = new Thickness(0, 0, 8, 0) };
            ok.Style = (Style)Application.Current.FindResource("AccentButton");
            ok.Click += (s, e) => Apply();
            var cancel = new Button { Content = "إلغاء", MinWidth = 90 };
            cancel.Click += (s, e) => Close();
            buttons.Children.Add(ok);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);

            Content = panel;
            _mode.SelectionChanged += (s, e) => { SyncFields(); UpdatePreview(); };
            _term.SelectionChanged += (s, e) => UpdatePreview();
            _start.TextChanged += (s, e) => UpdatePreview();
            _digits.TextChanged += (s, e) => UpdatePreview();
            _prefix.TextChanged += (s, e) => UpdatePreview();
            SyncFields();
            UpdatePreview();
        }

        private static StackPanel Row(string label, UIElement control)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            row.Children.Add(new TextBlock { Text = label, Width = 170, VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 });
            row.Children.Add(control);
            return row;
        }

        private SecretCodeMode Mode => _mode.SelectedIndex switch
        {
            1 => SecretCodeMode.Descending,
            2 => SecretCodeMode.ZeroPadded,
            3 => SecretCodeMode.Random,
            4 => SecretCodeMode.Prefix,
            _ => SecretCodeMode.Ascending
        };

        private void SyncFields()
        {
            var mode = Mode;
            _startRow.Visibility = mode == SecretCodeMode.Prefix || mode == SecretCodeMode.Random ? Visibility.Collapsed : Visibility.Visible;
            _digitsRow.Visibility = mode == SecretCodeMode.ZeroPadded || mode == SecretCodeMode.Random || mode == SecretCodeMode.Prefix
                ? Visibility.Visible : Visibility.Collapsed;
            _prefixRow.Visibility = mode == SecretCodeMode.Prefix ? Visibility.Visible : Visibility.Collapsed;
        }

        private (int Start, int Digits, string Prefix) Values()
        {
            int.TryParse(Mark.NormalizeDigits(_start.Text), out var start);
            if (!int.TryParse(Mark.NormalizeDigits(_digits.Text), out var digits)) digits = 4;
            digits = Math.Max(2, Math.Min(9, digits));
            return (start, digits, _prefix.Text ?? "");
        }

        private void UpdatePreview()
        {
            var values = Values();
            var codes = Database.BuildSecretCodes(_students, Mode, values.Start, values.Digits, values.Prefix);
            _preview.Foreground = Ui.Res("Ink", "#18272F");
            var head = string.Join("، ", codes.Take(10));
            _preview.Text = $"{(Term == 2 ? "الرقم السرى للفصل الثاني (آخر العام)" : "الرقم السرى للفصل الأول (نصف العام)")}\n" +
                            $"أول {Math.Min(10, codes.Count)} أرقام: {head}{(codes.Count > 10 ? " …" : "")}\n" +
                            $"عدد التلاميذ: {_students.Count}  —  الأرقام فريدة ولا تتكرر داخل الصف";
        }

        /// <summary>١ = نصف العام، ٢ = آخر العام.</summary>
        private int Term => _term.SelectedIndex == 1 ? 2 : 1;

        private void Apply()
        {
            var values = Values();
            var codes = Database.BuildSecretCodes(_students, Mode, values.Start, values.Digits, values.Prefix);
            if (!Ui.Confirm($"سيُعاد توزيع أرقام {(Term == 2 ? "الفصل الثاني (آخر العام)" : "الفصل الأول (نصف العام)")} " +
                            $"على تلاميذ هذا الصف فقط ({_students.Count}).\n" +
                            $"المثال: {string.Join("، ", codes.Take(5))} … متابعة؟")) return;
            _apply?.Invoke(Term, Mode, values.Start, values.Digits, values.Prefix);
            Close();
        }
    }
}
