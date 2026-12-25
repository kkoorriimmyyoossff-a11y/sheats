using System;

namespace Kontrol.Core
{
    /// <summary>
    /// تحويل العدد إلى حروف، نقلاً حرفياً عن دالة NoToTxt في كود الشيتات الأصلي
    /// حتى تطابق "المجموع بالحروف" ما تكتبه الشهادات عندهم تماماً.
    /// </summary>
    public static class ArabicWords
    {
        private static readonly string[] Hundreds =
            { "", "مائة", "مائتان", "ثلاثمائة", "أربعمائة", "خمسمائة", "ستمائة", "سبعمائة", "ثمانمائة", "تسعمائة" };
        private static readonly string[] Tens =
            { "", " عشر", "عشرون", "ثلاثون", "أربعون", "خمسون", "ستون", "سبعون", "ثمانون", "تسعون" };
        private static readonly string[] Ones =
            { "", "واحد", "اثنان", "ثلاثة", "أربعة", "خمسة", "ستة", "سبعة", "ثمانية", "تسعة" };

        /// <summary>يكتب العدد بكلمات مع الوحدة، مثل: فقط خمسمائة درجة من مائة.</summary>
        public static string Amount(decimal number, string unit = "درجة", string subUnit = " من مائة")
        {
            if (number > 999999999999.99m) return "";
            var remark = "فقط ";
            if (number < 0) { number = -number; remark = "يتبقى لكم "; }
            if (number == 0) return "صفر";

            number = Math.Round(number, 2);
            var text = ((long)Math.Truncate(number)).ToString("000000000000") + "." +
                       ((int)Math.Round((number - Math.Truncate(number)) * 100m)).ToString("00");
            var myAnd = " و";
            string billion = "", million = "", thousand = "", hundredPart = "", fraction = "";

            for (var i = 0; i < 15; i += 3)
            {
                var group = i < 12 ? text.Substring(i, 3) : "0" + text.Substring(i + 2 - 1, 2);
                if (int.Parse(group) <= 0) continue;
                var d1 = group[0] - '0';
                var d2 = group[1] - '0';
                var d3 = group[2] - '0';
                var lastTwo = group.Substring(1, 2);
                var my100 = Hundreds[d1];
                var my1 = Ones[d3];
                var my10 = Tens[d2];
                if (lastTwo == "11") my10 = "إحدى عشر";
                if (lastTwo == "12") my10 = "إثنى عشر";
                if (lastTwo == "10") my10 = "عشرة";
                if (d1 > 0 && int.Parse(lastTwo) > 0) my100 += myAnd;
                if (d3 > 0 && d2 > 1) my1 += myAnd;
                var getTxt = my100 + my1 + my10;
                if (d3 == 1 && d2 == 1) getTxt = d1 == 0 ? "إحدى عشر" : my100 + "إحدى عشر";
                if (d3 == 2 && d2 == 1) getTxt = d1 == 0 ? "إثنى عشر" : my100 + "إثنى عشر";

                var value = int.Parse(group);
                switch (i)
                {
                    case 0:
                        billion = value > 10 ? getTxt + " مليار" : getTxt + " مليارات";
                        if (value == 1) billion = " مليون".Replace("مليون", "مليار");
                        if (value == 2) billion = " ملياران";
                        break;
                    case 3:
                        million = value > 10 ? getTxt + " مليون" : getTxt + " ملايين";
                        if (value == 1) million = " مليون";
                        if (value == 2) million = " مليونان";
                        break;
                    case 6:
                        thousand = value > 10 ? getTxt + " ألف" : getTxt + " آلاف";
                        if (d3 == 1) thousand = " ألف";
                        if (d3 == 2) thousand = " ألفان";
                        break;
                    case 9: hundredPart = getTxt; break;
                    case 12: fraction = getTxt; break;
                }
            }

            if (billion != "" && (million != "" || thousand != "" || hundredPart != "")) billion += myAnd;
            if (million != "" && (thousand != "" || hundredPart != "")) million += myAnd;
            if (thousand != "" && hundredPart != "") thousand += myAnd;

            if (fraction != "")
            {
                if (billion != "" || million != "" || thousand != "" || hundredPart != "")
                    return remark + billion + million + thousand + hundredPart + " " + unit + myAnd + fraction + " " + subUnit;
                return remark + fraction + " " + subUnit;
            }
            return remark + billion + million + thousand + hundredPart + " " + unit;
        }

        /// <summary>صيغة الشهادات: المجموع بالحروف متبوعاً بـ"لا غير".</summary>
        public static string TotalWords(decimal total) => Amount(total) + " لا غير";
    }
}
