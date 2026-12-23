using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace Kontrol.Core
{
    public static class Base32
    {
        private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        public static string Encode(byte[] data)
        {
            var sb = new StringBuilder();
            int buffer = 0, bits = 0;
            foreach (var b in data)
            {
                buffer = (buffer << 8) | b;
                bits += 8;
                while (bits >= 5) { bits -= 5; sb.Append(Alphabet[(buffer >> bits) & 31]); }
                buffer &= (1 << bits) - 1;
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        public static byte[] Decode(string text)
        {
            var output = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (var c in text.ToUpperInvariant())
            {
                if (c == '-' || char.IsWhiteSpace(c)) continue;
                var v = Alphabet.IndexOf(c);
                if (v < 0) throw new FormatException("رمز غير صالح");
                buffer = (buffer << 5) | v;
                bits += 5;
                if (bits >= 8) { bits -= 8; output.Add((byte)(buffer >> bits)); }
                buffer &= (1 << bits) - 1;
            }
            return output.ToArray();
        }

        public static string Group(string s) =>
            string.Join("-", Enumerable.Range(0, (s.Length + 4) / 5).Select(i => s.Substring(i * 5, Math.Min(5, s.Length - i * 5))));
    }

    /// <summary>
    /// مفتاح التفعيل = [إصدار][تاريخ الانتهاء] + توقيع ECDSA على (البيانات + كود الجهاز).
    /// البرنامج يحمل المفتاح العام فقط، فلا يمكن توليد مفاتيح من داخله.
    /// </summary>
    public static class LicenseCodec
    {
        private static readonly DateTime Epoch = new DateTime(2020, 1, 1);

        public static string MachineCode(string machineGuid, string volume)
        {
            using (var sha = SHA256.Create())
                return Base32.Group(Base32.Encode(sha.ComputeHash(Encoding.UTF8.GetBytes("KONTROL|" + machineGuid + "|" + volume)).Take(10).ToArray()));
        }

        private static string Clean(string machineCode) =>
            new string(machineCode.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

        private static byte[] Message(byte[] payload, string machineCode) =>
            payload.Concat(Encoding.ASCII.GetBytes(Clean(machineCode))).ToArray();

        /// <summary>expires = null يعني ترخيص دائم.</summary>
        public static string Create(ECDsa privateKey, string machineCode, DateTime? expires)
        {
            var days = expires == null ? 0 : (int)(expires.Value.Date - Epoch).TotalDays;
            var payload = new byte[] { 1, (byte)(days >> 8), (byte)days };
            var signature = privateKey.SignData(Message(payload, machineCode), HashAlgorithmName.SHA256);
            return Base32.Group(Base32.Encode(payload.Concat(signature).ToArray()));
        }

        public static bool Verify(string publicKey, string machineCode, string licenseKey, out DateTime? expires)
        {
            expires = null;
            try
            {
                var key = Convert.FromBase64String((publicKey ?? "").Trim());
                var data = Base32.Decode(licenseKey ?? "");
                if (key.Length != 64 || data.Length != 67 || data[0] != 1) return false;
                using (var ecdsa = ECDsa.Create())
                {
                    ecdsa.ImportParameters(new ECParameters
                    {
                        Curve = ECCurve.NamedCurves.nistP256,
                        Q = new ECPoint { X = key.Take(32).ToArray(), Y = key.Skip(32).ToArray() }
                    });
                    var payload = data.Take(3).ToArray();
                    if (!ecdsa.VerifyData(Message(payload, machineCode), data.Skip(3).ToArray(), HashAlgorithmName.SHA256)) return false;
                }
                var days = (data[1] << 8) | data[2];
                if (days != 0) expires = Epoch.AddDays(days);
                return true;
            }
            catch (Exception e) when (e is FormatException || e is CryptographicException)
            {
                return false;
            }
        }
    }

    public interface ILicenseStore
    {
        /// <summary>كل النسخ المخزنة لقيمة ما (ريجستري وملف احتياطي).</summary>
        IEnumerable<string> ReadAll(string name);
        void Write(string name, string value);
    }

    public sealed class RegistryLicenseStore : ILicenseStore
    {
        private const string KeyPath = @"Software\MahmoudYoussef\Kontrol";

        private static string FilePath(string name) => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MahmoudYoussefKontrol", name + ".dat");

        private static string Protect(string v) => Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(v), null, DataProtectionScope.LocalMachine));

        private static string Unprotect(string v)
        {
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(v), null, DataProtectionScope.LocalMachine)); }
            catch (Exception e) when (e is FormatException || e is CryptographicException) { return "?"; } // عبث بالقيمة
        }

        public IEnumerable<string> ReadAll(string name)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                if (k?.GetValue(name) is string v) yield return Unprotect(v);
            string text = null;
            try { if (File.Exists(FilePath(name))) text = File.ReadAllText(FilePath(name)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            if (text != null) yield return Unprotect(text);
        }

        public void Write(string name, string value)
        {
            var data = Protect(value);
            using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue(name, data);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath(name)));
                File.WriteAllText(FilePath(name), data);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { } // مستخدم آخر أنشأ الملف
        }
    }

    public enum LicenseState { Licensed, Trial, Expired }

    public sealed class LicenseStatus
    {
        public LicenseState State;
        public DateTime? Expires;
        public TimeSpan Remaining;
        public bool CanRun => State != LicenseState.Expired;
    }

    public sealed class LicenseManager
    {
        public static readonly TimeSpan TrialLength = TimeSpan.FromDays(3);
        private readonly ILicenseStore _store;
        private readonly string _publicKey;

        public LicenseManager(ILicenseStore store, string publicKey, string machineCode)
        {
            _store = store;
            _publicKey = publicKey;
            MachineCode = machineCode;
        }

        public string MachineCode { get; }
        public bool ActivationAvailable => !string.IsNullOrWhiteSpace(_publicKey);

        public static string EmbeddedPublicKey()
        {
            using (var s = typeof(LicenseManager).Assembly.GetManifestResourceStream("public_key.txt"))
            using (var r = new StreamReader(s))
                return r.ReadToEnd().Trim();
        }

        public static string CurrentMachineCode()
        {
            string guid;
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
                       Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32))
            using (var k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                guid = k?.GetValue("MachineGuid") as string ?? Environment.MachineName;
            var drive = Path.GetPathRoot(Environment.SystemDirectory);
            GetVolumeInformation(drive, null, 0, out var serial, out _, out _, null, 0);
            return LicenseCodec.MachineCode(guid, serial.ToString("X8"));
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool GetVolumeInformation(string root, StringBuilder name, int nameSize, out uint serial,
            out uint maxComponent, out uint flags, StringBuilder fs, int fsSize);

        public LicenseStatus Check(DateTime utcNow)
        {
            // آخر وقت شوهد: لكشف إرجاع ساعة الجهاز
            var first = new List<long>();
            var last = new List<long>();
            var tampered = false;
            foreach (var v in _store.ReadAll("t"))
            {
                var p = v.Split('|');
                if (p.Length == 2 && long.TryParse(p[0], out var f) && long.TryParse(p[1], out var l)) { first.Add(f); last.Add(l); }
                else tampered = true;
            }
            var firstRun = first.Count == 0 ? utcNow.Ticks : first.Min();
            var lastSeen = last.Count == 0 ? utcNow.Ticks : last.Max();
            var rolledBack = utcNow.Ticks < lastSeen - TimeSpan.FromHours(1).Ticks;
            _store.Write("t", tampered ? "?" : firstRun + "|" + Math.Max(lastSeen, utcNow.Ticks));

            foreach (var key in _store.ReadAll("license"))
                if (LicenseCodec.Verify(_publicKey, MachineCode, key, out var expires))
                {
                    if (expires == null) return new LicenseStatus { State = LicenseState.Licensed };
                    var left = expires.Value.AddDays(1) - utcNow;
                    if (left > TimeSpan.Zero && !rolledBack)
                        return new LicenseStatus { State = LicenseState.Licensed, Expires = expires, Remaining = left };
                }

            var remaining = new DateTime(firstRun) + TrialLength - utcNow;
            return tampered || rolledBack || remaining <= TimeSpan.Zero
                ? new LicenseStatus { State = LicenseState.Expired }
                : new LicenseStatus { State = LicenseState.Trial, Remaining = remaining };
        }

        public bool Activate(string licenseKey, DateTime utcNow)
        {
            if (!LicenseCodec.Verify(_publicKey, MachineCode, licenseKey, out var expires)) return false;
            if (expires != null && expires.Value.AddDays(1) <= utcNow) return false;
            _store.Write("license", licenseKey.Trim());
            return true;
        }
    }

    public static class Password
    {
        public static string Hash(string password)
        {
            using (var d = new Rfc2898DeriveBytes(password, 16, 100000, HashAlgorithmName.SHA256))
                return Convert.ToBase64String(d.Salt) + ":" + Convert.ToBase64String(d.GetBytes(32));
        }

        public static bool Verify(string password, string stored)
        {
            var p = (stored ?? "").Split(':');
            if (p.Length != 2) return false;
            using (var d = new Rfc2898DeriveBytes(password, Convert.FromBase64String(p[0]), 100000, HashAlgorithmName.SHA256))
            {
                var a = d.GetBytes(32);
                var b = Convert.FromBase64String(p[1]);
                var diff = a.Length ^ b.Length;
                for (var i = 0; i < a.Length && i < b.Length; i++) diff |= a[i] ^ b[i];
                return diff == 0;
            }
        }
    }
}
