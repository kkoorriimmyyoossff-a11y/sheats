using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kontrol.Core;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;
using Size = System.Windows.Size;

namespace Kontrol.Tests
{
    /// <summary>يولد ملفات PDF وصور الشاشات ببيانات وهمية. تحفظ الصور في KONTROL_PREVIEWS إن وجد.</summary>
    public class OutputTests
    {
        private static readonly string Previews = Environment.GetEnvironmentVariable("KONTROL_PREVIEWS") ?? Temp.Folder();

        private static Database Demo()
        {
            var db = new Database(Path.Combine(Temp.Folder(), "k.db"));
            db.School = new SchoolInfo { Governorate = "مطروح", Administration = "مطروح", School = "التجريبية", Manager = "أ/ مدير", ControlHead = "أ/ رئيس", Year = "2026/2027" };
            var first = new[] { "أحمد", "محمد", "مريم", "يوسف", "سارة", "عمر", "فاطمة", "خالد", "هبة", "كريم", "نور", "مصطفى" };
            var random = new Random(7);
            for (var i = 0; i < 24; i++)
            {
                var s = new Student { Grade = 4, Gender = i % 2 == 0 ? "ذكر" : "أنثى", Name = $"{first[i % 12]} {first[(i * 5 + 1) % 12 / 2 * 2]} {first[(i * 3 + 3) % 12 / 2 * 2 + 1 - 1]}", Class = "أ" };
                db.Save(s);
                foreach (var subject in Grades.Subjects(4))
                    for (var term = 1; term <= 2; term++)
                        if (subject.HasExam)
                        {
                            db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(random.Next(24, 41)));
                            db.SetMark(s.Id, subject.Key, term, Components.Exam, Mark.Of(random.Next(i == 3 ? 8 : 28, 61)));
                            if (subject.Key == "science" && term == 1)
                                db.SetMark(s.Id, subject.Key, term, Components.Practical, Mark.Of(3 + i % 4));
                        }
                        else db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(random.Next(55, 101)));
            }
            for (var i = 0; i < 12; i++)
            {
                var s = new Student { Grade = 5, Gender = i % 2 == 0 ? "ذكر" : "أنثى", Name = $"{first[i % 12]} {first[(i * 7 + 1) % 12]} {first[(i * 5 + 3) % 12]}", Class = "أ" };
                db.Save(s);
                foreach (var subject in Grades.Subjects(5))
                    for (var term = 1; term <= 2; term++)
                        if (subject.HasExam)
                        {
                            db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(random.Next(24, 41)));
                            db.SetMark(s.Id, subject.Key, term, Components.Exam, Mark.Of(random.Next(28, 61)));
                        }
                        else db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(random.Next(55, 101)));
            }
            // تلاميذ الصف الثالث (بلا درجات) لاختبار كشوف المناداة بجدولين للصفّين معاً (الثالث + الرابع)
            for (var i = 0; i < 8; i++)
                db.Save(new Student { Grade = 3, Gender = i % 2 == 0 ? "ذكر" : "أنثى", Name = $"{first[i % 12]} {first[(i * 5 + 1) % 12]}", Class = "أ" });
            // درجات دور ثاني لبعض تلاميذ الرابع حتى يظهر شيت الدور الثاني بالبيانات
            var secondRoundRandom = new Random(11);
            foreach (var student in db.Students(4).Take(6))
            {
                db.SetMark(student.Id, "science", 3, Components.Total, Mark.Of(secondRoundRandom.Next(40, 70)));
                db.SetMark(student.Id, "religion", 3, Components.Total, Mark.Of(secondRoundRandom.Next(55, 95)));
            }
            // كل صف له لجانه المستقلة (تعبئة لجنة لجنة)
            foreach (var grade in new[] { 3, 4, 5 })
            {
                // الدرج لتلميذ واحد من الصف (النصف الثاني للصف المتزاوج): الرابع 24 تلميذ في 4 لجان × 6 أدراج
                db.SaveGradeCommittees(grade, grade == 4 ? new[] { 6, 6, 6, 6 } : new[] { 6, 6 });
                db.AssignCommittees(grade, grade * 1000 + 1, db.GradeCommittees(grade));
            }
            return db;
        }

        // ملاحظة: صور المعاينة (pdf-* و ui-*) تُحفظ في docs/previews وتُحدَّث مع كل بناء يحمل [previews]
        /// <summary>
        /// سجل ٢٧ (أغلفة الكنترول): يتأكد أن كل لجنة في كل صف لها غلاف بالبيانات الصحيحة،
        /// ويحفظ أول صفحات المعاينة لمراجعة الشكل.
        /// </summary>
        [Fact]
        public void ControlCoversFillEveryCommittee()
        {
            using (var db = Demo())
            {
                var all = Enumerable.Range(1, 6).SelectMany(g => db.Students(g)).ToList();
                // لجان المدرسة كلها (اللجنة الواحدة قد تضم تلاميذ من أكثر من صف)
                var committees = all.Where(s => s.Committee > 0).Select(s => s.Committee).Distinct().Count();
                Assert.True(committees > 0, "لا توجد لجان موزعة في بيانات الاختبار");

                var document = Pdf.ControlRegister(db.School, Period.Annual, 27, true, all);
                var images = document.GenerateImages(new ImageGenerationSettings { RasterDpi = 70 }).ToList();

                // صفحة كاملة لكل لجنة (ملصق باب) + أربعة ملصقات دوسيهات في كل صفحة
                var pairs = new[] { new[] { 1, 2 }, new[] { 3, 4 }, new[] { 5, 6 } };
                var dossiers = pairs.Sum(pair => pair
                    .SelectMany(g => all.Where(s => s.Grade == g && s.Committee > 0).Select(s => s.Committee))
                    .Distinct().Count());
                Assert.Equal(committees + (int)Math.Ceiling(dossiers / 4.0), images.Count);

                // نسخة PDF للمراجعة: صور المعاينة (PNG) قد تفقد الخطوط العربية، والـPDF هو ما يُطبع فعلياً
                var dir = Path.Combine(Previews, "pdf");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "pdf-register-covers.pdf"), document.GeneratePdf());
            }
        }

        /// <summary>
        /// شيت آخر العام: تعريف واحد تستخدمه الشاشة والمطبوع، يعرض الفصلين معاً (نصف العام + آخر العام)،
        /// ومجموع الفصلين للأنشطة ٢٠٠ والنجاح ١٠٠، مع الرقمين السريين.
        /// </summary>
        [Fact]
        public void AnnualSheetDefinitionShowsBothTerms()
        {
            using (var db = Demo())
            {
                var cols = Pdf.AnnualColumns(db.School, 1, db.SubjectConfigs(1));
                Assert.Contains(cols, c => c.Title == "الرقم السرى نصف العام");
                Assert.Contains(cols, c => c.Title == "الرقم السرى آخر العام");
                // كل مادة تظهر بفصليها معاً: اسم المادة في Subject والفصل في Term (تعريف واحد للمطبوع والشاشة)
                Assert.Contains(cols, c => c.Subject == "اللغة العربية" && c.Term == "الفصل الأول" && c.Title == "ملف التقييم");
                Assert.Contains(cols, c => c.Subject == "اللغة العربية" && c.Term == "الفصل الثاني" && c.Title == "ملف التقييم");
                // الأنشطة: مجموع الفصلين ٢٠٠ والنجاح ١٠٠ (تصحيح المستخدم)
                // عمود «الفصل» (بيانات التلميذ) أُلغي من تعريف الشيت، والفصلان موجودان كصفّين في الترويسة
                Assert.DoesNotContain(cols, c => c.Title == "الفصل");
                Assert.Contains(cols, c => c.Term == "مجموع الفصلين" && c.Max == "200" && c.Min == "100");
                Assert.Contains(cols, c => c.Term == "متوسط الفصلين");
                // مفاتيح الأعمدة فريدة: جدول الشاشة يُبنى منها مباشرة
                Assert.Equal(cols.Count, cols.Select(c => c.Key).Distinct().Count());
                // «التقدير» و«الإجراء» لكل مادة أُلغيا: الباقي تقدير وإجراء عامان فقط
                Assert.DoesNotContain(cols, c => c.Title == "التقدير" || c.Title == "الإجراء");
                Assert.Single(cols, c => c.Title == "التقدير العام");
                Assert.Single(cols, c => c.Title == "الإجراء العام");
            }
        }

        [Fact]
        public void AllPdfsAreGenerated()
        {
            using (var db = Demo())
            {
                var rows = Results.Build(db, 4, Period.Annual);
                var rowsMid = Results.Build(db, 4, Period.MidYear);
                var school = db.School;
                var students = db.Students(4);
                var documents = new (string, IDocument)[]
                {
                    ("sheet", Pdf.ResultSheet(school, 4, Period.Annual, rows)),
                    ("sheet-mid", Pdf.ResultSheet(school, 4, Period.MidYear, rowsMid)),
                    // معاينات إضافية: الصف الخامس ببيانات، والصف الثالث بلا درجات أصلاً (كل الخلايا فاضية)
                    // للتأكد من أن كل أعمدة الشيت تُطبع ولو كانت فاضية
                    ("sheet-mid-g5", Pdf.ResultSheet(school, 5, Period.MidYear, Results.Build(db, 5, Period.MidYear))),
                    ("sheet-mid-empty", Pdf.ResultSheet(school, 3, Period.MidYear, Results.Build(db, 3, Period.MidYear))),
                    // شيت آخر العام للصفين الأول والثالث: الفصلان معاً (نصف العام + آخر العام + مجمومهما ومتوسطهما)
                    ("sheet-year-g1", Pdf.ResultSheet(school, 1, Period.Annual, Results.Build(db, 1, Period.Annual))),
                    ("sheet-year-g3", Pdf.ResultSheet(school, 3, Period.Annual, Results.Build(db, 3, Period.Annual))),
                    ("certificate", Pdf.Certificates(school, 4, Period.Annual, rows.Take(2).ToList())),
                    ("seats", Pdf.SeatLabels(school, 4, students)),
                    ("committees", Pdf.CommitteeCallLists(school, Enumerable.Range(1, 6).ToDictionary(g => g, g => db.Students(g)))),
                    ("top", Pdf.TopTen(school, 4, Period.Annual, rows)),
                    ("second-round", Pdf.SecondRoundList(school, 4, Period.Annual, rows)),
                    ("second-sheet", Pdf.SecondRoundSheet(school, 4, Results.Build(db, 4, Period.SecondRound))),
                    ("statement", Pdf.SuccessStatement(school, 4, Period.Annual, rows.Take(2).ToList())),
                    ("prep", Pdf.PreparatoryList(school, 4, rows)),
                    ("distribution", Pdf.ExamDistribution(school, 4, Period.Annual, rows)),
                    ("second-labels", Pdf.SecondRoundLabels(school, 4, rows, 1, 12)),
                    ("statistics", Pdf.Statistics(school, 4, Period.Annual, rows)),
                    ("subject-levels", Pdf.SubjectLevels(school, 4, Period.Annual, rows)),
                    ("certificate-mid", Pdf.Certificates(school, 4, Period.MidYear, rowsMid.Take(2).ToList())),
                    // المرحلة الأولى: شهادات الصفوف ١–٣ (استمارة التقييم + شهادة الفصل الوزارية) للفصلين
                    ("assessment-mid", Pdf.AssessmentCertificates(school, 3, Period.MidYear, Results.Build(db, 3, Period.MidYear).Take(2).ToList())),
                    ("assessment-year", Pdf.AssessmentCertificates(school, 3, Period.Annual, Results.Build(db, 3, Period.Annual).Take(2).ToList())),
                    ("ministerial-mid", Pdf.MinisterialCertificates(school, 3, Period.MidYear, Results.Build(db, 3, Period.MidYear).Take(2).ToList())),
                    ("ministerial-year", Pdf.MinisterialCertificates(school, 3, Period.Annual, Results.Build(db, 3, Period.Annual).Take(2).ToList())),
                    // شهادة نصف العام «مجموع كلي» للصفوف العليا ٤–٥: ١١ مادة ومجموع ٥٠٠ كما في صورة الصف الخامس
                    ("assessment-mid-g4", Pdf.AssessmentCertificates(school, 4, Period.MidYear, Results.Build(db, 4, Period.MidYear).Take(2).ToList())),
                    ("assessment-mid-g5", Pdf.AssessmentCertificates(school, 5, Period.MidYear, Results.Build(db, 5, Period.MidYear).Take(2).ToList()))
                };
                foreach (var (name, document) in documents)
                {
                    // اسم الملف في رسالة الفشل حتى يُعرف أي مستند به مشكلة تنسيق فوراً
                    try
                    {
                        var bytes = document.GeneratePdf();
                        Assert.True(bytes.Length > 1000, name);
                        // نسخة PDF من شيتات النتائج تُحفظ أيضاً (صغيرة الحجم) لمراجعة النص المطبوع بالحرف
                        if (name.StartsWith("sheet"))
                        {
                            var dir = Path.Combine(Previews, "pdf");
                            Directory.CreateDirectory(dir);
                            File.WriteAllBytes(Path.Combine(dir, "pdf-" + name + ".pdf"), bytes);
                        }
                        // شيت نصف العام صار بعرض أعمدة الإكسل الحقيقي (٣١٥ و٤٤٢ سم)، فنُنزّل دقة صورته
                        // حتى تبقى المعاينة بحجم معقول في المستودع
                        var image = document.GenerateImages(new ImageGenerationSettings
                        {
                            RasterDpi = name.StartsWith("sheet-mid") || name.StartsWith("sheet-year") ? 30 : 80
                        }).First();
                        File.WriteAllBytes(Path.Combine(Previews, $"pdf-{name}.png"), image);
                    }
                    catch (Exception ex)
                    {
                        throw new Xunit.Sdk.XunitException("المستند الفاشل: " + name + " — " + ex.Message);
                    }
                }
            }
        }

        /// <summary>ورقة شيت نصف العام ١٢٠ × ٦٠ سم، وكل خانة على قد نصها (لا فراغ زائد ولا نص مقصوص).</summary>
        [Fact]
        public void MidSheetFitsOneTwentyBySixty()
        {
            using (var db = Demo())
            {
                var rows = Results.Build(db, 4, Period.MidYear);
                var bytes = Pdf.ResultSheet(db.School, 4, Period.MidYear, rows).GeneratePdf();
                var text = System.Text.Encoding.ASCII.GetString(bytes);
                var match = System.Text.RegularExpressions.Regex.Match(text, @"MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
                Assert.True(match.Success, "لم أجد مقاس الورقة داخل الملف");
                var width = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 28.3465f;
                var height = float.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) / 28.3465f;
                Assert.InRange(width, 119.5f, 120.5f);
                Assert.InRange(height, 59.5f, 60.5f);

                // الخانات مضبوطة على نصها: مجموع العروض = عرض الورقة، ولا عمود ياخد مساحة ضخمة
                var cols = SheetLayout.Mid(db.School, 4, null);
                var available = SheetLayout.MidPageWidthCm * 28.3465f - 40f;
                var fit = SheetLayout.Fit(cols, rows, available);
                Assert.InRange(fit.Total, available - 0.5f, available + 0.5f);
                Assert.InRange(fit.Font, 4.6f, 15f);
                // أوسع عمود (الاسم) لا ياخد أكتر من ٨٪ من عرض الشيت
                Assert.True(fit.Widths.Max() < available * 0.08f, "فيه عمود واسع أكتر من اللازم");
            }
        }

        /// <summary>شيت نصف العام: ٣٠ اسماً في الصفحة بالضبط (٧٠ تلميذاً = ٣٠ + ٣٠ + ١٠ = ٣ صفحات).</summary>
        [Fact]
        public void MidSheetPrintsThirtyStudentsPerPage()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                db.School = new SchoolInfo { Governorate = "مطروح", Administration = "مطروح", School = "التجريبية", Year = "2026/2027" };
                for (var i = 0; i < 70; i++)
                    db.Save(new Student { Grade = 2, Gender = i % 2 == 0 ? "ذكر" : "أنثى", Name = $"تلميذ رقم {i + 1}", Class = "أ" });
                var rows = Results.Build(db, 2, Period.MidYear);
                Assert.Equal(70, rows.Count);
                int Pages(int count) => Pdf.ResultSheet(db.School, 2, Period.MidYear, rows.Take(count).ToList())
                    .GenerateImages(new ImageGenerationSettings { RasterDpi = 10 }).ToList().Count;
                // أقصى عدد صفوف يدخل في صفحة واحدة (بحث ثنائي على عدد الصفوف)
                int lo = 1, hi = 60;
                while (lo < hi)
                {
                    var mid = (lo + hi + 1) / 2;
                    if (Pages(mid) == 1) lo = mid; else hi = mid - 1;
                }
                var capacity = lo;
                var fitFont = SheetLayout.Fit(
                    SheetLayout.Mid(db.School, 2, db.SubjectConfigs(2)), rows,
                    SheetLayout.MidPageWidthCm * 28.3465f - 28f, SheetLayout.MidMaxFont).Font;
                Assert.True(capacity >= 30, "أقصى عدد صفوف يدخل في الصفحة: " + capacity + " — خط الشيت " + fitFont.ToString("0.0"));
                Assert.Equal(3, Pages(70));
                // ٣٠ تلميذاً بالضبط = صفحة واحدة، و٣١ = صفحتان
                var thirty = Pages(30);
                var thirtyOne = Pages(31);
                Assert.Equal(1, thirty);
                Assert.Equal(2, thirtyOne);
            }
        }

        /// <summary>شيت آخر العام: ٣٠ اسماً في الصفحة بالضبط مثل شيت نصف العام (٣٠ = صفحة، ٣١ = صفحتان).</summary>
        [Fact]
        public void AnnualSheetPrintsThirtyStudentsPerPage()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                db.School = new SchoolInfo { Governorate = "مطروح", Administration = "مطروح", School = "التجريبية", Year = "2026/2027" };
                for (var i = 0; i < 70; i++)
                    db.Save(new Student { Grade = 2, Gender = i % 2 == 0 ? "ذكر" : "أنثى", Name = $"تلميذ رقم {i + 1}", Class = "أ" });
                var rows = Results.Build(db, 2, Period.Annual);
                Assert.Equal(70, rows.Count);
                int Pages(int count) => Pdf.ResultSheet(db.School, 2, Period.Annual, rows.Take(count).ToList())
                    .GenerateImages(new ImageGenerationSettings { RasterDpi = 10 }).ToList().Count;
                Assert.Equal(1, Pages(30));
                Assert.Equal(2, Pages(31));
            }
        }

        // صور الشاشات (ui-*.png) تُحدَّث أيضاً مع كل بناء يحمل [previews]
        [Fact]
        public void ScreensRender()
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    Kontrol.App.App.ResourcesOnly = true;
                    var app = new Kontrol.App.App();
                    app.InitializeComponent();
                    using (var db = Demo())
                    {
                        var license = new LicenseManager(new RegistryLicenseStore(), "", LicenseCodec.MachineCode("demo", "demo"));
                        var main = new Kontrol.App.MainWindow(db, license) { Width = 1366, Height = 730 };
                        main.Show();
                        // شاشة خادم البناء 1024 فقط، فنرسم المحتوى بمقاس شاشة لابتوب شائعة 1366×768
                        var content = (System.Windows.FrameworkElement)main.Content;
                        // Canvas لا يقص المحتوى الأكبر من النافذة
                        var canvas = new System.Windows.Controls.Canvas();
                        main.Content = canvas;
                        canvas.Children.Add(content);
                        content.Width = 1350;
                        content.Height = 690;
                        var tabs = (System.Windows.Controls.TabControl)main.FindName("Tabs");
                        ((System.Windows.Controls.ListBox)main.FindName("GradeBar")).SelectedIndex = 3;
                        ((System.Windows.Controls.ListBox)main.FindName("ResultPeriod")).SelectedIndex = 1;
                        var names = new[] { "home", "students", "marks", "results", "reports", "seats", "data", "settings", "activation" };
                        for (var i = 0; i < names.Length; i++)
                        {
                            tabs.SelectedIndex = i;
                            Capture(main, content, names[i]);
                        }
                        // دائرة السقوط في الشاشة: لأعمدة مجاميع المواد خطة خانة بمُشغِّل يرسم الدائرة
                        // عند قيمة عمود الإشارة المخفي (وقيمة هذا العمود مُختبرة في SheetLayoutTests)
                        var resultsGrid = (System.Windows.Controls.DataGrid)main.FindName("ResultsGrid");
                        Assert.Contains(resultsGrid.Columns, c => c.CellStyle != null && c.CellStyle.Triggers.Count > 0);

                        // شيت نصف العام في الشاشة: نفس أعمدة الـPDF بالترتيب ونفس العناصر (منها الأعمدة الفاضية)
                        var periods = (System.Windows.Controls.ListBox)main.FindName("ResultPeriod");
                        periods.SelectedIndex = 0;
                        tabs.SelectedIndex = 3;
                        Capture(main, content, "results-mid");
                        // عمود الاسم على قد أطول اسم فعلي (رباعي) فلا يُقص أي اسم، ومحاذاته في الوسط
                        var midCols = SheetLayout.Mid(db.School, 4, db.SubjectConfigs(4));
                        var midRows = Results.Build(db, 4, Period.MidYear);
                        var nameEm = SheetLayout.ContentEm(midCols, midRows)[1];
                        Assert.Equal(Math.Max(32, nameEm * 15.0 * 1.06 + 8), resultsGrid.Columns[1].Width.Value, 3);
                        // خانات السن الثلاث متناسقة وتكفي رقمين كبار في «يوم»
                        var age = new[] { "يوم", "شهر", "سنة" };
                        var ageWidths = midCols.Select((c, i) => (c, i)).Where(x => age.Contains(x.c.Title))
                            .Select(x => resultsGrid.Columns[x.i].Width.Value).ToList();
                        Assert.Equal(3, ageWidths.Count);
                        Assert.All(ageWidths, w => Assert.Equal(45d, w, 3));
                        // اسم كل شريط داخل الشريط الداكن نفسه (في وسطه)، يتحرك معه ولا يثبت على الشاشة
                        AssertStripLabel(main, SheetLayout.BandCounted);
                        AssertStripLabel(main, SheetLayout.BandOther);
                        // شهادات التلاميذ: أسماء الشريط، وكل نوع يظهر حسب الصف والفترة
                        var gradeBar = (System.Windows.Controls.ListBox)main.FindName("GradeBar");
                        Visibility Cert(string name) => ((System.Windows.UIElement)main.FindName(name)).Visibility;
                        gradeBar.SelectedIndex = 2;   // الصف الثالث
                        Assert.Equal(Visibility.Visible, Cert("CertificateKindsCard"));
                        Assert.Equal(Visibility.Visible, Cert("RepAssessmentMid"));
                        Assert.Equal(Visibility.Visible, Cert("RepMinisterialMid"));
                        Assert.Equal(Visibility.Collapsed, Cert("RepAssessmentAnnual"));
                        Assert.Equal(Visibility.Collapsed, Cert("RepMinisterialAnnual"));
                        periods.SelectedIndex = 1;    // الفصل الثاني
                        Assert.Equal(Visibility.Collapsed, Cert("RepAssessmentMid"));
                        Assert.Equal(Visibility.Collapsed, Cert("RepMinisterialMid"));
                        Assert.Equal(Visibility.Visible, Cert("RepAssessmentAnnual"));
                        Assert.Equal(Visibility.Visible, Cert("RepMinisterialAnnual"));
                        periods.SelectedIndex = 2;    // الدور الثاني: شهاداته في مرحلة لاحقة
                        Assert.Equal(Visibility.Collapsed, Cert("CertificateKindsCard"));
                        gradeBar.SelectedIndex = 3;   // الصف الرابع: شهادة نصف العام «مجموع كلي»
                        periods.SelectedIndex = 0;
                        Assert.Equal(Visibility.Visible, Cert("CertificateKindsCard"));
                        Assert.Equal(Visibility.Visible, Cert("RepAssessmentMid"));
                        Assert.Equal(Visibility.Collapsed, Cert("RepMinisterialMid"));
                        Assert.Equal(Visibility.Collapsed, Cert("RepAssessmentAnnual"));
                        Assert.Equal(Visibility.Collapsed, Cert("RepMinisterialAnnual"));
                        gradeBar.SelectedIndex = 4;   // الصف الخامس: نفس النوع
                        Assert.Equal(Visibility.Visible, Cert("RepAssessmentMid"));
                        periods.SelectedIndex = 1;    // آخر العام للصفوف العليا: بانتظار السكرين شوت
                        Assert.Equal(Visibility.Collapsed, Cert("CertificateKindsCard"));
                        gradeBar.SelectedIndex = 5;   // الصف السادس: خارج نطاق الصورة الحالية
                        Assert.Equal(Visibility.Collapsed, Cert("CertificateKindsCard"));
                        gradeBar.SelectedIndex = 3;
                        periods.SelectedIndex = 0;
                        // السجلات الـ27 كما هي لم تُمسّ
                        Assert.Equal(27, ((System.Windows.Controls.Panel)main.FindName("RegistersPanel")).Children.Count);
                        // تاب «الدور الثاني»: زرار شيت الدور الثاني + نفس التعريف المدمج (أعمدة قليلة)
                        periods.SelectedIndex = 2;
                        tabs.SelectedIndex = 3;
                        Assert.Equal("طباعة شيت الدور الثاني",
                            (string)((System.Windows.Controls.Button)main.FindName("PdfSheet")).Content);
                        Assert.InRange(resultsGrid.Columns.Count, 10, 24);
                        // الواجهة فقط: «م» و«حالة القيد» أوسع، والزيادة من «اسم التلميذ»، والـPDF ما اتغيرش
                        var srCols = SheetLayout.SecondRound(db.School, 4, db.SubjectConfigs(4));
                        var srRows = Results.Build(db, 4, Period.SecondRound);
                        var baseWidths = SheetLayout.ContentEm(srCols, srRows)
                            .Select(e => Math.Max(32, e * 15.0 * 1.06 + 8)).ToArray();
                        Assert.Equal(baseWidths[0] + 16, resultsGrid.Columns[0].Width.Value, 3);
                        Assert.Equal(Math.Max(96, baseWidths[1] - 36), resultsGrid.Columns[1].Width.Value, 3);
                        Assert.Equal(baseWidths[2] + 20, resultsGrid.Columns[2].Width.Value, 3);
                        periods.SelectedIndex = 1;
                        tabs.SelectedIndex = 3;
                        // كروت سجلات الكنترول الـ27 مع معايناتها التوضيحية المصغّرة
                        tabs.SelectedIndex = 4;
                        var reportsTabs = (System.Windows.Controls.TabControl)main.FindName("ReportsTabs");
                        reportsTabs.SelectedIndex = 1;
                        Capture(main, content, "registers");
                        reportsTabs.SelectedIndex = 0;
                        // الإدخال التفصيلي، مع درجة خاطئة وغياب لإظهار التلوين
                        tabs.SelectedIndex = 2;
                        ((System.Windows.Controls.ListBox)main.FindName("EntryMode")).SelectedIndex = 1;
                        var grid = (System.Windows.Controls.DataGrid)main.FindName("MarksGrid");
                        var view = (System.Data.DataView)grid.ItemsSource;
                        foreach (var key in new[] { "hw", "cw" }) view[0][key] = "4";
                        view[0]["weekly"] = "9";
                        view[0]["monthly"] = "13.5";
                        view[0]["behavior"] = "5";
                        view[1]["hw"] = "7";
                        view[2]["exam"] = "غ";
                        // الرصد التفصيلي بيجمع الأجزاء تلقائياً (زي SUM في الإكسل) بدل ما يفضل فاضي
                        Assert.Equal("35.5", Convert.ToString(view[0]["total"]));   // 4 + 4 + 9 + 13.5 + 5
                        // خانة خاطئة عن قصد (7 من 5): المجموع يفضل فاضي لحد ما تتصحح
                        Assert.Equal("", Convert.ToString(view[1]["total"]));
                        Capture(main, content, "marks-detailed");
                        // وأصغر شاشة مدعومة
                        content.Width = 1008;
                        content.Height = 690;
                        Capture(main, content, "marks-small");
                        tabs.SelectedIndex = 0;
                        Capture(main, content, "home-small");
                        view.Table.RejectChanges();

                        // الثيم الليلي (تبديل فوري في وقت التشغيل ثم رجوع للمريح):
                        // النصوص والأرقام المنشأة بالكود تقلب فاتحة، وخلفيات الرصد الخاطئ داكنة
                        Kontrol.App.Theme.Apply(Kontrol.App.Theme.Night);
                        System.Windows.Media.Color Night(string key) => ((System.Windows.Media.SolidColorBrush)Kontrol.App.Ui.Res(key)).Color;
                        Assert.True(Night("StatPass").G > 150);
                        Assert.True(Night("StatWarn").R > 200);
                        Assert.True(Night("MarkErrorBg").R < 120);
                        Assert.True(Night("Ink").R > 200);
                        tabs.SelectedIndex = 0;
                        Capture(main, content, "home-night");
                        tabs.SelectedIndex = 5;
                        Capture(main, content, "seats-night");
                        tabs.SelectedIndex = 1;
                        Capture(main, content, "students-night");
                        Kontrol.App.Theme.Apply(Kontrol.App.Theme.Comfort);
                        Assert.True(Night("StatPass").G < 160);
                        Assert.True(Night("Ink").R < 100);

                        // الشريط الجانبي: شريط رموز رفيع ثابت بلا زر إظهار/إخفاء، وفيه فقاعة عائمة باسم الصفحة
                        content.Width = 1350;
                        content.Height = 690;
                        tabs.SelectedIndex = 0;
                        var sidebar = (System.Windows.Controls.Border)main.FindName("SideBar");
                        Assert.Equal(62, (int)sidebar.Width);
                        Assert.Null(main.FindName("IslandButton"));
                        var bubble = (System.Windows.Controls.Border)main.FindName("NavBubble");
                        Assert.NotNull(bubble);
                        bubble.Visibility = System.Windows.Visibility.Visible;
                        bubble.Opacity = 1;
                        ((System.Windows.Controls.TextBlock)main.FindName("NavBubbleText")).Text = "الجلوس واللجان";
                        System.Windows.Controls.Canvas.SetLeft(bubble, 74);
                        System.Windows.Controls.Canvas.SetTop(bubble, 210);
                        Capture(main, content, "nav-bubble");
                        bubble.Visibility = System.Windows.Visibility.Collapsed;

                        // نوافذ الأرقام (أرقام الجلوس والأسرار): لكل صف نافذتها بإعداداتها ومعاينتها
                        CaptureDialog(new Kontrol.App.SeatPatternWindow(Grades.Name(4), 24, 4001, p => { }), "seat-numbers", 540);
                        CaptureDialog(new Kontrol.App.SecretCodesWindow(Grades.Name(4), db.Students(4), 4001, 1, (term, mode, start, digits, prefix) => { }), "secret-codes", 560);

                        // السلوك: البحث بلا همزة، ثم تعديل درجة وحفظها بزر الحفظ
                        tabs.SelectedIndex = 2;
                        var search = (System.Windows.Controls.TextBox)main.FindName("MarkSearch");
                        view = (System.Data.DataView)grid.ItemsSource;
                        search.Text = "احمد";
                        Assert.InRange(view.Count, 1, 23);
                        search.Text = "";
                        Assert.Equal(24, view.Count);
                        var id = long.Parse((string)view[0]["id"]);
                        view[0].BeginEdit();
                        view[0]["exam"] = "55.5";
                        view[0].EndEdit();
                        ((System.Windows.Controls.Button)main.FindName("SaveMarks"))
                            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        Assert.Equal(Mark.Of(55.5m), db.Scores(4)[id]["arabic", 1, Components.Exam]);

                        // تبديل الصف من الشريط العلوي يبدل الجدول
                        var grades = (System.Windows.Controls.ListBox)main.FindName("GradeBar");
                        grades.SelectedIndex = 0;
                        Assert.Empty((System.Data.DataView)grid.ItemsSource);
                        grades.SelectedIndex = 3;
                        Assert.Equal(24, ((System.Data.DataView)grid.ItemsSource).Count);
                        // التلاميذ من الواجهة: إضافة تلميذ تظهر في الجدول وقاعدة البيانات، والبحث يصفّي القائمة
                        tabs.SelectedIndex = 1;
                        var studentsGrid = (System.Windows.Controls.DataGrid)main.FindName("StudentsGrid");
                        var beforeAdd = ((System.Collections.Generic.List<Student>)studentsGrid.ItemsSource).Count;
                        ((System.Windows.Controls.Button)main.FindName("AddStudent"))
                            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        var afterAdd = (System.Collections.Generic.List<Student>)studentsGrid.ItemsSource;
                        Assert.Equal(beforeAdd + 1, afterAdd.Count);
                        Assert.Contains(afterAdd, s => s.Name == "تلميذ جديد");
                        Assert.Equal(beforeAdd + 1, db.Students(4).Count);
                        var studentSearch = (System.Windows.Controls.TextBox)main.FindName("StudentSearch");
                        studentSearch.Text = "تلميذ جديد";
                        var studentsView = System.Windows.Data.CollectionViewSource.GetDefaultView(studentsGrid.ItemsSource);
                        Assert.Single(studentsView.Cast<Student>());
                        studentSearch.Text = "";
                        Assert.Equal(beforeAdd + 1, studentsView.Cast<Student>().Count());

                        // الإعدادات من الواجهة: تعديل اسم المدرسة وحفظه بالزر يصل إلى قاعدة البيانات
                        tabs.SelectedIndex = 7;
                        var settingsRoot = (System.Windows.DependencyObject)main.FindName("SettingsPanel");
                        var schoolBox = SettingsBox(settingsRoot, "اسم المدرسة");
                        Assert.NotNull(schoolBox);
                        schoolBox.Text = "مدرسة الاختبار المضافة";
                        FindButtonByContent(settingsRoot, "حفظ بيانات المدرسة")
                            .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                        Assert.Equal("مدرسة الاختبار المضافة", db.School.School);
                        tabs.SelectedIndex = 2;

                        var login = new Kontrol.App.LoginWindow(db);
                        login.Show();
                        Capture(login, (FrameworkElement)login.Content, "login");
                        login.Close();
                        main.Close();
                    }
                }
                catch (Exception e) { failure = ExceptionDispatchInfo.Capture(e); }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            // وكيل البناء السحابي بطيء أحياناً؛ المهلة هنا حماية من التعليق الحقيقي فقط
            Assert.True(thread.Join(TimeSpan.FromMinutes(8)), "تعليق أثناء رسم الشاشات");
            failure?.Throw();
        }

        private static System.Collections.Generic.IEnumerable<System.Windows.DependencyObject> Tree(System.Windows.DependencyObject root)
        {
            yield return root;
            for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Tree(System.Windows.Media.VisualTreeHelper.GetChild(root, i)))
                    yield return child;
        }

        private static System.Windows.Controls.TextBox SettingsBox(System.Windows.DependencyObject root, string label)
        {
            foreach (var d in Tree(root))
                if (d is System.Windows.Controls.TextBlock block && block.Text == label &&
                    block.Parent is System.Windows.Controls.StackPanel holder)
                    foreach (var child in holder.Children)
                        if (child is System.Windows.Controls.TextBox box) return box;
            return null;
        }

        private static System.Windows.Controls.Button FindButtonByContent(System.Windows.DependencyObject root, string content)
        {
            foreach (var d in Tree(root))
                if (d is System.Windows.Controls.Button button && Equals(button.Content, content)) return button;
            return null;
        }

        /// <summary>تصوير نافذة إعدادات (لم تُعرض) بمقاسها الفعلي.</summary>
        private static void CaptureDialog(Window window, string name, double width)
        {
            var root = (FrameworkElement)window.Content;
            window.Content = null;
            window.SizeToContent = SizeToContent.Manual;
            root.Width = width;
            root.Measure(new Size(width, double.PositiveInfinity));
            root.Arrange(new Rect(new Size(width, Math.Ceiling(root.DesiredSize.Height))));
            root.UpdateLayout();
            window.Width = width;
            window.Height = root.ActualHeight;
            window.Background = Kontrol.App.Ui.Res("Back", "#E5EBED");
            Capture(window, root, name, false);
            root.Width = double.NaN;
        }

        /// <summary>
        /// اسم شريط النوع في ترويسة الشاشة: موجود نصاً، ومرسوم داخل حدود الشاشة (لا يخرج عنها فيختفي)،
        /// ويظهر مرة واحدة فقط لكل نوع (خانة واحدة عريضة لا تتكرر فوق كل مادة).
        /// </summary>
        private static void AssertStripLabel(Window window, string label)
        {
            var host = (System.Windows.Controls.Border)window.FindName("SheetHeaderHost");
            var found = new System.Collections.Generic.List<System.Windows.Controls.TextBlock>();
            var scrollers = new System.Collections.Generic.List<System.Windows.Controls.ScrollViewer>();
            var seen = new System.Collections.Generic.HashSet<DependencyObject>();
            void Walk(DependencyObject node)
            {
                if (node == null || !seen.Add(node)) return;
                if (node is System.Windows.Controls.TextBlock tb && tb.Text == label) found.Add(tb);
                if (node is System.Windows.Controls.ScrollViewer sv)
                {
                    scrollers.Add(sv);
                    if (sv.Content is DependencyObject inner) Walk(inner);
                }
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i));
            }
            Walk(host);
            Assert.True(found.Count > 0, "اسم الشريط غير موجود: " + label);
            // نص واحد فقط لكل شريط: لا نسخ مكررة عند طرفي الخانة ولا تكرار لكل مادة
            Assert.Single(found);
            var text = found[0];
            Assert.Equal(System.Windows.HorizontalAlignment.Center, text.HorizontalAlignment);
            Assert.Equal(System.Windows.VerticalAlignment.Center, text.VerticalAlignment);
            // الاسم داخل خانة الشريط الداكن نفسه: يتحرك مع الشريط عند السكرول، لا في طبقة ثابتة على الشاشة
            var band = text.Parent as System.Windows.Controls.Border;
            Assert.NotNull(band);
            var brush = band.Background as SolidColorBrush;
            Assert.NotNull(brush);
            Assert.Equal(SheetHeader.BandColor,
                "#" + brush.Color.R.ToString("X2") + brush.Color.G.ToString("X2") + brush.Color.B.ToString("X2"));
            Assert.Equal(SheetHeader.BandRow, System.Windows.Controls.Grid.GetRow(band));
            Assert.Contains(scrollers, sv => ReferenceEquals(sv.Content, band.Parent));
        }

        private static void Capture(Window window, FrameworkElement root, string name, bool mirror = true)
        {
            window.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var visual = new DrawingVisual();
            var size = new Size(root.ActualWidth, root.ActualHeight);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(window.Background, null, new Rect(size));
                // المحتوى من اليمين لليسار: الفرشاة تعكسه فنعيده (نوافذ الإعدادات ترسم مباشرة بلا عكس)
                if (mirror) dc.PushTransform(new ScaleTransform(-1, 1, size.Width / 2, 0));
                dc.DrawRectangle(new VisualBrush(root) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(size) }, null, new Rect(size));
            }
            var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var file = File.Create(Path.Combine(Previews, $"ui-{name}.png"))) png.Save(file);
        }
    }
}
