using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Kontrol.Core
{
    public enum Period { MidYear, Annual }

    public sealed class ResultRow
    {
        public Student Student;
        public StudentResult Result;
        public string SecondRound = "";
    }

    public static class Results
    {
        public static List<ResultRow> Build(Database db, int grade, Period period)
        {
            var scores = db.Scores(grade);
            var absences = db.Absences(grade);
            var school = db.School;
            var totalDays = school.SchoolDaysTerm1 + school.SchoolDaysTerm2;
            var rows = db.Students(grade).Select(s =>
            {
                if (!scores.TryGetValue(s.Id, out var set)) set = new ScoreSet();
                decimal? attendance = null;
                var has1 = absences.TryGetValue((s.Id, 1), out var a1);
                var has2 = absences.TryGetValue((s.Id, 2), out var a2);
                if ((has1 || has2) && totalDays > 0) attendance = (totalDays - a1 - a2) * 100m / totalDays;
                var result = period == Period.MidYear ? GradeEngine.MidYear(grade, set) : GradeEngine.Annual(grade, set, attendance);
                return new ResultRow
                {
                    Student = s, Result = result,
                    SecondRound = period == Period.Annual ? GradeEngine.SecondRound(result, set, grade, s.Status) : ""
                };
            }).ToList();
            GradeEngine.Rank(rows.Select(r => r.Result));
            return rows;
        }

        public static DataTable ToTable(int grade, IEnumerable<ResultRow> rows)
        {
            var table = new DataTable();
            void Add(string name, string caption) => table.Columns.Add(name).Caption = caption;
            Add("seat", "رقم الجلوس");
            Add("name", "الاسم");
            foreach (var s in Grades.Subjects(grade)) Add(s.Key, s.Name);
            Add("total", $"المجموع ({Grades.TotalMax(grade):0})");
            Add("level", "التقدير");
            Add("outcome", "النتيجة");
            Add("rank", "الترتيب");
            Add("notes", "ملاحظات");
            foreach (var row in rows)
            {
                var r = row.Result;
                var values = new List<object> { row.Student.SeatNumber == 0 ? "" : row.Student.SeatNumber.ToString(), row.Student.Name };
                values.AddRange(r.Subjects.Select(s => (object)(!s.Complete ? "—" : s.Subject.Counted ? $"{s.Score} {s.Level}" : s.Level)));
                values.Add(r.Total.ToString());
                values.Add(r.TotalLevel);
                values.Add(r.OutcomeText);
                values.Add(r.Rank == 0 ? "" : r.Rank.ToString());
                var notes = r.Outcome == Outcome.Incomplete ? "ناقص: " + string.Join("، ", r.MissingSubjects)
                    : r.AttendanceFailed ? "دور ثان بسبب الغياب"
                    : string.Join("، ", r.FailedSubjects);
                if (row.SecondRound != "") notes += " | الدور الثاني: " + row.SecondRound;
                values.Add(notes);
                table.Rows.Add(values.ToArray());
            }
            return table;
        }
    }
}
