using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;

namespace Kontrol.App
{
    /// <summary>
    /// تبديل ثيم البرنامج في وقت التشغيل: «مريح» (رمادي مزرق هادي) أو «ليلي» (كحلي غامق).
    /// كل الألوان في الواجهة مربوطة بـDynamicResource، فتبديل قاموس الثيم يغيّر الشاشة فوراً
    /// بدون إعادة تشغيل. الاختيار يُحفظ في ملف صغير بجانب بيانات البرنامج.
    /// </summary>
    public static class Theme
    {
        public const string Comfort = "comfort";
        public const string Night = "night";

        public static string Current { get; private set; } = Comfort;

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MahmoudYoussefKontrol", "theme.txt");

        public static string Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var text = File.ReadAllText(FilePath).Trim();
                    if (text == Night) return Night;
                }
            }
            catch { }
            return Comfort;
        }

        public static void Apply(string mode)
        {
            Current = mode == Night ? Night : Comfort;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, Current);
            }
            catch { }

            var dictionaries = Application.Current.Resources.MergedDictionaries;
            for (var i = dictionaries.Count - 1; i >= 0; i--)
                if (dictionaries[i].Source != null && dictionaries[i].Source.OriginalString.Contains("/Themes/"))
                    dictionaries.RemoveAt(i);
            dictionaries.Insert(0, new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/Kontrol;component/Themes/" + (Current == Night ? "Night" : "Comfort") + ".xaml", UriKind.Absolute)
            });
            // كل نص ورقم أُنشئ بالكود يقرأ لونه من هنا فينقلب مع الثيم فوراً
            Ui.RefreshTheme();
        }
    }
}
