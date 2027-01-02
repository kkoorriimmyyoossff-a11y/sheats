package eg.kontrol.attendance.ui

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp

/** يعزل الرقم في اتجاه يسار-يمين حتى لا يتبادل مكانه مع النص العربي. */
fun number(value: Any): String = "\u200E$value"

@Composable
fun SectionCard(title: String, subtitle: String? = null, content: @Composable () -> Unit) {
    Card(
        modifier = Modifier.fillMaxWidth().padding(vertical = 5.dp),
        shape = RoundedCornerShape(14.dp),
        colors = CardDefaults.cardColors(containerColor = Color.White),
        elevation = CardDefaults.cardElevation(defaultElevation = 1.dp)
    ) {
        Column(Modifier.padding(14.dp)) {
            Text(title, style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, color = BrandDark)
            if (!subtitle.isNullOrBlank()) Text(subtitle, style = MaterialTheme.typography.bodySmall, color = MutedInk)
            Spacer(Modifier.height(6.dp))
            content()
        }
    }
}

/** رقم صغير بجانب شرح واضح، بدل أرقام كبيرة بلا معنى. */
@Composable
fun LabeledNumber(label: String, value: String, note: String? = null) {
    Column(Modifier.fillMaxWidth().padding(vertical = 5.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(label, style = MaterialTheme.typography.bodyMedium, color = MutedInk, modifier = Modifier.weight(1f))
            Text(number(value), style = MaterialTheme.typography.titleMedium, fontWeight = FontWeight.Bold, color = BrandDark)
        }
        if (!note.isNullOrBlank()) Text(note, style = MaterialTheme.typography.labelSmall, color = MutedInk)
    }
}

@Composable
fun ProgressBar(fraction: Float) {
    Box(
        Modifier.fillMaxWidth().height(8.dp)
            .background(Color(0xFFE6EBEE), RoundedCornerShape(5.dp))
    ) {
        Box(
            Modifier.fillMaxWidth(fraction.coerceIn(0f, 1f)).height(8.dp)
                .background(if (fraction >= 1f) SuccessGreen else Brand, RoundedCornerShape(5.dp))
        )
    }
}

/** كتلة تقدّم بأرقام موسومة وشرح، بلا صيغة «س / ص» التي تختلط في العربي. */
@Composable
fun ProgressBlock(title: String, done: Int, expected: Int, note: String? = null) {
    val percent = if (expected == 0) 100 else done * 100 / expected
    Column(Modifier.fillMaxWidth().padding(vertical = 6.dp)) {
        Text(title, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.Bold)
        if (!note.isNullOrBlank()) Text(note, style = MaterialTheme.typography.labelSmall, color = MutedInk)
        Spacer(Modifier.height(4.dp))
        LabeledNumber("خانات مرصودة", done.toString())
        LabeledNumber("إجمالي الخانات المتوقعة", expected.toString())
        LabeledNumber("المتبقي", ((expected - done).coerceAtLeast(0)).toString())
        LabeledNumber("نسبة الاستكمال", "$percent٪")
        Spacer(Modifier.height(6.dp))
        ProgressBar(if (expected == 0) 1f else done.toFloat() / expected)
    }
}

/** قائمة منسدلة/قابلة للطي: العنوان ظاهر والمحتوى لا يظهر إلا عند الفتح. */
@Composable
fun ExpandableSection(
    title: String,
    subtitle: String? = null,
    startExpanded: Boolean = false,
    content: @Composable () -> Unit
) {
    var expanded by remember { mutableStateOf(startExpanded) }
    Card(
        modifier = Modifier.fillMaxWidth().padding(vertical = 4.dp),
        shape = RoundedCornerShape(12.dp),
        colors = CardDefaults.cardColors(containerColor = Color.White)
    ) {
        Row(
            Modifier.fillMaxWidth().clickable { expanded = !expanded }.padding(12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Column(Modifier.weight(1f)) {
                Text(title, style = MaterialTheme.typography.bodyLarge, fontWeight = FontWeight.Bold, color = BrandDark)
                if (!subtitle.isNullOrBlank()) Text(subtitle, style = MaterialTheme.typography.labelSmall, color = MutedInk)
            }
            Text(if (expanded) "▲" else "▼", color = Brand)
        }
        if (expanded) {
            Box(Modifier.padding(horizontal = 12.dp, vertical = 4.dp)) { content() }
            Spacer(Modifier.height(8.dp))
        }
    }
}

/** اختيار من قائمة منسدلة حقيقية (الصفوف / اللجان / الفترات / المواد). */
@Composable
fun DropdownSelector(
    label: String,
    items: List<String>,
    selected: Int,
    onSelect: (Int) -> Unit
) {
    var expanded by remember { mutableStateOf(false) }
    Box(Modifier.padding(vertical = 4.dp)) {
        OutlinedButton(
            onClick = { expanded = true },
            colors = ButtonDefaults.outlinedButtonColors(containerColor = Color.White, contentColor = BrandDark)
        ) {
            Text("$label: ${items.getOrNull(selected) ?: "—"}", style = MaterialTheme.typography.bodyMedium)
            Spacer(Modifier.width(6.dp))
            Text("▼", style = MaterialTheme.typography.labelSmall)
        }
        DropdownMenu(expanded = expanded, onDismissRequest = { expanded = false }) {
            items.forEachIndexed { index, name ->
                DropdownMenuItem(
                    text = { Text(name, fontWeight = if (index == selected) FontWeight.Bold else FontWeight.Normal) },
                    onClick = { onSelect(index); expanded = false }
                )
            }
        }
    }
}

@Composable
fun InfoBanner(text: String, tone: Color = BrandLight, ink: Color = Color(0xFF0B3A44)) {
    Row(
        Modifier.fillMaxWidth().padding(vertical = 5.dp)
            .background(tone, RoundedCornerShape(12.dp))
            .padding(horizontal = 12.dp, vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically
    ) { Text(text, style = MaterialTheme.typography.bodyMedium, color = ink) }
}

@Composable
fun KeyValue(label: String, value: String) {
    Row(Modifier.fillMaxWidth().padding(vertical = 3.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(label, style = MaterialTheme.typography.bodyMedium, color = MutedInk, modifier = Modifier.weight(1f))
        Text(value, style = MaterialTheme.typography.bodyMedium, fontWeight = FontWeight.SemiBold)
    }
}

@Composable
fun NumberBadge(text: String, color: Color = BrandDark) {
    Box(Modifier.background(color, RoundedCornerShape(8.dp)).padding(horizontal = 8.dp, vertical = 4.dp)) {
        Text(number(text), color = Color.White, style = MaterialTheme.typography.labelLarge, fontWeight = FontWeight.Bold)
    }
}

@Composable
fun EmptyHint(text: String) {
    Column(Modifier.fillMaxWidth().padding(24.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Text(text, style = MaterialTheme.typography.bodyMedium, color = MutedInk)
    }
}

/** شريط اختيار قصير للفترات فقط (بقية الاختيارات قوائم منسدلة). */
@Composable
fun ChoiceRow(labels: List<String>, selected: Int, onSelect: (Int) -> Unit) {
    Row(
        Modifier.fillMaxWidth().horizontalScroll(rememberScrollState()).padding(vertical = 6.dp),
        horizontalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        labels.forEachIndexed { index, label ->
            val active = index == selected
            OutlinedButton(
                onClick = { onSelect(index) },
                colors = ButtonDefaults.outlinedButtonColors(
                    containerColor = if (active) BrandDark else Color.White,
                    contentColor = if (active) Color.White else BrandDark
                ),
                shape = RoundedCornerShape(10.dp)
            ) { Text(label, style = MaterialTheme.typography.labelLarge, fontWeight = if (active) FontWeight.Bold else FontWeight.Normal) }
        }
    }
}
