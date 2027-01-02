package eg.kontrol.attendance

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.unit.LayoutDirection
import eg.kontrol.attendance.ui.AppRoot
import eg.kontrol.attendance.ui.AppTheme

/** تطبيق عرض فقط: لقطة JSON صادرة من برنامج الكنترول على الكمبيوتر. */
class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            AppTheme {
                // عربي بالكامل: من اليمين لليسار في كل التابات
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
                    AppRoot(applicationContext)
                }
            }
        }
    }
}
