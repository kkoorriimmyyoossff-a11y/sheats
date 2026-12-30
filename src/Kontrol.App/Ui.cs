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
        public LoginWindow(Database db)
        {
            var firstRun = db.Get("password") == "";
            Style = (Style)Application.Current.FindResource("AppWindow");
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Title = Branding.AppName;
            Width = 440;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;

            var panel = new StackPanel { Margin = new Thickness(28) };
            var password = new PasswordBox();
            var confirm = new PasswordBox();
            var title = Ui.Text(Branding.AppName, 26, true);
            title.Foreground = Ui.Res("Primary", "#0F4C5C");
            title.TextAlignment = TextAlignment.Center;
            panel.Children.Add(title);
            panel.Children.Add(Ui.Text(firstRun ? "أول تشغيل: اختر كلمة سر (4 حروف على الأقل). احفظها جيداً." : "أدخل كلمة السر"));
            panel.Children.Add(password);
            if (firstRun)
            {
                panel.Children.Add(Ui.Text("أعد كتابة كلمة السر"));
                panel.Children.Add(confirm);
            }
            var enter = Ui.Button("دخول", () =>
            {
                if (firstRun)
                {
                    if (password.Password.Length < 4) { Ui.Error("كلمة السر قصيرة"); return; }
                    if (password.Password != confirm.Password) { Ui.Error("الكلمتان غير متطابقتين"); return; }
                    db.Set("password", Core.Password.Hash(password.Password));
                }
                else if (!Core.Password.Verify(password.Password, db.Get("password")))
                {
                    db.Log("محاولة دخول بكلمة سر خاطئة");
                    Ui.Error("كلمة السر خاطئة");
                    return;
                }
                DialogResult = true;
            }, "PrimaryButton");
            enter.IsDefault = true;
            panel.Children.Add(enter);
            panel.Children.Add(Ui.Text(Branding.Credit, 11));
            Content = new Border { Style = (Style)Application.Current.FindResource("Card"), Margin = new Thickness(18), Padding = new Thickness(0), Child = panel };
            Loaded += (s, e) => password.Focus();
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
