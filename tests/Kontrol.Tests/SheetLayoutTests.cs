using System;
using System.Collections.Generic;
using System.Linq;
using Kontrol.Core;
using Xunit;

namespace Kontrol.Tests
{
    /// <summary>
    /// ثبات شيت نصف العام: الأعمدة ونفس الترتيب الذي في ملف الإكسل، وأن شاشة الشيت والـPDF
    /// يقرآن من نفس التعريف فلا يختلفان، وأن كل الأعمدة تُطبع ولو كانت فاضية.
    /// </summary>
    public class SheetLayoutTests
    {
        private static SchoolInfo School() => new SchoolInfo { Governorate = "مطروح", Administration = "مطروح", School = "التجريبية", Year = "2026/2027" };

        [Fact]
        public void MidSheetForLowerGradesHasEveryExcelColumnInOrder()
        {
            var cols = SheetLayout.Mid(School(), 1, null);
            // ١٤ عمود بيانات + ٣ مواد × ٣ (ملف/امتحان/مجموع بعد حذف التقدير والإجراء) + المجموع وتقديره وإجرائه
            // + الدينية ٣ + البدنية ١ + توكاتسو ١ + نسبة الحضور
            Assert.Equal(31, cols.Count);   // عمود «الفصل» أُلغي من كل الشيتات
            Assert.Equal(
                new[] { "م", "اسم التلميذ", "رقم الجلوس", "النوع", "الديانة", "حالة القيد", "تاريخ الميلاد", "يوم", "شهر", "سنة", "الرقم السرى", "نتيجة التلميذ", "الترتيب" },
                cols.Take(13).Select(c => c.Title).ToArray());
            Assert.DoesNotContain(cols, c => c.Title == "الفصل" || c.Key == "class");
            // المواد المضافة بترتيبها ثم المجموع ثم الدينية ثم البدنية ثم توكاتسو
            Assert.Equal(new[] { "اللغة العربية", "الرياضيات", "اللغة الإنجليزية" }, cols.Skip(13).Take(9).Select(c => c.Subject).Distinct().ToArray());
            Assert.Equal("مجموع المواد الأساسية", cols[22].Title);
            Assert.Equal("300", cols[22].Max);
            Assert.Equal("150", cols[22].Min);
            Assert.Equal("التقدير العام", cols[23].Title);
            Assert.Equal("الإجراء العام", cols[24].Title);
            Assert.Equal("التربية الدينية", cols[25].Subject);
            Assert.Equal("70", cols[27].Min);   // النهاية الصغرى لمجموع الدين
            Assert.Equal("التربية البدنية", cols[28].Subject);
            Assert.Equal("توكاتسو", cols[29].Subject);
            Assert.Equal("نسبة الحضور", cols[30].Title);
            Assert.Equal(SheetLayout.BandCounted, cols[13].Band);
            Assert.Equal(SheetLayout.BandOther, cols[25].Band);
            // لا يوجد عمود تقدير/إجراء لكل مادة بعد الآن
            Assert.DoesNotContain(cols, c => c.Key.EndsWith("_level") || c.Key.EndsWith("_proc"));
        }

        [Fact]
        public void MidSheetForUpperGradesHasSciencesAndActivities()
        {
            var cols = SheetLayout.Mid(School(), 4, null);
            // ١٤ + ٥ مواد × ٣ + ٣ (مجموع/تقدير/إجراء) + الدينية ٣ + ICT ٣ + ٤ أنشطة × ١ + نسبة الحضور
            Assert.Equal(42, cols.Count);
            var subjects = cols.Where(c => c.Subject != "" && c.Band != "").Select(c => c.Subject).Distinct().ToArray();
            // الأسماء كما في البرنامج (مادة بمادة) — تتضمن الأنشطة والمواد غير المضافة
            Assert.Equal(11, subjects.Length);
            foreach (var name in new[] { "اللغة العربية", "الرياضيات", "اللغة الإنجليزية", "العلوم", "الدراسات الاجتماعية", "التربية الدينية" })
                Assert.Contains(name, subjects);
            var five = cols.First(c => c.Max == "500");
            Assert.Equal("250", five.Min);
            Assert.DoesNotContain(cols, c => c.Key.EndsWith("_level") || c.Key.EndsWith("_proc"));
        }

        /// <summary>
        /// شيت الدور الثاني: تعريف مدمج واحد للشاشة والـPDF، عمود درجة واحد لكل مادة بنهايته،
        /// بلا «التقدير/الدرجة/الإجراء» لكل مادة، ومواد الصفوف ١–٣ أقل من ٤–٦.
        /// </summary>
        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        public void SecondRoundColumnsAreCompactAndShared(int grade)
        {
            var cols = SheetLayout.SecondRound(School(), grade, null);
            Assert.InRange(cols.Count, 10, grade <= 3 ? 18 : 24);
            Assert.Equal(cols.Count, cols.Select(c => c.Key).Distinct().Count());
            Assert.Contains(cols, c => c.Title == "اسم التلميذ");
            Assert.Contains(cols, c => c.Title == "مجموع المواد الأساسية");
            Assert.Contains(cols, c => c.Title == "نتيجة التلميذ");
            Assert.DoesNotContain(cols, c => c.Title == "التقدير" || c.Title == "الإجراء" || c.Title == "ملف التقييم");
            // شيت الدور الثاني بلا عمود غياب ولا نسبة حضور
            Assert.DoesNotContain(cols, c => c.Title == "نسبة الحضور" || c.Title == "الغياب" || c.Key == "sr_attendance" || c.Key == "sr_absence");
            Assert.All(cols.Where(c => c.Subject != ""), c => Assert.True(c.Max != "" && c.Min != "", "النهايتان تحت كل مادة"));
            Assert.NotEmpty(SheetHeader.Build(cols));
        }

        /// <summary>
        /// شيت آخر العام للصفوف ٤–٦: «الديانة» و«حالة القيد» على قد النص، والفرق لخانة الاسم،
        /// أما الصفوف ١–٣ و«تاريخ الميلاد» فتبقى كما هي.
        /// </summary>
        [Fact]
        public void AnnualUpperNameColumnGainsReligionAndStatusSpace()
        {
            var lower = Pdf.AnnualColumns(School(), 1, null);
            var upper = Pdf.AnnualColumns(School(), 4, null);
            float W(IReadOnlyList<SheetColumn> cols, string title) => cols.First(c => c.Title == title).Width;
            Assert.True(W(upper, "الديانة") < 13f, "خانة الديانة لسه أوسع من «مسلم»");
            Assert.True(W(upper, "حالة القيد") < 13f, "خانة حالة القيد لسه أوسع من «منقول»");
            Assert.True(W(upper, "تاريخ الميلاد") > W(upper, "الديانة") + 4f);
            Assert.True(W(upper, "اسم التلميذ") > W(lower, "اسم التلميذ") + 8f);
            Assert.Equal(W(lower, "الديانة"), W(lower, "حالة القيد"));
            Assert.Equal(25f, W(lower, "اسم التلميذ"));
        }

        /// <summary>
        /// ترويسة الشيت (نصف العام وآخر العام): مصدر واحد يقرأه المطبوع والشاشة.
        /// المسميات تُكتب كاملة في خانة واحدة ولا تُفكَّك إلى حروف، ومسميات الدرجات رأسية،
        /// وأسماء المواد أفقية، وكل خانة داخل حدود الترويسة، وكل (عمود، صف) مغطى مرة واحدة بلا تداخل.
        /// </summary>
        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        public void SheetHeaderCoversEveryCellOnceWithWholeLabels(int grade)
        {
            foreach (var cols in new[] { SheetLayout.Mid(School(), grade, null), Pdf.AnnualColumns(School(), grade, null) })
            {
                var cells = SheetHeader.Build(cols);
                Assert.NotEmpty(cells);

                // كل خانة داخل حدود الترويسة
                Assert.All(cells, c =>
                {
                    Assert.InRange(c.Row, 0, SheetHeader.Rows - 1);
                    Assert.InRange(c.RowEnd, 0, SheetHeader.Rows - 1);
                    Assert.InRange(c.Col, 0, cols.Count - 1);
                    Assert.InRange(c.ColEnd, 0, cols.Count - 1);
                });

                // تغطية كاملة بلا تداخل: كل (عمود، صف) ينتمي لخانة واحدة فقط
                var covered = new int[cols.Count, SheetHeader.Rows];
                foreach (var c in cells)
                    for (var col = c.Col; col <= c.ColEnd; col++)
                        for (var row = c.Row; row <= c.RowEnd; row++)
                            covered[col, row]++;
                for (var col = 0; col < cols.Count; col++)
                    for (var row = 0; row < SheetHeader.Rows; row++)
                        Assert.Equal(1, covered[col, row]);

                // المسميات كاملة في خانة واحدة: لا خانة نصها حرف واحد من كلمة أطول
                Assert.DoesNotContain(cells, c => c.Text.Length == 1 && c.Text != "م");

                // مسميات الدرجات رأسية، وأسماء المواد أفقية
                Assert.Contains(cells, c => c.Slant && c.Text == "ملف التقييم");
                Assert.Contains(cells, c => !c.Slant && c.Text == "اللغة العربية");

                // النهاية العظمى/الصغرى (١٠٠ و٥٠) تُكتب تحت كل فصل على حدة ولا تُدمج في خانة واحدة فوق الفصلين
                foreach (var cell in cells.Where(c => c.FillRow == SheetHeader.MaxRow || c.FillRow == SheetHeader.MinRow))
                {
                    var terms = cols.Skip(cell.Col).Take(cell.ColEnd - cell.Col + 1)
                        .Select(c => c.Term ?? "").Distinct().Count();
                    Assert.Equal(1, terms);
                }
            }
        }

        [Fact]
        public void AnnualHeaderShowsTermsAndPairTotalsAsWholeLabels()
        {
            var cols = Pdf.AnnualColumns(School(), 1, null);
            var cells = SheetHeader.Build(cols);
            Assert.Contains(cells, c => c.Slant && c.Text == "الفصل الأول");
            Assert.Contains(cells, c => c.Slant && c.Text == "الفصل الثاني");
            Assert.Contains(cells, c => c.Slant && c.Text == "مجموع الفصلين");
            Assert.Contains(cells, c => c.Slant && c.Text == "متوسط الفصلين");
            // الارتفاع اللازم للترويسة يكفي أطول مسمّى رأسي (لا قص للمسميات)
            var heights = SheetHeader.Heights(cells, 9f);
            Assert.Equal(SheetHeader.Rows, heights.Length);
            var longest = cells.Where(c => c.Slant).OrderByDescending(c => SheetHeader.Needed(c, 9f)).First();
            var span = 0f;
            for (var r = longest.Row; r <= longest.RowEnd; r++) span += heights[r];
            Assert.True(span + 0.5f >= SheetHeader.Needed(longest, 9f), "الترويسة أقصر من أطول مسمّى رأسي");
        }

        [Fact]
        public void ScreenTableUsesTheSameColumnsAsThePdf()
        {
            var school = School();
            var cols = SheetLayout.Mid(school, 3, null);
            var head = Results.SheetHead(cols);
            Assert.Equal(cols.Count, head.Count);
            var table = Results.SheetTable(cols, Enumerable.Empty<ResultRow>());
            // عمود إشارة سقوط مخفي لكل مادة تُطوَّق درجتها بدائرة (يستخدمه الشاشة في رسم الدائرة)
            var visible = table.Columns.Cast<System.Data.DataColumn>().Where(c => !c.ColumnName.EndsWith(Results.AlarmSuffix)).ToArray();
            Assert.Equal(cols.Count + cols.Count(c => c.Alarm != null), table.Columns.Count);
            Assert.Equal(cols.Select(c => c.Key).ToArray(), visible.Select(c => c.ColumnName).ToArray());
            Assert.Equal(cols.Select(c => c.SubText).ToArray(), visible.Select(c => c.Caption).ToArray());
        }

        [Fact]
        public void EmptyCellsStillProduceAColumnWithNoValue()
        {
            var cols = SheetLayout.Mid(School(), 2, null);
            var row = new ResultRow
            {
                Student = new Student { Name = "تلميذ بلا بيانات", Grade = 2 },
                Result = new StudentResult { Subjects = new System.Collections.Generic.List<SubjectResult>() }
            };
            // لا استثناءات، وكل عمود موجود ويُرجع نصاً فارغاً حيث لا توجد بيانات — لا يُحذف عمود
            foreach (var c in cols) Assert.NotNull(c.Value(row, 1));
            Assert.Equal("", cols.First(c => c.Key == "secret").Value(row, 1));
            Assert.Equal("", cols.First(c => c.Key == "birth").Value(row, 1));
            Assert.Equal("", cols.First(c => c.Key == "seat").Value(row, 1));
            Assert.Equal("تلميذ بلا بيانات", cols.First(c => c.Key == "name").Value(row, 1));
        }

        /// <summary>
        /// لا تُطبع أي علامة | ولا أي محرف تحكم/اتجاه مخفي داخل أي خانة (لا في الترويسة ولا في القيم).
        /// الشرطة الرأسية التي كانت تظهر بعد الأرقام في الشيت مصدرها محارف مخفية/نص مُدار لا يُقصد طبعه.
        /// </summary>
        [Fact]
        public void NoPrintedCellContainsAHiddenOrBarCharacter()
        {
            static void Clean(string text, string where)
            {
                foreach (var ch in text ?? "")
                {
                    var code = (int)ch;
                    // 10 و13 مسموحان: سطر جديد بين عنوان العمود ونهايته العظمى/الصغرى في الترويسة
                    var bad = code == 124 || code == 92 || (code < 32 && code != 10 && code != 13)
                              || (code >= 0x7f && code <= 0xa0)     // DEL ومحارف C1
                              || (code >= 0x2000 && code <= 0x206f) // علامات الاتجاه والمسافات المخفية
                              || (code >= 0xfe00 && code <= 0xfe0f); // محددات التنويع
                    Assert.False(bad, where + " فيه محرف غير مسموح U+" + code.ToString("X4") + " في: " + text);
                }
            }
            for (var grade = 1; grade <= 6; grade++)
            {
                var cols = SheetLayout.Mid(School(), grade, null);
                foreach (var c in cols)
                {
                    foreach (var text in new[] { c.Band, c.Subject, c.Title, c.Max, c.Min, c.SubText })
                        Clean(text, "عمود " + c.Key);
                    var row = new ResultRow
                    {
                        Student = new Student { Name = "تلميذ " + grade, Grade = grade },
                        Result = new StudentResult { Subjects = new System.Collections.Generic.List<SubjectResult>() }
                    };
                    Clean(c.Value != null ? c.Value(row, 1) : "", "قيمة العمود " + c.Key);
                }
            }
        }

        /// <summary>التلميذ اللي لسه ما اترصدش له أي درجة: خانات الدرجات والتقدير والإجراء والمجموع والترتيب تطلع فاضية.</summary>
        [Fact]
        public void MidSheetLeavesMarksCellsEmptyUntilRecorded()
        {
            using (var db = new Database(System.IO.Path.Combine(Temp.Folder(), "k.db")))
            {
                var marked = new Student { Grade = 2, Name = "أحمد", Class = "أ", Gender = "ذكر" };
                var unmarked = new Student { Grade = 2, Name = "بسمة", Class = "أ", Gender = "أنثى" };
                db.Save(marked);
                db.Save(unmarked);
                db.SetMark(marked.Id, "arabic", 1, Components.Total, Mark.Of(30));
                db.SetMark(marked.Id, "arabic", 1, Components.Exam, Mark.Of(45));

                var rows = Results.Build(db, 2, Period.MidYear);
                var cols = SheetLayout.Mid(db.School, 2, db.SubjectConfigs(2));
                string Cell(string name, string key)
                {
                    var row = rows.First(r => r.Student.Name == name);
                    return cols.First(c => c.Key == key).Value(row, 1);
                }

                foreach (var key in new[] { "arabic_file", "arabic_exam", "arabic_total",
                                            "total", "totalLevel", "totalProc", "rank", "attendance" })
                    Assert.Equal("", Cell("بسمة", key));

                Assert.Equal("45", Cell("أحمد", "arabic_exam"));
                Assert.NotEqual("", Cell("أحمد", "arabic_total"));

                // «التقدير» و«الإجراء» لكل مادة أُلغيا نهائياً: الباقي هو التقدير والإجراء العامان فقط
                Assert.DoesNotContain(cols, c => c.Key.EndsWith("_level") || c.Key.EndsWith("_proc"));
                Assert.Contains(cols, c => c.Key == "totalLevel");
                Assert.Contains(cols, c => c.Key == "totalProc");
            }
        }

        /// <summary>دائرة السقوط: درجة المادة اللي رسب فيها التلميذ تُطوَّق في المطبوع والشاشة، والناجح لا.</summary>
        [Fact]
        public void FailingSubjectTotalGetsAlarmCircle()
        {
            using (var db = new Database(System.IO.Path.Combine(Temp.Folder(), "k.db")))
            {
                var failing = new Student { Grade = 2, Name = "سامي", Class = "أ", Gender = "ذكر" };
                var passing = new Student { Grade = 2, Name = "هدى", Class = "أ", Gender = "أنثى" };
                db.Save(failing);
                db.Save(passing);
                // سامي: ٥ من ٦٠ في الامتحان (راسب)، هدى: ٣٠ + ٤٥ (ناجحة)
                db.SetMark(failing.Id, "arabic", 1, Components.Exam, Mark.Of(5));
                db.SetMark(passing.Id, "arabic", 1, Components.Total, Mark.Of(30));
                db.SetMark(passing.Id, "arabic", 1, Components.Exam, Mark.Of(45));

                var rows = Results.Build(db, 2, Period.MidYear);
                var cols = SheetLayout.Mid(db.School, 2, db.SubjectConfigs(2));
                var totalCol = cols.First(c => c.Key == "arabic_total");
                Assert.NotNull(totalCol.Alarm);
                Assert.True(totalCol.Alarm(rows.First(r => r.Student.Name == "سامي")));
                Assert.False(totalCol.Alarm(rows.First(r => r.Student.Name == "هدى")));

                // جدول الشاشة يحمل عمود إشارة السقوط المخفي حتى ترسم الشاشة الدائرة
                var table = Results.SheetTable(cols, rows);
                var alarmColumn = "arabic_total" + Results.AlarmSuffix;
                Assert.True(table.Columns.Contains(alarmColumn));
                // الراسب إشارته "1" (فتُرسم حول درجته الدائرة على الشاشة)، والناجح بلا إشارة
                Assert.Equal("1", Convert.ToString(table.Rows.Cast<System.Data.DataRow>()
                    .Single(r => Convert.ToString(r["name"]) == "سامي")[alarmColumn]));
                Assert.Equal("", Convert.ToString(table.Rows.Cast<System.Data.DataRow>()
                    .Single(r => Convert.ToString(r["name"]) == "هدى")[alarmColumn]));
            }
        }

        [Fact]
        public void AnnualHeaderMergesEachSubjectNameOnceAndHasNoExamMinimum()
        {
            var cols = Pdf.AnnualColumns(School(), 1, null);
            var cells = SheetHeader.Build(cols);
            // اسم المادة يُدمج فوق كل فصوله وخاناته مرة واحدة فقط (لا يتكرر ولا يُقص في الخانات الضيقة)
            Assert.Single(cells, c => c.FillRow == SheetHeader.SubjectRow && c.Text == "اللغة العربية");
            Assert.Single(cells, c => c.FillRow == SheetHeader.SubjectRow && c.Text == "الرياضيات");
            Assert.DoesNotContain(cells, c => c.Text == "لغة العرب" || c.Text == "اللغة العربي");
            // خانات الفصل الثاني = خانات الفصل الأول: النهاية الصغرى «١٨» أُلغيت من تحت امتحان الفصل الثاني
            Assert.DoesNotContain(cols, c => c.Min == "18");
            Assert.DoesNotContain(cells, c => c.Text == "18");
        }

        [Fact]
        public void MidOutcomeCategoriesAreTheThreePrintedOnes()
        {
            Assert.Equal(new[] { "ناجح", "برنامج علاجي", "غير مكتمل" }, SheetLayout.OutcomeCategories);
            Assert.Equal("ناجح", SheetLayout.OutcomeCategory(new StudentResult { Outcome = Outcome.Passed }));
            Assert.Equal("برنامج علاجي", SheetLayout.OutcomeCategory(new StudentResult { Outcome = Outcome.Remedial }));
            Assert.Equal("برنامج علاجي", SheetLayout.OutcomeCategory(new StudentResult { Outcome = Outcome.SecondRound }));
            Assert.Equal("غير مكتمل", SheetLayout.OutcomeCategory(new StudentResult { Outcome = Outcome.Incomplete }));
        }
    }
}
