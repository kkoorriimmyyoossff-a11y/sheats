package eg.kontrol.attendance.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.DateRange
import androidx.compose.material.icons.filled.List
import androidx.compose.material.icons.filled.Person
import androidx.compose.material.icons.filled.Search
import androidx.compose.material.icons.filled.Share
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import eg.kontrol.attendance.core.Dates
import eg.kontrol.attendance.data.Db
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

private data class HomeStats(
    val students: Int = 0,
    val committees: Int = 0,
    val absentToday: Int = 0,
    val dayOpened: Boolean = false
)

@Composable
fun HomeScreen(db: Db, version: Int, onNavigate: (AppScreen) -> Unit) {
    val today = remember { Dates.todayKey() }
    val stats by produceState(initialValue = HomeStats(), today, version) {
        value = withContext(Dispatchers.IO) {
            val day = db.dayOf(today)
            HomeStats(
                students = db.studentCount(),
                committees = db.committeeSummary().count { it.first > 0 },
                absentToday = day?.let { db.absenceCount(it.id) } ?: 0,
                dayOpened = day != null
            )
        }
    }

    ScreenScaffold(
        title = "غياب الكنترول",
        subtitle = Dates.full(today)
    ) { padding ->
        Column(
            modifier = Modifier
                .fillMaxSize()
                .padding(padding)
                .verticalScroll(rememberScrollState())
                .padding(16.dp)
        ) {
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                SummaryTile("التلاميذ", stats.students.toString(), Modifier.weight(1f))
                SummaryTile("اللجان", stats.committees.toString(), Modifier.weight(1f))
                SummaryTile(
                    title = "غائبون النهاردة",
                    value = stats.absentToday.toString(),
                    modifier = Modifier.weight(1f),
                    tint = if (stats.absentToday > 0) DangerRed else SuccessGreen
                )
            }

            Spacer(Modifier.height(16.dp))

            if (stats.students == 0) {
                InfoBanner(
                    text = "لا توجد بيانات بعد. ابدأ باستيراد ملف Excel الصادر من برنامج الكنترول.",
                    tone = BannerTone.WARNING
                )
                Spacer(Modifier.height(12.dp))
            }

            Card(
                modifier = Modifier.fillMaxWidth(),
                colors = CardDefaults.cardColors(containerColor = BrandDark),
                shape = RoundedCornerShape(18.dp)
            ) {
                Column(
                    Modifier
                        .fillMaxWidth()
                        .padding(16.dp)
                ) {
                    Text(
                        text = "غياب النهاردة",
                        style = MaterialTheme.typography.titleLarge,
                        color = Color.White,
                        fontWeight = FontWeight.Bold
                    )
                    Spacer(Modifier.height(4.dp))
                    Text(
                        text = if (stats.dayOpened) {
                            "${Dates.full(today)} — مسجّل ${stats.absentToday} غائب"
                        } else {
                            "لم يُفتح يوم جديد للنهاردة بعد"
                        },
                        style = MaterialTheme.typography.bodyMedium,
                        color = Color(0xFFCDE7EC)
                    )
                    Spacer(Modifier.height(12.dp))
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Button(
                            onClick = { onNavigate(AppScreen.Absence(today)) },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = Color.White,
                                contentColor = BrandDark
                            )
                        ) {
                            Text(if (stats.dayOpened) "متابعة الغياب" else "فتح يوم جديد", fontWeight = FontWeight.Bold)
                        }
                        OutlinedButton(
                            onClick = { onNavigate(AppScreen.Stats) },
                            colors = ButtonDefaults.outlinedButtonColors(contentColor = Color.White)
                        ) {
                            Text("الإحصائية")
                        }
                    }
                }
            }

            Spacer(Modifier.height(18.dp))
            Text("الأدوات", style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold)
            Spacer(Modifier.height(8.dp))

            MenuCard(
                title = "اللجان والتلاميذ",
                description = "كل لجنة بالطلاب بتوعها وأرقام جلوسهم",
                icon = Icons.Filled.List,
                onClick = { onNavigate(AppScreen.Committees) }
            )
            MenuCard(
                title = "البحث عن طالب",
                description = "اكتب الاسم أو رقم الجلوس وتعرف اللجنة والرقم",
                icon = Icons.Filled.Search,
                onClick = { onNavigate(AppScreen.Search) }
            )
            MenuCard(
                title = "سجل الغياب",
                description = "كل الأيام المسجّلة والرجوع لأي يوم",
                icon = Icons.Filled.DateRange,
                onClick = { onNavigate(AppScreen.Log) }
            )
            MenuCard(
                title = "إحصائية الغياب",
                description = "إجمالي الغياب أو يوم معيّن مع الملاحظين",
                icon = Icons.Filled.Share,
                onClick = { onNavigate(AppScreen.Stats) }
            )
            MenuCard(
                title = "استيراد ملف Excel",
                description = "ملف التصدير من برنامج الكنترول: الاسم، اللجنة، رقم الجلوس",
                icon = Icons.Filled.Person,
                onClick = { onNavigate(AppScreen.Import) }
            )

            Spacer(Modifier.height(20.dp))
            Text(
                text = "التاريخ والوقت يُؤخذان من ساعة الموبايل تلقائياً عند تسجيل الغياب.",
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
            Spacer(Modifier.height(6.dp))
            Text(
                text = "برمجة: محمود يوسف 01094083747",
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
            Spacer(Modifier.height(12.dp))
        }
    }
}

@Composable
private fun SummaryTile(title: String, value: String, modifier: Modifier = Modifier, tint: Color = BrandDark) {
    Card(
        modifier = modifier,
        colors = CardDefaults.cardColors(containerColor = Color.White),
        shape = RoundedCornerShape(14.dp)
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .padding(vertical = 12.dp, horizontal = 8.dp),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            Text(text = value, style = MaterialTheme.typography.headlineSmall, color = tint, fontWeight = FontWeight.Bold)
            Spacer(Modifier.height(2.dp))
            Text(
                text = title,
                style = MaterialTheme.typography.labelMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                maxLines = 1
            )
        }
    }
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun MenuCard(
    title: String,
    description: String,
    icon: ImageVector,
    onClick: () -> Unit
) {
    Card(
        modifier = Modifier
            .fillMaxWidth()
            .padding(vertical = 5.dp),
        colors = CardDefaults.cardColors(containerColor = Color.White),
        shape = RoundedCornerShape(14.dp),
        onClick = onClick
    ) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(14.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Icon(
                imageVector = icon,
                contentDescription = null,
                tint = Brand,
                modifier = Modifier.size(26.dp)
            )
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(text = title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.SemiBold)
                Text(
                    text = description,
                    style = MaterialTheme.typography.bodySmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
        }
    }
}
