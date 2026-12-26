using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kontrol.Core;

namespace Kontrol.App
{
    /// <summary>
    /// شاشة طريقة فرز وترتيب التلاميذ: تُطبَّق عند «تطبيق» على كل الشاشات والمطبوعات،
    /// ولا يتغير الترتيب إلا من هنا (الفرز بالنقر على رؤوس الأعمدة معطّل في كل الجداول).
    /// </summary>
    public sealed class StudentSortWindow : Window
    {
        private readonly Action<StudentSortMode> _onApply;
        private readonly RadioButton _boys = new RadioButton { Content = "الأولاد أولاً (ثم ترتيب أبجدي داخل كل نوع)", Margin = new Thickness(0, 0, 0, 8) };
        private readonly RadioButton _girls = new RadioButton { Content = "البنات أولاً (ثم ترتيب أبجدي داخل كل نوع)", Margin = new Thickness(0, 0, 0, 8) };
        private readonly RadioButton _alpha = new RadioButton { Content = "ترتيب أبجدي" };

        public StudentSortWindow(StudentSortMode current, Action<StudentSortMode> onApply)
        {
            _onApply = onApply;
            Title = "طريقة الفرز والترتيب";
            Width = 440;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            FlowDirection = FlowDirection.RightToLeft;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Style = (Style)Application.Current.FindResource("AppWindow");

            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock
            {
                Text = "طريقة فرز وترتيب أسماء التلاميذ",
                FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 12)
            });
            if (current == StudentSortMode.BoysFirst) _boys.IsChecked = true;
            else if (current == StudentSortMode.GirlsFirst) _girls.IsChecked = true;
            else _alpha.IsChecked = true;
            panel.Children.Add(_boys);
            panel.Children.Add(_girls);
            panel.Children.Add(_alpha);
            panel.Children.Add(new TextBlock
            {
                Text = "يُطبَّق الاختيار على كل الشاشات والمطبوعات، ولا يتغير إلا من هذا الزر.",
                Foreground = (Brush)FindResource("Muted"), TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0)
            });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
            var apply = new Button { Content = "تطبيق", Margin = new Thickness(0, 0, 8, 0) };
            apply.Style = (Style)Application.Current.FindResource("AccentButton");
            apply.Click += (s, e) =>
            {
                var mode = _boys.IsChecked == true ? StudentSortMode.BoysFirst
                    : _girls.IsChecked == true ? StudentSortMode.GirlsFirst
                    : StudentSortMode.Alphabetical;
                _onApply?.Invoke(mode);
                Close();
            };
            buttons.Children.Add(apply);
            var cancel = new Button { Content = "إلغاء" };
            cancel.Click += (s, e) => Close();
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);
            Content = panel;
        }
    }
}
