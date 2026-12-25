using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using Kontrol.Core;
using Microsoft.Win32;

namespace Kontrol.KeyGen
{
    /// <summary>أداة المطور فقط. لا توزع على العملاء.</summary>
    public static class Program
    {
        private static ECDsa _key;

        [STAThread]
        public static void Main() => new Application().Run(Build());

        private static Window Build()
        {
            var panel = new StackPanel { Margin = new Thickness(18) };
            void Label(string t) => panel.Children.Add(new TextBlock { Text = t, Margin = new Thickness(3, 10, 3, 3), TextWrapping = TextWrapping.Wrap });
            TextBox Box(int height, bool ltr = true)
            {
                var b = new TextBox
                {
                    Height = height, TextWrapping = TextWrapping.Wrap,
                    FlowDirection = ltr ? FlowDirection.LeftToRight : FlowDirection.RightToLeft
                };
                panel.Children.Add(b);
                return b;
            }
            void Button(string text, Action action)
            {
                var b = new Button { Content = text, Margin = new Thickness(3), Padding = new Thickness(8) };
                b.Click += (s, e) =>
                {
                    try { action(); }
                    catch (CryptographicException) { MessageBox.Show("كلمة سر الملف خاطئة أو الملف تالف"); }
                    catch (Exception ex) { MessageBox.Show(ex.Message); }
                };
                panel.Children.Add(b);
            }

            Label("كلمة سر ملف المفتاح الخاص (8 حروف على الأقل)");
            var password = new PasswordBox();
            panel.Children.Add(password);
            TextBox publicKey = null;
            Button("إنشاء مفتاح جديد (مرة واحدة فقط)", () =>
            {
                if (password.Password.Length < 8) throw new InvalidOperationException("كلمة السر قصيرة");
                var d = new SaveFileDialog { FileName = "kontrol-private.kgkey", Filter = "مفتاح|*.kgkey" };
                if (d.ShowDialog() != true) return;
                _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                KeyFile.Save(_key, password.Password, d.FileName);
                publicKey.Text = KeyFile.PublicKey(_key);
                MessageBox.Show("احتفظ بنسختين من ملف المفتاح وكلمة سره. لو ضاعوا لن تستطيع إصدار تفعيلات.");
            });
            Button("فتح ملف مفتاح موجود", () =>
            {
                var d = new OpenFileDialog { Filter = "مفتاح|*.kgkey" };
                if (d.ShowDialog() != true) return;
                _key = KeyFile.Load(password.Password, d.FileName);
                publicKey.Text = KeyFile.PublicKey(_key);
            });
            Label("المفتاح العام (يوضع في src/Kontrol.Core/public_key.txt):");
            publicKey = Box(48);

            Label("كود جهاز العميل:");
            var machine = Box(28);
            Label("مدة التفعيل بالأيام (اتركها فارغة للتفعيل الدائم):");
            var days = Box(28);
            TextBox license = null;
            Button("إصدار مفتاح التفعيل", () =>
            {
                if (_key == null) throw new InvalidOperationException("أنشئ أو افتح ملف المفتاح أولاً");
                if (machine.Text.Count(char.IsLetterOrDigit) != 16) throw new InvalidOperationException("كود الجهاز 16 حرفاً ورقماً");
                DateTime? expires = days.Text.Trim() == "" ? (DateTime?)null : DateTime.UtcNow.Date.AddDays(int.Parse(days.Text.Trim()));
                license.Text = LicenseCodec.Create(_key, machine.Text, expires);
                Clipboard.SetText(license.Text);
                MessageBox.Show("تم إصدار المفتاح ونسخه");
            });
            license = Box(80);

            return new Window
            {
                Title = "مولد مفاتيح التفعيل - " + Branding.Developer, Content = panel, Width = 560,
                SizeToContent = SizeToContent.Height, FlowDirection = FlowDirection.RightToLeft,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
        }
    }

    /// <summary>المفتاح الخاص مشفر بـ AES-256 مع HMAC، ومفتاح التشفير مشتق من كلمة السر.</summary>
    public static class KeyFile
    {
        public static string PublicKey(ECDsa key)
        {
            var q = key.ExportParameters(false).Q;
            return Convert.ToBase64String(q.X.Concat(q.Y).ToArray());
        }

        private static (byte[] Aes, byte[] Mac) Derive(string password, byte[] salt)
        {
            using (var d = new Rfc2898DeriveBytes(password, salt, 200000, HashAlgorithmName.SHA256))
            {
                var all = d.GetBytes(64);
                return (all.Take(32).ToArray(), all.Skip(32).ToArray());
            }
        }

        public static void Save(ECDsa key, string password, string path)
        {
            var p = key.ExportParameters(true);
            var plain = p.D.Concat(p.Q.X).Concat(p.Q.Y).ToArray();
            var salt = new byte[16];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(salt);
            var keys = Derive(password, salt);
            using (var aes = Aes.Create())
            using (var mac = new HMACSHA256(keys.Mac))
            {
                aes.Key = keys.Aes;
                var body = salt.Concat(aes.IV).Concat(aes.CreateEncryptor().TransformFinalBlock(plain, 0, plain.Length)).ToArray();
                File.WriteAllBytes(path, body.Concat(mac.ComputeHash(body)).ToArray());
            }
        }

        public static ECDsa Load(string password, string path)
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 96) throw new CryptographicException();
            var body = data.Take(data.Length - 32).ToArray();
            var keys = Derive(password, body.Take(16).ToArray());
            using (var mac = new HMACSHA256(keys.Mac))
                if (!mac.ComputeHash(body).SequenceEqual(data.Skip(body.Length))) throw new CryptographicException();
            using (var aes = Aes.Create())
            {
                aes.Key = keys.Aes;
                aes.IV = body.Skip(16).Take(16).ToArray();
                var plain = aes.CreateDecryptor().TransformFinalBlock(body, 32, body.Length - 32);
                var key = ECDsa.Create();
                key.ImportParameters(new ECParameters
                {
                    Curve = ECCurve.NamedCurves.nistP256,
                    D = plain.Take(32).ToArray(),
                    Q = new ECPoint { X = plain.Skip(32).Take(32).ToArray(), Y = plain.Skip(64).ToArray() }
                });
                return key;
            }
        }
    }
}
