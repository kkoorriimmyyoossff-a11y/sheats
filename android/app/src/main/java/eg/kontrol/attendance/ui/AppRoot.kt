package eg.kontrol.attendance.ui

import android.content.Context
import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Scaffold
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
import eg.kontrol.attendance.data.Snapshot
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AppRoot(context: Context, incoming: Uri? = null, onConsumed: () -> Unit = {}) {
    var snapshot by remember { mutableStateOf<Snapshot?>(null) }
    var message by remember { mutableStateOf("") }
    var screen by remember { mutableStateOf<String?>(null) }
    var grade by remember { mutableStateOf(1) }
    var studentDetail by remember { mutableStateOf<Long?>(null) }
    var detailGrade by remember { mutableStateOf(1) }
    val scope = rememberCoroutineScope()
    val file = remember { File(context.filesDir, "snapshot.json") }

    /** قراءة النسخة من أي مصدر: اختيار ملف من داخل التطبيق أو فتحه من مدير الملفات/واتساب. */
    val importUri: (Uri) -> Unit = { uri ->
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
                screen = null
                grade = 1
                studentDetail = null
                message = "تم تحميل نسخة ${snap.school.school.ifBlank { "المدرسة" }}"
            } else {
                message = "تعذر قراءة الملف: ${loaded.exceptionOrNull()?.message ?: "خطأ غير معروف"}"
            }
        }
    }

    LaunchedEffect(Unit) {
        val loaded = withContext(Dispatchers.IO) {
            runCatching { Snapshot.parse(file.readText(Charsets.UTF_8)) }.getOrNull()
        }
        if (loaded != null) snapshot = loaded
    }

    // فتح ملف النسخة مباشرة من خارج التطبيق («افتح بـ MYcontrol»)
    LaunchedEffect(incoming) {
        if (incoming != null) {
            importUri(incoming)
            onConsumed()
        }
    }

    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.GetContent()) { uri ->
        if (uri != null) importUri(uri)
    }
    val onImport: () -> Unit = { launcher.launch("*/*") }
    val onOpenStudent: (Long) -> Unit = { id -> detailGrade = grade; studentDetail = id; message = "" }
    val goHome: () -> Unit = { screen = null; studentDetail = null; message = "" }

    BackHandler(enabled = screen != null || studentDetail != null) {
        if (studentDetail != null) studentDetail = null else goHome()
    }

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
                            ).joinToString(" • ").ifBlank { "كنترول الامتحانات" },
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
                if (message.isNotBlank()) InfoBanner(message)
                BackupScreen(null, onImport, message, null)
                return@Column
            }
            val detail = studentDetail
            if (detail != null) {
                StudentDetailScreen(snap, detailGrade, detail) { studentDetail = null }
            } else {
                when (screen) {
                    "students" -> StudentsScreen(snap, grade, { grade = it }, goHome, onOpenStudent)
                    "committees" -> CommitteesScreen(snap, grade, { grade = it }, goHome, onOpenStudent)
                    "backup" -> BackupScreen(snap, onImport, message, goHome)
                    "settings" -> SettingsScreen(snap, goHome)
                    else -> {
                        if (message.isNotBlank()) InfoBanner(message)
                        HomeScreen(snap) { screen = it }
                    }
                }
            }
        }
    }
}
