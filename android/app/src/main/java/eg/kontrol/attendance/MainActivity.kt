package eg.kontrol.attendance

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.platform.LocalLayoutDirection
import androidx.compose.ui.unit.LayoutDirection
import eg.kontrol.attendance.data.Db
import eg.kontrol.attendance.ui.AppRoot
import eg.kontrol.attendance.ui.AppTheme

class MainActivity : ComponentActivity() {

    private lateinit var db: Db

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        db = Db(applicationContext)
        setContent {
            AppTheme {
                // التطبيق عربي بالكامل: الاتجاه من اليمين لليسار في كل الشاشات
                CompositionLocalProvider(LocalLayoutDirection provides LayoutDirection.Rtl) {
                    AppRoot(db)
                }
            }
        }
    }

    override fun onDestroy() {
        super.onDestroy()
        if (isFinishing && this::db.isInitialized) db.close()
    }
}
