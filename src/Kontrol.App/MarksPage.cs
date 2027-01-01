using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Kontrol.Core;

namespace Kontrol.App
{
    /// <summary>صفحة رصد الدرجات.</summary>
    public partial class MainWindow
    {
        private const string AttendanceItem = "نسبة الحضور";
        private const string SumColumn = "sum";
        private const string SearchColumn = "find";
        private string _secondRoundFilter;
        private bool _syncing;
        private bool _editingCell;
        private readonly Dictionary<DataGridColumn, decimal> _columnMax = new Dictionary<DataGridColumn, decimal>();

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
            var result = Grades.ApplyConfig(Grades.SubjectsFor(grade, _db.School, null), _db.SubjectConfigs(grade)).ToDictionary(s => s.Key, s => new HashSet<long>());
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

            // ترتيب المواد واحد في كل البرنامج: الأساسية ثم مجموعها ثم الدينية ثم باقي المواد
            var subjects = Grades.DisplaySubjects(grade, _db.School, _db.SubjectConfigs(grade));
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
                // تاب «نسبة الحضور»: محسوب تلقائياً من «المواظبة والسلوك» في كل مادة،
                // والعداد يبين كم تلميذاً اكتملت مواظبته في كل المواد (فالرصد الناقص يظهر فوراً).
                var attendanceSubjects = Attendance.Subjects(grade, _db.School, _db.SubjectConfigs(grade));
                items.Add(Item(AttendanceItem, students.Count(s =>
                    scores.TryGetValue(s.Id, out var set) && Attendance.Recorded(set, term, attendanceSubjects) == attendanceSubjects.Count),
                    students.Count));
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
                var name = _markContext.Subject?.Name ?? AttendanceItem;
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
            var subject = Grades.ApplyConfig(Grades.SubjectsFor(grade, _db.School, null), _db.SubjectConfigs(grade)).FirstOrDefault(s => s.Name == name);
            _markContext = (grade, term, subject);
            _secondRoundFilter = null;

            if (subject != null) _marks = ExcelIO.MarksTable(_db, grade, subject, term);
            else
            {
                _marks = new DataTable();
                _marks.Columns.Add("id");
                _marks.Columns.Add("name").Caption = "الاسم";
                _marks.Columns.Add("seat").Caption = "رقم الجلوس";
                _marks.Columns.Add("attendance").Caption = "نسبة الحضور";
                var scores = _db.Scores(grade);
                var attendanceSubjects = Attendance.Subjects(grade, _db.School, _db.SubjectConfigs(grade));
                foreach (var s in _db.Students(grade))
                {
                    if (!scores.TryGetValue(s.Id, out var set)) set = new ScoreSet();
                    var percent = Attendance.Percent(set, term, attendanceSubjects);
                    _marks.Rows.Add(s.Id, s.Name, s.SeatNumber == 0 ? "" : s.SeatNumber.ToString(), Attendance.Text(percent));
                }
            }

            var split = subject != null && subject.HasExam && term < 3;
            // إذا وجدت درجات تفصيلية فالإدخال المختصر يخفيها، لذا يعرض التفصيلي دائماً
            var hasParts = split && _marks.Rows.Cast<DataRow>().Any(r => Components.Coursework.Any(c => Convert.ToString(r[c.Key]) != ""));
            var detailed = split && (Detailed || hasParts);
            _loading = true;
            EntryMode.SelectedIndex = detailed ? 1 : 0;
            _loading = false;
            EntryMode.Visibility = split ? Visibility.Visible : Visibility.Collapsed;

            _marks.Columns.Add("seq");
            for (var i = 0; i < _marks.Rows.Count; i++) _marks.Rows[i]["seq"] = (i + 1).ToString();
            _marks.Columns.Add(SearchColumn);
            foreach (DataRow row in _marks.Rows)
                row[SearchColumn] = Ui.SearchKey(Convert.ToString(row["name"])) + " " + row["seat"];
            var table = _marks;
            if (split)
            {
                table.Columns.Add(SumColumn).Caption = "الإجمالي";
                // الرصد التفصيلي: «المجموع» = مجموع الأجزاء المرصودة تلقائياً (زي SUM في الإكسل)
                if (detailed)
                    foreach (DataRow row in table.Rows) row[Components.Total] = PartsSum(row, subject, term);
                foreach (DataRow row in table.Rows) row[SumColumn] = Sum(row, subject, term);
            }
            table.ColumnChanged += (s, e) =>
            {
                if (e.Column.ColumnName == SumColumn || _syncing) return;
                if (split)
                {
                    // الرصد التفصيلي: أي جزء مرصود يتجمع تلقائياً في «المجموع»، والإجمالي = المجموع + الامتحان
                    _syncing = true;
                    try
                    {
                        var partKeys = Components.Coursework.Select(c => c.Key).ToArray();
                        if (detailed && partKeys.Contains(e.Column.ColumnName))
                            e.Row[Components.Total] = PartsSum(e.Row, subject, term);
                        else if (!detailed && e.Column.ColumnName == Components.Total
                            && Convert.ToString(e.Row[Components.Total]).Trim() != "")
                            foreach (var k in partKeys) e.Row[k] = "";
                    }
                    finally { _syncing = false; }
                    e.Row[SumColumn] = Sum(e.Row, subject, term);
                }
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
            _columnMax.Clear();
            void Add(string key, string header, DataGridLength width, bool readOnly, decimal? max, bool start = false)
            {
                var column = new DataGridTextColumn
                {
                    Header = new TextBlock { Text = header, TextAlignment = TextAlignment.Center },
                    Binding = new Binding("[" + key + "]") { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus },
                    IsReadOnly = readOnly, Width = width, MinWidth = key == "seq" ? 36 : key == "name" ? 180 : key == "seat" ? 62 : 74, CanUserSort = false, // الترتيب لا يتغير إلا من زر الفرز في شاشة التلاميذ
                    ElementStyle = Ui.CellText(start)
                };
                var style = new Style(typeof(DataGridCell), (Style)Application.Current.FindResource(typeof(DataGridCell)));
                if (max != null)
                    style.Setters.Add(new Setter(Control.BackgroundProperty,
                        new Binding("[" + key + "]") { Converter = new MarkColor(max.Value) }));
                if (key == SumColumn)
                {
                    style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("HeadBg")));
                    style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
                }
                column.CellStyle = style;
                if (max != null) _columnMax[column] = max.Value;
                MarksGrid.Columns.Add(column);
            }
            DataGridLength Share() => new DataGridLength(1, DataGridLengthUnitType.Star);

            Add("seq", "م", 40, true, null);
            Add("name", "الاسم", 220, true, null, true);
            Add("seat", "الجلوس", 66, true, null);
            if (subject == null)
            {
                // عمود للعرض فقط: ٥ درجات مواظبة = ١٠٠٪، وكل درجة = ٢٠٪، من مجمل المواد كلها
                Add("attendance", "نسبة الحضور", Share(), true, null);
                return;
            }
            var split = subject.HasExam && term < 3;
            foreach (var (key, _) in ExcelIO.MarkColumns(subject, term))
            {
                var max = Components.Max(subject, term, key);
                var part = Components.Coursework.FirstOrDefault(c => c.Key == key);
                if (part.Key != null)
                {
                    if (detailed) Add(key, $"{part.Name.Replace(' ', '\n')}\n{max:0}", Share(), false, max);
                    continue;
                }
                var header = !split ? (term == 3 ? "درجة الدور الثاني" : "الدرجة")
                    : key == Components.Practical ? "عملى" : key == Components.Exam ? "الامتحان" : detailed ? "المجموع" : "أعمال السنة";
                // في الرصد التفصيلي «المجموع» يُحسب تلقائياً من الأجزاء فلا يُكتب يدوياً
                Add(key, $"{header}\n{max:0}", Share(), detailed && key == Components.Total, max);
            }
            if (split) Add(SumColumn, $"الإجمالي\n{subject.MaxTotal.ToString("0.##", CultureInfo.InvariantCulture)}", Share(), true, null);
        }

        /// <summary>مجموع أجزاء أعمال السنة المرصودة فعلاً كما في SUM بالإكسل (فاضي لو مفيش أي جزء).</summary>
        private static string PartsSum(DataRow row, Subject subject, int term)
        {
            var numbers = 0;
            var absent = 0;
            var running = 0m;
            foreach (var (key, _, _) in Components.Coursework)
            {
                if (!row.Table.Columns.Contains(key)) continue;
                if (!Mark.TryParseEntry(Convert.ToString(row[key]), Components.Max(subject, term, key), out var mark, out _)) return "";
                if (mark.IsNumber) { running += mark.Value; numbers++; }
                else if (mark.IsAbsent) absent++;
            }
            if (numbers > 0) return Mark.Of(running).ToString();
            return absent > 0 ? Levels.Absent : "";
        }

        /// <summary>
        /// الإجمالي الحيّ = المجموع (أو أعمال السنة في الإدخال المجمّع) + الامتحان، يُجمع مع كل كتابة
        /// زي SUM في الإكسل بدل ما يفضل فاضي لحد ما الرصد يكتمل. أي خانة غير صحيحة تُبقي الإجمالي فاضي.
        /// </summary>
        private static string Sum(DataRow row, Subject subject, int term)
        {
            var numbers = 0;
            var absent = 0;
            var running = 0m;
            foreach (var key in new[] { Components.Total, Components.Exam })
            {
                if (!row.Table.Columns.Contains(key)) continue;
                if (!Mark.TryParseEntry(Convert.ToString(row[key]), Components.Max(subject, term, key), out var mark, out _)) return "";
                if (mark.IsNumber) { running += mark.Value; numbers++; }
                else if (mark.IsAbsent) absent++;
            }
            if (numbers > 0) return Mark.Of(running).ToString();
            return absent > 0 ? Levels.Absent : "";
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

        /// <summary>تجربة إدخال سريعة: أسهم تنقل بين الخلايا، تحديد نطاق، نسخ/لصق، Delete يمسح المحدد.</summary>
        private void SetupMarksGrid()
        {
            MarksGrid.ClipboardCopyMode = DataGridClipboardCopyMode.ExcludeHeader;
            MarksGrid.PreparingCellForEdit += (s, e) =>
            {
                _editingCell = true;
                if (!(e.EditingElement is TextBox tb)) return;
                tb.SelectAll();
                tb.PreviewKeyDown += (s2, e2) =>
                {
                    if (e2.Key != Key.Left && e2.Key != Key.Right && e2.Key != Key.Up && e2.Key != Key.Down) return;
                    if (_columnMax.TryGetValue(e.Column, out var cellMax) && !Mark.TryParseEntry(tb.Text, cellMax, out _, out var entryError))
                    { Ui.Error(entryError); e2.Handled = true; return; }
                    e2.Handled = true;
                    MarksGrid.CommitEdit(DataGridEditingUnit.Cell, true);
                    MoveCell(e2.Key);
                };
            };
            MarksGrid.CellEditEnding += (s, e) =>
            {
                if (e.EditAction == DataGridEditAction.Commit && e.EditingElement is TextBox tb && _columnMax.TryGetValue(e.Column, out var cellMax)
                    && !Mark.TryParseEntry(tb.Text, cellMax, out _, out var entryError))
                {
                    e.Cancel = true;
                    Ui.Error(entryError);
                    return;
                }
                _editingCell = false;
            };
            MarksGrid.PreviewKeyDown += (s, e) =>
            {
                if (_editingCell) return;
                if (e.Key == Key.Delete) { ClearSelectedCells(); e.Handled = true; }
                else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) { PasteCells(); e.Handled = true; }
            };
        }

        private void MoveCell(Key key)
        {
            var cell = MarksGrid.CurrentCell;
            if (cell.Item == null || cell.Column == null) return;
            var row = MarksGrid.Items.IndexOf(cell.Item);
            var col = MarksGrid.Columns.IndexOf(cell.Column);
            if (key == Key.Up || key == Key.Down)
            {
                row += key == Key.Down ? 1 : -1;
            }
            else
            {
                // في التخطيط العربي: الأيمن يذهب للخلية على اليمين (عمود سابق) والأيسر لليسار (عمود تالٍ)
                var delta = key == Key.Left ? 1 : -1;
                col += delta;
                while (col >= 0 && col < MarksGrid.Columns.Count && MarksGrid.Columns[col].IsReadOnly) col += delta;
            }
            if (row < 0 || row >= MarksGrid.Items.Count || col < 0 || col >= MarksGrid.Columns.Count) return;
            MarksGrid.CurrentCell = new DataGridCellInfo(MarksGrid.Items[row], MarksGrid.Columns[col]);
            MarksGrid.BeginEdit();
        }

        private static string CellKey(DataGridColumn col) =>
            (col is DataGridTextColumn tc && tc.Binding is Binding b) ? b.Path.Path.Trim('[', ']') : null;

        /// <summary>مسح الخلايا المحددة بزر Delete (تحرير خلية، لا عملية مسح شاملة).</summary>
        private void ClearSelectedCells()
        {
            if (_marks == null || _loading) return;
            var cleared = false;
            foreach (var cell in MarksGrid.SelectedCells.ToList())
            {
                if (cell.Column == null || cell.Column.IsReadOnly || !(cell.Item is DataRowView drv)) continue;
                var key = CellKey(cell.Column);
                if (key == null || key == "id" || key == "name" || key == "seat" || key == SumColumn || key == SearchColumn) continue;
                if (Convert.ToString(drv.Row[key]) != "") { drv.Row[key] = ""; cleared = true; }
            }
            if (cleared) DirtyText.Text = "● تغييرات غير محفوظة";
        }

        /// <summary>لصق نطاق منسوخ: عند تحديد نفس عدد الخلايا تُلصق في مواضعها، أو من خلية مفردة ممتدة.</summary>
        private void PasteCells()
        {
            if (_marks == null || _loading) return;
            string text;
            try { text = Clipboard.GetText(); } catch { return; }
            if (string.IsNullOrWhiteSpace(text)) return;
            var lines = text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            var matrix = lines.Select(l => l.Split('\t')).ToList();
            var ph = matrix.Count;
            var pw = matrix.Max(r => r.Length);

            var cells = MarksGrid.SelectedCells.ToList();
            if (cells.Count == 0) { Ui.Info("حدد الخلايا المراد اللصق فيها أولاً"); return; }
            var selRows = cells.Select(c => MarksGrid.Items.IndexOf(c.Item)).Distinct().OrderBy(i => i).ToList();
            var selCols = cells.Select(c => c.Column).Distinct().OrderBy(c => MarksGrid.Columns.IndexOf(c)).ToList();
            if (selCols.Any(c => c.IsReadOnly || CellKey(c) == null || CellKey(c) == "id" || CellKey(c) == "name" || CellKey(c) == "seat" || CellKey(c) == SumColumn))
            { Ui.Info("اللصق يكون في خلايا الدرجات القابلة للكتابة فقط"); return; }

            int startRow;
            List<DataGridColumn> targets;
            if (selRows.Count == ph && selCols.Count == pw && cells.Count == ph * pw)
            {
                startRow = selRows[0];
                targets = selCols;
            }
            else if (cells.Count == 1)
            {
                startRow = selRows[0];
                var startCol = MarksGrid.Columns.IndexOf(selCols[0]);
                targets = MarksGrid.Columns.Skip(startCol).Where(c => !c.IsReadOnly).Take(pw).ToList();
                if (targets.Count < pw) { Ui.Info("لا توجد خلايا كافية يمين/بعد الخلية المحددة للصق"); return; }
            }
            else
            {
                Ui.Info($"حدد نفس عدد الخلايا المنسوخة ({ph} صف × {pw} عمود) ثم الصق، أو حدد خلية واحدة للصق منها");
                return;
            }

            for (var r = 0; r < ph && startRow + r < MarksGrid.Items.Count; r++)
            {
                if (!(MarksGrid.Items[startRow + r] is DataRowView drv)) continue;
                for (var c = 0; c < pw && c < matrix[r].Length; c++)
                    drv.Row[CellKey(targets[c])] = matrix[r][c];
            }
        }

        private bool SaveMarkTable()
        {
            if (_marks == null) return true;
            MarksGrid.CommitEdit(DataGridEditingUnit.Row, true);
            var (grade, term, subject) = _markContext;
            // تاب «نسبة الحضور» محسوب تلقائياً من المواظبة: لا يُدخل ولا يُحفظ منه شيء
            if (subject == null) { _marks.AcceptChanges(); DirtyText.Text = ""; return true; }
            var errors = new List<string>();
            var pending = new List<Action>();
            foreach (DataRow row in _marks.Rows)
            {
                if (row.RowState != DataRowState.Modified) continue;
                var id = long.Parse(Convert.ToString(row["id"]), CultureInfo.InvariantCulture);
                var cols = ExcelIO.MarkColumns(subject, term).ToList();
                var splitRow = subject.HasExam && term < 3;
                var partKeys = Components.Coursework.Select(c => c.Key).ToList();
                // رصد تفصيلي أو مجمّع فقط: أي جزء مرصود يلغي المجموع المباشر، وغياب الأجزاء يلغيها من قاعدة البيانات
                var hasParts = splitRow && partKeys.Any(k => Convert.ToString(row[k]).Trim() != "");
                foreach (var (key, caption) in cols)
                {
                    if (splitRow && key == Components.Total && hasParts) continue;
                    if (splitRow && partKeys.Contains(key) && !hasParts) continue;
                    if (Mark.TryParseEntry(Convert.ToString(row[key]), Components.Max(subject, term, key), out var mark, out var error))
                        pending.Add(() => _db.SetMark(id, subject.Key, term, key, mark));
                    else errors.Add($"{row["name"]} - {caption}: {error}");
                }
                if (splitRow)
                {
                    if (hasParts) pending.Add(() => _db.SetMark(id, subject.Key, term, Components.Total, Mark.Empty));
                    else foreach (var k in partKeys) pending.Add(() => _db.SetMark(id, subject.Key, term, k, Mark.Empty));
                }
            }
            if (errors.Count > 0)
            {
                // بلا تنبيهات مزعجة: الخانات الخاطئة حمراء ولا تُحفظ حتى تُصحح
                DirtyText.Foreground = Ui.Res("Danger");
                DirtyText.Text = $"✗ {errors.Count} خلية خاطئة (بالأحمر) لم تُحفظ — صحّحها ثم احفظ";
                return false;
            }
            DirtyText.Foreground = Ui.Res("Accent");
            _db.Transaction(() => { foreach (var save in pending) save(); });
            _marks.AcceptChanges();
            DirtyText.Text = "";
            return true;
        }
    }

    /// <summary>خلفية مميزة للدرجة الخاطئة وللغائب، بألوان تتبع الثيم حتى تُقرأ في الليلي.</summary>
    public sealed class MarkColor : IValueConverter
    {
        private readonly decimal _max;
        public MarkColor(decimal max) { _max = max; }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!Mark.TryParseEntry(value as string, _max, out var mark, out _)) return Ui.Res("MarkErrorBg");
            return mark.IsAbsent ? Ui.Res("MarkAbsentBg") : System.Windows.Media.Brushes.Transparent;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
