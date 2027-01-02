using System.IO;
using Kontrol.Core;
using Xunit;

namespace Kontrol.Tests
{
    /// <summary>
    /// ملف JSON المُصدَّر لتطبيق الهاتف: لقطة قراءة فقط فيها كل الصفوف والرصد الخام
    /// والنتائج، وبلا كلمات سر أو بيانات تفعيل.
    /// </summary>
    public class MobileExportTests
    {
        [Fact]
        public void JsonSnapshotIncludesRawScoresAllGradesAndNoPassword()
        {
            var db = new Database(Path.Combine(Temp.Folder(), "mobile.db"));
            db.School = new SchoolInfo
            {
                Governorate = "مطروح", School = "يونس جاب الله", Year = "2026/2027",
                Observers = "أحلام عوض\nمحمد فؤاد"
            };
            db.Set("password", "secret-hash-should-never-travel");
            var student = new Student { Name = "ابراهيم الشاذلي", Grade = 2, SeatNumber = 1, Committee = 1 };
            db.Save(student);
            db.SetMark(student.Id, "arabic", 1, "hw", Mark.Of(4));
            db.SetMark(student.Id, "arabic", 1, Components.Exam, Mark.Absent);

            var json = MobileExport.Build(db);

            Assert.Contains("\"format\":\"kontrol-mobile\"", json);
            Assert.Contains("\"version\":1", json);
            Assert.Contains("يونس جاب الله", json);
            Assert.Contains("أحلام عوض", json);
            Assert.Contains("ابراهيم الشاذلي", json);
            Assert.Contains("\"grade\":6", json);              // كل الصفوف الستة
            Assert.Contains("\"component\":\"hw\"", json);     // الرصد الخام بمكوناته
            Assert.Contains("\"value\":\"4\"", json);
            Assert.Contains("\"value\":\"غ\"", json);          // الغائب كما هو
            Assert.Contains("\"components\":[{", json);       // تعريف المكونات والنهايات
            Assert.Contains("\"results\":[{", json);          // نتائج الفترات الثلاث
            Assert.Contains("\"committees\":[{", json);       // اللجان وأعدادها
            Assert.DoesNotContain("secret-hash-should-never-travel", json);
            Assert.DoesNotContain("\"password\"", json);

            var path = Path.Combine(Temp.Folder(), "mobile.json");
            MobileExport.Save(db, path);
            Assert.Equal(json, File.ReadAllText(path, System.Text.Encoding.UTF8));
            db.Dispose();
        }
    }
}
