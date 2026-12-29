using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Kontrol.Core;

namespace Kontrol.App
{
    public partial class App : Application
    {
        private Mutex _single;

        /// <summary>للاختبارات الآلية فقط: يحمل الأنماط دون تشغيل البرنامج ولا يعرض أي نافذة.</summary>
        public static bool ResourcesOnly { get; set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            try { Theme.Apply(Theme.Load()); } catch { }
            if (ResourcesOnly) return;
            DispatcherUnhandledException += (s, a) =>
            {
                MainWindow.WriteCrashLog("خطأ غير متوقع", a.Exception);
                Ui.Error("حصل خطأ غير متوقع لكن البرنامج كمّل شغل والبيانات سليمة." + Environment.NewLine + Environment.NewLine +
                         "التفاصيل: " + a.Exception.Message);
                a.Handled = true;
            };
            _single = new Mutex(true, "MahmoudYoussef.Kontrol", out var isNew);
            if (!isNew) { Ui.Info("البرنامج مفتوح بالفعل"); Shutdown(); return; }

            try
            {
                var license = new LicenseManager(new RegistryLicenseStore(), LicenseManager.EmbeddedPublicKey(), LicenseManager.CurrentMachineCode());
                var db = new Database(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MahmoudYoussefKontrol", "kontrol.db"));

                var status = license.Check(DateTime.UtcNow);
                if (!status.CanRun) new ActivationWindow(license, db).ShowDialog();
                if (!license.Check(DateTime.UtcNow).CanRun || !new LoginWindow(db).ShowDialog().GetValueOrDefault()) { Shutdown(); return; }

                var main = new MainWindow(db, license);
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
                timer.Tick += (s, a) =>
                {
                    if (license.Check(DateTime.UtcNow).CanRun) return;
                    timer.Stop();
                    new ActivationWindow(license, db).ShowDialog();
                    if (license.Check(DateTime.UtcNow).CanRun) timer.Start(); else main.Close();
                };
                timer.Start();
                main.Closed += (s, a) =>
                {
                    try { db.AutoBackup("إغلاق"); }
                    catch (Exception ex) { Ui.Error("تعذر عمل النسخة التلقائية: " + ex.Message); }
                    db.Dispose();
                    Shutdown();
                };
                main.Show();
            }
            catch (Exception ex)
            {
                Ui.Error("تعذر تشغيل البرنامج: " + ex.Message);
                Shutdown(1);
            }
        }
    }
}
