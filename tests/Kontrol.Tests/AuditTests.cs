using System;
using System.IO;
using System.Linq;
using Kontrol.Core;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using Xunit;

namespace Kontrol.Tests
{
    /// <summary>اختبارات نتائج مراجعة الشيتات الأصلية: التربية الدينية الموحدة، المواد الاختيارية، الحضور، قرار الدور الثاني، المجموع بالحروف.</summary>
    public class AuditTests
    {
        private static SubjectResult Of(StudentResult r, string key) => r.Subjects.Single(s => s.Subject.Key == key);

        private static void FillAll(ScoreSet set, int grade, decimal coursework, decimal exam)
        {
            foreach (var s in Grades.Subjects(grade))
                for (var term = 1; term <= 2; term++)
                {
                    if (s.HasExam)
                    {
                        set[s.Key, term, Components.Total] = Mark.Of(coursework);
                        set[s.Key, term, Components.Exam] = Mark.Of(exam);
                    }
                    else set[s.Key, term, Components.Total] = Mark.Of(80);
                }
        }

        [Fact]
        public void ReligionIsOneSubjectForAllStudents()
        {
            var set = new ScoreSet();
            FillAll(set, 2, 30, 39); // التربية الدينية 69: لم يجتز (النجاح من 70)
            var muslim = GradeEngine.Annual(2, set, null, "مسلم", null);
            Assert.Equal(Levels.NotPassed, Of(muslim, "religion").Level);
            Assert.DoesNotContain(muslim.Subjects, s => s.Subject.Key.StartsWith("religion-"));

            // بلا درجات التربية الدينية: النتيجة غير مكتملة مهما كانت ديانة التلميذ
            for (var term = 1; term <= 2; term++)
            {
                set["religion", term, Components.Total] = Mark.Empty;
                set["religion", term, Components.Exam] = Mark.Empty;
            }
            var christian = GradeEngine.Annual(2, set, null, "مسيحي", null);
            Assert.False(Of(christian, "religion").Complete);
            Assert.Equal(Outcome.Incomplete, christian.Outcome);
        }

        [Fact]
        public void LegacySplitReligionKeysMigrateToUnified()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                var s = new Student { Grade = 5, Name = "تلميذ مسيحي", Religion = "مسيحي", Status = "منقول" };
                db.Save(s);
                foreach (var subject in Grades.SubjectsFor(5, null, "مسيحي"))
                    for (var term = 1; term <= 2; term++)
                    {
                        if (subject.HasExam)
                        {
                            db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(30));
                            db.SetMark(s.Id, subject.Key, term, Components.Exam, Mark.Of(45));
                        }
                        else db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(80));
                    }
                // احذف درجات الدين الموحدة المباشرة، وازرع درجات بالمفتاح القديم المفصول
                db.SetMark(s.Id, "religion", 1, Components.Total, Mark.Empty);
                db.SetMark(s.Id, "religion", 1, Components.Exam, Mark.Empty);
                db.SetMark(s.Id, "religion", 2, Components.Total, Mark.Empty);
                db.SetMark(s.Id, "religion", 2, Components.Exam, Mark.Empty);
                db.SetMark(s.Id, "religion-christian", 1, Components.Total, Mark.Of(30));
                db.SetMark(s.Id, "religion-christian", 1, Components.Exam, Mark.Of(45));
                db.SetMark(s.Id, "religion-christian", 2, Components.Total, Mark.Of(30));
                db.SetMark(s.Id, "religion-christian", 2, Components.Exam, Mark.Of(45));

                var row = Results.Build(db, 5, Period.Annual).Single();
                Assert.Equal(Levels.Passed, Of(row.Result, "religion").Level);
                Assert.Equal(Outcome.Passed, row.Result.Outcome);
            }
        }

        [Fact]
        public void OptionalLevelSubjectsExistOnlyWhenNamedAndNeverEnterTheTotal()
        {
            var school = new SchoolInfo { Optional1Name = "التربية الرياضية" };
            var set = new ScoreSet();
            FillAll(set, 4, 40, 60);
            // المستوى الأول كاملاً 100
            set["level1", 1, Components.Total] = Mark.Of(40);
            set["level1", 1, Components.Exam] = Mark.Of(60);
            set["level1", 2, Components.Total] = Mark.Of(40);
            set["level1", 2, Components.Exam] = Mark.Of(60);
            var r = GradeEngine.Annual(4, set, school, "مسلم", null);
            Assert.Equal("التربية الرياضية", Of(r, "level1").Subject.Name);
            Assert.False(Of(r, "level1").Subject.Counted);
            Assert.Equal(500m, r.Total.Value); // لا تدخل في المجموع
            Assert.Equal(Outcome.Passed, r.Outcome);

            // رسوب المستوى وحده يجعله دور ثان (امتحان آخر العام دون 18)
            set["level1", 2, Components.Exam] = Mark.Of(10);
            var failed = GradeEngine.Annual(4, set, school, "مسلم", null);
            Assert.Equal(Levels.Fail, Of(failed, "level1").Level);
            Assert.Equal(Outcome.SecondRound, failed.Outcome);
            Assert.Contains("level1", GradeEngine.SecondRoundSubjects(failed).Select(s => s.Key));

            // بدون اسم لا تظهر أصلاً
            var plain = GradeEngine.Annual(4, set, null, "مسلم", null);
            Assert.DoesNotContain(plain.Subjects, s => s.Subject.Key == "level1");
        }

        [Fact]
        public void MidYearAttendanceIsOnlyANoteLikeSheetHalf()
        {
            // في "شيت نصف" عمود M يعتمد على المواد فقط (CP)؛ الحضور يظهر ملاحظة في CN ولا يغير النتيجة
            var set = new ScoreSet();
            FillAll(set, 3, 40, 60);
            var ok = GradeEngine.MidYear(3, set, null, "مسلم", 70m);
            Assert.Equal(Outcome.Passed, ok.Outcome);
            var low = GradeEngine.MidYear(3, set, null, "مسلم", 69.5m);
            Assert.True(low.AttendanceFailed);
            Assert.Equal(Outcome.Passed, low.Outcome);
        }

        [Fact]
        public void ScienceHasNoPracticalColumn()
        {
            // خانة «عملى» أُلغيت من البرنامج: درجة العلوم = أعمال السنة + الامتحان فقط
            var set = new ScoreSet();
            FillAll(set, 4, 30, 45);
            var science = Grades.Find(4, "science");
            Assert.Equal(75m, GradeEngine.Term(science, set, 1).Total.Value);
            set["science", 1, Components.Practical] = Mark.Of(6);
            Assert.Equal(75m, GradeEngine.Term(science, set, 1).Total.Value); // العملى لا يزيد المجموع
            var annual = GradeEngine.Annual(4, set, null, "مسلم", null);
            Assert.Equal(75m, Of(annual, "science").Score.Value);
            Assert.DoesNotContain(ExcelIO.MarkColumns(science, 1), c => c.Key == Components.Practical);
        }

        [Fact]
        public void SocialAbsenceGuardsTotalLevelInUpperGrades()
        {
            // حارسا BX بـ"شيت اخر" (4–6): متوسط الدراسات غ ⇒ التقدير العام غ؛ امتحانها الثاني غ ⇒ دون المستوى
            var set = new ScoreSet();
            FillAll(set, 4, 40, 60);
            var ok = GradeEngine.Annual(4, set, null, "مسلم", null);
            Assert.Equal(Levels.Excellent, ok.TotalLevel);

            set["social", 2, Components.Exam] = Mark.Absent;
            var examAbsent = GradeEngine.Annual(4, set, null, "مسلم", null);
            Assert.Equal(Levels.Fail, examAbsent.TotalLevel);

            set["social", 1, Components.Total] = Mark.Absent;
            set["social", 1, Components.Exam] = Mark.Absent;
            set["social", 2, Components.Total] = Mark.Absent;
            var avgAbsent = GradeEngine.Annual(4, set, null, "مسلم", null);
            Assert.Equal(Levels.Absent, avgAbsent.TotalLevel);
            Assert.Equal(400m, avgAbsent.Total.Value); // الرقم يبقى، والتقدير غ كما في الشيت

            // لا ينطبق على الصفوف 1–3 (AY بلا حارس الدراسات أصلاً)
            var lower = new ScoreSet();
            FillAll(lower, 3, 40, 60);
            lower["arabic", 2, Components.Exam] = Mark.Absent;
            var lowerResult = GradeEngine.Annual(3, lower, null, "مسلم", null);
            Assert.NotEqual(Levels.Fail, lowerResult.TotalLevel);
        }

        [Fact]
        public void AttendanceOnlySecondRoundExcludesActivities()
        {
            var set = new ScoreSet();
            FillAll(set, 4, 40, 60);
            var r = GradeEngine.Annual(4, set, null, "مسلم", 60m);
            Assert.Equal(Outcome.SecondRound, r.Outcome);
            var subjects = GradeEngine.SecondRoundSubjects(r).Select(s => s.Key).ToList();
            Assert.Contains("arabic", subjects);
            Assert.Contains("ict", subjects);
            Assert.Contains("religion", subjects);
            Assert.DoesNotContain("art", subjects);
            Assert.DoesNotContain("pe", subjects);
            Assert.DoesNotContain("music", subjects);
        }

        [Fact]
        public void OverallAbsenceDrivesTheFinalDecision()
        {
            var set = new ScoreSet();
            FillAll(set, 5, 30, 45);
            foreach (var s in Grades.SubjectsFor(5, null, "مسلم").Where(x => x.HasExam))
                for (var term = 1; term <= 2; term++)
                {
                    set[s.Key, term, Components.Total] = Mark.Absent;
                    set[s.Key, term, Components.Exam] = Mark.Absent;
                }
            var r = GradeEngine.Annual(5, set, null, "مسلم", null);
            Assert.True(r.OverallAbsent);
            Assert.Equal("موقوف قيده", GradeEngine.SecondRound(r, set, 5, "منقطع"));
            Assert.Equal("راسب وباق للإعادة", GradeEngine.SecondRound(r, set, 5, "منقول"));
            Assert.Equal("ناجح بحكم القانون", GradeEngine.SecondRound(r, set, 5, "معيد"));
            Assert.Equal("يحول إلى مهني", GradeEngine.SecondRound(r, set, 6, "معيد"));
        }

        [Fact]
        public void ProceduresFollowTheLevels()
        {
            var set = new ScoreSet();
            FillAll(set, 4, 40, 60);
            set["arabic", 1, Components.Total] = Mark.Of(10);
            set["arabic", 1, Components.Exam] = Mark.Of(10);
            set["arabic", 2, Components.Total] = Mark.Of(10);
            set["arabic", 2, Components.Exam] = Mark.Of(10);
            set["art", 1, Components.Total] = Mark.Of(30); // لم يجتز في الترمين: المتوسط 30
            set["art", 2, Components.Total] = Mark.Of(30);
            var r = GradeEngine.Annual(4, set, null, "مسلم", null);
            Assert.Equal("أنشطة علاجية", Of(r, "arabic").Procedure);
            Assert.Equal("أنشطة علاجية", Of(r, "art").Procedure);
            Assert.Equal("أنشطة إثرائية", Of(r, "science").Procedure);
            Assert.Equal("أنشطة إثرائية", Of(r, "religion").Procedure);
            Assert.Equal("رعاية و تحفيز", r.GeneralProcedure); // المجموع 420/500 = 84% أي جيد جداً
        }

        [Fact]
        public void WordsMatchTheOriginalSheetFunction()
        {
            // كما في دالة NoToTxt الأصلية: "من مائة" تظهر مع الكسر فقط
            Assert.Equal("صفر", ArabicWords.Amount(0));
            Assert.Equal("فقط خمسمائة درجة", ArabicWords.Amount(500));
            Assert.Equal("فقط خمسمائة درجة لا غير", ArabicWords.TotalWords(500));
            Assert.Equal("فقط أربعمائة وخمسة وثلاثون درجة", ArabicWords.Amount(435));
            Assert.Equal("فقط إحدى عشر درجة", ArabicWords.Amount(11));
            Assert.Equal("فقط خمسة وسبعون درجة", ArabicWords.Amount(75));
            Assert.Equal("فقط ستون درجة وخمسون  من مائة", ArabicWords.Amount(60.5m)); // مسافتان كما في الأصل
        }

        [Fact]
        public void NewDocumentsAreGenerated()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "k.db")))
            {
                var school = new SchoolInfo
                {
                    Governorate = "مطروح", Administration = "مطروح", School = "التجريبية",
                    Manager = "أ/ مدير", ControlHead = "أ/ رئيس", ComputerTeacher = "أ/ مسئول",
                    Year = "2026/2027", CommitteeLocation = "مبنى أ"
                };
                db.School = school;
                // ناجح، وراسب علوم سينجح في الدور الثاني، وغائب كلي منقطع
                var names = new[] { "أحمد ناجح", "مريم راسبة", "عمر غائب" };
                var students = new Student[3];
                for (var i = 0; i < 3; i++)
                {
                    var s = new Student
                    {
                        Grade = 6, Name = names[i], Class = "أ",
                        Religion = i == 1 ? "مسيحي" : "مسلم",
                        Status = i == 2 ? "منقطع" : "منقول",
                        Gender = i == 1 ? "أنثى" : "ذكر",
                        NationalId = i == 0 ? "31201011234567" : ""
                    };
                    db.Save(s);
                    students[i] = s;
                    foreach (var subject in Grades.SubjectsFor(6, school, s.Religion))
                        for (var term = 1; term <= 2; term++)
                        {
                            var absentAll = i == 2 && subject.HasExam;
                            if (subject.HasExam)
                            {
                                db.SetMark(s.Id, subject.Key, term, Components.Total, absentAll ? Mark.Absent : Mark.Of(35));
                                db.SetMark(s.Id, subject.Key, term, Components.Exam,
                                    absentAll ? Mark.Absent : Mark.Of(i == 1 && subject.Key == "science" && term == 2 ? 5 : 50));
                            }
                            else db.SetMark(s.Id, subject.Key, term, Components.Total, Mark.Of(absentAll ? 0 : 80));
                        }
                    if (i == 1) db.SetMark(s.Id, "science", 3, Components.Total, Mark.Of(65));
                }
                db.AssignCommittees(6, 6001, new[] { 30, 30, 30 });
                var annual = Results.Build(db, 6, Period.Annual);
                var second = Results.Build(db, 6, Period.SecondRound);
                Assert.Equal(Outcome.Passed, second.Single(r => r.Student.Name == names[1]).Result.Outcome);
                Assert.StartsWith("ناجح و منقول للصف الأول الإعدادي",
                    second.Single(r => r.Student.Name == names[1]).FinalDecision);
                Assert.Equal("موقوف قيده", second.Single(r => r.Student.Name == names[2]).FinalDecision);

                var documents = new (string, IDocument)[]
                {
                    ("statement", Pdf.SuccessStatement(school, 6, Period.Annual, annual)),
                    ("statement2", Pdf.SuccessStatement(school, 6, Period.SecondRound, second)),
                    ("prep", Pdf.PreparatoryList(school, 6, annual)),
                    ("distribution", Pdf.ExamDistribution(school, 6, Period.Annual, annual)),
                    ("second-certificates", Pdf.Certificates(school, 6, Period.SecondRound, second)),
                    ("second-labels", Pdf.SecondRoundLabels(school, 6, annual, 1, 2)),
                    ("second-committees", Pdf.SecondRoundCommittees(school, 6, annual, 1, 2))
                };
                foreach (var (name, document) in documents)
                {
                    byte[] bytes;
                    try { bytes = document.GeneratePdf(); }
                    catch (Exception ex) { throw new InvalidOperationException("document: " + name, ex); }
                    Assert.True(bytes.Length > 1000, name);
                }
            }
        }
        [Fact]
        public void BothReligionsFeedTheUnifiedSubject()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "rels.db")))
            {
                var school = new SchoolInfo { Year = "2026/2027", SchoolDaysTerm1 = 100, SchoolDaysTerm2 = 100 };
                db.School = school;
                var muslim = new Student { Grade = 5, Name = "أحمد", Class = "أ", Religion = "مسلم", Status = "منقول", Gender = "ذكر" };
                db.Save(muslim);
                var christian = new Student { Grade = 5, Name = "مينا", Class = "أ", Religion = "مسيحي", Status = "منقول", Gender = "ذكر" };
                db.Save(christian);
                foreach (var (stu, key) in new[] { (muslim, "religion-islam"), (christian, "religion-christian") })
                    for (var term = 1; term <= 2; term++)
                    {
                        db.SetMark(stu.Id, key, term, Components.Total, Mark.Of(35));
                        db.SetMark(stu.Id, key, term, Components.Exam, Mark.Of(50));
                    }

                // الدرجات القديمة بالمفتاحين المفصولين تظهر تحت المفتاح الموحد «religion»
                var scores = db.Scores(5);
                Assert.Equal("35", scores[muslim.Id]["religion", 1, Components.Total].ToString());
                Assert.Equal("35", scores[christian.Id]["religion", 1, Components.Total].ToString());

                foreach (var row in Results.Build(db, 5, Period.Annual))
                {
                    Assert.Equal(Levels.Passed, Of(row.Result, "religion").Level); // 85 من 100 ≥ 70
                    Assert.DoesNotContain(row.Result.Subjects, s => s.Subject.Key.StartsWith("religion-"));
                    Assert.Single(row.Result.Subjects, s => s.Subject.Kind == SubjectKind.Religion);
                }
            }
        }

    }
}
