using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kontrol.Core;
using Xunit;

namespace Kontrol.Tests
{
    /// <summary>
    /// نسبة الحضور: تُحتسب تلقائياً من «المواظبة والسلوك» (٥ درجات ⇒ كل درجة ٢٠٪) في كل المواد،
    /// والفصل الثاني = متوسط نسبتي الترمين، والشيت يقرأ نفس القيمة. لا أيام غياب ولا أيام دراسة.
    /// </summary>
    public class AttendanceTests
    {
        private static void Fill(ScoreSet set, int term, decimal grade, IReadOnlyList<Subject> subjects)
        {
            foreach (var s in subjects)
                set[s.Key, term, Attendance.Behavior] = Mark.Of(grade * Components.Max(s, term, Attendance.Behavior) / 5m);
        }

        [Fact]
        public void EachBehaviorPointIsTwentyPercent()
        {
            var subjects = Attendance.Subjects(4, null, null);
            var set = new ScoreSet();
            Fill(set, 1, 5, subjects);
            Assert.Equal(100m, Attendance.Percent(set, 1, subjects));
            Fill(set, 1, 4, subjects);
            Assert.Equal(80m, Attendance.Percent(set, 1, subjects));
            Fill(set, 1, 1, subjects);
            Assert.Equal(20m, Attendance.Percent(set, 1, subjects));
            Assert.Equal("80٪", Attendance.Text(80m));
            Assert.Equal("", Attendance.Text(null));
        }

        [Fact]
        public void UnrecordedBehaviorIsZeroNotExcluded()
        {
            var subjects = Attendance.Subjects(4, null, null);
            var set = new ScoreSet();
            Assert.Null(Attendance.Percent(set, 1, subjects));   // لم يبدأ رصد المواظبة بعد
            set["arabic", 1, Attendance.Behavior] = Mark.Of(5);
            Assert.Equal(1, Attendance.Recorded(set, 1, subjects));
            // لا تُستبعد المواد غير المرصودة: الرصد الناقص يظهر في النسبة
            Assert.InRange(Attendance.Percent(set, 1, subjects).Value, 10m, 20m);
            set["arabic", 1, Attendance.Behavior] = Mark.Absent;
            Assert.Equal(0m, Attendance.Percent(set, 1, subjects));
        }

        [Fact]
        public void OverallIsAverageOfTheTwoTerms()
        {
            Assert.Equal(80m, Attendance.Overall(100m, 60m));
            Assert.Equal(60m, Attendance.Overall(null, 60m));
            Assert.Equal(100m, Attendance.Overall(100m, null));
            Assert.Null(Attendance.Overall(null, null));
        }

        [Fact]
        public void ResultsAndSheetReadTheSameComputedPercentage()
        {
            using (var db = new Database(Path.Combine(Temp.Folder(), "attendance.db")))
            {
                var student = new Student { Grade = 4, Name = "تلميذ الحضور", Class = "أ", Religion = "مسلم", Status = "منقول", Gender = "ذكر" };
                db.Save(student);
                var subjects = Attendance.Subjects(4, db.School, null);
                foreach (var subject in subjects)
                    for (var term = 1; term <= 2; term++)
                    {
                        db.SetMark(student.Id, subject.Key, term, Attendance.Behavior, Mark.Of(term == 1 ? 5 : 3));
                        db.SetMark(student.Id, subject.Key, term, Components.Total, Mark.Of(40));
                        db.SetMark(student.Id, subject.Key, term, Components.Exam, Mark.Of(60));
                    }
                var mid = Results.Build(db, 4, Period.MidYear).Single();
                Assert.Equal(100m, mid.Result.AttendancePercent);
                Assert.False(mid.Result.AttendanceFailed);
                var annual = Results.Build(db, 4, Period.Annual).Single();
                Assert.Equal(80m, annual.Result.AttendancePercent);   // (١٠٠ + ٦٠) ÷ ٢
                Assert.False(annual.Result.AttendanceFailed);

                // عمود «نسبة الحضور» في الشيت يقرأ نفس النتيجة المحسوبة من التاب
                var row = new ResultRow { Student = student, Result = new StudentResult { AttendancePercent = 80m } };
                var column = SheetLayout.Mid(db.School, 4, null).Single(c => c.Title == "نسبة الحضور");
                Assert.Equal("80٪", column.Value(row, 1));
            }
        }

        [Fact]
        public void SecondRoundSheetHasNoAttendanceColumn()
        {
            foreach (var grade in new[] { 2, 4 })
            {
                var cols = SheetLayout.SecondRound(new SchoolInfo(), grade, null);
                Assert.DoesNotContain(cols, c => c.Title == "نسبة الحضور" || c.Title == "الغياب");
            }
        }
    }
}
