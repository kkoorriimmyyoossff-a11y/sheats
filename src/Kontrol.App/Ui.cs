using System;
using System.Collections.Generic;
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

        /// <summary>
        /// لون من ثيم البرنامج الحالي (يتغير مع الثيم مباشرة): كل النصوص والأرقام التي تُنشأ بالكود
        /// تقرأ المفتاح هنا فتقلب فاتحة في الليلي وغامقة في المريح، بدل التقاط لون لحظة الإنشاء.
        /// </summary>
        public static Brush Res(string key, string fallback = null)
        {
            var id = key + "|" + (fallback ?? "");
            lock (_themeBrushes)
            {
                if (_resBrushes.TryGetValue(id, out var cached)) return cached;
                var brush = Watch(() => ResolveColor(key, fallback));
                _resBrushes[id] = brush;
                return brush;
            }
        }

        private static Color ResolveColor(string key, string fallback)
        {
            if (Application.Current != null && Application.Current.TryFindResource(key) is SolidColorBrush brush)
                return brush.Color;
            return fallback == null ? Colors.Transparent : (Color)ColorConverter.ConvertFromString(fallback);
        }

        /// <summary>
        /// لون خلفية ترويسة الشاشة: في الليلي تُحوَّل ألوان المطبوع الفاتحة إلى درجات كحلية غامقة
        /// فلا يظهر بياض بلا داعي، وتُقرأ مسمياتها باللون الفاتح. المطبوع نفسه لا يتغير.
        /// </summary>
        public static Brush HeadBrush(string hex) => Watch(() => HeadColor(hex));

        private static Color HeadColor(string hex)
        {
            var color = string.IsNullOrEmpty(hex)
                ? Colors.White : (Color)ColorConverter.ConvertFromString(hex);
            if (Theme.Current != Theme.Night || hex == Kontrol.Core.SheetHeader.BandColor) return color;
            // مزج خفيف من لون المطبوع داخل الكحلي: تظل الفروق بين الخانات بلا بقع فاتحة
            return Color.FromRgb(
                (byte)(0x1B + color.R * 0.18),
                (byte)(0x2C + color.G * 0.18),
                (byte)(0x34 + color.B * 0.18));
        }

        /// <summary>فرشاة مسجّلة مع مزوّد لونها: تُحدَّث عند تبديل الثيم (مرجع ضعيف فلا تُبقي الشاشات القديمة).</summary>
        private sealed class WatchedBrush
        {
            public WeakReference<SolidColorBrush> Brush;
            public Func<Color> Color;
        }

        private static readonly List<WatchedBrush> _themeBrushes = new List<WatchedBrush>();
        private static readonly Dictionary<string, SolidColorBrush> _resBrushes = new Dictionary<string, SolidColorBrush>();

        /// <summary>فرشاة عادية (SolidColorBrush مختوم) لكن لونها يتبع الثيم عند كل تبديل.</summary>
        private static SolidColorBrush Watch(Func<Color> provider)
        {
            var brush = new SolidColorBrush(provider());
            lock (_themeBrushes)
                _themeBrushes.Add(new WatchedBrush { Brush = new WeakReference<SolidColorBrush>(brush), Color = provider });
            return brush;
        }

        /// <summary>يُنادى من Theme.Apply بعد تبديل القاموس: تُحدَّث كل الفرش المنشأة بالكود فوراً.</summary>
        public static void RefreshTheme()
        {
            lock (_themeBrushes)
            {
                for (var i = _themeBrushes.Count - 1; i >= 0; i--)
                {
                    var watched = _themeBrushes[i];
                    if (!watched.Brush.TryGetTarget(out var brush)) { _themeBrushes.RemoveAt(i); continue; }
                    var color = watched.Color();
                    if (!brush.IsFrozen && brush.Color != color) brush.Color = color;
                }
            }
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

    /// <summary>
    /// حركات الواجهة: منحنى تباطؤ طبيعي واحد مستخدم في كل البرنامج (شبيه cubic-bezier(0.16, 1, 0.3, 1))،
    /// واحترام إعداد «تقليل الحركة» في ويندوز: نقلّل الحركة المكانية ونبقي الشفافية وتغيّر الحالة.
    /// </summary>
    public static class Motion
    {
        /// <summary>هل يطلب النظام تقليل الحركة؟</summary>
        public static bool Reduced => !SystemParameters.ClientAreaAnimation || !SystemParameters.MenuAnimation;

        /// <summary>المنحنى المعتمد: تباطؤ قوي في النهاية بلا ارتداد.</summary>
        public static System.Windows.Media.Animation.IEasingFunction Ease() =>
            new SmoothEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };

        /// <summary>ظهور/تلاشي بالشفافية فقط (يعمل أيضاً مع تقليل الحركة).</summary>
        public static void Fade(UIElement el, double from, double to, int ms, int delay = 0)
        {
            el.BeginAnimation(UIElement.OpacityProperty, Reduced || ms <= 0
                ? null
                : new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
                {
                    BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = Ease()
                });
            if (Reduced || ms <= 0) el.Opacity = to;
        }

        /// <summary>إزاحة رأسية ناعمة (تُلغى عند تقليل الحركة).</summary>
        public static void Rise(UIElement el, double from, double to, int ms, int delay = 0)
        {
            if (!(el.RenderTransform is TranslateTransform tr)) return;
            if (Reduced || ms <= 0) { tr.Y = to; return; }
            tr.BeginAnimation(TranslateTransform.YProperty,
                new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
                {
                    BeginTime = TimeSpan.FromMilliseconds(delay), EasingFunction = Ease()
                });
        }

        /// <summary>تكبير/تصغير ناعم حول المركز (يُلغى عند تقليل الحركة).</summary>
        public static void Scale(UIElement el, double from, double to, int ms, int delay = 0)
        {
            if (!(el.RenderTransform is ScaleTransform sc)) return;
            if (Reduced || ms <= 0) { sc.ScaleX = to; sc.ScaleY = to; return; }
            var d = TimeSpan.FromMilliseconds(ms);
            var begin = TimeSpan.FromMilliseconds(delay);
            sc.BeginAnimation(ScaleTransform.ScaleXProperty,
                new System.Windows.Media.Animation.DoubleAnimation(from, to, d) { BeginTime = begin, EasingFunction = Ease() });
            sc.BeginAnimation(ScaleTransform.ScaleYProperty,
                new System.Windows.Media.Animation.DoubleAnimation(from, to, d) { BeginTime = begin, EasingFunction = Ease() });
        }
    }

    /// <summary>منحنى التباطؤ المعتمد (0.16, 1, 0.3, 1) — نهاية هادئة بلا ارتداد.</summary>
    public sealed class SmoothEase : System.Windows.Media.Animation.EasingFunctionBase
    {
        protected override double EaseInCore(double t) => Math.Pow(t, 3.2);
        protected override Freezable CreateInstanceCore() => new SmoothEase();
    }

    public sealed class LoginWindow : Window
    {
        private readonly Border _card;
        private readonly Button _enter;
        private readonly PasswordBox _password = new PasswordBox();
        private readonly PasswordBox _confirm = new PasswordBox();
        private readonly Border _busy;
        private readonly Border _busyBar;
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

            var panel = new StackPanel { Margin = new Thickness(30, 26, 30, 22) };

            // العلامة: تظهر كوحدة واحدة مع اسم البرنامج (اللحظة المؤلَّفة الوحيدة في الشاشة)
            var mark = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var logo = new Image
            {
                Source = Ui.Logo(), Width = 108, Height = 108, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(0.94, 0.94)
            };
            var brand = Ui.Text(Branding.AppName, 34, true);
            brand.HorizontalAlignment = HorizontalAlignment.Center;
            brand.TextAlignment = TextAlignment.Center;
            brand.Foreground = Ui.Res("Primary", "#0F4C5C");
            mark.Children.Add(logo);
            mark.Children.Add(brand);
            mark.Opacity = 0;
            logo.Opacity = 0;
            brand.Opacity = 0;
            panel.Children.Add(mark);

            var sub = Ui.Text(Branding.AppArabic, 14);
            sub.Opacity = 0;
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            sub.TextAlignment = TextAlignment.Center;
            panel.Children.Add(sub);

            // النموذج يُظهر بعد العلامة بإيقاع واحد (لا تلاشي متكرر لكل عنصر)
            var form = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Opacity = 0 };
            form.Children.Add(new Border
            {
                Height = 1, Margin = new Thickness(6, 0, 6, 12), Background = Ui.Res("PrimarySoft", "#DCEAEE")
            });
            form.Children.Add(Ui.Text(firstRun ? "أول تشغيل: اختر كلمة سر (4 حروف على الأقل). احفظها جيداً." : "أدخل كلمة السر"));
            _password.FontSize = 18;
            form.Children.Add(_password);
            if (firstRun)
            {
                form.Children.Add(Ui.Text("أعد كتابة كلمة السر"));
                _confirm.FontSize = 18;
                form.Children.Add(_confirm);
            }

            // شريط تقدّم: حركة بالتحويل (لا بالعرض) حتى لا تتحرك بقية العناصر
            _busyBar = new Border
            {
                Background = Ui.Res("Primary", "#0F4C5C"), CornerRadius = new CornerRadius(2), Width = 360,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                RenderTransformOrigin = new Point(0, 0.5), RenderTransform = new ScaleTransform(0, 1)
            };
            _busy = new Border
            {
                Visibility = Visibility.Collapsed, Height = 4, CornerRadius = new CornerRadius(2),
                Margin = new Thickness(2, 12, 2, 2), Background = Ui.Res("PrimarySoft", "#DCEAEE"),
                Child = _busyBar
            };
            form.Children.Add(_busy);

            _enter = Ui.Button("تسجيل الدخول", () => Submit(db, firstRun), "PrimaryButton");
            _enter.IsDefault = true;
            _enter.FontSize = 17;
            _enter.Height = 46;
            _enter.RenderTransformOrigin = new Point(0.5, 0.5);
            form.Children.Add(_enter);
            panel.Children.Add(form);

            var credit = Ui.Text(Branding.Credit, 11);
            credit.HorizontalAlignment = HorizontalAlignment.Center;
            credit.TextAlignment = TextAlignment.Center;
            credit.Opacity = 0;
            panel.Children.Add(credit);

            _card = new Border
            {
                Style = (Style)Application.Current.FindResource("Card"), Margin = new Thickness(18),
                Padding = new Thickness(0), Child = panel, Opacity = 0,
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new TranslateTransform(0, 14)
            };
            Content = _card;

            // الظهور: البطاقة تستقر، ثم العلامة تكبر قليلاً، ثم النموذج — تسلسل واحد قصير
            Loaded += (s, e) =>
            {
                Motion.Fade(_card, 0, 1, 360);
                Motion.Rise(_card, 14, 0, 420);
                Motion.Fade(logo, 0, 1, 420);
                Motion.Scale(logo, 0.94, 1, 620);
                Motion.Fade(brand, 0, 1, 360, 90);
                Motion.Fade(sub, 0, 1, 320, 140);
                Motion.Fade(form, 0, 1, 300, 190);
                Motion.Fade(credit, 0, 1, 300, 240);
                _password.Focus();
            };
        }

        /// <summary>اهتزازة خفيفة عند كلمة السر الخطأ (تُلغى مع تقليل الحركة).</summary>
        private void Shake()
        {
            if (Motion.Reduced) return;
            var tr = _card.RenderTransform as TranslateTransform ?? new TranslateTransform();
            _card.RenderTransform = tr;
            var shake = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(300) };
            var ease = Motion.Ease();
            foreach (var (value, ms) in new[] { (-7.0, 0), (7.0, 70), (-4.0, 140), (4.0, 210), (0.0, 290) })
                shake.KeyFrames.Add(new System.Windows.Media.Animation.EasingDoubleKeyFrame(value,
                    System.Windows.Media.Animation.KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))) { EasingFunction = ease });
            tr.BeginAnimation(TranslateTransform.XProperty, shake);
        }

        /// <summary>ضغطة الزر: تأكيد فوري صغير، ثم شريط تقدّم، ثم خروج أسرع من الدخول.</summary>
        private async System.Threading.Tasks.Task LeaveAsync()
        {
            var press = new ScaleTransform(1, 1);
            _enter.RenderTransform = press;
            Motion.Scale(_enter, 1, 0.97, 110);
            Motion.Scale(_enter, 0.97, 1, 160, 120);

            _busy.Visibility = Visibility.Visible;
            Motion.Fade(_busy, 0, 1, 150);
            var bar = (ScaleTransform)_busyBar.RenderTransform;
            if (Motion.Reduced)
            {
                bar.ScaleX = 1;
            }
            else
            {
                bar.BeginAnimation(ScaleTransform.ScaleXProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1,
                    TimeSpan.FromMilliseconds(520)) { EasingFunction = Motion.Ease() });
            }

            await System.Threading.Tasks.Task.Delay(Motion.Reduced ? 180 : 420);

            var sc = new ScaleTransform(1, 1);
            _card.RenderTransformOrigin = new Point(0.5, 0.5);
            _card.RenderTransform = sc;
            Motion.Fade(_card, 1, 0, 240);
            Motion.Scale(_card, 1, 0.985, 240);
            await System.Threading.Tasks.Task.Delay(Motion.Reduced ? 60 : 250);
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
            Ui.Res(value as string == "ناجح" ? "StatPass" : value as string == "غير مكتمل" ? "StatDim" : "StatWarn");

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
