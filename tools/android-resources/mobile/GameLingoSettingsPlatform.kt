package cz.caseycz.gamelingo

import android.app.Activity
import android.app.AlertDialog

internal object GameLingoSettingsPlatform {
    val fullscreenTheme = android.R.style.Theme_Material_NoActionBar_Fullscreen

    fun alert(activity: Activity) = AlertDialog.Builder(activity)

    fun showProfiles(activity: Activity, settings: Nastaveni, onRefresh: () -> Unit) =
        GameLingoProfiles.show(activity, settings, onRefresh)

    fun showSubtitleAppearance(activity: Activity) = GameLingoSubtitleAppearance.show(activity)

    fun showDiagnostics(activity: Activity) = GameLingoDiagnostics.show(activity)
}
