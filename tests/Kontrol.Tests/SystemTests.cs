using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Kontrol.Core;
using Kontrol.KeyGen;
using Xunit;

namespace Kontrol.Tests
{
    internal static class Temp
    {
        public static string Folder()
        {
            var f = Path.Combine(Path.GetTempPath(), "kontrol-tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(f);
            return f;
        }

        public static string Repository()
        {
            var d = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Directory.Build.props"))) d = d.Parent;
            return d.FullName;
        }
    }

    public class LicenseTests
    {
        private sealed class MemoryStore : ILicenseStore
        {
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public IEnumerable<string> ReadAll(string name) => Values.TryGetValue(name, out var v) ? new[] { v } : new string[0];
            public void Write(string name, string value) => Values[name] = value;
        }

        private static readonly DateTime Now = new DateTime(2027, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        private static readonly string Machine = LicenseCodec.MachineCode("guid", "volume");

        [Fact]
        public void TrialLastsThreeDaysAndClockRollbackEndsIt()
        {
            var store = new MemoryStore();
            var manager = new LicenseManager(store, "", Machine);
            Assert.Equal(LicenseState.Trial, manager.Check(Now).State);
            Assert.Equal(LicenseState.Trial, manager.Check(Now.AddDays(2.9)).State);
            Assert.Equal(LicenseState.Expired, manager.Check(Now.AddDays(1)).State); // الساعة رجعت
            Assert.Equal(LicenseState.Expired, manager.Check(Now.AddDays(3.1)).State);
        }

        [Fact]
        public void KeyWorksOnlyOnItsMachineAndUntilItsDate()
        {
            using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                var store = new MemoryStore();
                var manager = new LicenseManager(store, KeyFile.PublicKey(key), Machine);
                var other = LicenseCodec.Create(key, LicenseCodec.MachineCode("x", "y"), null);
                Assert.False(manager.Activate(other, Now));

                var yearly = LicenseCodec.Create(key, Machine, Now.AddDays(365));
                var tampered = (yearly[0] == 'A' ? "B" : "A") + yearly.Substring(1);
                Assert.False(manager.Activate(tampered, Now));
                Assert.False(manager.Activate("كلام", Now));
                Assert.True(manager.Activate(yearly, Now));
                Assert.Equal(LicenseState.Licensed, manager.Check(Now.AddDays(300)).State);
                Assert.Equal(LicenseState.Expired, manager.Check(Now.AddDays(400)).State);

                Assert.True(manager.Activate(LicenseCodec.Create(key, Machine, null), Now));
                Assert.Equal(LicenseState.Licensed, manager.Check(Now.AddDays(4000)).State);
            }
        }

        [Fact]
        public void PrivateKeyFileNeedsItsPassword()
        {
            var path = Path.Combine(Temp.Folder(), "k.kgkey");
            using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                KeyFile.Save(key, "correct-password", path);
                Assert.Equal(KeyFile.PublicKey(key), KeyFile.PublicKey(KeyFile.Load("correct-password", path)));
                Assert.Throws<CryptographicException>(() => KeyFile.Load("wrong-password", path));
            }
        }

        [Fact]
        public void RegistryStoreRoundTrip()
        {
            var store = new RegistryLicenseStore();
            store.Write("unit-test", "value");
            Assert.All(store.ReadAll("unit-test"), v => Assert.Equal("value", v));
            Assert.NotEmpty(store.ReadAll("unit-test"));
            Assert.Equal(19, LicenseManager.CurrentMachineCode().Length);
        }
    }

    public class DataTests
    {
        [Fact]
        public void BackupWipeRestore()
        {
            var folder = Temp.Folder();
            using (var db = new Database(Path.Combine(folder, "k.db")))
            {
                db.Set("password", Password.Hash("secret1"));
                var s = new Student { Grade = 2, Name = "تلميذ اختبار" };
                db.Save(s);
                db.SetMark(s.Id, "arabic", 1, Components.Exam, Mark.Of(55.5m));
                var backup = Path.Combine(folder, "b.ctlbak");
                db.BackupTo(backup);
                Assert.False(db.WipeAll("wrong"));
                Assert.Single(db.Students(2));
                Assert.True(db.WipeAll("secret1"));
                Assert.Empty(db.Students(2));
                Assert.NotEmpty(Directory.GetFiles(Path.Combine(folder, "Backups")));
                db.Restore(backup);
                Assert.Equal(55.5m, db.Scores(2)[s.Id]["arabic", 1, Components.Exam].Value);
                var junk = Path.Combine(folder, "junk.ctlbak");
                File.WriteAllText(junk, "");
                Assert.Throws<InvalidDataException>(() => db.Restore(junk));
            }
        }

        [Fact]
        public void LicenseRoundTripAndMachineBinding()
        {
            using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                var q = key.ExportParameters(false).Q;
                var pub = Convert.ToBase64String(q.X.Concat(q.Y).ToArray());
                Assert.Equal(64, Convert.FromBase64String(pub).Length);
                var machine = LicenseCodec.MachineCode("test-guid-1", "1234ABCD");
                var permanent = LicenseCodec.Create(key, machine, null);
                Assert.True(LicenseCodec.Verify(pub, machine, permanent, out var exp) && exp == null);
                Assert.False(LicenseCodec.Verify(pub, LicenseCodec.MachineCode("other-guid", "XXXX0000"), permanent, out _));
                var exp30 = LicenseCodec.Create(key, machine, DateTime.UtcNow.Date.AddDays(30));
                Assert.True(LicenseCodec.Verify(pub, machine, exp30, out var exp2)
                    && exp2 != null && (exp2.Value.Date - DateTime.UtcNow.Date).TotalDays == 30);
                Assert.False(LicenseCodec.Verify(pub, machine, permanent + "X", out _));
            }
        }

        [Theory]
        [InlineData("كنترول.xlsx", new[] { 171, 193, 188, 198, 185, 154 })] // بلا عناوين الأقسام الوهمية (محولون/باقون)
        [InlineData("اسماء التلاميذ كنترول.xlsx", new[] { 171, 193, 188, 198, 185, 154 })]
        [InlineData("أسماء التلاميذ.xlsx", new[] { 162, 188, 185, 193, 182, 149 })]
        public void ImportsTheSchoolFiles(string file, int[] counts)
        {
            // ملفات المدرسة الحقيقية لا تُرفع مع الريبو (بيانات تلاميذ)؛ الاختبار يعمل عند وجودها على القرص فقط
            var path = Path.Combine(Temp.Repository(), file);
            if (!File.Exists(path)) return;
            var students = ExcelIO.ReadStudents(path, 1);
            Assert.Equal(counts, Enumerable.Range(1, 6).Select(g => students.Count(s => s.Grade == g)).ToArray());
            if (file == "كنترول.xlsx")
            {
                Assert.True(students.Count(s => Student.BirthDate(s.NationalId) != null) > students.Count * 0.95);
                Assert.True(students.Count(s => s.Code != "") > students.Count * 0.95);
            }
        }

        [Fact]
        public void MarksTemplateRoundTripAndAllOrNothing()
        {
            var folder = Temp.Folder();
            using (var db = new Database(Path.Combine(folder, "k.db")))
            {
                var a = new Student { Grade = 4, Name = "الأول للاختبار" };
                var b = new Student { Grade = 4, Name = "الثاني للاختبار" };
                db.Save(a);
                db.Save(b);
                var subject = Grades.Find(4, "math");
                var path = Path.Combine(folder, "t.xlsx");
                ExcelIO.WriteMarksTemplate(db, 4, subject, 1, path);
                using (var book = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var sheet = book.Worksheet(1);
                    sheet.Cell(3, 10).Value = 50;   // الامتحان
                    sheet.Cell(4, 10).Value = 61;   // خطأ
                    book.Save();
                }
                Assert.Throws<InvalidOperationException>(() => ExcelIO.ImportMarks(db, path));
                Assert.Empty(db.Scores(4));
                using (var book = new ClosedXML.Excel.XLWorkbook(path))
                {
                    book.Worksheet(1).Cell(4, 10).Value = "غ";
                    book.Save();
                }
                Assert.Equal(2, ExcelIO.ImportMarks(db, path));
                Assert.Equal(2, db.Scores(4).Count);
            }
        }

        [Fact]
        public void SeatsAndCommittees()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                foreach (var n in new[] { "ياسر", "أحمد", "منى" })
                    db.Save(new Student { Grade = 1, Name = n, Gender = n == "منى" ? "أنثى" : "ذكر" });
                db.AssignCommittees(1, 100, new[] { 3 });
                var list = db.Students(1);
                Assert.Equal(new[] { "أحمد", "منى", "ياسر" }, list.Select(s => s.Name).ToArray());
                Assert.Equal(new[] { 100, 101, 102 }, list.Select(s => s.SeatNumber).ToArray());
                Assert.Equal(new[] { 1, 1, 1 }, list.Select(s => s.Committee).ToArray());
                Assert.Equal(new[] { 1, 2, 3 }, list.Select(s => s.Desk).ToArray());
            }
        }
    }
}
