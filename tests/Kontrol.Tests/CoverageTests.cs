using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using Kontrol.Core;
using Xunit;

namespace Kontrol.Tests
{
    /// <summary>
    /// تغطية إضافية: صفوف النتائج للفترات الثلاث (نصف/آخر/دور ثانٍ)، وجدول العرض،
    /// ومحتوى ملف Excel المُصدَّر فعلاً، وسلوك حذف التلميذ من قاعدة البيانات.
    /// </summary>
    public class CoverageTests
    {
        private const int Grade = 4;

        private static Database Setup(out SchoolInfo school)
        {
            var db = new Database(Path.Combine(Temp.Folder(), "k.db"));
            school = new SchoolInfo
            {
                Governorate = "مطروح", School = "التجريبية", Year = "2026/2027",
                SchoolDaysTerm1 = 100, SchoolDaysTerm2 = 100
            };
            db.School = school;
            var sch = school;
            AddStudent(db, school, "ناجح كامل", "منقول", s => { });
            // امتحان علوم آخر العام 5 (< 18) فيرسب فيها، ثم ينجح في الدور الثاني بـ 64
            AddStudent(db, school, "يحتاج دور ثان", "منقول", s =>
            {
                db.SetMark(s.Id, "science", 2, Components.Exam, Mark.Of(5));
                db.SetMark(s.Id, "science", 3, Components.Total, Mark.Of(64));
            });
            // غائب كلي منقطع: كل المواد الممتحنة غ في الفصلين، والأنشطة صفر
            AddStudent(db, school, "غائب منقطع", "منقطع", s =>
            {
                foreach (var subject in Grades.SubjectsFor(Grade, sch, s.Religion))
                    for (var term = 1; term <= 2; term++)
                    {
                        if (subject.HasExam)
                        {
                            db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Absent);
                            db.SetMark(s.Id, subject.Key, term, Components.Exam, Mark.Absent);
                        }
                        else db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(0));
                    }
            });
            // ناقص: امتحان الدراسات في آخر العام غير مرصود أصلاً
            AddStudent(db, school, "ناقص الدرجات", "منقول", s =>
                db.SetMark(s.Id, "social", 2, Components.Exam, Mark.Empty));
            // ناجح في الدرجات راسب في الحضور (40 + 40 غياب من 200 يوم = 60%)
            AddStudent(db, school, "حضور ضعيف", "منقول", s =>
            {
                db.SetAbsence(s.Id, 1, 40);
                db.SetAbsence(s.Id, 2, 40);
            });
            return db;
        }

        private static Student AddStudent(Database db, SchoolInfo school, string name, string status, Action<Student> customize)
        {
            var s = new Student { Grade = Grade, Name = name, Class = "أ", Religion = "مسلم", Status = status, Gender = "ذكر" };
            db.Save(s);
            foreach (var subject in Grades.SubjectsFor(Grade, school, s.Religion))
                for (var term = 1; term <= 2; term++)
                    if (subject.HasExam)
                    {
                        db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(40));
                        db.SetMark(s.Id, subject.Key, term, Components.Exam, Mark.Of(60));
                    }
                    else db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(80));
            customize(s);
            return s;
        }

        private static ResultRow Row(List<ResultRow> rows, string name) =>
            rows.Single(r => r.Student.Name == name);

        [Fact]
        public void PartialCourseworkShownIsSumOfEnteredParts()
        {
            using (var db = Setup(out var school))
            {
                AddStudent(db, school, "رصد جزئي", "منقول", s =>
                {
                    // بدون الإجمالي المباشر: واجب 5 + حصة 2.5 فقط، وبقية المكونات فارغة
                    db.SetMark(s.Id, "arabic", 1, Components.Total, Mark.Empty);
                    db.SetMark(s.Id, "arabic", 1, "hw", Mark.Of(5));
                    db.SetMark(s.Id, "arabic", 1, "cw", Mark.Of(2.5m));
                    // عملى العلوم بنصف العام
                    db.SetMark(s.Id, "science", 1, Components.Practical, Mark.Of(6));
                });
                var row = Row(Results.Build(db, Grade, Period.MidYear), "رصد جزئي");
                var arabic = row.Result.Subjects.First(s => s.Subject.Key == "arabic");
                // كما في SUM(F:J) بصفحات المواد بالإكسل: مجموع ما رُصد فعلاً، للعرض في الشيت
                Assert.Equal("7.5", arabic.First.CourseworkShown.ToString());
                Assert.False(arabic.First.Complete);
                var science = row.Result.Subjects.First(s => s.Subject.Key == "science");
                Assert.Equal("6", science.First.Practical.ToString());
            }
        }

        [Fact]
        public void EveryPeriodBuildsCorrectRows()
        {
            using (var db = Setup(out var school))
            {
                // نصف العام
                var mid = Results.Build(db, Grade, Period.MidYear);
                var ok = Row(mid, "ناجح كامل");
                Assert.Equal(Outcome.Passed, ok.Result.Outcome);
                Assert.Equal(500m, ok.Result.Total.Value);
                Assert.Equal(Levels.Excellent, ok.Result.TotalLevel);
                Assert.Equal(1, ok.Result.Rank);
                Assert.Equal(Outcome.Passed, Row(mid, "يحتاج دور ثان").Result.Outcome);
                Assert.Equal(Outcome.Remedial, Row(mid, "غائب منقطع").Result.Outcome);
                Assert.Contains("العلوم", Row(mid, "غائب منقطع").Result.FailedSubjects);
                // الحضور الضعيف في نصف العام ملاحظة فقط، لا يغيّر النتيجة (عمودا CN وM في "شيت نصف")
                var weakMid = Row(mid, "حضور ضعيف");
                Assert.Equal(Outcome.Passed, weakMid.Result.Outcome);
                Assert.True(weakMid.Result.AttendanceFailed);
                Assert.Equal(Outcome.Passed, Row(mid, "ناقص الدرجات").Result.Outcome);

                // آخر العام
                var annual = Results.Build(db, Grade, Period.Annual);
                Assert.Equal(Outcome.Passed, Row(annual, "ناجح كامل").Result.Outcome);
                // الناجح من أول مرة لا قرار دور ثانٍ له: الخانة فارغة كما في الشيت
                Assert.Equal("", Row(annual, "ناجح كامل").FinalDecision);
                var retry = Row(annual, "يحتاج دور ثان");
                Assert.Equal(Outcome.SecondRound, retry.Result.Outcome);
                Assert.Contains(retry.Result.Subjects, s => s.Subject.Key == "science" && s.Failed);
                Assert.False(string.IsNullOrEmpty(retry.SecondRound));
                Assert.Equal("موقوف قيده", Row(annual, "غائب منقطع").FinalDecision);
                var incomplete = Row(annual, "ناقص الدرجات");
                Assert.Equal(Outcome.Incomplete, incomplete.Result.Outcome);
                Assert.Equal("", incomplete.FinalDecision);
                var att = Row(annual, "حضور ضعيف");
                Assert.Equal(Outcome.SecondRound, att.Result.Outcome);
                Assert.Empty(att.Result.FailedSubjects);
                Assert.True(att.Result.AttendanceFailed);

                // الدور الثاني: درجة 64 تحل محل متوسط العلوم فينجح التلميذ
                var second = Results.Build(db, Grade, Period.SecondRound);
                var passedRetry = Row(second, "يحتاج دور ثان");
                Assert.Equal(Outcome.Passed, passedRetry.Result.Outcome);
                Assert.Equal(64m, passedRetry.Result.Subjects.Single(s => s.Subject.Key == "science").Score.Value);
                Assert.StartsWith("ناجح و منقول", passedRetry.FinalDecision);
                Assert.Equal("موقوف قيده", Row(second, "غائب منقطع").FinalDecision);
                Assert.Equal(Outcome.Incomplete, Row(second, "ناقص الدرجات").Result.Outcome);

                // جدول العرض نفسه (ما يظهر في شاشة النتائج ويُصدَّر)
                string Cell(DataTable t, string name, string column)
                {
                    foreach (DataRow r in t.Rows)
                        if ((string)r["name"] == name) return r[column].ToString();
                    return "";
                }

                var midTable = Results.ToTable(Grade, mid, school, null, Period.MidYear);
                Assert.Contains(midTable.Columns.Cast<DataColumn>(), c => c.Caption == "المجموع\n500");
                Assert.Equal("500", Cell(midTable, "ناجح كامل", "total"));
                Assert.Contains("عدم تحقيق نسبة الحضور", Cell(midTable, "حضور ضعيف", "notes"));
                Assert.Contains("علاج", Cell(midTable, "غائب منقطع", "outcome"));

                var annualTable = Results.ToTable(Grade, annual, school, null, Period.Annual);
                Assert.Contains("الدور الثاني:", Cell(annualTable, "يحتاج دور ثان", "notes"));
                Assert.Contains("دور ثان بسبب الغياب", Cell(annualTable, "حضور ضعيف", "notes"));
                Assert.StartsWith("ناقص:", Cell(annualTable, "ناقص الدرجات", "notes"));

                var secondTable = Results.ToTable(Grade, second, school, null, Period.SecondRound);
                Assert.StartsWith("ناجح و منقول", Row(second, "يحتاج دور ثان").FinalDecision);
                Assert.Contains("64", Cell(secondTable, "يحتاج دور ثان", "science_final"));
            }
        }

        [Fact]
        public void ExportedResultsExcelContainsOurTable()
        {
            using (var db = Setup(out var school))
            {
                var annual = Results.Build(db, Grade, Period.Annual);
                var table = Results.ToTable(Grade, annual, school);
                var path = Path.Combine(Temp.Folder(), "results.xlsx");
                ExcelIO.WriteTable(table, "نتيجة آخر العام", path);

                using (var book = new ClosedXML.Excel.XLWorkbook(path))
                {
                    var sheet = book.Worksheet("البيانات");
                    Assert.Equal("نتيجة آخر العام", sheet.Cell(1, 1).GetString());
                    var headers = Enumerable.Range(1, table.Columns.Count).Select(c => sheet.Cell(3, c).GetString()).ToList();
                    Assert.Contains("رقم الجلوس", headers);
                    Assert.Contains("المجموع\n500", headers);
                    Assert.Contains("ملاحظات", headers);

                    int RowOf(string name)
                    {
                        for (var r = 4; r < 4 + table.Rows.Count; r++)
                            if (sheet.Cell(r, 2).GetString() == name) return r; // العمود الثاني: «الاسم» بعد «م» مباشرة
                        return -1;
                    }

                    var row = RowOf("ناجح كامل");
                    Assert.True(row > 0);
                    Assert.Equal("500", sheet.Cell(row, headers.IndexOf("المجموع\n500") + 1).GetString());
                    Assert.Equal("ناجح", sheet.Cell(row, headers.IndexOf("النتيجة") + 1).GetString());
                    Assert.Equal("موقوف قيده", Row(annual, "غائب منقطع").FinalDecision);
                    Assert.Contains("الدور الثاني:",
                        sheet.Cell(RowOf("يحتاج دور ثان"), headers.IndexOf("ملاحظات") + 1).GetString());
                }
            }
        }

        [Fact]
        public void DeletingAStudentRemovesItsMarksAndAbsence()
        {
            using (var db = Setup(out _))
            {
                var student = db.Students(Grade).First();
                Assert.True(db.Scores(Grade).ContainsKey(student.Id));
                db.SetAbsence(student.Id, 1, 3);
                db.Delete(student);
                Assert.DoesNotContain(db.Students(Grade), s => s.Id == student.Id);
                Assert.False(db.Scores(Grade).ContainsKey(student.Id));
                Assert.False(db.Absences(Grade).ContainsKey((student.Id, 1)));
            }
        }

        [Fact]
        public void StudentImportSectionsSetStatusAndSkipHeaders()
        {
            var path = Path.Combine(Temp.Folder(), "sections.xlsx");
            using (var book = new ClosedXML.Excel.XLWorkbook())
            {
                var sheet = book.Worksheets.Add("بيانات");
                sheet.RightToLeft = true;
                sheet.Cell(1, 1).Value = "بيانات تلاميذ الصف الرابع الابتدائي";
                var headers = new[] { "الاسم", "الرقم القومي", "الفصل", "الديانة", "حالة القيد" };
                for (var c = 0; c < headers.Length; c++) sheet.Cell(2, c + 1).Value = headers[c];
                void Row(int r, string name, string status = "")
                {
                    sheet.Cell(r, 1).Value = name;
                    if (status != "") sheet.Cell(r, 5).Value = status;
                }
                Row(3, "الطلاب المنقولون");
                Row(4, "محمد علي حسن");
                Row(5, "الطلاب المحولون");
                Row(6, "سارة محمود إبراهيم");
                Row(7, "علياء كريم سامي", "مستجد");
                Row(8, "الطلاب المستجدون");
                Row(9, "يوسف إبراهيم خليل");
                book.SaveAs(path);
            }
            var students = ExcelIO.ReadStudents(path, 4);
            Assert.Equal(4, students.Count); // عناوين الأقسام ليست تلاميذ ولا تأخذ ترتيباً
            Assert.Equal("منقول", students[0].Status);
            Assert.Equal("محول", students[1].Status);
            Assert.Equal("مستجد", students[2].Status); // الحالة الصريحة في العمود تتقدم على القسم
            Assert.Equal("مستجد", students[3].Status);
        }

        [Fact]
        public void MarksImportRejectsWrongSubject()
        {
            using (var db = Setup(out var school))
            {
                var arabic = Grades.Find(Grade, "arabic", school);
                var path = Path.Combine(Temp.Folder(), "arabic.xlsx");
                ExcelIO.WriteMarksTemplate(db, Grade, arabic, 1, path);
                var ex = Assert.Throws<InvalidOperationException>(() => ExcelIO.ImportMarks(db, path, "math"));
                Assert.Contains("المادة في الملف هي (اللغة العربية)", ex.Message);
                // وبالمادة الصحيحة المقصودة يُستورد طبيعياً
                Assert.True(ExcelIO.ImportMarks(db, path, "arabic") > 0);
            }
        }

        [Fact]
        public void EntryParserAcceptsOnlyNumbersAbsentOrPassFail()
        {
            Assert.True(Mark.TryParseEntry("اجتاز", 5m, out var ok, out _) && ok.Value == 5m);
            Assert.True(Mark.TryParseEntry("لم يجتز", 5m, out var no, out _) && no.Value == 0m);
            Assert.True(Mark.TryParseEntry("غ", 5m, out var abs, out _) && abs.IsAbsent);
            Assert.True(Mark.TryParseEntry("3.5", 5m, out var num, out _) && num.Value == 3.5m);
            Assert.False(Mark.TryParseEntry("ممتاز", 5m, out _, out _));
            Assert.False(Mark.TryParseEntry("7", 5m, out _, out _));
            Assert.False(Mark.TryParseEntry("خمسة", 5m, out _, out _));
        }

        [Fact]
        public void CommitteesPairTwoGradesPerDesk()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                db.School = new SchoolInfo { Year = "2026/2027" };
                Student Mk(int grade, string name)
                {
                    var s = new Student { Grade = grade, Name = name, Religion = "مسلم", Status = "منقول" };
                    db.Save(s);
                    return s;
                }
                Mk(1, "أحمد أولى"); Mk(1, "بكر أولى"); Mk(1, "تامر أولى");
                Mk(2, "خالد ثانية"); Mk(2, "سالم ثانية");
                // الصفان 1 و2 في الجلسة نفسها: يُوزَّعان معاً على اللجان كلها
                db.SaveGradeSessions(new[] { 1, 1, 2, 2, 2, 2 });
                var plan = db.AssignCommittees(new[] { 100, 200, 300, 400, 500, 600 }, new[] { 2, 2 }, new[] { 1, 1, 2, 2, 2, 2 });
                Assert.True(plan.Fits);
                Assert.Single(plan.Sessions);
                Assert.Equal(new[] { 1, 2 }, plan.Sessions[0].GradeNumbers);
                // كل صف له بدايته الخاصة في أرقام الجلوس
                Assert.Equal(new[] { 100, 101, 102 }, db.Students(1).Select(s => s.SeatNumber).OrderBy(n => n).ToArray());
                Assert.Equal(new[] { 200, 201 }, db.Students(2).Select(s => s.SeatNumber).OrderBy(n => n).ToArray());
                var all = db.Students(1).Concat(db.Students(2)).ToList();
                // الدرج الواحد: تلميذان من الصفين المختلفين
                foreach (var desk in all.GroupBy(s => (s.Committee, s.Desk)))
                {
                    Assert.True(desk.Count() <= 2);
                    if (desk.Count() == 2) Assert.Equal(2, desk.Select(s => s.Grade).Distinct().Count());
                }
                // القسمة بالتساوي: 3 و2 على اللجنتين
                Assert.Equal(new[] { 3, 2 }, new[] { 1, 2 }.Select(c => all.Count(s => s.Committee == c)).ToArray());
            }
        }

        [Fact]
        public void EverySessionSpreadsOverAllCommitteesAndReusesThem()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                db.School = new SchoolInfo { Year = "2026/2027" };
                foreach (var grade in new[] { 1, 2, 3, 4 })
                    for (var i = 0; i < 4; i++)
                        db.Save(new Student { Grade = grade, Name = $"تلميذ {grade}-{i}", Religion = "مسلم", Status = "منقول" });
                foreach (var grade in new[] { 5, 6 })
                    for (var i = 0; i < 3; i++)
                        db.Save(new Student { Grade = grade, Name = $"تلميذ {grade}-{i}", Religion = "مسلم", Status = "منقول" });
                // الصفوف 1–4 في الجلسة الأولى، والصفان 5–6 في الثانية
                db.SaveExamSessions(2);
                db.SaveGradeSessions(new[] { 1, 1, 1, 1, 2, 2 });
                var starts = new[] { 1001, 2001, 3001, 4001, 5001, 6001 };
                var desks = new[] { 4, 4, 4, 4 };
                var plan = db.AssignCommittees(starts, desks, new[] { 1, 1, 1, 1, 2, 2 });
                Assert.True(plan.Fits);
                Assert.Equal(2, plan.Sessions.Count);
                Assert.Equal(new[] { 4, 4, 4, 4 }, plan.Sessions[0].PerCommittee);
                Assert.Equal(new[] { 2, 2, 1, 1 }, plan.Sessions[1].PerCommittee);
                Assert.Equal(4, plan.Committees);

                var all = Enumerable.Range(1, 6).SelectMany(g => db.Students(g)).ToList();
                // كل جلسة تُستخدم فيها اللجان كلها (نفس الأرقام 1…4)
                var first = all.Where(s => s.Grade <= 4).ToList();
                var second = all.Where(s => s.Grade >= 5).ToList();
                Assert.Equal(new[] { 1, 2, 3, 4 }, first.Select(s => s.Committee).Distinct().OrderBy(c => c).ToArray());
                Assert.Equal(new[] { 1, 2, 3, 4 }, second.Select(s => s.Committee).Distinct().OrderBy(c => c).ToArray());
                // أرقام الجلوس: كل صف يبدأ من بدايته ويكمل بالتسلسل
                foreach (var grade in new[] { 1, 2, 3, 4, 5, 6 })
                {
                    var seats = db.Students(grade).Select(s => s.SeatNumber).OrderBy(n => n).ToArray();
                    var expected = Enumerable.Range(starts[grade - 1], seats.Length).ToArray();
                    Assert.Equal(expected, seats);
                }
            }
        }

        [Fact]
        public void PlanReportsShortageBeforeDistribution()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                db.School = new SchoolInfo { Year = "2026/2027" };
                for (var i = 0; i < 5; i++)
                    db.Save(new Student { Grade = 1, Name = "تلميذ " + i, Religion = "مسلم", Status = "منقول" });
                var starts = new[] { 100, 200, 300, 400, 500, 600 };
                // 5 تلاميذ على 2 لجنة × 2 درج (سعة 8): يكفي
                var ok = db.PlanSeating(new[] { 2, 2 }, new[] { 1, 1, 1, 1, 1, 1 }, starts);
                Assert.True(ok.Fits);
                Assert.Equal(new[] { 3, 2 }, ok.Sessions[0].PerCommittee);
                Assert.Equal(2, ok.Sessions[0].NeededDesks);
                // 5 تلاميذ على 2 لجنة × 1 درج (سعة 4): لا يكفي ويُقال قبل التنفيذ
                var short_ = db.PlanSeating(new[] { 1, 1 }, new[] { 1, 1, 1, 1, 1, 1 }, starts);
                Assert.False(short_.Fits);
                Assert.Contains(short_.Problems, p => p.Contains("لجنة 1") && p.Contains("درج"));
                Assert.All(db.Students(1), s => Assert.Equal(0, s.SeatNumber));
                // بدايات أرقام جلوس متقاطعة بين صفين: تُرفض
                db.Save(new Student { Grade = 2, Name = "ثاني", Religion = "مسلم", Status = "منقول" });
                var overlap = db.PlanSeating(new[] { 40, 40 }, new[] { 1, 1, 1, 1, 1, 1 }, new[] { 100, 103, 300, 400, 500, 600 });
                Assert.False(overlap.Fits);
                Assert.Contains(overlap.Problems, p => p.Contains("تتعارض"));
            }
        }

        [Fact]
        public void GradeSessionsRoundTripInsufficientDesksAndClear()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                db.School = new SchoolInfo { Year = "2026/2027" };
                for (var i = 0; i < 3; i++)
                    db.Save(new Student { Grade = 4, Name = "تلميذ " + i, Religion = "مسلم", Status = "منقول" });
                db.SaveExamSessions(2);
                db.SaveGradeSessions(new[] { 1, 2, 1, 1, 1, 1 });
                Assert.Equal(2, db.ExamSessions());
                Assert.Equal(new[] { 1, 2, 1, 1, 1, 1 }, db.GradeSessions());

                // أدراج غير كافية: التوزيع يُرفض وتبقى أرقام الجلوس كما هي (لا توزيع جزئي)
                var starts = new[] { 4001, 4002, 4003, 4004, 4005, 4006 };
                Assert.Throws<InvalidOperationException>(() => db.AssignCommittees(starts, new[] { 1 }, new[] { 1, 2, 1, 1, 1, 1 }));
                Assert.All(db.Students(4), s => Assert.Equal(0, s.SeatNumber));

                // توزيع ناجح ثم مسح كامل للتوزيع والجلسات وإعدادات الأدراج
                db.SaveCommitteesDesks(new[] { 2 });
                db.AssignCommittees(starts, new[] { 2 }, new[] { 1, 2, 1, 1, 1, 1 });
                Assert.All(db.Students(4), s => Assert.True(s.SeatNumber > 0));
                db.ClearSeatDistribution();
                Assert.All(db.Students(4), s => Assert.Equal(0, s.SeatNumber));
                Assert.Equal(new[] { 1, 1, 1, 1, 1, 1 }, db.GradeSessions());
                Assert.Equal(1, db.ExamSessions());
                Assert.Empty(db.CommitteesDesks());
            }
        }

        [Fact]
        public void SubjectMaxSettingPersistsAndSubjectAlwaysShown()
        {
            using (var db = Setup(out var school))
            {
                // لا إخفاء/إظهار للمواد بعد الآن: كل المواد تظهر دائماً في الرصد والشيت، ويبقى ضبط النهاية العظمى فقط
                db.SaveSubjectConfigs(Grade, new[] { new SubjectConfig { Key = "social", MaxTotal = 80m } });
                var rows = Results.Build(db, Grade, Period.Annual);
                var ok = Row(rows, "ناجح كامل");
                Assert.Contains(ok.Result.Subjects, s => s.Subject.Key == "social");
                Assert.Equal(80m, db.SubjectConfigs(Grade).Single(c => c.Key == "social").MaxTotal);
            }
        }

        [Fact]
        public void ObserverAssignmentIsManualPerCommittee()
        {
            using (var db = Setup(out _))
            {
                db.SetCommitteeObservers(1, new[] { "أحمد", "محمد" });
                db.SetCommitteeObservers(2, new[] { "علي", " " });
                var saved = db.ObserverAssignment();
                Assert.Equal(new[] { "أحمد", "محمد" }, saved[1]);
                Assert.Equal(new[] { "علي" }, saved[2]);

                // الحفظ التلقائي عند إفراغ خانة يحذف الاسم فقط، ولا يمس اللجان الأخرى
                db.SetCommitteeObservers(1, new[] { "أحمد", "" });
                Assert.Equal(new[] { "أحمد" }, db.ObserverAssignment()[1]);

                // مسح لجنة كاملة
                db.SetCommitteeObservers(2, new string[0]);
                Assert.False(db.ObserverAssignment().ContainsKey(2));

                db.ClearObserverAssignment();
                Assert.Empty(db.ObserverAssignment());
            }
        }

        [Fact]
        public void ExportFileHasStudentsAndObserversSheets()
        {
            using (var db = Setup(out _))
            {
                db.SetCommitteeObservers(1, new[] { "أحمد", "محمد" });
                var students = new DataTable();
                foreach (var c in new[] { "رقم الجلوس", "الاسم", "اللجنة" }) students.Columns.Add(c);
                students.Rows.Add("1001", "تلميذ أول", "1");
                var observers = new DataTable();
                foreach (var c in new[] { "اللجنة", "الملاحظ الأول", "الملاحظ الثاني" }) observers.Columns.Add(c);
                observers.Rows.Add("1", "أحمد", "محمد");

                var path = Path.Combine(Path.GetTempPath(), "kontrol-export-" + Guid.NewGuid().ToString("N") + ".xlsx");
                try
                {
                    ExcelIO.WriteTables(new[]
                    {
                        new ExcelIO.ExportSheet { Name = "البيانات", Title = "تلاميذ الصف الأول", Table = students },
                        new ExcelIO.ExportSheet { Name = "الملاحظون", Title = "ملاحظو اللجان", Table = observers }
                    }, path);
                    using (var book = new ClosedXML.Excel.XLWorkbook(path))
                    {
                        Assert.Equal(2, book.Worksheets.Count);
                        Assert.Equal("تلميذ أول", book.Worksheet("البيانات").Cell(4, 2).GetString());
                        Assert.Equal("أحمد", book.Worksheet("الملاحظون").Cell(4, 2).GetString());
                    }
                }
                finally { if (File.Exists(path)) File.Delete(path); }
            }
        }

        [Fact]
        public void MaxOverrideScalesComponentsAndLevels()
        {
            using (var db = Setup(out var school))
            {
                db.SaveSubjectConfigs(Grade, new[] { new SubjectConfig { Key = "arabic", MaxTotal = 200m } });
                var arabic = Grades.Find(Grade, "arabic", school).WithMax(200m);
                Assert.Equal(80m, Components.Max(arabic, 1, Components.Total));
                Assert.Equal(120m, Components.Max(arabic, 1, Components.Exam));
                Assert.Equal(10m, Components.Max(arabic, 1, "hw"));
                Assert.Equal(100m, arabic.PassMark);
                var rows = Results.Build(db, Grade, Period.MidYear);
                var ok = Row(rows, "ناجح كامل");
                Assert.Equal(600m, ok.Result.TotalMax);
                // العربي رُصد 40+60=100 من 200 = 50% ⇒ مقبول
                Assert.Equal(Levels.Acceptable, ok.Result.Subjects.First(s => s.Subject.Key == "arabic").Level);
            }
        }

        [Fact]
        public void LevelBandMappingFollowsSheetLevels()
        {
            // تعيين مستويات "احصاء مواد" من تقدير الشيت كما في COUNTIF على عمود التقدير بالإكسل
            Assert.Equal(Levels.ExceedsExpectations, Levels.BandOf(Levels.Excellent));
            Assert.Equal(Levels.HasSkills, Levels.BandOf(Levels.VeryGood));
            Assert.Equal(Levels.HasSkills, Levels.BandOf(Levels.Good));
            Assert.Equal(Levels.NeedsSupport, Levels.BandOf(Levels.Acceptable));
            Assert.Equal(Levels.NotMastered, Levels.BandOf(Levels.Fail));
            Assert.Equal("", Levels.BandOf(Levels.Passed));
            Assert.Equal("", Levels.BandOf(Levels.Absent));
            Assert.Equal("", Levels.BandOf(""));
        }

        [Fact]
        public void SubjectLevelCountsClassifyStudents()
        {
            using (var db = Setup(out var school))
            {
                AddStudent(db, school, "مستويات متدرجة", "منقول", s =>
                {
                    db.SetMark(s.Id, "arabic", 1, Components.Total, Mark.Of(20));   // 20+60=80 جيد جداً
                    db.SetMark(s.Id, "math", 1, Components.Total, Mark.Of(0));     // 0+55=55 مقبول
                    db.SetMark(s.Id, "math", 1, Components.Exam, Mark.Of(55));
                    db.SetMark(s.Id, "english", 1, Components.Total, Mark.Of(0));  // 0+30=30 دون المستوى
                    db.SetMark(s.Id, "english", 1, Components.Exam, Mark.Of(30));
                });
                var rows = Results.Build(db, Grade, Period.MidYear);
                var stats = Results.CountSubjectLevels(Grade, rows, school, db.SubjectConfigs(Grade));

                var arabic = stats.Single(s => s.Subject.Key == "arabic");
                Assert.False(arabic.PassFail);
                Assert.Equal(5, arabic.Present);      // الكل عدا الغائب كلياً
                Assert.Equal(4, arabic.Exceeds);      // أربعة بعلامة كاملة 100
                Assert.Equal(1, arabic.HasSkills);    // صاحب 80
                Assert.Equal(0, arabic.NeedsSupport);
                Assert.Equal(0, arabic.NotMastered);
                Assert.Equal(1, arabic.Absent);
                Assert.Equal(1, stats.Single(s => s.Subject.Key == "math").NeedsSupport);
                Assert.Equal(1, stats.Single(s => s.Subject.Key == "english").NotMastered);

                var religion = stats.Single(s => s.Subject.Kind == SubjectKind.Religion);
                Assert.True(religion.PassFail);
                Assert.Equal(5, religion.Passed);
                Assert.Equal(0, religion.NotPassed);
                Assert.Equal(1, religion.Absent);

                var pe = stats.Single(s => s.Subject.Key == "pe");
                Assert.True(pe.PassFail);
                Assert.Equal(6, pe.Present);
                Assert.Equal(5, pe.Passed);
                Assert.Equal(1, pe.NotPassed);        // أنشطة الغائب كلياً صفر
                Assert.Equal(0, pe.Absent);
            }
        }
        [Fact]
        public void ResultsTableSplitsSubjectsAndShowsActivityScores()
        {
            using (var db = Setup(out var school))
            {
                string Cell(DataTable t, string name, string column)
                {
                    foreach (DataRow r in t.Rows)
                        if ((string)r["name"] == name) return r[column].ToString();
                    return "";
                }

                var mid = Results.Build(db, Grade, Period.MidYear);
                var midTable = Results.ToTable(Grade, mid, school, null, Period.MidYear);
                // عمود «م» التسلسلي في أول الجدول
                Assert.Equal("م", midTable.Columns[0].Caption);
                Assert.Equal("1", midTable.Rows[0]["seq"].ToString());
                // تقسيم درجة المادة كما في الشيت: ملف التقييم والامتحان والمجموع منفصلة
                Assert.Equal("40", Cell(midTable, "ناجح كامل", "arabic_file"));
                Assert.Equal("60", Cell(midTable, "ناجح كامل", "arabic_exam"));
                Assert.Equal("100", Cell(midTable, "ناجح كامل", "arabic_total"));
                // درجة النشاط من نهايته العظمى ظاهرة في جدول النتائج
                Assert.Equal("80", Cell(midTable, "ناجح كامل", "pe_total"));

                var annual = Results.Build(db, Grade, Period.Annual);
                var annualTable = Results.ToTable(Grade, annual, school, null, Period.Annual);
                Assert.Equal("80", Cell(annualTable, "ناجح كامل", "pe_total1"));
                Assert.Equal("80", Cell(annualTable, "ناجح كامل", "pe_final"));
                Assert.Equal("160", Cell(annualTable, "ناجح كامل", "pe_sum"));
                // الرصد الناقص لا يُعرض «ناجح» أبداً مهما كانت الدرجات
                Assert.Equal("غير مكتمل", Cell(annualTable, "ناقص الدرجات", "outcome"));
            }
        }

        [Fact]
        public void SecretCodesAssignInChosenModes()
        {
            using (var db = Setup(out _))
            {
                var seeded = db.Students(Grade);
                for (var i = 0; i < seeded.Count; i++) { seeded[i].SeatNumber = 1001 + i; db.Save(seeded[i]); }
                db.AssignSecretCodes(Grade, 1, SecretCodeMode.Ascending);
                var asc = db.Students(Grade).OrderBy(s => s.SeatNumber).ToList();
                Assert.Equal("1", asc[0].Code);
                Assert.Equal(asc.Count.ToString(), asc[asc.Count - 1].Code);

                db.AssignSecretCodes(Grade, 1, SecretCodeMode.Descending);
                var desc = db.Students(Grade).OrderBy(s => s.SeatNumber).ToList();
                Assert.Equal(desc.Count.ToString(), desc[0].Code);
                Assert.Equal("1", desc[desc.Count - 1].Code);

                db.AssignSecretCodes(Grade, 1, SecretCodeMode.ZeroPadded);
                var padded = db.Students(Grade).OrderBy(s => s.SeatNumber).ToList();
                Assert.Equal("01", padded[0].Code);
                Assert.Equal("02", padded[1].Code);
            }
        }

        [Fact]
        public void SubjectMaxAppliesToAllGrades()
        {
            using (var db = Setup(out var school))
            {
                // النهاية العظمى تُضبط من أي صف وتُطبق على كامل البرنامج، والمادة تظهر دائماً في الرصد والشيت
                db.SaveSubjectConfigs(4, new[] { new SubjectConfig { Key = "arabic", MaxTotal = 120m } });
                var configs = db.SubjectConfigs(1);
                Assert.Equal(120m, configs.Single(c => c.Key == "arabic").MaxTotal);
                Assert.Contains(Grades.DisplaySubjects(1, school, configs), s => s.Key == "arabic");
                Assert.Contains(Grades.DisplaySubjects(1, school, configs, true), s => s.Key == "arabic");
                Assert.Contains(Grades.DisplaySubjects(6, school, configs, true), s => s.Key == "arabic");
            }

            // توافق رجعي: صيغة قديمة (مفتاح,ظهور الرصد,ظهور الشيت,النهاية) تُقرأ نهايتها العظمى ويُتجاهل الإخفاء
            using (var legacy = new Database(Path.Combine(Temp.Folder(), "legacy.db")))
            {
                legacy.Set("subjectcfg5", "math,1,0,140");
                var configs = legacy.SubjectConfigs(2);
                Assert.Equal(140m, configs.Single(c => c.Key == "math").MaxTotal);
            }
        }

    }
}
