package eg.kontrol.attendance.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Clear
import androidx.compose.material.icons.filled.Search
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.core.ArabicText
import eg.kontrol.attendance.core.Dates
import eg.kontrol.attendance.data.Db
import eg.kontrol.attendance.data.Student
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

/** هل يطابق التلميذ نص البحث؟ يدعم الاسم أو رقم الجلوس أو رقم اللجنة أو الفصل. */
fun studentMatches(student: Student, query: String): Boolean {
    val text = query.trim()
    if (text.isEmpty()) return true
    val key = ArabicText.searchKey(text)
    if (key.isEmpty()) return true
    if (ArabicText.searchKey(student.name).contains(key)) return true
    if (student.seat > 0 && student.seat.toString().contains(key)) return true
    if (student.className.isNotEmpty() && ArabicText.searchKey(student.className).contains(key)) return true
    if (text.toIntOrNull() != null && student.committee == text.toIntOrNull()) return true
    return false
}

@Composable
fun CommitteesScreen(db: Db, version: Int, onBack: () -> Unit) {
    val students by produceState(initialValue = emptyList<Student>(), version) {
        value = withContext(Dispatchers.IO) { db.students() }
    }
    val absentToday by produceState(initialValue = emptySet<Long>(), version) {
        value = withContext(Dispatchers.IO) {
            val today = Dates.todayKey()
            val day = db.dayOf(today)
            if (day == null) emptySet() else db.absentStudentIds(day.id)
        }
    }

    var selectedCommittee by remember { mutableStateOf<Int?>(null) }
    var query by remember { mutableStateOf("") }

    val committees = remember(students) {
        students.groupBy { it.committee }.mapValues { it.value.size }.toSortedMap()
    }
    val visible = remember(students, selectedCommittee, query) {
        students.filter { student ->
            (selectedCommittee == null || student.committee == selectedCommittee) && studentMatches(student, query)
        }
    }

    ScreenScaffold(
        title = "اللجان والتلاميذ",
        subtitle = "${students.size} تلميذاً — ${committees.count { it.key > 0 }} لجنة",
        onBack = onBack
    ) { padding ->
        Column(
            Modifier
                .fillMaxSize()
                .padding(padding)
        ) {
            OutlinedTextField(
                value = query,
                onValueChange = { query = it },
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 8.dp),
                placeholder = { Text("اكتب اسم التلميذ أو رقم الجلوس") },
                leadingIcon = { Icon(Icons.Filled.Search, contentDescription = null) },
                trailingIcon = {
                    if (query.isNotEmpty()) {
                        IconButton(onClick = { query = "" }) {
                            Icon(Icons.Filled.Clear, contentDescription = "مسح")
                        }
                    }
                },
                singleLine = true,
                shape = RoundedCornerShape(12.dp)
            )

            if (committees.isNotEmpty()) {
                LazyRow(
                    contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 16.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    item {
                        CommitteeChip(
                            label = "الكل",
                            count = students.size,
                            selected = selectedCommittee == null,
                            onClick = { selectedCommittee = null }
                        )
                    }
                    items(committees.keys.toList()) { committee ->
                        CommitteeChip(
                            label = committeeLabel(committee),
                            count = committees[committee] ?: 0,
                            selected = selectedCommittee == committee,
                            onClick = { selectedCommittee = committee }
                        )
                    }
                }
            }

            Spacer(Modifier.height(8.dp))

            if (visible.isEmpty()) {
                EmptyHint(
                    if (students.isEmpty()) "لا توجد بيانات. استورد ملف Excel من الشاشة الرئيسية."
                    else "لا يوجد تلميذ مطابق للبحث."
                )
            } else {
                LazyColumn(
                    modifier = Modifier.fillMaxSize(),
                    contentPadding = androidx.compose.foundation.layout.PaddingValues(
                        start = 16.dp, end = 16.dp, bottom = 24.dp
                    ),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    items(visible, key = { it.id }) { student ->
                        StudentCard(student = student, absentToday = student.id in absentToday)
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun CommitteeChip(label: String, count: Int, selected: Boolean, onClick: () -> Unit) {
    FilterChip(
        selected = selected,
        onClick = onClick,
        label = { Text("$label ($count)") }
    )
}

@Composable
fun StudentCard(student: Student, absentToday: Boolean = false, trailing: @Composable () -> Unit = {}) {
    Card(
        modifier = Modifier.fillMaxWidth(),
        colors = CardDefaults.cardColors(
            containerColor = if (absentToday) DangerLight else Color.White
        ),
        shape = RoundedCornerShape(12.dp)
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 12.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            NumberBadge(
                text = if (student.seat > 0) student.seat.toString() else "—",
                color = if (absentToday) DangerRed else BrandDark
            )
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text(
                    text = student.name,
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        text = committeeLabel(student.committee),
                        style = MaterialTheme.typography.labelMedium,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    val extra = listOfNotNull(
                        student.className.takeIf { it.isNotBlank() }?.let { "فصل $it" },
                        student.grade.takeIf { it in 1..6 }?.let { gradeLabel(it) }
                    ).joinToString(" • ")
                    if (extra.isNotBlank()) {
                        Text(
                            text = " • $extra",
                            style = MaterialTheme.typography.labelMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                }
            }
            if (absentToday) {
                Text(
                    text = "غائب",
                    color = DangerRed,
                    style = MaterialTheme.typography.labelLarge,
                    fontWeight = FontWeight.Bold
                )
            }
            trailing()
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun SearchScreen(db: Db, version: Int, onBack: () -> Unit) {
    val students by produceState(initialValue = emptyList<Student>(), version) {
        value = withContext(Dispatchers.IO) { db.students() }
    }
    var query by remember { mutableStateOf("") }
    val results = remember(students, query) {
        if (query.trim().isEmpty()) emptyList() else students.filter { studentMatches(it, query) }
    }

    ScreenScaffold(
        title = "البحث عن طالب",
        subtitle = "بالاسم أو رقم الجلوس أو اللجنة",
        onBack = onBack
    ) { padding ->
        Column(
            Modifier
                .fillMaxSize()
                .padding(padding)
        ) {
            OutlinedTextField(
                value = query,
                onValueChange = { query = it },
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp, vertical = 8.dp),
                placeholder = { Text("مثال: محمد أو 1234") },
                leadingIcon = { Icon(Icons.Filled.Search, contentDescription = null) },
                trailingIcon = {
                    if (query.isNotEmpty()) {
                        IconButton(onClick = { query = "" }) {
                            Icon(Icons.Filled.Clear, contentDescription = "مسح")
                        }
                    }
                },
                singleLine = true,
                shape = RoundedCornerShape(12.dp)
            )

            when {
                students.isEmpty() -> EmptyHint("لا توجد بيانات. استورد ملف Excel أولاً.")
                query.trim().isEmpty() -> EmptyHint("اكتب جزءاً من اسم التلميذ أو رقم جلوسه.")
                results.isEmpty() -> EmptyHint("لا يوجد تلميذ بهذا الاسم أو الرقم.")
                else -> LazyColumn(
                    modifier = Modifier.fillMaxSize(),
                    contentPadding = androidx.compose.foundation.layout.PaddingValues(
                        start = 16.dp, end = 16.dp, bottom = 24.dp
                    ),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    item {
                        Text(
                            text = "${results.size} نتيجة",
                            style = MaterialTheme.typography.labelMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant,
                            modifier = Modifier.padding(vertical = 4.dp)
                        )
                    }
                    items(results, key = { it.id }) { student ->
                        StudentCard(student = student)
                    }
                }
            }
        }
    }
}
