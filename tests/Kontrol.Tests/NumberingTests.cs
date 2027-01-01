using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kontrol.App;
using Kontrol.Core;
using QuestPDF.Fluent;
using Xunit;

namespace Kontrol.Tests
{
    /// <summary>
    /// أرقام الجلوس والأرقام السرية لكل صف على حدة، وترتيب المواد، وشيت الدور الثاني.
    /// </summary>
    public class NumberingTests
    {
        private static Database Db(out SchoolInfo school)
        {
            var db = new Database(Path.Combine(Temp.Folder(), "k.db"));
            school = new SchoolInfo { Governorate = "مطروح", Administration = "مطروح", School = "التجريبية", Year = "2026/2027" };
            db.School = school;
            return db;
        }

        [Fact]
        public void SeatPatternContinuesWithTheSameDifference()
        {
            var numbers = Database.ExpandSeatPattern(new[] { 1, 2, 3, 4 }, 7);
            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, numbers);

            var tens = Database.ExpandSeatPattern(new[] { 10, 20, 30, 40 }, 6);
            Assert.Equal(new[] { 10, 20, 30, 40, 50, 60 }, tens);

            var single = Database.ExpandSeatPattern(new[] { 4001 }, 3);
            Assert.Equal(new[] { 4001, 4002, 4003 }, single);
        }

        [Fact]
        public void WrittenPatternIsParsedWithArabicDigitsAndSeparators()
        {
            Assert.Equal(new[] { 1, 2, 3, 4 }, SeatPatternWindow.ParsePattern("1,2,3,4"));
            Assert.Equal(new[] { 10, 20, 30 }, SeatPatternWindow.ParsePattern("١٠، ٢٠، ٣٠"));
            Assert.Equal(new[] { 5, 10 }, SeatPatternWindow.ParsePattern(" 5 - 10 "));
            Assert.Empty(SeatPatternWindow.ParsePattern("لا أرقام"));
        }

        [Fact]
        public void SeatNumbersApplyToTheOpenedGradeOnly()
        {
            using (var db = Db(out _))
            {
                for (var i = 0; i < 5; i++)
                {
                    db.Save(new Student { Grade = 4, Name = $"رابع {i}" });
                    db.Save(new Student { Grade = 5, Name = $"خامس {i}" });
                }
                var fifthBefore = db.Students(5).Select(s => s.SeatNumber).ToList();

                db.AssignSeatNumbers(4, new[] { 10, 20, 30, 40 });

                Assert.Equal(new[] { 10, 20, 30, 40, 50 }, db.Students(4).Select(s => s.SeatNumber).OrderBy(x => x).ToArray());
                Assert.Equal(fifthBefore, db.Students(5).Select(s => s.SeatNumber).ToList());
            }
        }

        [Fact]
        public void SeatPatternMustAscend()
        {
            using (var db = Db(out _))
            {
                db.Save(new Student { Grade = 4, Name = "تلميذ" });
                Assert.Throws<ArgumentException>(() => db.AssignSeatNumbers(4, new[] { 5, 3 }));
            }
        }

        [Fact]
        public void RandomSecretCodesAreUniqueAndUseTheChosenDigits()
        {
            var students = Enumerable.Range(1, 40).Select(i => new Student { Name = $"تلميذ {i}", SeatNumber = 1000 + i }).ToList();
            var codes = Database.BuildSecretCodes(students, SecretCodeMode.Random, 1, 5, "0");

            Assert.Equal(40, codes.Count);
            Assert.Equal(40, codes.Distinct().Count());
            Assert.All(codes, code => Assert.Equal(5, code.Length));
            Assert.All(codes, code => Assert.DoesNotContain("-", code));
        }

        [Fact]
        public void PrefixMethodEmulatesZeroPlusSeatNumber()
        {
            var students = Enumerable.Range(1, 3).Select(i => new Student { Name = $"تلميذ {i}", SeatNumber = 4000 + i }).ToList();
            var codes = Database.BuildSecretCodes(students, SecretCodeMode.Prefix, 1, 4, "0");
            Assert.Equal(new[] { "04001", "04002", "04003" }, codes);
        }

        [Fact]
        public void AscendingZeroPaddedAndDescendingMethods()
        {
            var students = Enumerable.Range(1, 3).Select(i => new Student { Name = $"ت{i}", SeatNumber = i }).ToList();
            Assert.Equal(new[] { "7", "8", "9" }, Database.BuildSecretCodes(students, SecretCodeMode.Ascending, 7, 2, ""));
            Assert.Equal(new[] { "9", "8", "7" }, Database.BuildSecretCodes(students, SecretCodeMode.Descending, 7, 2, ""));
            Assert.Equal(new[] { "07", "08", "09" }, Database.BuildSecretCodes(students, SecretCodeMode.ZeroPadded, 7, 2, ""));
        }

        [Fact]
        public void SecretCodesApplyToTheOpenedGradeOnly()
        {
            using (var db = Db(out _))
            {
                for (var i = 0; i < 3; i++)
                {
                    db.Save(new Student { Grade = 4, Name = $"رابع {i}", SeatNumber = 10 + i });
                    db.Save(new Student { Grade = 5, Name = $"خامس {i}", SeatNumber = 10 + i });
                }
                var fifthBefore = db.Students(5).Select(s => s.Code).ToList();

                db.AssignSecretCodes(4, SecretCodeMode.Prefix, 0, 4, "0");

                Assert.Equal(new[] { "00010", "00011", "00012" }, db.Students(4).OrderBy(s => s.SeatNumber).Select(s => s.Code).ToArray());
                Assert.Equal(fifthBefore, db.Students(5).Select(s => s.Code).ToList());
            }
        }

        /// <summary>الرقم السرى لنصف العام منفصل عن رقم آخر العام: توزيع أحدهما لا يمس الآخر.</summary>
        [Fact]
        public void SecretCodesAreSeparateForEachTerm()
        {
            using (var db = Db(out _))
            {
                for (var i = 0; i < 4; i++) db.Save(new Student { Grade = 2, Name = $"تاني {i}", SeatNumber = 20 + i });

                db.AssignSecretCodes(2, SecretCodeMode.Ascending, 100, 3, "", 1);
                var firstTerm = db.Students(2).OrderBy(s => s.SeatNumber).ToList();
                Assert.Equal(new[] { "100", "101", "102", "103" }, firstTerm.Select(s => s.Code).ToArray());
                Assert.All(firstTerm, s => Assert.Equal("", s.Code2));

                db.AssignSecretCodes(2, SecretCodeMode.ZeroPadded, 900, 4, "", 2);
                var bothTerms = db.Students(2).OrderBy(s => s.SeatNumber).ToList();
                Assert.Equal(new[] { "100", "101", "102", "103" }, bothTerms.Select(s => s.Code).ToArray());
                Assert.Equal(new[] { "0900", "0901", "0902", "0903" }, bothTerms.Select(s => s.Code2).ToArray());
            }
        }

        [Fact]
        public void DisplayOrderPutsCoreThenReligionThenTheRest()
        {
            var order = Grades.DisplaySubjects(4, null, null).Select(s => s.Key).ToList();
            Assert.Equal(new[] { "arabic", "math", "english", "science", "social" }, order.Take(5).ToArray());
            Assert.Equal("religion", order[5]);
            Assert.DoesNotContain("religion", order.Skip(6));

            var lower = Grades.DisplaySubjects(2, null, null).Select(s => s.Key).ToList();
            Assert.Equal(new[] { "arabic", "math", "english", "religion" }, lower.Take(4).ToArray());
        }

        [Fact]
        public void CoreSubjectsAreTheOnlyCountedOnes()
        {
            foreach (var grade in Enumerable.Range(1, 6))
            {
                foreach (var subject in Grades.DisplaySubjects(grade, null, null))
                {
                    var isCore = new[] { "arabic", "math", "english", "science", "social" }.Contains(subject.Key);
                    Assert.Equal(isCore, subject.Counted);
                }
            }
            Assert.Equal(300m, Grades.TotalMax(1));
            Assert.Equal(500m, Grades.TotalMax(6));
        }

        /// <summary>
        /// حالة كانت تُسقط البرنامج: لجنة كاملة (30 درجاً) بأسماء طويلة. لازم تُطبع بلا أي استثناء.
        /// </summary>
        [Fact]
        public void CallListBuildsForFullCommitteeWithLongNames()
        {
            using (var db = Db(out var school))
            {
                var longName = "عبد الرحمن محمد عبد الرحمن السيد الطويل";
                foreach (var grade in new[] { 3, 4 })
                {
                    for (var i = 0; i < 30; i++)
                        db.Save(new Student { Grade = grade, Name = $"{longName} {i}", SeatNumber = grade * 1000 + 1 + i, Committee = 1, Desk = i + 1 });
                }
                var byGrade = Enumerable.Range(1, 6).ToDictionary(g => g, g => db.Students(g));
                var bytes = Pdf.CommitteeCallLists(school, byGrade).GeneratePdf();
                Assert.True(bytes.Length > 1000);
            }
        }

        /// <summary>شيت الدور الثاني يستوعب ٥٠ اسماً في الصفحة (بياناته قليلة) وترقيم صفحاته كباقي الشيتات.</summary>
        [Fact]
        public void SecondRoundSheetKeepsFiftyStudentsPerPage()
        {
            using (var db = Db(out var school))
            {
                for (var i = 0; i < 55; i++)
                {
                    var student = new Student { Grade = 4, Name = $"تلميذ دور ثان {i}", SeatNumber = 4001 + i, Status = "منقول" };
                    db.Save(student);
                    foreach (var subject in Grades.Subjects(4).Where(s => s.HasExam))
                    {
                        db.SetMark(student.Id, subject.Key, 1, Components.Total, Mark.Of(20));
                        db.SetMark(student.Id, subject.Key, 1, Components.Exam, Mark.Of(20));
                        db.SetMark(student.Id, subject.Key, 2, Components.Total, Mark.Of(20));
                        db.SetMark(student.Id, subject.Key, 2, Components.Exam, Mark.Of(20));
                    }
                    db.SetMark(student.Id, "science", 3, Components.Total, Mark.Of(55));
                }
                var rows = Results.Build(db, 4, Period.SecondRound);
                int Pages(int count) => Pdf.SecondRoundSheet(school, 4, rows.Take(count).ToList(), null)
                    .GenerateImages(new QuestPDF.Infrastructure.ImageGenerationSettings { RasterDpi = 10 }).ToList().Count;
                Assert.Equal(1, Pages(50));
                Assert.Equal(2, Pages(51));
            }
        }

        [Fact]
        public void SecondRoundSheetBuildsWithAllSubjects()
        {
            using (var db = Db(out var school))
            {
                for (var i = 0; i < 8; i++)
                {
                    var student = new Student { Grade = 4, Name = $"تلميذ دور ثان {i}", SeatNumber = 4001 + i, Status = "منقول" };
                    db.Save(student);
                    foreach (var subject in Grades.Subjects(4).Where(s => s.HasExam))
                    {
                        db.SetMark(student.Id, subject.Key, 1, Components.Total, Mark.Of(20));
                        db.SetMark(student.Id, subject.Key, 1, Components.Exam, Mark.Of(20));
                        db.SetMark(student.Id, subject.Key, 2, Components.Total, Mark.Of(20));
                        db.SetMark(student.Id, subject.Key, 2, Components.Exam, Mark.Of(20));
                    }
                    db.SetMark(student.Id, "science", 3, Components.Total, Mark.Of(55));
                }
                var rows = Results.Build(db, 4, Period.SecondRound);
                Assert.Equal(8, rows.Count);

                var bytes = Pdf.SecondRoundSheet(school, 4, rows, null).GeneratePdf();
                Assert.True(bytes.Length > 1000);
            }
        }
    }
}
