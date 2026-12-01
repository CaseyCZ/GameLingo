#!/usr/bin/env python3
"""Check the real generated TV source after all pinned build transformations."""
import sys
from pathlib import Path
import re

folder = Path(sys.argv[1]) / "app/src/main/java/cz/titulky/tv"
main = (folder / "MainActivity.kt").read_text(encoding="utf-8")
settings = (folder / "GameLingoTVSettings.kt").read_text(encoding="utf-8")
ui = (folder / "GameLingoTVUi.kt").read_text(encoding="utf-8")

def section(text, start, end):
    return text.split(start, 1)[1].split(end, 1)[0]

boot = section(main, "override fun onCreate(", "override fun onNewIntent(")
resume = section(main, "override fun onResume()", "override fun onPause()")
back = section(main, "override fun onBackPressed()", "// ------------------------------------------------------------------")
return_home = section(main, "private fun zpetNaVyber()", "private fun zastavPrijemANavrat()")
stop = section(main, "private fun zastavPrijemANavrat()", "/** Velká volba")
assert "ukazUvod()" in boot and "hratSTelefonem()" not in boot
assert 'if (obrazovka == "hlavni") ukazHlavni()' in resume
assert "hratSTelefonem()" not in resume
assert '"prijem" -> zpetNaVyber()' in back
assert '"hlavni" -> if (telefon) super.onBackPressed() else zpetNaHlavni()' in back
navigation_back = section(back, "when (obrazovka)", "private fun zpetNaHlavni")
assert "ukonciAplikaci()" not in navigation_back and "PrijemService.zastav(this)" not in navigation_back
exit_prompt = section(back, "private fun zpetNaHlavni()", "private fun ukonciAplikaci()")
assert "ted - predchozi > 3000L" in exit_prompt and "Toast.makeText" in exit_prompt
assert "BUTTON_NEGATIVE" in exit_prompt and "ukonciAplikaci()" in exit_prompt
exit_action = section(back, "private fun ukonciAplikaci()", "finishAndRemoveTask()")
assert "AutoStart.nastavZapnuto(this, false)" in exit_action
assert "OverlayService.blockForAppExit()" in exit_action
assert "OverlayService.allowAfterAppExit()" in boot
for service in ("RemotePlayService", "PrijemService", "OverlayService"):
    assert f"stopService(Intent(this, {service}::class.java))" in exit_action
assert "GameLingoScreenTranslationService.stop(this)" in exit_action
assert "finishAndRemoveTask()" in back
assert "ui.postDelayed(kontrolaNavratuPovoleni, 1000)" in resume
assert "vykreslenePovoleni = if (telefon) null else Settings.canDrawOverlays(this)" in main
assert "vykreslenePovoleni != Settings.canDrawOverlays(this@MainActivity)" in main
assert "if (vykreslenePovoleni == true) potvrdPovoleni()" in main
assert "navodPovoleni?.dismiss()" in main
permission_card = section(main, "val povoleni: View?", "// ---------- jazyk")
assert "!telefon && vykreslenePovoleni == false" in permission_card
assert "GameLingoTVUi.panel(this@MainActivity)" in permission_card
assert "GameLingoTVUi.action(this@MainActivity" in permission_card
assert "pozadejOPovoleni()" in permission_card and "primary = true" in permission_card
assert "} else null" in permission_card
for legacy in ("AnimatorSet", "ObjectAnimator", "#2A0A0D", "#9A1A22", "logoRadek.addView"):
    assert legacy not in permission_card, f"Legacy permission UI: {legacy}"
assert "permissionAction.nextFocusDownId = dlazdiceTel.id" in main
assert "dlazdiceTel.nextFocusUpId = permissionAction.id" in main
assert "dlazdiceTv.nextFocusUpId = permissionAction.id" in main
assert "if (povolitBtn != null) povolitBtn?.requestFocus()" in main
assert "povoleni?.let { obsah.addView(it" in main
# Stop is a real home action, not just an informational dialog.
assert 'GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Zastavit překlad"))' in main
assert "vykreslenyPreklad != stavPrekladuProMenu()" in main
stop_translation = section(main, "private fun nabidniZastaveniPrekladu(", "private fun spustPrimyZdroj(")
assert stop_translation.index("AutoStart.nastavZapnuto(this, false)") < stop_translation.index("stopService(")
for service in ("RemotePlayService", "PrijemService"):
    assert f"stopService(Intent(this, {service}::class.java))" in stop_translation
assert "GameLingoScreenTranslationService.stop(this)" in stop_translation
assert "finishAndRemoveTask" not in stop_translation
source_menu = section(main, "private fun vyberZdrojTelevize()", "private fun stavPrekladuProMenu()")
assert '"Samostatná TV"' in source_menu and "nabidniZastaveniPrekladu(" in source_menu
assert '.setPositiveButton("OK", null)' not in source_menu


assert "ukazHlavni()" in return_home and "PrijemService.zastav" not in return_home
assert "PrijemService.zastav(this)" in stop and "zpetNaVyber()" in stop
assert 'if (!telefon && PrijemService.bezi) { ukazPrijem(); return }' not in main
assert re.search(r'val zastav = GameLingoTVUi\.action\(this, GameLingoLanguages\.ui\(this, "Zpět"\)\)\s*\{\s*zpetNaVyber\(\)', main)
receiver = section(main, "private fun ukazPrijem()", "private val obnova:")
assert 'GameLingoTVUi.header(this, logo, zastav, GameLingoHelp.button(this, "tv"))' in receiver
assert "paticka.addView(zastav)" not in receiver
assert "GameLingoQRDisplay.showManual(this)" in receiver
assert "LinearLayout.LayoutParams(dp(180), dp(180))" in receiver
assert "Gravity.CENTER_HORIZONTAL" in receiver
assert "kodText" not in receiver and "pinAndQr" not in receiver
qr = (folder / "GameLingoQRDisplay.kt").read_text(encoding="utf-8")
manual = section(qr, "fun showManual(", "fun show(activity:")
assert "IPhoneTVPairing.activeCode() != pin" in manual
assert 'pin.chunked(8).joinToString("\\n")' in manual
assert 'label.text = ""' in manual and "handler.removeCallbacks(tick)" in manual
assert 'if (television) "" else pin.chunked(8)' in qr

assert re.search(r'GameLingoLanguages\.ui\(this, "Zastavit příjem"\)\)\s*\{\s*zastavPrijemANavrat\(\)', main)
assert 'val back = GameLingoTVUi.action(a, GameLingoLanguages.ui(a, "Zpět")) { dialog.dismiss() }' in settings
assert 'dialog.setOnDismissListener {' in settings and 'if (!reopeningForScale && !openingDevices && !a.isFinishing && !a.isDestroyed) onUpdate()' in settings
assert 'openingDevices = true; dialog.dismiss(); onDevices()' in settings
assert 'val back=action(a,GameLingoLanguages.ui(a,"Zpět")){dialog.dismiss()}' in ui
assert 'dialog.setOnDismissListener { onClose() }' in ui
phone_receiver = section(main, "private fun hratSTelefonem()", "private fun ukazPrijem()")
assert "GameLingoScreenTranslationService.running || RemotePlayService.aktivni" in phone_receiver
assert "GameLingoScreenTranslationService.stop(this)" not in phone_receiver
assert phone_receiver.index("return") < phone_receiver.index("PrijemService.spust(this)")
print("TV_NAVIGATION_SOURCE_CHECKS passed: startup, resume, remote back, on-screen back, explicit stop, settings dismissal, nested pages")
