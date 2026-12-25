using System;
using System.Globalization;
using System.Text;

namespace Kontrol.Core
{
    /// <summary>خانة درجة: فارغة أو غائب أو رقم.</summary>
    public readonly struct Mark : IEquatable<Mark>
    {
        public const string AbsentText = "غ";
        private readonly byte _state;
        private readonly decimal _value;

        private Mark(byte state, decimal value) { _state = state; _value = value; }

        public static readonly Mark Empty = default;
        public static readonly Mark Absent = new Mark(2, 0);
        public static Mark Of(decimal v) => new Mark(1, v);

        public bool IsEmpty => _state == 0;
        public bool IsAbsent => _state == 2;
        public bool IsNumber => _state == 1;
        public bool IsNumberOrAbsent => _state != 0;
        /// <summary>الغائب والفارغ يحسبان صفراً في الجمع (مثل SUM في الشيتات).</summary>
        public decimal Value => _value;

        public override string ToString() =>
            IsEmpty ? "" : IsAbsent ? AbsentText : _value.ToString("0.##", CultureInfo.InvariantCulture);

        public bool Equals(Mark o) => _state == o._state && _value == o._value;
        public override bool Equals(object o) => o is Mark m && Equals(m);
        public override int GetHashCode() => _state ^ _value.GetHashCode();

        public static string NormalizeDigits(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s)
            {
                if (c >= '٠' && c <= '٩') sb.Append((char)('0' + c - '٠'));
                else if (c >= '۰' && c <= '۹') sb.Append((char)('0' + c - '۰'));
                else if (c == '٫' || c == ',') sb.Append('.');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>يقبل الأرقام العربية و"غ". يرفض السالب وما فوق النهاية العظمى وغير مضاعفات ربع الدرجة.</summary>
        public static bool TryParse(string text, decimal max, out Mark mark, out string error)
        {
            error = null;
            mark = Empty;
            var s = NormalizeDigits((text ?? "").Trim());
            if (s.Length == 0) return true;
            if (s == AbsentText || s == "غـ" || s == "غائب") { mark = Absent; return true; }
            if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v))
                error = "اكتب رقماً أو (غ) للغائب";
            else if (v > max) error = $"الدرجة أكبر من النهاية العظمى ({max:0})";
            else if (v * 4 != decimal.Truncate(v * 4)) error = "الكسور المسموحة ربع ونصف وثلاثة أرباع فقط";
            else { mark = Of(v); return true; }
            return false;
        }

        /// <summary>تحليل خانة الرصد: رقم أو «غ» أو «اجتاز»/«لم يجتز» فقط، وما عداها مرفوض.</summary>
        public static bool TryParseEntry(string text, decimal max, out Mark mark, out string error)
        {
            error = null;
            mark = Empty;
            var s = NormalizeDigits((text ?? "").Trim());
            if (s.Length == 0) return true;
            if (s == "اجتاز") { mark = Of(max); return true; }
            if (s == "لم يجتز" || s == "لم يجتاز") { mark = Of(0); return true; }
            return TryParse(s, max, out mark, out error);
        }

        public static Mark FromStorage(string s) =>
            string.IsNullOrEmpty(s) ? Empty : s == AbsentText ? Absent : Of(decimal.Parse(s, CultureInfo.InvariantCulture));
    }
}
