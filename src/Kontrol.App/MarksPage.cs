using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Kontrol.Core;

namespace Kontrol.App
{
    /// <summary>صفحة رصد الدرجات.</summary>
    public partial class MainWindow
    {
        private const string AbsenceItem = "الغياب (أيام)";
        private const string SumColumn = "sum";
        private const string SearchColumn = "find";
        private string _secondRoundFilter;

        public sealed class SubjectItem
        {
            public string Name { get; set; }
            public string Progress { get; set; }
            public double Percent { get; set; }
        }

        private bool Dirty => _marks?.GetChanges() != null;

        private bool Detailed => _db.Get("detailedEntry") == "1";

        private string SelectedSubjectName => (MarkSubject.SelectedItem as SubjectItem)?.Name;

        /// <summary>تلاميذ الدور الثاني لكل مادة (نفس قواعد مواد الدور الثاني في المحرك).</summary>
        private Dictionary<string, HashSet<long>> SecondRoundStudents(int grade)
        {
            var result = Grades.SubjectsFor(grade, _db.School, null).ToDictionary(s => s.Key, s => new HashSet<long>());
            foreach (var row in Results.Build(_db, grade, Period.Annual).Where(r => r.Result.Outcome == Outcome.SecondRound))
                foreach (var subject in GradeEngine.SecondRoundSubjects(row.Result))
                    if (result.TryGetValue(subject.Key, out var set)) set.Add(row.Student.Id);
            return result;
        }

        /// <summary>قائمة المواد مع نسبة ما رصد من كل مادة.</summary>
        private void FillSubjects()
        {
            var grade = Grade;
            var term = MarkTerm.SelectedIndex + 1;
            var index = Math.Max(0, MarkSubject.SelectedIndex);
            var students = _db.Students(grade);
            var scores = _db.Scores(grade);
            var second = term == 3 ? SecondRoundStudents(grade) : null;

            SubjectItem Item(string name, int done, int total) => new SubjectItem
            {
                Name = name, Progress = total == 0 ? "" : $"{done}/{total}", Percent = total == 0 ? 0 : done * 100.0 / total
            };

            var subjects = Grades.SubjectsFor(grade, _db.School, null);
            var items = subjects.Select(subject =>
            {
                var required = term == 3 ? students.Where(s => second[subject.Key].Contains(s.Id)).ToList() : students;
                var done = required.Count(s => scores.TryGetValue(s.Id, out var set) && (term == 3
                    ? !set[subject.Key, 3, Components.Total].IsEmpty
                    : GradeEngine.Term(subject, set, term).Complete));
                return Item(subject.Name, done, required.Count);
            }).ToList();
            if (term < 3)
            {
                var absences = _db.Absences(grade);
                items.Add(Item(AbsenceItem, students.Count(s => absences.ContainsKey((s.Id, term))), students.Count));
            }
            MarkSubject.ItemsSource = items;
            MarkSubject.SelectedIndex = Math.Min(index, items.Count - 1);
        }

        private void ChangeMarks(bool refill)
        {
            var wanted = MarkSubject.SelectedIndex;
            if (!SaveIfDirty())
            {
                // فشل الحفظ: ارجع للاختيار السابق حتى لا تضيع الدرجات
                _loading = true;
                MarkTerm.SelectedIndex = _markContext.Term - 1;
                FillSubjects();
                var name = _markContext.Subject?.Name ?? AbsenceItem;
                MarkSubject.SelectedItem = MarkSubject.Items.Cast<SubjectItem>().First(i => i.Name == name);
                _loading = false;
                return;
            }
            _loading = true;
            if (!refill) MarkSubject.SelectedIndex = wanted;
            FillSubjects();
            _loading = false;
            LoadMarks();
        }

        private void ReloadMarks()
        {
            _loading = true;
            FillSubjects();
            _loading = false;
            LoadMarks();
        }

        private bool SaveIfDirty()
        {
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            if (!Dirty) return true;
            if (Ui.Confirm("توجد درجات لم تحفظ. حفظها الآن؟")) return SaveMarkTable();
            _marks.RejectChanges();
            DirtyText.Text = "";
            return true;
        }

        private void SaveFromUser()
        {
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            if (!Dirty) { Notify("لا توجد تغييرات"); return; }
            if (!SaveMarkTable()) return;
            _loading = true;
            FillSubjects();
            _loading = false;
            Notify("تم حفظ الدرجات");
        }

        private void LoadMarks()
        {
            var grade = Grade;
            var term = MarkTerm.SelectedIndex + 1;
            var name = SelectedSubjectName;
            var subject = Grades.SubjectsFor(grade, _db.School, null).FirstOrDefault(s => s.Name == name);
            _markContext = (grade, term, subject);
            _secondRoundFilter = null;

            if (subject != null) _marks = ExcelIO.MarksTable(_db, grade, subject, term);
            else
            {
                _marks = new DataTable();
                _marks.Columns.Add("id");
                _marks.Columns.Add("name").Caption = "الاسم";
                _marks.Columns.Add("seat").Caption = "رقم الجلوس";
                _marks.Columns.Add("days").Caption = "أيام الغياب";
                var absences = _db.Absences(grade);
                foreach (var s in _db.Students(grade))
                    _marks.Rows.Add(s.Id, s.Name, s.SeatNumber == 0 ? "" : s.SeatNumber.ToString(),
                        absences.TryGetValue((s.Id, term), out var d) ? d.ToString() : "");
            }

            var split = subject != null && subject.HasExam && term < 3;
            // إذا وجدت درجات تفصيلية فالإدخال المختصر يخفيها، لذا يعرض التفصيلي دائماً
            var hasParts = split && _marks.Rows.Cast<DataRow>().Any(r => Components.Coursework.Any(c => Convert.ToString(r[c.Key]) != ""));
            var detailed = split && (Detailed || hasParts);
            _loading = true;
            EntryMode.SelectedIndex = detailed ? 1 : 0;
            _loading = false;
            EntryMode.Visibility = split ? Visibility.Visible : Visibility.Collapsed;

            _marks.Columns.Add(SearchColumn);
            foreach (DataRow row in _marks.Rows)
                row[SearchColumn] = Ui.SearchKey(Convert.ToString(row["name"])) + " " + row["seat"];
            var table = _marks;
            if (split)
            {
                table.Columns.Add(SumColumn).Caption = "الإجمالي";
                foreach (DataRow row in table.Rows) row[SumColumn] = Sum(row, subject, term);
            }
            table.ColumnChanged += (s, e) =>
            {
                if (e.Column.ColumnName == SumColumn) return;
                if (split) e.Row[SumColumn] = Sum(e.Row, subject, term);
                DirtyText.Text = "● تغييرات غير محفوظة";
            };
            table.AcceptChanges();
            DirtyText.Text = "";

            if (term == 3 && subject != null)
            {
                var ids = SecondRoundStudents(grade)[subject.Key];
                _secondRoundFilter = ids.Count == 0 ? "1=0" : "id IN (" + string.Join(",", ids.Select(i => "'" + i + "'")) + ")";
            }

            BuildMarkColumns(subject, term, detailed);
            MarksGrid.ItemsSource = table.DefaultView;
            FilterMarks();
        }

        private void BuildMarkColumns(Subject subject, int term, bool detailed)
        {
            MarksGrid.Columns.Clear();
            void Add(string key, string header, DataGridLength width, bool readOnly, decimal? max, bool start = false)
            {
                var column = new DataGridTextColumn
                {
                    Header = new TextBlock { Text = header, TextAlignment = TextAlignment.Center },
                    Binding = new Binding("[" + key + "]") { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
                    IsReadOnly = readOnly, Width = width, MinWidth = key == "name" ? 180 : key == "seat" ? 62 : 74, CanUserSort = key == "name" || key == "seat",
                    ElementStyle = Ui.CellText(start)
                };
                var style = new Style(typeof(DataGridCell), (Style)Application.Current.FindResource(typeof(DataGridCell)));
                if (max != null)
                    style.Setters.Add(new Setter(Control.BackgroundProperty,
                        new Binding("[" + key + "]") { Converter = new MarkColor(max.Value) }));
                if (key == SumColumn)
                {
                    style.Setters.Add(new Setter(Control.BackgroundProperty, Ui.Brush("#EDF3F5")));
                    style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
                }
                column.CellStyle = style;
                MarksGrid.Columns.Add(column);
            }
            DataGridLength Share() => new DataGridLength(1, DataGridLengthUnitType.Star);

            Add("name", "الاسم", 220, true, null, true);
            Add("seat", "الجلوس", 66, true, null);
            if (subject == null)
            {
                var school = _db.School;
                var days = term == 1 ? school.SchoolDaysTerm1 : school.SchoolDaysTerm2;
                Add("days", $"أيام الغياب\nمن {days}", Share(), false, days);
                return;
            }
            var split = subject.HasExam && term < 3;
            foreach (var (key, _) in ExcelIO.MarkColumns(subject, term))
            {
                var max = Components.Max(subject, term, key);
                var part = Components.Coursework.FirstOrDefault(c => c.Key == key);
                if (part.Key != null)
                {
                    if (detailed) Add(key, $"{part.Name.Replace(' ', '\n')}\nمن {max:0}", Share(), false, max);
                    continue;
                }
                var header = !split ? (term == 3 ? "درجة الدور الثاني" : "الدرجة")
                    : key == Components.Practical ? "عملى" : key == Components.Exam ? "الامتحان" : detailed ? "أو المجموع\nمباشرة" : "أعمال السنة";
                Add(key, $"{header}\nمن {max:0}", Share(), false, max);
            }
            if (split) Add(SumColumn, "الإجمالي\nمن 100", Share(), true, null);
        }

        /// <summary>الإجمالي بنفس قواعد محرك النتائج؛ يبقى فارغاً ما دام الرصد ناقصاً أو فيه خطأ.</summary>
        private static string Sum(DataRow row, Subject subject, int term)
        {
            var set = new ScoreSet();
            foreach (var (key, _) in ExcelIO.MarkColumns(subject, term))
            {
                if (!Mark.TryParse(Convert.ToString(row[key]), Components.Max(subject, term, key), out var mark, out _)) return "";
                set[subject.Key, term, key] = mark;
            }
            var result = GradeEngine.Term(subject, set, term);
            return result.Complete ? result.Total.ToString() : "";
        }

        private void FilterMarks()
        {
            MarkSearchHint.Visibility = MarkSearch.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            if (_marks == null || !_marks.Columns.Contains(SearchColumn)) return;
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var filters = new List<string>();
            if (_secondRoundFilter != null) filters.Add(_secondRoundFilter);
            var find = Ui.SearchKey(MarkSearch.Text);
            if (find != "")
            {
                var escaped = string.Concat(find.Select(c => "[]*%".IndexOf(c) >= 0 ? "[" + c + "]" : c == '\'' ? "''" : c.ToString()));
                filters.Add($"{SearchColumn} LIKE '%{escaped}%'");
            }
            _marks.DefaultView.RowFilter = string.Join(" AND ", filters);
            MarksEmpty.Text = _marks.DefaultView.Count > 0 ? ""
                : find != "" ? "لا يوجد تلميذ بهذا الاسم"
                : _markContext.Term == 3 ? "لا يوجد تلاميذ دور ثان في هذه المادة" : "أضف التلاميذ أولاً من صفحة التلاميذ";
        }

        private bool SaveMarkTable()
        {
            if (_marks == null) return true;
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var (grade, term, subject) = _markContext;
            var errors = new List<string>();
            var pending = new List<Action>();
            var school = _db.School;
            foreach (DataRow row in _marks.Rows)
            {
                if (row.RowState != DataRowState.Modified) continue;
                var id = long.Parse(Convert.ToString(row["id"]), CultureInfo.InvariantCulture);
                if (subject == null)
                {
                    var text = Mark.NormalizeDigits(Convert.ToString(row["days"])).Trim();
                    var max = term == 1 ? school.SchoolDaysTerm1 : school.SchoolDaysTerm2;
                    if (text == "") pending.Add(() => _db.SetAbsence(id, term, null));
                    else if (int.TryParse(text, out var days) && days >= 0 && days <= max) pending.Add(() => _db.SetAbsence(id, term, days));
                    else errors.Add($"{row["name"]}: أيام الغياب من 0 إلى {max}");
                    continue;
                }
                foreach (var (key, caption) in ExcelIO.MarkColumns(subject, term))
                {
                    if (Mark.TryParse(Convert.ToString(row[key]), Components.Max(subject, term, key), out var mark, out var error))
                        pending.Add(() => _db.SetMark(id, subject.Key, term, key, mark));
                    else errors.Add($"{row["name"]} - {caption}: {error}");
                }
            }
            if (errors.Count > 0)
            {
                Ui.Error("لم يتم الحفظ. صحح الخانات الحمراء:\n" + string.Join("\n", errors.Take(12)));
                return false;
            }
            _db.Transaction(() => { foreach (var save in pending) save(); });
            _marks.AcceptChanges();
            DirtyText.Text = "";
            return true;
        }
    }

    /// <summary>أحمر للدرجة الخاطئة، وأصفر للغائب.</summary>
    public sealed class MarkColor : IValueConverter
    {
        private readonly decimal _max;
        public MarkColor(decimal max) { _max = max; }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!Mark.TryParse(value as string, _max, out var mark, out _)) return Ui.Brush("#F8C9CE");
            return mark.IsAbsent ? Ui.Brush("#FFF0C2") : System.Windows.Media.Brushes.Transparent;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
