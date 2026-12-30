using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

namespace Kontrol.Core
{
    /// <summary>طريقة فرز وترتيب التلاميذ الثابتة في كل الشاشات والمطبوعات (تُضبط من زر الفرز فقط).</summary>
    public enum StudentSortMode
    {
        Alphabetical,
        BoysFirst,
        GirlsFirst
    }

    public sealed class Student
    {
        public long Id { get; set; }
        /// <summary>رقم تسلسلي للعرض في الجداول فقط (لا يُحفظ).</summary>
        public int Seq { get; set; }
        public int Grade { get; set; } = 1;
        public string Name { get; set; } = "";
        public string Class { get; set; } = "";
        public string Gender { get; set; } = "";
        public string Religion { get; set; } = "مسلم";
        public string Status { get; set; } = "منقول";
        public string NationalId { get; set; } = "";
        /// <summary>الرقم السرى للفصل الأول (نصف العام).</summary>
        public string Code { get; set; } = "";
        /// <summary>الرقم السرى للفصل الثاني (آخر العام) — منفصل تماماً عن الأول.</summary>
        public string Code2 { get; set; } = "";
        /// <summary>تلميذ دمج (مدمج) — صفة مستقلة عن حالة القيد، تُعلَّم بمربع اختيار.</summary>
        public bool Merge { get; set; }
        /// <summary>الاسم كما يُطبع في كشوف النداء: يتبعه «(دمج)» لتلميذ الدمج.</summary>
        public string DisplayName => Merge ? Name + " (دمج)" : Name;
        public int SeatNumber { get; set; }
        public int Committee { get; set; }
        public int Desk { get; set; }
        public string Guardian { get; set; } = "";
        public string Address { get; set; } = "";

        public static DateTime? BirthDate(string nationalId)
        {
            var id = Mark.NormalizeDigits(nationalId ?? "").Trim();
            if (id.Length != 14 || !id.All(char.IsDigit) || (id[0] != '2' && id[0] != '3')) return null;
            var text = (id[0] == '3' ? "20" : "19") + id.Substring(1, 6);
            return DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? d : (DateTime?)null;
        }

        /// <summary>الرقم قبل الأخير: فردي ذكر، زوجي أنثى.</summary>
        public static string GenderFromNationalId(string nationalId) =>
            BirthDate(nationalId) == null ? "" : (Mark.NormalizeDigits(nationalId).Trim()[12] - '0') % 2 == 1 ? "ذكر" : "أنثى";

        public static (int Years, int Months, int Days)? Age(string nationalId, DateTime on)
        {
            var b = BirthDate(nationalId);
            if (b == null || b > on) return null;
            var months = (on.Year - b.Value.Year) * 12 + on.Month - b.Value.Month;
            if (b.Value.AddMonths(months) > on) months--;
            return (months / 12, months % 12, (on - b.Value.AddMonths(months)).Days);
        }
    }

    public sealed class SchoolInfo
    {
        public string Governorate { get; set; } = "";
        public string Administration { get; set; } = "";
        public string Directorate { get; set; } = "";
        public string School { get; set; } = "";
        public string Manager { get; set; } = "";
        public string ControlHead { get; set; } = "";
        /// <summary>مسئول الحاسب الآلي (يوقع على الشهادات والبيانات والإحصاءات).</summary>
        public string ComputerTeacher { get; set; } = "";
        /// <summary>رئيس لجان الامتحانات (يوقّع على سجلات الكنترول).</summary>
        public string CommitteesHead { get; set; } = "";
        /// <summary>مسئول أمن اللجنة.</summary>
        public string SecurityOfficer { get; set; } = "";
        /// <summary>النوبتجي المستلم.</summary>
        public string NightGuard { get; set; } = "";
        /// <summary>أعضاء لجنة الكنترول (كل اسم في سطر).</summary>
        public string ControlMembers { get; set; } = "";
        /// <summary>ملاحظو اللجان (كل اسم في سطر) — مصدر توزيع الملاحظين.</summary>
        public string Observers { get; set; } = "";
        /// <summary>مراقبو الأدوار (كل اسم في سطر).</summary>
        public string FloorSupervisors { get; set; } = "";

        public List<string> ControlMemberList() => SplitNames(ControlMembers);
        public List<string> ObserverList() => SplitNames(Observers);
        public List<string> FloorSupervisorList() => SplitNames(FloorSupervisors);

        private static List<string> SplitNames(string raw) =>
            (raw ?? "").Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x != "").ToList();
        public string Year { get; set; } = "2026/2027";
        public int SchoolDaysTerm1 { get; set; } = 106;
        public int SchoolDaysTerm2 { get; set; } = 65;
        /// <summary>اسم المادة الاختيارية الأولى (البيانات I9). فارغ = غير مفعلة.</summary>
        public string Optional1Name { get; set; } = "";
        /// <summary>اسم المادة الاختيارية الثانية (البيانات K9). فارغ = غير مفعلة.</summary>
        public string Optional2Name { get; set; } = "";
        /// <summary>مقر اللجنة (يظهر على أرقام الجلوس وكشوف المناداة).</summary>
        public string CommitteeLocation { get; set; } = "";
        /// <summary>أول رقم جلوس للدور الثاني. صفر = يبدأ من 1.</summary>
        public int SecondRoundSeatStart { get; set; }
        /// <summary>تاريخ بداية امتحانات الدور الثاني (يظهر في إخطار ولي الأمر).</summary>
        public DateTime SecondRoundDate { get; set; } = new DateTime(2026, 9, 1);
    }
}
