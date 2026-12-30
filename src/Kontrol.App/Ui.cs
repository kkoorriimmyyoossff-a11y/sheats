using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kontrol.Core;
using Microsoft.Win32;

namespace Kontrol.App
{
    public static class Ui
    {
        private const MessageBoxOptions Rtl = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

        /// <summary>لوجو البرنامج (مورد داخل المشروع). يرجع null إن لم يوجد حتى لا تتعطل أي شاشة.</summary>
        public static ImageSource Logo()
        {
            try
            {
                var image = new System.Windows.Media.Imaging.BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri("pack://application:,,,/Assets/logo.png", UriKind.Absolute);
                image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        public static void Info(string text) =>
            MessageBox.Show(text, Branding.AppName, MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK, Rtl);

        public static void Error(string text) =>
            MessageBox.Show(text, Branding.AppName, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK, Rtl);

        public static bool Confirm(string text) =>
            MessageBox.Show(text, Branding.AppName, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Rtl) == MessageBoxResult.Yes;

        public static string SavePath(string name, string filter)
        {
            var d = new SaveFileDialog { FileName = name, Filter = filter };
            return d.ShowDialog() == true ? d.FileName : null;
        }

        public static string OpenPath(string filter)
        {
            var d = new OpenFileDialog { Filter = filter };
            return d.ShowDialog() == true ? d.FileName : null;
        }

        /// <summary>تسجيل أي خطأ في ملف سجل بجوار قاعدة البيانات حتى يمكن تشخيصه لاحقاً.</summary>
        public static void WriteCrashLog(string title, Exception ex)
        {
            try
            {
                var folder = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MahmoudYoussefKontrol");
                System.IO.Directory.CreateDirectory(folder);
                System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "errors.log"),
                    string.Format("[{0:yyyy-MM-dd HH:mm:ss}] {1}{2}{3}{2}{4}{2}", DateTime.Now, title, Environment.NewLine, ex, new string('-', 60)));
            }
            catch { }
        }

        public static void Open(string path)
        {
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
            catch (Exception) { Info("تم الحفظ في:\n" + path); }
        }

        public static Window Dialog(string title, out StackPanel panel, double width = 420)
        {
            panel = new StackPanel { Margin = new Thickness(20) };
            return new Window
            {
                Title = title, Content = panel, Width = width, SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize, Style = (Style)Application.Current.FindResource("AppWindow"), WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
        }

        public static SolidColorBrush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));

        /// <summary>لون من ثيم البرنامج الحالي (يتغير مع الثيم مباشرة) مع بديل لو المفتاح غير موجود.</summary>
        public static Brush Res(string key, string fallback = null)
        {
            if (Application.Current != null && Application.Current.TryFindResource(key) is Brush brush) return brush;
            return fallback == null ? Brushes.Transparent : Brush(fallback);
        }

        /// <summary>توحيد الهمزات والتاء المربوطة والياء حتى يجد البحث الاسم بأي كتابة.</summary>
        public static string SearchKey(string text) => Mark.NormalizeDigits((text ?? "").Trim())
            .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا').Replace('ة', 'ه').Replace('ى', 'ي');

        public static Style CellText(bool alignStart)
        {
            var style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, alignStart ? TextAlignment.Left : TextAlignment.Center));
            // النص يلتف داخل الخانة ولا يُقص: ارتفاع الصف يتمدد معه (شيت النتائج)
            style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.None));
            style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center));
            style.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(2, 3, 2, 3)));
            return style;
        }

        public static TextBlock Text(string text, double size = 14, bool bold = false) => new TextBlock
        {
            Text = text, FontSize = size, Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal
        };

        public static Button Button(string text, Action click, string style = null)
        {
            var b = new Button { Content = text };
            if (style != null) b.Style = (Style)Application.Current.FindResource(style);
            b.Click += (s, e) =>
            {
                try { click(); }
                catch (Exception ex) { Error(ex.Message); }
            };
            return b;
        }

        public static string AskPassword(string message)
        {
            var w = Dialog("كلمة السر", out var p);
            var box = new PasswordBox();
            var ok = Button("موافق", () => w.DialogResult = true, "PrimaryButton");
            ok.IsDefault = true;
            p.Children.Add(Text(message));
            p.Children.Add(box);
            p.Children.Add(ok);
            w.Loaded += (s, e) => box.Focus();
            return w.ShowDialog() == true ? box.Password : null;
        }
    }

    public sealed class LoginWindow : Window
    {
        private readonly Border _card;
        private readonly StackPanel _panel;
        private readonly Button _enter;
        private readonly PasswordBox _password = new PasswordBox();
        private readonly PasswordBox _confirm = new PasswordBox();
        private readonly Border _busy;
        private bool _busyNow;

        public LoginWindow(Database db)
        {
            var firstRun = db.Get("password") == "";
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = Branding.FullName;
            Width = 470;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;

            _panel = new StackPanel { Margin = new Thickness(30, 26, 30, 20) };

            // اللوجو + اسم البرنامج
            var logo = new Image
            {
                Source = Ui.Logo(), Width = 104, Height = 104, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8),
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(0.75, 0.75), Opacity = 0
            };
            _panel.Children.Add(logo);
            var brand = Ui.Text(Branding.AppName, 34, true);
            brand.HorizontalAlignment = HorizontalAlignment.Center;
            brand.TextAlignment = TextAlignment.Center;
            brand.Foreground = Ui.Res("Primary", "#0F4C5C");
            brand.Opacity = 0;
            _panel.Children.Add(brand);
            var sub = Ui.Text(Branding.AppArabic, 14);
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            sub.TextAlignment = TextAlignment.Center;
            sub.Opacity = 0;
            _panel.Children.Add(sub);
            _panel.Children.Add(new Border
            {
                Height = 1, Margin = new Thickness(6, 14, 6, 12), Background = Ui.Res("PrimarySoft", "#DCEAEE"), Opacity = 0
            });

            _panel.Children.Add(Ui.Text(firstRun ? "أول تشغيل: اختر كلمة سر (4 حروف على الأقل). احفظها جيداً." : "أدخل كلمة السر"));
            _password.FontSize = 18;
            _panel.Children.Add(_password);
            if (firstRun)
            {
                _panel.Children.Add(Ui.Text("أعد كتابة كلمة السر"));
                _confirm.FontSize = 18;
                _panel.Children.Add(_confirm);
            }

            // شريط تقدّم يظهر أثناء الدخول
            _busy = new Border
            {
                Visibility = Visibility.Collapsed, Opacity = 0, Height = 4, CornerRadius = new CornerRadius(2),
                Margin = new Thickness(2, 10, 2, 2), Background = Ui.Res("PrimarySoft", "#DCEAEE"),
                Child = new Border { Background = Ui.Res("Primary", "#0F4C5C"), Width = 120, HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) }
            };
            _panel.Children.Add(_busy);

            _enter = Ui.Button("تسجيل الدخول", () => Submit(db, firstRun), "PrimaryButton");
            _enter.IsDefault = true;
            _enter.FontSize = 17;
            _enter.Height = 46;
            _panel.Children.Add(_enter);
            var credit = Ui.Text(Branding.Credit, 11);
            credit.HorizontalAlignment = HorizontalAlignment.Center;
            credit.TextAlignment = TextAlignment.Center;
            credit.Opacity = 0;
            _panel.Children.Add(credit);

            _card = new Border
            {
                Style = (Style)Application.Current.FindResource("Card"), Margin = new Thickness(18),
                Padding = new Thickness(0), Child = _panel, Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new TranslateTransform(0, 22)
            };
            Content = _card;

            // حركة دخول ناعمة: البطاقة تنزلق وتظهر، واللوجو ينبض، ثم بقية العناصر
            Loaded += (s, e) =>
            {
                Animate(_card, Window.OpacityProperty, null, 0, 1, 420, 0);
                Slide(_card, 22, 0, 480, 0);
                Pop(logo, 0.75, 1, 700, 60);
                Animate(logo, UIElement.OpacityProperty, null, 0, 1, 380, 60);
                FadeIn(brand, 140);
                FadeIn(sub, 220);
                FadeIn(credit, 320);
                _password.Focus();
            };
        }

        private static void Animate(UIElement el, System.Windows.DependencyProperty prop, System.Windows.Media.Animation.IEasingFunction ease,
            double from, double to, int ms, int delay)
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = ease ?? new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            el.BeginAnimation(prop, anim);
        }

        private static void Slide(UIElement el, double from, double to, int ms, int delay)
        {
            if (!(el.RenderTransform is TranslateTransform tr))
            {
                tr = new TranslateTransform();
                el.RenderTransform = tr;
            }
            tr.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
            {
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            });
        }

        private static void Pop(UIElement el, double from, double to, int ms, int delay)
        {
            if (!(el.RenderTransform is ScaleTransform sc))
            {
                sc = new ScaleTransform(from, from);
                el.RenderTransform = sc;
            }
            var ease = new System.Windows.Media.Animation.BackEase
            {
                Amplitude = 0.35, EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut
            };
            var duration = TimeSpan.FromMilliseconds(ms);
            var begin = TimeSpan.FromMilliseconds(delay);
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(from, to, duration) { BeginTime = begin, EasingFunction = ease });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, new System.Windows.Media.Animation.DoubleAnimation(from, to, duration) { BeginTime = begin, EasingFunction = ease });
        }

        private static void FadeIn(UIElement el, int delay) =>
            Animate(el, UIElement.OpacityProperty, null, 0, 1, 420, delay);

        /// <summary>اهتزاز خفيف عند كلمة السر الخطأ.</summary>
        private void Shake()
        {
            var tr = _card.RenderTransform as TranslateTransform ?? new TranslateTransform();
            _card.RenderTransform = tr;
            var shake = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380) };
            foreach (var (value, ms) in new[] { (-9.0, 0), (9.0, 70), (-6.0, 140), (6.0, 210), (-3.0, 280), (0.0, 350) })
                shake.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(value,
                    System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
            tr.BeginAnimation(TranslateTransform.XProperty, shake);
        }

        /// <summary>خروج ناعم من الشاشة بعد نجاح الدخول.</summary>
        private async System.Threading.Tasks.Task LeaveAsync()
        {
            _busy.Visibility = Visibility.Visible;
            Animate(_busy, UIElement.OpacityProperty, null, 0, 1, 220, 0);
            var bar = (Border)_busy.Child;
            bar.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(120, 372, TimeSpan.FromMilliseconds(560))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut }
            });
            await System.Threading.Tasks.Task.Delay(600);
            var sc = new ScaleTransform(1, 1);
            _card.RenderTransformOrigin = new Point(0.5, 0.5);
            _card.RenderTransform = sc;
            var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
            _card.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
            var scale = new System.Windows.Media.Animation.DoubleAnimation(1, 1.04, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease };
            sc.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            sc.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
            await System.Threading.Tasks.Task.Delay(290);
            DialogResult = true;
        }

        private async void Submit(Database db, bool firstRun)
        {
            if (_busyNow) return;
            if (firstRun)
            {
                if (_password.Password.Length < 4) { Ui.Error("كلمة السر قصيرة"); Shake(); return; }
                if (_password.Password != _confirm.Password) { Ui.Error("الكلمتان غير متطابقتين"); Shake(); return; }
                db.Set("password", Core.Password.Hash(_password.Password));
            }
            else if (!Core.Password.Verify(_password.Password, db.Get("password")))
            {
                db.Log("محاولة دخول بكلمة سر خاطئة");
                Ui.Error("كلمة السر خاطئة");
                Shake();
                return;
            }
            _busyNow = true;
            _enter.IsEnabled = false;
            _enter.Content = "جارٍ الدخول…";
            await LeaveAsync();
        }
    }

    public sealed class ActivationWindow : Window
    {
        public ActivationWindow(LicenseManager license, Database db)
        {
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = "تفعيل البرنامج";
            Width = 660;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Content = Panel(license, db, () => Close());
        }

        public static FrameworkElement Panel(LicenseManager license, Database db, Action activated)
        {
            var status = license.Check(DateTime.UtcNow);
            var panel = new StackPanel { Margin = new Thickness(24, 16, 24, 16) };
            panel.Children.Add(Ui.Text("تفعيل " + Branding.AppName, 22, true));
            var state = status.State == LicenseState.Licensed
                ? "البرنامج مفعل" + (status.Expires == null ? " تفعيلاً دائماً" : $" حتى {status.Expires:yyyy/MM/dd}")
                : status.State == LicenseState.Trial
                    ? $"فترة تجريبية: باقي {Math.Ceiling(status.Remaining.TotalHours):0} ساعة"
                    : "انتهت الفترة التجريبية (3 أيام). بياناتك محفوظة.";
            panel.Children.Add(Ui.Text(state, 15, true));
            panel.Children.Add(Ui.Text($"للتفعيل تواصل مع المطور:\n{Branding.Developer}  -  {Branding.Phone}", 17, true));
            panel.Children.Add(Ui.Text("١. أرسل كود الجهاز التالي للمطور:"));
            panel.Children.Add(new TextBox
            {
                Text = license.MachineCode, IsReadOnly = true, FontSize = 20, FlowDirection = FlowDirection.LeftToRight,
                HorizontalContentAlignment = HorizontalAlignment.Center
            });
            panel.Children.Add(Ui.Button("نسخ كود الجهاز", () => Clipboard.SetText(license.MachineCode)));
            panel.Children.Add(Ui.Text("٢. الصق مفتاح التفعيل هنا:"));
            var key = new TextBox
            {
                TextWrapping = TextWrapping.Wrap, Height = 72, FlowDirection = FlowDirection.LeftToRight, AcceptsReturn = true
            };
            panel.Children.Add(key);
            var activate = Ui.Button("تفعيل", () =>
            {
                if (!license.Activate(key.Text, DateTime.UtcNow)) { Ui.Error("مفتاح التفعيل غير صحيح أو منتهي، أو يخص جهازاً آخر"); return; }
                Ui.Info("تم التفعيل، شكراً لك");
                activated();
            }, "AccentButton");
            activate.IsEnabled = license.ActivationAvailable;
            panel.Children.Add(activate);
            if (!license.ActivationAvailable)
                panel.Children.Add(Ui.Text("ملاحظة: هذه النسخة تجريبية والتفعيل غير مهيأ فيها بعد، تواصل مع المطور."));
            if (!license.ActivationAvailable) panel.Children.Add(Ui.Text("هذه نسخة تجريبية لم يضف إليها مفتاح المطور بعد.", 12));
            if (status.State == LicenseState.Expired)
                panel.Children.Add(Ui.Button("حفظ نسخة احتياطية من بياناتي", () =>
                {
                    var path = Ui.SavePath($"kontrol-{DateTime.Now:yyyyMMdd}.ctlbak", "نسخة احتياطية|*.ctlbak");
                    if (path != null) db.BackupTo(path);
                }));
            panel.Children.Add(Ui.Text(Branding.Credit, 11));
            return new Border
            {
                Style = (Style)Application.Current.FindResource("Card"), Child = panel, Width = 600, Margin = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(0)
            };
        }
    }

    public sealed class OutcomeColor : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            Ui.Brush(value as string == "ناجح" ? "#1F7A57" : value as string == "غير مكتمل" ? "#8A99A1" : "#C2600C");

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
