package eg.kontrol.attendance.ui

import android.content.Context
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
import androidx.compose.material3.ScrollableTabRow
import androidx.compose.material3.Tab
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.material3.TopAppBarDefaults
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.data.DesktopTabs
import eg.kontrol.attendance.data.Snapshot
import eg.kontrol.attendance.data.gradeShort
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AppRoot(context: Context) {
    var snapshot by remember { mutableStateOf<Snapshot?>(null) }
    var message by remember { mutableStateOf("") }
    var tab by remember { mutableStateOf(0) }
    var grade by remember { mutableStateOf(1) }
    var studentDetail by remember { mutableStateOf<Long?>(null) }
    var detailGrade by remember { mutableStateOf(1) }
    val scope = rememberCoroutineScope()
    val file = remember { File(context.filesDir, "snapshot.json") }

    LaunchedEffect(Unit) {
        val loaded = withContext(Dispatchers.IO) {
            runCatching { Snapshot.parse(file.readText(Charsets.UTF_8)) }.getOrNull()
        }
        if (loaded != null) snapshot = loaded
    }

    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.GetContent()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        scope.launch {
            val loaded = withContext(Dispatchers.IO) {
                runCatching {
                    val text = context.contentResolver.openInputStream(uri)
                        ?.bufferedReader(Charsets.UTF_8)?.use { it.readText() }
                        ?: throw IllegalArgumentException("تعذر قراءة الملف")
                    val snap = Snapshot.parse(text)
                    file.writeText(text, Charsets.UTF_8)
                    snap
                }
            }
            val snap = loaded.getOrNull()
            if (snap != null) {
                snapshot = snap
                tab = 0
                grade = 1
                studentDetail = null
                message = "تم تحميل نسخة ${snap.school.school.ifBlank { "المدرسة" }} — عرض فقط"
            } else {
                message = "تعذر قراءة الملف: ${loaded.exceptionOrNull()?.message ?: "خطأ غير معروف"}"
            }
        }
    }
    val onImport: () -> Unit = { launcher.launch("*/*") }
    val onOpenStudent: (Long) -> Unit = { id -> detailGrade = grade; studentDetail = id; message = "" }

    BackHandler(enabled = studentDetail != null) { studentDetail = null }

    Scaffold(
        topBar = {
            TopAppBar(
                title = {
                    Column {
                        Text("MYcontrol", style = MaterialTheme.typography.titleLarge)
                        Text(
                            listOfNotNull(
                                snapshot?.school?.school?.takeIf { it.isNotBlank() },
                                snapshot?.school?.year?.takeIf { it.isNotBlank() }
                            ).joinToString(" • ").ifBlank { "عرض بيانات المدرسة والدرجات" },
                            style = MaterialTheme.typography.labelMedium
                        )
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(containerColor = BrandDark, titleContentColor = Color.White)
            )
        },
        containerColor = AppBackground
    ) { padding ->
        Column(Modifier.fillMaxSize().padding(padding)) {
            val snap = snapshot
            if (snap == null) {
                InfoBanner(message.ifBlank { "حمّل نسخة لتطبيق الهاتف الصادرة من شاشة «النسخ والبيانات» في برنامج الكمبيوتر." })
                BackupScreen(null, onImport, message)
                return@Column
            }
            val detail = studentDetail
            if (detail != null) {
                Box(Modifier.weight(1f)) {
                    StudentDetailScreen(snap, detailGrade, detail) { studentDetail = null }
                }
                return@Column
            }
            if (message.isNotBlank()) InfoBanner(message)
            ScrollableTabRow(
                selectedTabIndex = tab, edgePadding = 8.dp,
                containerColor = Color.White, contentColor = BrandDark
            ) {
                DesktopTabs.forEachIndexed { index, name ->
                    Tab(selected = tab == index, onClick = { tab = index; message = "" },
                        text = { Text(name, maxLines = 1) })
                }
            }
            if (tab in 1..4) {
                DropdownSelector("الصف", (1..6).map { gradeShort(it) }, grade - 1) { grade = it + 1 }
            }
            Box(Modifier.weight(1f)) {
                when (tab) {
                    0 -> HomeScreen(snap, onImport)
                    1 -> StudentsScreen(snap, grade, onOpenStudent)
                    2 -> MarksScreen(snap, grade, onOpenStudent)
                    3 -> PrintScreen(snap, grade)
                    4 -> CommitteesScreen(snap, grade, onOpenStudent)
                    5 -> BackupScreen(snap, onImport, message)
                    6 -> SettingsScreen(snap)
                    else -> SupportScreen(snap)
                }
            }
        }
    }
}
