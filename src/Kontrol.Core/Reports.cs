using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;

namespace Kontrol.Core
{
    public enum Period { MidYear, Annual, SecondRound }

    public sealed class ResultRow
    {
        public Student Student;
        public StudentResult Result;
        /// <summary>نتيجة الدور الثاني المختصرة (ناجح/راسب وباق للإعادة/.../غير مكتمل).</summary>
        public string SecondRound = "";
        /// <summary>القرار النهائي الكامل (BK في "نتيجة دور ثان").</summary>
        public string FinalDecision = "";
        /// <summary>مجموع أيام الغياب المرصودة (فارغ إن لم يُرصد غياب).</summary>
        public int? AbsenceDays;
        /// <summary>مفاتيح المواد التي رُصدت لها درجة في تاب «الدور الثاني» بشاشة الرصد (الترم ٣).</summary>
        public HashSet<string> SecondRoundKeys = new HashSet<string>();
    }

    /// <summary>عدّات مستويات مادة واحدة في إحصاء مستويات المواد.</summary>
    public sealed class SubjectLevelStat
    {
        public Subject Subject;
        /// <summary>الدين والأنشطة: تصنيف اجتاز/لم يجتز بدل مستويات التقدير.</summary>
        public bool PassFail;
        public int Present;
        public int Absent;
        public int Exceeds;
        public int HasSkills;
        public int NeedsSupport;
        public int NotMastered;
        public int Passed;
        public int NotPassed;
    }

    public static class Results
    {
        public static List<ResultRow> Build(Database db, int grade, Period period)
        {
            var scores = db.Scores(grade);
            var absences = db.Absences(grade);
            var school = db.School;
            var configs = db.SubjectConfigs(grade);
            var days1 = school.SchoolDaysTerm1;
            var days2 = school.SchoolDaysTerm2;
            var totalDays = days1 + days2;
            var rows = db.Students(grade).Select(s =>
            {
                if (!scores.TryGetValue(s.Id, out var set)) set = new ScoreSet();
                decimal? attendance = null;
                if (period == Period.MidYear)
                {
                    if (absences.TryGetValue((s.Id, 1), out var a1) && days1 > 0)
                        attendance = (days1 - a1) * 100m / days1;
                }
                else
                {
                    var has1 = absences.TryGetValue((s.Id, 1), out var a1);
                    var has2 = absences.TryGetValue((s.Id, 2), out var a2);
                    if ((has1 || has2) && totalDays > 0) attendance = (totalDays - a1 - a2) * 100m / totalDays;
                }

                var result = period == Period.MidYear
                    ? GradeEngine.MidYear(grade, set, school, s.Religion, attendance, configs)
                    : GradeEngine.Annual(grade, set, school, s.Religion, attendance, configs);
                var row = new ResultRow { Student = s, Result = result };
                if (period == Period.MidYear)
                {
                    if (absences.ContainsKey((s.Id, 1))) row.AbsenceDays = absences[(s.Id, 1)];
                }
                else
                {
                    var hasA = absences.ContainsKey((s.Id, 1)) || absences.ContainsKey((s.Id, 2));
                    if (hasA) row.AbsenceDays = absences.TryGetValue((s.Id, 1), out var ad1) ? ad1 : 0;
                    if (hasA) row.AbsenceDays = (row.AbsenceDays ?? 0) + (absences.TryGetValue((s.Id, 2), out var ad2) ? ad2 : 0);
                }
                if (period != Period.MidYear)
                {
                    row.SecondRound = GradeEngine.SecondRound(result, set, grade, s.Status);
                    var decision = GradeEngine.FinalDecision(result, set, grade, s.Status);
                    // قبل رصد درجات الدور الثاني لا قرار نهائي بعد (يظهر "غير مكتمل" في ملاحظات الجدول فقط)
                    row.FinalDecision = decision == "غير مكتمل" ? "" : decision;
                    if (period == Period.SecondRound)
                    {
                        // درجات الدور الثاني القليلة مصدرها تاب «الدور الثاني» في شاشة الرصد
                        foreach (var subject in Grades.SubjectsFor(grade, school, s.Religion))
                            if (!set[subject.Key, 3, Components.Total].IsEmpty) row.SecondRoundKeys.Add(subject.Key);
                        ApplySecondRound(result, set);
                    }
                }
                return row;
            }).ToList();
            GradeEngine.Rank(rows.Select(r => r.Result));
            return rows;
        }

        /// <summary>
        /// عدّ مستويات كل مادة كما في "احصاء مواد نصف/اخر": تُستبعد النتائج غير المكتملة الرصد،
        /// ويُحسب الغائب من التقدير "غ". الدين والأنشطة بتصنيف اجتاز/لم يجتز/غ كما في الإكسل.
        /// </summary>
        public static List<SubjectLevelStat> CountSubjectLevels(int grade, IReadOnlyList<ResultRow> rows, SchoolInfo school = null, IReadOnlyList<SubjectConfig> configs = null)
        {
            var result = new List<SubjectLevelStat>();
            foreach (var subject in Grades.DisplaySubjects(grade, school, configs))
            {
                var stat = new SubjectLevelStat
                {
                    Subject = subject,
                    PassFail = subject.Kind == SubjectKind.Religion || subject.Kind == SubjectKind.Activity
                };
                foreach (var row in rows)
                {
                    var s = Grades.FindResult(row.Result, subject);
                    if (s == null || !s.Complete) continue;
                    if (s.Level == Levels.Absent || s.Score.IsAbsent) { stat.Absent++; continue; }
                    stat.Present++;
                    if (stat.PassFail)
                    {
                        if (s.Level == Levels.Passed) stat.Passed++; else stat.NotPassed++;
                    }
                    else switch (Levels.BandOf(s.Level))
                    {
                        case Levels.ExceedsExpectations: stat.Exceeds++; break;
                        case Levels.HasSkills: stat.HasSkills++; break;
                        case Levels.NeedsSupport: stat.NeedsSupport++; break;
                        case Levels.NotMastered: stat.NotMastered++; break;
                    }
                }
                result.Add(stat);
            }
            return result;
        }

        /// <summary>
        /// نتيجة ما بعد الدور الثاني: درجة الدور الثاني تحل محل متوسط الفصلين في المادة الراسب فيها
        /// (كما في "درجات دور ثان" و"شهادات ثانى")، والتقدير منها بحد النجاح نفسه.
        /// </summary>
        private static void ApplySecondRound(StudentResult result, ScoreSet set)
        {
            if (result.Outcome != Outcome.SecondRound) return;
            foreach (var s in result.Subjects)
            {
                var m = set[s.Subject.Key, 3, Components.Total];
                if (m.IsEmpty)
                {
                    if (s.Failed) s.Complete = false;
                    continue;
                }
                s.Score = m;
                s.Complete = true;
                s.Level = m.IsAbsent ? Levels.Absent
                    : s.Subject.Kind == SubjectKind.Core || s.Subject.Kind == SubjectKind.Language ? Levels.Of(m.Value, s.Subject.MaxTotal)
                    : m.Value < s.Subject.PassMark ? Levels.NotPassed : Levels.Passed;
                s.Procedure = Levels.ProcedureOf(s.Level,
                    s.Subject.Kind == SubjectKind.Religion || s.Subject.Kind == SubjectKind.Activity);
            }
            result.Outcome = result.Subjects.Any(s => !s.Complete) ? Outcome.Incomplete
                : result.Subjects.Any(s => s.Failed) ? Outcome.SecondRound
                : Outcome.Passed;
        }

        /// <summary>الأعمدة الفرعية لمادة في الشيت (مفتاح العمود، مجموعة الفترة فوقه، عنوانه الفرعي، نهايته العظمى المعروضة) بنفس ترتيب قيم الصفوف في ToTable.</summary>
        private static List<(string Key, string Group, string Sub, string Max)> SubjectSubs(int grade, bool mid, bool secondRound, Subject s)
        {
            string Mx(decimal d) => d.ToString("0.##", CultureInfo.InvariantCulture);
            var cw = Mx(s.MaxTotal * 0.4m);
            var ex = Mx(s.MaxTotal * 0.6m);
            var tot = Mx(s.MaxTotal);
            var list = new List<(string, string, string, string)>();
            void S(string key, string group, string sub, string max = "") => list.Add((key, group, sub, max));
            if (!s.HasExam)
            {
                if (mid) S(s.Key + "_total", "", "الدرجة", tot);
                else
                {
                    S(s.Key + "_total1", "الفصل الأول", "الدرجة", tot);
                    S(s.Key + "_total2", "الفصل الثاني", "الدرجة", tot);
                    S(s.Key + "_sum", "مجموع الفصلين", "");
                    S(s.Key + "_final", secondRound ? "الدرجة النهائية" : "متوسط الفصلين", "", tot);
                }
            }
            else if (mid)
            {
                S(s.Key + "_file", "", "ملف التقييم", cw);
                S(s.Key + "_exam", "", "امتحان", ex);
                S(s.Key + "_total", "", "المجموع", tot);
            }
            else
            {
                S(s.Key + "_file1", "الفصل الأول", "ملف التقييم", cw);
                S(s.Key + "_exam1", "الفصل الأول", "امتحان", ex);
                S(s.Key + "_total1", "الفصل الأول", "المجموع", tot);
                S(s.Key + "_file2", "الفصل الثاني", "ملف التقييم", cw);
                S(s.Key + "_exam2", "الفصل الثاني", "امتحان", ex);
                S(s.Key + "_total2", "الفصل الثاني", "المجموع", tot);
                S(s.Key + "_sum", "مجموع الفصلين", "", Mx(s.MaxTotal * 2m));
                S(s.Key + "_final", secondRound ? "الدرجة النهائية" : "متوسط الفصلين", "", tot);
            }
            S(s.Key + "_level", "", "التقدير");
            S(s.Key + "_proc", "", "الإجراء");
            return list;
        }

        /// <summary>لاحقة عمود إشارة السقوط في جدول الشاشة («مفتاح العمود» + هذه اللاحقة).</summary>
        public const string AlarmSuffix = "!fail";

        /// <summary>مجموعة ترويسة شاشة الشيت: اسم المادة خلية كبيرة واحدة فوق خلاياها الفرعية (Title فارغ للعمود المفرد الممتد بالصفين).</summary>
        public sealed class SheetHeaderGroup
        {
            public string Title = "";
            public readonly List<(string Group, string Text)> Subs = new List<(string, string)>();
        }

        /// <summary>رأس عمود في شاشة الشيت: الشريط العلوي + اسم المادة + عنوان العمود (مع النهايات) — بنفس ترتيب الـPDF.</summary>
        public sealed class SheetHeadCell
        {
            public string Band = "";
            public string Subject = "";
            public string Sub = "";
            public bool Single => Band == "" && Subject == "";
        }

        /// <summary>رؤوس أعمدة شاشة الشيت من نفس تعريف أعمدة المطبوع، بلا أي اختلاف في الترتيب.</summary>
        public static List<SheetHeadCell> SheetHead(IReadOnlyList<SheetColumn> cols) =>
            cols.Select(c => new SheetHeadCell { Band = c.Band, Subject = c.Subject, Sub = c.SubText }).ToList();

        /// <summary>
        /// جدول الشيت في الشاشة من نفس تعريف أعمدة الـPDF: نفس الأعمدة ونفس الترتيب ونفس القيم النصية،
        /// فما يظهر على الشاشة هو نفسه ما يُطبع حرفاً بحرف (بما في ذلك الأعمدة الفاضية).
        /// </summary>
        public static DataTable SheetTable(IReadOnlyList<SheetColumn> cols, IEnumerable<ResultRow> rows)
        {
            var table = new DataTable();
            // أعمدة إشارة السقوط: عمود خفي لكل مادة تُطوَّق درجتها بدائرة إذا رسب التلميذ فيها
            foreach (var c in cols)
            {
                table.Columns.Add(c.Key).Caption = c.SubText;
                if (c.Alarm != null) table.Columns.Add(c.Key + AlarmSuffix);
            }
            var seq = 0;
            foreach (var row in rows)
            {
                seq++;
                var values = new object[table.Columns.Count];
                var at = 0;
                for (var i = 0; i < cols.Count; i++)
                {
                    values[at++] = cols[i].Value == null ? "" : cols[i].Value(row, seq);
                    if (cols[i].Alarm != null) values[at++] = cols[i].Alarm(row) ? "1" : "";
                }
                table.Rows.Add(values);
            }
            return table;
        }

        /// <summary>مجموعات ترويسة الشاشة بنفس ترتيب أعمدة ToTable تماماً: المجموعات الأولى مفردة (م/الاسم/رقم الجلوس)،
        /// ثم مجموعة لكل مادة (اسمها فوق عناوين أعمدتها الفرعية)، ثم أعمدة المجموع والتقدير العام مفردة.</summary>
        public static List<SheetHeaderGroup> SheetScreenHeader(int grade, SchoolInfo school, IReadOnlyList<SubjectConfig> configs, Period period)
        {
            var groups = new List<SheetHeaderGroup>();
            void Single(string label)
            {
                var g = new SheetHeaderGroup();
                g.Subs.Add(("", label));
                groups.Add(g);
            }
            Single("م"); Single("الاسم"); Single("رقم الجلوس");
            var mid = period == Period.MidYear;
            var secondRound = period == Period.SecondRound;
            void AddSubject(Subject s)
            {
                var g = new SheetHeaderGroup { Title = s.Name };
                foreach (var (_, grp, sub, max) in SubjectSubs(grade, mid, secondRound, s))
                    g.Subs.Add((grp, max == "" ? sub : sub + "\n" + max));
                groups.Add(g);
            }
            void AddCoreTotal()
            {
                var g = new SheetHeaderGroup { Title = "مجموع المواد الأساسية" };
                g.Subs.Add(("", "المجموع\n" + Grades.TotalMax(grade).ToString("0", CultureInfo.InvariantCulture)));
                g.Subs.Add(("", "التقدير"));
                g.Subs.Add(("", "الإجراء"));
                groups.Add(g);
            }
            foreach (var s in Grades.DisplaySubjects(grade, school, configs).Where(x => x.Counted)) AddSubject(s);
            AddCoreTotal();
            foreach (var s in Grades.DisplaySubjects(grade, school, configs).Where(x => !x.Counted)) AddSubject(s);
            Single("النتيجة"); Single("الترتيب"); Single("ملاحظات");
            return groups;
        }

        /// <summary>
        /// جدول النتائج كما في الشيت المستخرج: لكل مادة أعمدة منفصلة (ملف التقييم والامتحان والمجموع والتقدير
        /// والإجراء بالفصل الأول، ودرجات الفصلين ومجموعهما ومتوسطهما بالفصل الثاني)، والأنشطة بدرجتها من نهايتها
        /// العظمى مع التقدير والإجراء، وعمود «م» التسلسلي في البداية.
        /// </summary>
        public static DataTable ToTable(int grade, IEnumerable<ResultRow> rows, SchoolInfo school = null, IReadOnlyList<SubjectConfig> configs = null, Period period = Period.Annual)
        {
            var table = new DataTable();
            void Add(string name, string caption) => table.Columns.Add(name).Caption = caption;
            var list = rows.ToList();
            var display = Grades.DisplaySubjects(grade, school, configs);
            var mid = period == Period.MidYear;
            var secondRound = period == Period.SecondRound;

            Add("seq", "م");
            Add("name", "الاسم");
            Add("seat", "رقم الجلوس");
            var subjectCols = new List<int>();
            // ترتيب الأعمدة: المواد الأساسية ← مجموع المواد الأساسية ← المواد غير المضافة للمجموع
            var ordered = display.Where(d => d.Counted).Concat(new Subject[] { null }).Concat(display.Where(d => !d.Counted)).ToList();
            foreach (var s in ordered)
            {
                if (s == null)
                {
                    Add("total", $"مجموع المواد الأساسية\n{(list.Count > 0 ? list[0].Result.TotalMax : Grades.TotalMax(grade)):0}");
                    Add("level", "التقدير العام");
                    Add("procedure", "الإجراء العام");
                    subjectCols.Add(3);
                    continue;
                }
                var before = table.Columns.Count;
                // اسم المادة مرة واحدة فوق أول عمود فرعي لها فقط، وبقية الأعمدة الفرعية بسطر أول فارغ
                // لتظهر رؤوسها (ملف التقييم/الامتحان/المجموع/التقدير...) تحت اسم المادة دون تكراره
                var firstSub = true;
                foreach (var (key, grp, sub, max) in SubjectSubs(grade, mid, secondRound, s))
                {
                    var head1 = firstSub ? s.Name : "";
                    firstSub = false;
                    var caption = string.Join("\n", new[] { head1, grp, sub, max }.Where(x => x != ""));
                    Add(key, caption);
                }
                subjectCols.Add(table.Columns.Count - before);
            }
            Add("outcome", "النتيجة");
            Add("rank", "الترتيب");
            Add("notes", "ملاحظات");

            string MarkText(Mark m) => m.IsAbsent ? "غ" : m.IsNumber ? m.ToString() : "—";
            // مجموع الفصل كما في الشيت: SUM يتجاهل الفارغ والغائب إلا إذا غاب الكل أو فرغ الكل
            (bool Absent, bool Empty, decimal Value) Shown(SubjectResult s, TermScore t, bool practical)
            {
                if (!s.Subject.HasExam) return (t.Total.IsAbsent, t.Total.IsEmpty, t.Total.Value);
                var absent = t.CourseworkShown.IsAbsent && t.Exam.IsAbsent;
                var empty = t.CourseworkShown.IsEmpty && t.Exam.IsEmpty && (!practical || t.Practical.IsEmpty);
                return (absent, empty, t.CourseworkShown.Value + t.Exam.Value + (practical ? t.Practical.Value : 0m));
            }
            string ShownText(SubjectResult s, TermScore t, bool practical)
            {
                var v = Shown(s, t, practical);
                return v.Empty ? "—" : v.Absent ? "غ" : Mark.Of(v.Value).ToString();
            }
            string SumText(SubjectResult s)
            {
                var a = Shown(s, s.First, false);
                var b = Shown(s, s.Second, false);
                return a.Absent && b.Absent ? "غ" : a.Empty || b.Empty ? "—" : Mark.Of(a.Value + b.Value).ToString();
            }
            string FinalText(SubjectResult s)
            {
                if (secondRound) return MarkText(s.Score);
                var a = Shown(s, s.First, false);
                var b = Shown(s, s.Second, false);
                return a.Absent && b.Absent ? "غ" : a.Empty || b.Empty ? "—" : Mark.Of((a.Value + b.Value) / 2m).ToString();
            }

            for (var idx = 0; idx < list.Count; idx++)
            {
                var row = list[idx];
                var r = row.Result;
                var values = new List<object> { (idx + 1).ToString(), row.Student.Name, row.Student.SeatNumber == 0 ? "" : row.Student.SeatNumber.ToString() };
                for (var di = 0; di < ordered.Count; di++)
                {
                    var d = ordered[di];
                    if (d == null)
                    {
                        values.Add(r.Total.ToString());
                        values.Add(r.TotalLevel);
                        values.Add(r.GeneralProcedure);
                        continue;
                    }
                    var s = Grades.FindResult(r, d);
                    if (s == null) { for (var k = 0; k < subjectCols[di]; k++) values.Add(""); continue; }
                    var practical = false; // لا خانة عملى بعد الآن
                    if (!d.HasExam)
                    {
                        if (mid) values.Add(MarkText(s.First.Total));
                        else
                        {
                            values.Add(MarkText(s.First.Total));
                            values.Add(MarkText(s.Second.Total));
                            values.Add(SumText(s));
                            values.Add(FinalText(s));
                        }
                    }
                    else if (mid)
                    {
                        values.Add(MarkText(s.First.CourseworkShown));
                        values.Add(MarkText(s.First.Exam));
                        values.Add(ShownText(s, s.First, practical));
                    }
                    else
                    {
                        values.Add(MarkText(s.First.CourseworkShown));
                        values.Add(MarkText(s.First.Exam));
                        values.Add(ShownText(s, s.First, false));
                        values.Add(MarkText(s.Second.CourseworkShown));
                        values.Add(MarkText(s.Second.Exam));
                        values.Add(ShownText(s, s.Second, false));
                        values.Add(SumText(s));
                        values.Add(FinalText(s));
                    }
                    values.Add(s.Complete ? s.Level : "—");
                    values.Add(s.Complete ? s.Procedure : "");
                }
                values.Add(r.OutcomeText);
                values.Add(r.Rank == 0 ? "" : r.Rank.ToString());
                var notes = r.Outcome == Outcome.Incomplete ? "ناقص: " + string.Join("، ", r.MissingSubjects)
                    : string.Join("، ", r.FailedSubjects);
                // الحضور: في آخر العام يسبب دوراً ثانياً، وفي نصف العام ملاحظة فقط كما في CN بـ"شيت نصف"
                if (r.AttendanceFailed)
                    notes += (notes == "" ? "" : " | ") + (r.Outcome == Outcome.SecondRound ? "دور ثان بسبب الغياب" : "عدم تحقيق نسبة الحضور");
                if (row.SecondRound != "") notes += " | الدور الثاني: " + row.SecondRound;
                values.Add(notes);
                table.Rows.Add(values.ToArray());
            }
            return table;
        }

    }
}
