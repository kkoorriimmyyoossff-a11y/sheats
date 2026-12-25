using System.Linq;
using Kontrol.Core;
using Xunit;

namespace Kontrol.Tests
{
    public class EngineTests
    {
        /// <summary>تلميذ كل درجاته: أعمال سنة coursework وامتحان exam، والأنشطة activity.</summary>
        public static ScoreSet Full(int grade, decimal coursework = 30, decimal exam = 45, decimal activity = 80)
        {
            var set = new ScoreSet();
            foreach (var s in Grades.Subjects(grade))
                for (var term = 1; term <= 2; term++)
                    if (s.HasExam)
                    {
                        set[s.Key, term, Components.Total] = Mark.Of(coursework);
                        set[s.Key, term, Components.Exam] = Mark.Of(exam);
                    }
                    else set[s.Key, term, Components.Total] = Mark.Of(activity);
            return set;
        }

        private static SubjectResult Of(StudentResult r, string key) => r.Subjects.Single(s => s.Subject.Key == key);

        [Theory]
        [InlineData(1, 300)]
        [InlineData(3, 300)]
        [InlineData(4, 500)]
        [InlineData(6, 500)]
        public void TotalMaximum(int grade, int max) => Assert.Equal(max, Grades.TotalMax(grade));

        [Theory]
        [InlineData("49.75", Levels.Fail)]
        [InlineData("50", Levels.Acceptable)]
        [InlineData("59.9", Levels.Acceptable)]
        [InlineData("60", Levels.Good)]
        [InlineData("74.9", Levels.Good)]
        [InlineData("75", Levels.VeryGood)]
        [InlineData("84.9", Levels.VeryGood)]
        [InlineData("85", Levels.Excellent)]
        [InlineData("100", Levels.Excellent)]
        public void LevelBoundaries(string score, string level) =>
            Assert.Equal(level, Levels.Of(decimal.Parse(score, System.Globalization.CultureInfo.InvariantCulture), 100));

        [Fact]
        public void AnnualIsAverageOfBothTerms()
        {
            var set = Full(6);
            set["arabic", 1, Components.Exam] = Mark.Of(40.5m); // 70.5
            set["arabic", 2, Components.Exam] = Mark.Of(45m);   // 75
            var r = GradeEngine.Annual(6, set, null);
            Assert.Equal(72.75m, Of(r, "arabic").Score.Value);
            Assert.Equal(72.75m + 4 * 75m, r.Total.Value);
            Assert.Equal(Outcome.Passed, r.Outcome);
        }

        [Fact]
        public void FinalExamBelow18FailsEvenWithHighAverage()
        {
            var set = Full(4, 40, 60);
            set["math", 2, Components.Exam] = Mark.Of(17.75m);
            var r = GradeEngine.Annual(4, set, null);
            Assert.Equal(Levels.Fail, Of(r, "math").Level);
            Assert.Equal(Outcome.SecondRound, r.Outcome);
            set["math", 2, Components.Exam] = Mark.Of(18m);
            Assert.Equal(Outcome.Passed, GradeEngine.Annual(4, set, null).Outcome);
        }

        [Fact]
        public void Absences()
        {
            var set = Full(5);
            set["math", 2, Components.Exam] = Mark.Absent;
            set["english", 1, Components.Exam] = Mark.Absent;
            var r = GradeEngine.Annual(5, set, null);
            Assert.Equal(Levels.Absent, Of(r, "math").Level);
            Assert.Equal(Levels.Fail, Of(r, "english").Level);
        }

        [Fact]
        public void ReligionNeeds70()
        {
            var set = Full(2, 30, 39); // 69
            Assert.Equal(Levels.NotPassed, Of(GradeEngine.Annual(2, set, null), "religion-islam").Level);
            set = Full(2, 30, 40);
            Assert.Equal(Levels.Passed, Of(GradeEngine.Annual(2, set, null), "religion-islam").Level);
        }

        [Fact]
        public void LowAttendanceMeansSecondRound()
        {
            Assert.Equal(Outcome.SecondRound, GradeEngine.Annual(1, Full(1), 69.99m).Outcome);
            Assert.Equal(Outcome.Passed, GradeEngine.Annual(1, Full(1), 70m).Outcome);
        }

        [Fact]
        public void EmptyCellIsNeverSilentlyZero()
        {
            var set = Full(3);
            set["arabic", 1, Components.Exam] = Mark.Empty;
            var r = GradeEngine.Annual(3, set, null);
            Assert.Equal(Outcome.Incomplete, r.Outcome);
            Assert.True(r.Total.IsEmpty);
        }

        [Fact]
        public void CourseworkComponentsAreSummedAndMustBeComplete()
        {
            var set = new ScoreSet();
            var values = new[] { 5m, 4.5m, 9m, 13.25m, 5m };
            for (var i = 0; i < 5; i++) set["arabic", 1, Components.Coursework[i].Key] = Mark.Of(values[i]);
            set["arabic", 1, Components.Exam] = Mark.Of(50);
            var subject = Grades.Find(1, "arabic");
            Assert.Equal(86.75m, GradeEngine.Term(subject, set, 1).Total.Value);
            set["arabic", 1, "hw"] = Mark.Empty;
            Assert.False(GradeEngine.Term(subject, set, 1).Complete);
        }

        [Fact]
        public void MidYearAndRanking()
        {
            var a = GradeEngine.MidYear(6, Full(6, 40, 60));
            var b = GradeEngine.MidYear(6, Full(6, 40, 60));
            var c = GradeEngine.MidYear(6, Full(6));
            var failed = GradeEngine.MidYear(6, Full(6, 10, 10));
            GradeEngine.Rank(new[] { c, a, failed, b });
            // الترتيب في الشيتات على كل مجموع رقمي، حتى الراسب (RANK على عمود المجموع)
            Assert.Equal(new[] { 1, 1, 3, 4 }, new[] { a.Rank, b.Rank, c.Rank, failed.Rank });
            Assert.Equal(Outcome.Remedial, failed.Outcome);
        }

        [Fact]
        public void SecondRoundDecisions()
        {
            var set = Full(6);
            set["science", 2, Components.Exam] = Mark.Of(5);
            var annual = GradeEngine.Annual(6, set, null);
            Assert.Equal("غير مكتمل", GradeEngine.SecondRound(annual, set, 6, "منقول"));
            set["science", 3, Components.Total] = Mark.Of(50);
            Assert.Equal("ناجح", GradeEngine.SecondRound(annual, set, 6, "منقول"));
            set["science", 3, Components.Total] = Mark.Of(49);
            Assert.Equal("راسب وباق للإعادة", GradeEngine.SecondRound(annual, set, 6, "منقول"));
            Assert.Equal("يحول إلى مهني", GradeEngine.SecondRound(annual, set, 6, "معيد"));
        }

        [Theory]
        [InlineData("٤٥٫٥", true)]
        [InlineData("غ", true)]
        [InlineData("", true)]
        [InlineData("60", true)]
        [InlineData("60.25", false)]
        [InlineData("-1", false)]
        [InlineData("12.3", false)]
        [InlineData("abc", false)]
        public void MarkValidation(string text, bool ok) => Assert.Equal(ok, Mark.TryParse(text, 60, out _, out _));

        [Fact]
        public void NationalId()
        {
            // رقم وهمي للاختبار
            Assert.Equal("ذكر", Student.GenderFromNationalId("31506013300130"));
            Assert.Equal("أنثى", Student.GenderFromNationalId("31506013300140"));
            Assert.Null(Student.BirthDate("31513013300130"));
            Assert.Equal((11, 4, 0), Student.Age("31506013300130", new System.DateTime(2026, 10, 1)));
        }
    }
}
