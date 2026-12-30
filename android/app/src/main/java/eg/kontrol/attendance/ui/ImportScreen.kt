package eg.kontrol.attendance.ui

import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.FilterChip
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.core.ExcelImport
import eg.kontrol.attendance.core.XlsxReader
import eg.kontrol.attendance.data.Db
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ImportScreen(db: Db, version: Int, onBack: () -> Unit, onDataChanged: () -> Unit) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()

    var busy by remember { mutableStateOf(false) }
    var outcome by remember { mutableStateOf<ExcelImport.Outcome?>(null) }
    var chosenGrade by remember { mutableStateOf<Int?>(null) }
    var message by remember { mutableStateOf<String?>(null) }
    var confirmClear by remember { mutableStateOf(false) }

    val studentsCount by produceState(initialValue = 0, version) {
        value = withContext(Dispatchers.IO) { db.studentCount() }
    }
    val committeeCount by produceState(initialValue = 0, version) {
        value = withContext(Dispatchers.IO) { db.committeeSummary().count { it.first > 0 } }
    }

    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri: Uri? ->
        if (uri == null) return@rememberLauncherForActivityResult
        busy = true
        message = null
        scope.launch {
            try {
                val parsed = withContext(Dispatchers.IO) { parseFromUri(context, uri) }
                outcome = parsed
                chosenGrade = null
                if (!parsed.hasStudents) {
                    message = parsed.warnings.joinToString("\n").ifBlank { "لم يُعثر على أي تلميذ في الملف." }
                }
            } catch (e: XlsxReader.ExcelFormatException) {
                message = e.message
            } catch (e: Exception) {
                message = "تعذّر قراءة الملف: ${e.message ?: "خطأ غير معروف"}"
            } finally {
                busy = false
            }
        }
    }

    fun commit(replace: Boolean) {
        val parsed = outcome ?: return
        val grade = chosenGrade
        val data = if (parsed.gradeUnknown && grade != null) parsed.withGrade(grade) else parsed
        if (data.gradeUnknown) {
            message = "حدّد الصف الدراسي أولاً."
            return
        }
        busy = true
        scope.launch {
            val saved = withContext(Dispatchers.IO) {
                if (replace) db.replaceStudents(data.students) else db.addStudents(data.students)
            }
            outcome = null
            busy = false
            message = if (replace) {
                "تم حفظ $saved تلميذاً بعد استبدال البيانات القديمة."
            } else {
                "تمت إضافة $saved تلميذاً جديداً (المكرر تم تجاهله)."
            }
            onDataChanged()
        }
    }

    ScreenScaffold(
        title = "استيراد ملف Excel",
        subtitle = "$studentsCount تلميذاً — $committeeCount لجنة",
        onBack = onBack
    ) { padding ->
        LazyColumn(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding),
            contentPadding = PaddingValues(16.dp),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            item {
                Card(
                    modifier = Modifier.fillMaxWidth(),
                    colors = CardDefaults.cardColors(containerColor = Color.White),
                    shape = RoundedCornerShape(14.dp)
                ) {
                    Column(Modifier.padding(16.dp)) {
                        Text(
                            text = "خطوات الاستيراد",
                            style = MaterialTheme.typography.titleMedium,
                            fontWeight = FontWeight.Bold
                        )
                        Spacer(Modifier.height(6.dp))
                        Text(
                            text = "1. من برنامج الكنترول على الكمبيوتر: صفحة التلاميذ ← تصدير إلى Excel.\n" +
                                "2. انقل الملف إلى الموبايل (واتساب، فلاشة، أو أي وسيلة).\n" +
                                "3. اضغط الزر بالأسفل واختر الملف.",
                            style = MaterialTheme.typography.bodyMedium,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                        Spacer(Modifier.height(12.dp))
                        Button(
                            onClick = {
                                launcher.launch(
                                    arrayOf(
                                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                                        "application/vnd.ms-excel",
                                        "application/octet-stream"
                                    )
                                )
                            },
                            enabled = !busy,
                            modifier = Modifier.fillMaxWidth(),
                            colors = ButtonDefaults.buttonColors(containerColor = BrandDark)
                        ) {
                            Text(if (busy) "جارٍ القراءة…" else "اختيار ملف Excel", fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }

            item {
                InfoBanner(
                    text = "الأعمدة المطلوبة: الاسم، رقم الجلوس، اللجنة. ويُقرأ أيضاً الفصل والصف والرقم القومي إن وُجدت.",
                    tone = BannerTone.INFO
                )
            }

            message?.let { text ->
                item { InfoBanner(text = text, tone = BannerTone.SUCCESS) }
            }

            if (studentsCount > 0) {
                item {
                    Card(
                        modifier = Modifier.fillMaxWidth(),
                        colors = CardDefaults.cardColors(containerColor = Color.White),
                        shape = RoundedCornerShape(14.dp)
                    ) {
                        Column(Modifier.padding(16.dp)) {
                            Text(
                                text = "بيانات محفوظة حالياً",
                                style = MaterialTheme.typography.titleMedium,
                                fontWeight = FontWeight.Bold
                            )
                            Spacer(Modifier.height(4.dp))
                            Text(
                                text = "$studentsCount تلميذاً في $committeeCount لجنة. سجل الغياب محفوظ ولا يتأثر باستبدال بيانات التلاميذ.",
                                style = MaterialTheme.typography.bodyMedium,
                                color = MaterialTheme.colorScheme.onSurfaceVariant
                            )
                            Spacer(Modifier.height(10.dp))
                            OutlinedButton(
                                onClick = { confirmClear = true },
                                colors = ButtonDefaults.outlinedButtonColors(contentColor = DangerRed)
                            ) {
                                Text("مسح بيانات التلاميذ")
                            }
                        }
                    }
                }
            }
        }
    }

    outcome?.let { parsed ->
        AlertDialog(
            onDismissRequest = { if (!busy) outcome = null },
            title = { Text("نتيجة قراءة الملف") },
            text = {
                Column {
                    Text(
                        text = "تم العثور على ${parsed.students.size} تلميذاً" +
                            (parsed.sheetNames.takeIf { it.isNotEmpty() }?.let { " في ${it.size} ورقة" } ?: ""),
                        fontWeight = FontWeight.SemiBold
                    )
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = "الصف: " + (if (parsed.gradeUnknown) "غير معروف من الملف" else parsed.grades.joinToString("، ") { gradeLabel(it) }),
                        style = MaterialTheme.typography.bodySmall
                    )
                    if (parsed.gradeUnknown) {
                        Spacer(Modifier.height(8.dp))
                        Text("اختر الصف الدراسي لهذا الملف:", style = MaterialTheme.typography.bodySmall)
                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            for (grade in 1..6) {
                                FilterChip(
                                    selected = chosenGrade == grade,
                                    onClick = { chosenGrade = grade },
                                    label = { Text(grade.toString()) }
                                )
                            }
                        }
                    }
                    if (parsed.warnings.isNotEmpty()) {
                        Spacer(Modifier.height(8.dp))
                        Text(
                            text = parsed.warnings.joinToString("\n"),
                            style = MaterialTheme.typography.bodySmall,
                            color = MaterialTheme.colorScheme.onSurfaceVariant
                        )
                    }
                    Spacer(Modifier.height(8.dp))
                    Text(
                        text = "«استبدال» يحذف بيانات التلاميذ القديمة ويضع هذه مكانها. «إضافة» يضيف الجديد فقط.",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
            },
            confirmButton = {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Button(
                        onClick = { commit(replace = true) },
                        enabled = !busy,
                        colors = ButtonDefaults.buttonColors(containerColor = BrandDark)
                    ) { Text("استبدال") }
                    Spacer(Modifier.width(6.dp))
                    Button(
                        onClick = { commit(replace = false) },
                        enabled = !busy,
                        colors = ButtonDefaults.buttonColors(containerColor = Brand)
                    ) { Text("إضافة") }
                }
            },
            dismissButton = {
                TextButton(onClick = { outcome = null }, enabled = !busy) { Text("إلغاء") }
            }
        )
    }

    if (confirmClear) {
        AlertDialog(
            onDismissRequest = { confirmClear = false },
            title = { Text("مسح بيانات التلاميذ") },
            text = { Text("سيتم حذف قائمة التلاميذ الحالية. سجل الغياب السابق يبقى كما هو. هل تريد المتابعة؟") },
            confirmButton = {
                TextButton(onClick = {
                    confirmClear = false
                    scope.launch {
                        withContext(Dispatchers.IO) { db.clearStudents() }
                        message = "تم مسح بيانات التلاميذ."
                        onDataChanged()
                    }
                }) { Text("مسح", color = DangerRed) }
            },
            dismissButton = { TextButton(onClick = { confirmClear = false }) { Text("إلغاء") } }
        )
    }
}

private fun parseFromUri(context: android.content.Context, uri: Uri): ExcelImport.Outcome {
    val cache = File(context.cacheDir, "import.xlsx")
    val input = context.contentResolver.openInputStream(uri)
        ?: throw IllegalStateException("تعذّر فتح الملف المحدد.")
    input.use { stream -> cache.outputStream().use { out -> stream.copyTo(out) } }
    val outcome = ExcelImport.parseFile(cache)
    cache.delete()
    return outcome
}
