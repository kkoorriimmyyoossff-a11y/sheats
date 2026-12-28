package eg.kontrol.attendance.ui

import androidx.activity.compose.BackHandler
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import eg.kontrol.attendance.data.Db

sealed interface AppScreen {
    data object Home : AppScreen
    data object Committees : AppScreen
    data object Search : AppScreen
    data class Absence(val date: String) : AppScreen
    data class Observers(val date: String) : AppScreen
    data object Log : AppScreen
    data object Stats : AppScreen
    data object Import : AppScreen
}

@Composable
fun AppRoot(db: Db) {
    // رقم يُزاد بعد أي تعديل (استيراد مثلاً) فتُحدَّث الشاشات التي تعتمد على البيانات
    var dataVersion by remember { mutableStateOf(0) }
    val stack = remember { mutableStateListOf<AppScreen>(AppScreen.Home) }
    val onDataChanged: () -> Unit = { dataVersion += 1 }

    fun navigate(target: AppScreen) {
        stack.add(target)
    }

    fun goBack() {
        if (stack.size > 1) stack.removeAt(stack.lastIndex)
    }

    BackHandler(enabled = stack.size > 1) { goBack() }

    when (val current = stack.last()) {
        AppScreen.Home -> HomeScreen(
            db = db,
            version = dataVersion,
            onNavigate = { navigate(it) }
        )
        AppScreen.Committees -> CommitteesScreen(
            db = db,
            version = dataVersion,
            onBack = { goBack() }
        )
        AppScreen.Search -> SearchScreen(
            db = db,
            version = dataVersion,
            onBack = { goBack() }
        )
        AppScreen.Log -> LogScreen(
            db = db,
            version = dataVersion,
            onBack = { goBack() },
            onOpenDay = { date -> navigate(AppScreen.Absence(date)) },
            onDataChanged = onDataChanged
        )
        AppScreen.Stats -> StatsScreen(
            db = db,
            version = dataVersion,
            onBack = { goBack() },
            onOpenDay = { date -> navigate(AppScreen.Absence(date)) }
        )
        AppScreen.Import -> ImportScreen(
            db = db,
            version = dataVersion,
            onBack = { goBack() },
            onDataChanged = onDataChanged
        )
        is AppScreen.Absence -> AbsenceScreen(
            db = db,
            date = current.date,
            version = dataVersion,
            onBack = { goBack() },
            onDataChanged = onDataChanged,
            onOpenLog = { navigate(AppScreen.Log) },
            onOpenStats = { navigate(AppScreen.Stats) },
            onOpenObservers = { date -> navigate(AppScreen.Observers(date)) }
        )
        is AppScreen.Observers -> ObserversScreen(
            db = db,
            date = current.date,
            onBack = {
                onDataChanged()
                goBack()
            },
            onDataChanged = onDataChanged
        )
    }
}
