package eg.kontrol.attendance.ui

import android.content.Context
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
    val scope = rememberCoroutineScope()
    val file = remember { File(context.filesDir, "snapshot.json") }

    // اللقطة الأخيرة تُفتح تلقائياً عند تشغيل التطبيق (قراءة فقط، بلا إنترنت).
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
                message = "تم تحميل لقطة ${snap.school.school.ifBlank { "المدرسة" }} — عرض فقط"
            } else {
                message = "تعذر قراءة الملف: ${loaded.exceptionOrNull()?.message ?: "خطأ غير معروف"}"
            }
        }
    }
    val onImport: () -> Unit = { launcher.launch("*/*") }

    Scaffold(
        topBar = {
            TopAppBar(
                title = {
                    Column {
                        Text(
                            snapshot?.school?.school?.ifBlank { "كنترول الامتحانات" } ?: "كنترول الامتحانات",
                            style = MaterialTheme.typography.titleLarge
                        )
                        Text(
                            listOfNotNull(
                                snapshot?.school?.administration?.takeIf { it.isNotBlank() },
                                snapshot?.school?.year?.takeIf { it.isNotBlank() }
                            ).joinToString(" • ").ifBlank { "عرض بيانات المدرسة والدرجات" },
                            style = MaterialTheme.typography.labelMedium
                        )
                    }
                },
                colors = TopAppBarDefaults.topAppBarColors(
                    containerColor = BrandDark,
                    titleContentColor = Color.White
                )
            )
        },
        containerColor = AppBackground
    ) { padding ->
        Column(Modifier.fillMaxSize().padding(padding)) {
            val snap = snapshot
            if (snap == null) {
                InfoBanner(message.ifBlank { "حمّل ملف JSON الصادر من شاشة «النسخ والبيانات» في برنامج الكمبيوتر." })
                BackupScreen(null, onImport, message)
            } else {
                if (message.isNotBlank()) InfoBanner(message)
                ScrollableTabRow(
                    selectedTabIndex = tab,
                    edgePadding = 8.dp,
                    containerColor = Color.White,
                    contentColor = BrandDark
                ) {
                    DesktopTabs.forEachIndexed { index, name ->
                        Tab(
                            selected = tab == index,
                            onClick = { tab = index; message = "" },
                            text = { Text(name, maxLines = 1) }
                        )
                    }
                }
                // شريط الصفوف مثل شريط الصفوف أعلى برنامج الكمبيوتر
                if (tab in 1..5) {
                    ChoiceRow(
                        labels = (1..6).map { gradeShort(it) },
                        selected = grade - 1,
                        onSelect = { grade = it + 1 }
                    )
                }
                Box(Modifier.weight(1f)) {
                    when (tab) {
                        0 -> HomeScreen(snap, onImport)
                        1 -> StudentsScreen(snap, grade)
                        2 -> MarksScreen(snap, grade)
                        3 -> SheetScreen(snap, grade)
                        4 -> PrintScreen(snap, grade)
                        5 -> CommitteesScreen(snap, grade)
                        6 -> BackupScreen(snap, onImport, message)
                        7 -> SettingsScreen(snap)
                        else -> SupportScreen(snap)
                    }
                }
            }
        }
    }
}
