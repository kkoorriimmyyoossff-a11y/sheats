package eg.kontrol.attendance

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.mutableStateOf
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.unit.LayoutDirection
import eg.kontrol.attendance.ui.AppRoot
import eg.kontrol.attendance.ui.AppTheme

/** MYcontrol: يفتح نسخة المدرسة من داخل التطبيق أو مباشرة من مدير الملفات/واتساب. */
class MainActivity : ComponentActivity() {

    private val incoming = mutableStateOf<Uri?>(null)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        incoming.value = intent?.data
        setContent {
            AppTheme {
                // عربي بالكامل: من اليمين لليسار في كل الشاشات
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
                    AppRoot(applicationContext, incoming.value) { incoming.value = null }
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        incoming.value = intent.data
    }
}
