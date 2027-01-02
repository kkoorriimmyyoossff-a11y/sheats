package eg.kontrol.attendance.ui

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color

val BrandDark = Color(0xFF0F4C5C)
val Brand = Color(0xFF157A8A)
val BrandLight = Color(0xFFDCEEF2)
val AppBackground = Color(0xFFF5F7F8)
val DangerRed = Color(0xFFB3261E)
val DangerLight = Color(0xFFFBE3E1)
val SuccessGreen = Color(0xFF2E7D32)
val SuccessLight = Color(0xFFE3F3E4)
val MutedInk = Color(0xFF44525B)

private val colors = lightColorScheme(
    primary = BrandDark,
    onPrimary = Color.White,
    primaryContainer = BrandLight,
    onPrimaryContainer = Color(0xFF07282F),
    secondary = Brand,
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFE3F3F6),
    onSecondaryContainer = Color(0xFF0B3A44),
    background = AppBackground,
    onBackground = Color(0xFF14202B),
    surface = Color.White,
    onSurface = Color(0xFF14202B),
    surfaceVariant = Color(0xFFEDF2F4),
    onSurfaceVariant = MutedInk,
    error = DangerRed,
    onError = Color.White,
    errorContainer = DangerLight,
    onErrorContainer = Color(0xFF410E0B),
    outline = Color(0xFF9AA7AE)
)

@Composable
fun AppTheme(content: @Composable () -> Unit) {
    MaterialTheme(colorScheme = colors, content = content)
}
