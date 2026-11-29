package cz.caseycz.gamelingo

import android.app.Activity
import android.app.AlertDialog

internal object GameLingoSettingsPlatform {
    val fullscreenTheme = R.style.GameLingoTVFullscreen

    fun alert(activity: Activity) = AlertDialog.Builder(activity, R.style.GameLingoTVAlert)

    @Suppress("UNUSED_PARAMETER")
    fun showProfiles(activity: Activity, settings: Nastaveni, onRefresh: () -> Unit) =
        GameLingoTVProfiles.show(activity, onRefresh)

    fun showSubtitleAppearance(activity: Activity) = GameLingoTVCaptionStyle.show(activity)

    fun showDiagnostics(activity: Activity) = GameLingoScreenTranslationService.diagnostics(activity)
}
