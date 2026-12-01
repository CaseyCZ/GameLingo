package cz.caseycz.gamelingo

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.widget.EditText
import org.json.JSONObject
import org.json.JSONArray

/** TV-only profiles. Never store console credentials or pairing secrets. */
object GameLingoTVProfiles {
    private fun store(a: Context) = a.getSharedPreferences("gamelingo_tv_profiles", Context.MODE_PRIVATE)
    private fun all(a: Context): JSONObject? = runCatching {
        val raw = store(a).getString("profiles", null)
        val items = if (raw == null) JSONObject() else JSONObject(raw)
        require(items.keys().asSequence().all { items.optJSONObject(it) != null })
        require(raw == null || raw.length <= 8 * 1024 * 1024)
        items
    }.getOrNull()
    private fun profileError(a: Activity) {
        android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil nelze načíst"),android.widget.Toast.LENGTH_LONG).show()
    }
    private fun writeError(a: Activity) {
        android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Neznámá chyba."),android.widget.Toast.LENGTH_LONG).show()
    }
    private fun busy() = GameLingoLanguages.translationSettingsBusy()
    // Incoming phone configuration belongs to that phone; never save it as a local TV profile.
    private fun receiving() = PrijemService.bezi && PrijemService.telefonPripojen()
    private fun array(r: FloatArray) = JSONArray().apply { r.forEach { put(it.toDouble()) } }
    private fun snapshot(a: Activity): JSONObject {
        if (!busy()) { OblastTitulku.nacti(a); Volby.nacti(a); GameLingoOCRConfig.load(a) }
        val n = Nastaveni(a)
        val style = a.getSharedPreferences("gamelingo_tv_local_style", Context.MODE_PRIVATE)
        return JSONObject().apply {
            put("automatic",GameLingoAutomaticConfig.profile(a))
            put("source", GameLingoLanguages.game(a)); put("target", GameLingoLanguages.target(a))
            put("ocr", GameLingoOCRConfig.mode); put("filter", GameLingoOCRConfig.filterMenuText); put("expand", GameLingoOCRConfig.expandSearch)
            put("filterChoiceControls", GameLingoOCRConfig.filterChoiceControls)
            put("minYellowHeight", GameLingoOCRConfig.minYellowHeight)
            put("yellowOCRMode", GameLingoOCRConfig.yellowOCRMode)
            put("minBlueHeight", GameLingoOCRConfig.minBlueHeight)
            put("ignoredBlueLines", GameLingoOCRConfig.ignoredBlueLines); put("ignoredYellowLines", GameLingoOCRConfig.ignoredYellowLines)
            put("showPreviousDialogue", GameLingoOCRConfig.showPreviousDialogue(a))
            put("previousDialogueCount", GameLingoOCRConfig.previousDialogueCount(a))
            put("hideOnSourceGone", GameLingoOCRConfig.hideOnSourceGone(a))
            put("sourceGoneDelay", GameLingoOCRConfig.sourceGoneDelay(a))
            put("dialogues", n.dialogy); put("hints", n.napovedy); put("cover", n.prekryvat); put("story", n.pribehovy); put("duration", n.casPribehuProcenta)
            put("autoRegion",GameLingoOCRConfig.region(a))
            put("fixedTiming",GameLingoOCRConfig.fixedTiming(a));put("seconds",GameLingoOCRConfig.seconds(a))
            put("skipOld",GameLingoOCRConfig.skipOld(a));put("maxAge",GameLingoOCRConfig.maxAge(a))
            put("manual", OblastTitulku.rucne); put("blue", array(OblastTitulku.oblast))
            put("blueLocked", OblastTitulku.zamceno); put("yellowLocked", Volby.zamceno)
            put("greenLocked", GameLingoDirectTVLayout.locked(a,"Green")); put("orangeLocked", GameLingoDirectTVLayout.locked(a,"Orange"))
            put("yellowEnabled", Volby.zapnuto); put("yellowText", Volby.rezimText); put("yellow", array(Volby.oblast))
            put("orange", array(GameLingoDirectTVLayout.orange(a)))
            val green = GameLingoDirectTVLayout.green(a)
            put("greenEnabled", green != null)
            put("green", array(GameLingoDirectTVLayout.storedGreen(a)))
            put("color", style.getString("color", "white")); put("opacity", style.getInt("opacity", 230))
        }
    }
    private fun validGeometry(p: JSONObject): Boolean = geometry(p) != null
    private data class Geometry(val blue: FloatArray, val yellow: FloatArray, val orange: FloatArray, val greenEnabled: Boolean, val green: FloatArray?)
    private fun geometry(p: JSONObject): Geometry? {
        fun read(key: String, size: Int): FloatArray? {
            val v = p.optJSONArray(key) ?: return null
            if (v.length() != size) return null
            return FloatArray(size) { v.optDouble(it, Double.NaN).toFloat() }.takeIf { r -> r.all { it.isFinite() } }
        }
        fun rect(r: FloatArray) = r.take(4).all { it in 0f..1f } && r[2] > r[0]+0.1f && r[3] > r[1]+0.05f
        val blue = read("blue", 4)?.takeIf(::rect) ?: return null
        val yellow = read("yellow", 4)?.takeIf(::rect) ?: return null
        val orange = read("orange", 5)?.takeIf { rect(it) && it[4] in 0.1f..2f } ?: return null
        val greenEnabled = p.optBoolean("greenEnabled")
        val green = read("green", 4)?.takeIf { it[0] in 0f..1f && it[1] in 0f..1f && it[2] in 0.2f..1f && it[3] in 0.1f..2f }
        if (greenEnabled && green == null) return null
        if (p.has("automatic") && (p.optJSONObject("automatic") == null || !GameLingoAutomaticConfig.validProfile(p.optJSONObject("automatic")))) return null
        return Geometry(blue,yellow,orange,greenEnabled,green)
    }
    private fun restore(a: Activity, p: JSONObject): Boolean {
        if (busy()) return false
        val (blue,yellow,orange,greenEnabled,green) = geometry(p) ?: return false
        if (!GameLingoAutomaticConfig.restore(a,p.optJSONObject("automatic"))) return false
        GameLingoLanguages.restoreProfile(a, p.optString("source"), p.optString("target"))
        val mode = p.optString("ocr")
        if (mode in setOf("classic", "automatic", "street")) GameLingoOCRConfig.setMode(a, mode)
        GameLingoOCRConfig.setFilterMenu(a, p.optBoolean("filter", true))
        GameLingoOCRConfig.setFilterChoiceControls(a, p.optBoolean("filterChoiceControls", false))
        GameLingoOCRConfig.setMinYellowHeight(a, p.optInt("minYellowHeight", 0))
        GameLingoOCRConfig.setYellowOCRMode(a, p.optString("yellowOCRMode", "follow"))
        GameLingoOCRConfig.setMinBlueHeight(a, p.optInt("minBlueHeight", 0))
        GameLingoOCRConfig.setIgnoredLines(a, false, p.optString("ignoredBlueLines", ""))
        GameLingoOCRConfig.setIgnoredLines(a, true, p.optString("ignoredYellowLines", ""))
        GameLingoOCRConfig.setExpandSearch(a, p.optBoolean("expand", false))
        GameLingoOCRConfig.setRegion(a,p.optString("autoRegion","legacy").takeIf { it in GameLingoOCRConfig.regionKeys } ?: "legacy")
        GameLingoOCRConfig.saveTiming(a,p.optBoolean("fixedTiming"),p.optInt("seconds",6),p.optBoolean("skipOld"),p.optInt("maxAge",5))
        GameLingoOCRConfig.setShowPreviousDialogue(a, p.optBoolean("showPreviousDialogue", false))
        GameLingoOCRConfig.setPreviousDialogueCount(a, p.optInt("previousDialogueCount", 1))
        GameLingoOCRConfig.setHideOnSourceGone(a, p.optBoolean("hideOnSourceGone", false))
        GameLingoOCRConfig.setSourceGoneDelay(a, p.optInt("sourceGoneDelay", 0))
        Nastaveni(a).apply { dialogy = p.optBoolean("dialogues", true); napovedy = p.optBoolean("hints", true); prekryvat = p.optBoolean("cover"); pribehovy = p.optBoolean("story"); casPribehuProcenta = p.optInt("duration", casPribehuProcenta).coerceIn(CasovaniPribehu.MIN_PROCENT, CasovaniPribehu.MAX_PROCENT) }
        OblastTitulku.zamceno = p.optBoolean("blueLocked"); Volby.zamceno = p.optBoolean("yellowLocked")
        OblastTitulku.rucne = p.optBoolean("manual"); OblastTitulku.oblast = blue; OblastTitulku.uloz(a)
        Volby.zapnuto = p.optBoolean("yellowEnabled"); Volby.rezimText = p.optBoolean("yellowText"); Volby.oblast = yellow; Volby.uloz(a)
        val editor = a.getSharedPreferences("gamelingo", Context.MODE_PRIVATE).edit().putBoolean("directGreenEnabled", greenEnabled)
        editor.putBoolean("directLockGreen", p.optBoolean("greenLocked")).putBoolean("directLockOrange", p.optBoolean("orangeLocked"))
        orange.forEachIndexed { i, v -> editor.putFloat("directOrange"+i, v) }
        green?.forEachIndexed { i, v -> editor.putFloat("directGreen"+i, v) }
        if (!editor.commit()) return false
        val color = p.optString("color", "white").takeIf { it in setOf("white", "yellow", "cyan", "green", "purple") } ?: "white"
        return a.getSharedPreferences("gamelingo_tv_local_style", Context.MODE_PRIVATE).edit().putString("color", color).putInt("opacity", p.optInt("opacity",230).coerceIn(0,255)).commit()
    }
    /** Same stored TV profiles for console and MediaProjection sessions. */
    fun chooseForStart(a: Activity, onChosen: () -> Unit) {
        if (busy()) return
        val items = all(a) ?: run { profileError(a); return }
        val names = items.keys().asSequence().sorted().toList()
        if (names.isEmpty()) { onChosen(); return }
        val current = store(a).getString("activeProfile", null)
        GameLingoTVUi.select(a, GameLingoLanguages.ui(a, "Vybrat profil"), (listOf(GameLingoLanguages.ui(a, "Aktuální nastavení")) + names).toTypedArray(),
            names.indexOf(current ?: "")+1) { index ->
            if (busy()) return@select
            if (index == 0) onChosen()
            else {
                val name = names.getOrNull(index - 1)
                val profile = name?.let { all(a)?.optJSONObject(it) }
                if (name != null && profile != null && restore(a, profile)) {
                    if (!store(a).edit().putString("activeProfile", name).commit() || !activateGlossary(a, name)) { writeError(a); return@select }
                    onChosen()
                } else android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil nelze načíst"),android.widget.Toast.LENGTH_LONG).show()
            }
        }
    }
    fun saveCurrent(a: Activity, onSaved: () -> Unit = {}) {
        if (receiving()) return
        if (all(a) == null) { profileError(a); return }
        val input = EditText(a).apply {
            hint = GameLingoLanguages.ui(a, "Název hry nebo aplikace"); setSingleLine(true)
            setText(store(a).getString("activeProfile","").orEmpty())
            selectAll()
        }
        fun persist(name: String) {
            if (receiving()) return
            val latest=all(a) ?: run { profileError(a); return }
            if (latest.has(name) && !validGeometry(latest.getJSONObject(name))) { profileError(a); return }
            latest.put(name,snapshot(a))
            // Saving does not apply a profile or switch the active glossary mid-session.
            if (!store(a).edit().putString("profiles",latest.toString()).commit()) { writeError(a); return }
            android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil uložen") + ": " + name,android.widget.Toast.LENGTH_SHORT).show()
            onSaved()
        }
        android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setTitle(GameLingoLanguages.ui(a, "Uložit profil")).setView(input).setNegativeButton(GameLingoLanguages.ui(a, "Zrušit"),null)
            .setPositiveButton(GameLingoLanguages.ui(a, "Uložit")) { _,_ ->
                val entered=input.text.toString().trim()
                val items = all(a) ?: run { profileError(a); return@setPositiveButton }
                val matches=items.keys().asSequence().filter { it.equals(entered, ignoreCase=true) }.toList()
                if(matches.size>1) { profileError(a); return@setPositiveButton }
                val name=matches.firstOrNull() ?: entered
                if (name.isEmpty() || name.length > 64 || name.any { it.isISOControl() }) {
                    android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Zadej název hry (max. 64 znaků)"),android.widget.Toast.LENGTH_SHORT).show()
                } else if (items.has(name)) {
                    android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(a, "Přepsat profil") + " " + name + "?")
                        .setNegativeButton(GameLingoLanguages.ui(a, "Zrušit"),null).setPositiveButton(GameLingoLanguages.ui(a, "Přepsat")){_,_->persist(name)}.show()
                } else persist(name)
            }.show()
    }
    private fun activateGlossary(a: Activity,name: String): Boolean =
        GameLingoGlossaryStore.activate(a,name.takeIf { GameLingoGlossaryStore.read(a,it)!=null })
    private fun editSettings(a: Activity, name: String, openLayout: Boolean = false, onApplied: () -> Unit = {}) {
        if(busy()) return
        val body=android.widget.LinearLayout(a).apply { orientation=android.widget.LinearLayout.VERTICAL }
        body.addView(GameLingoTVUi.title(a,GameLingoLanguages.ui(a, "Uprav aktuální nastavení. Tlačítkem Uložit změny do profilu přepíšeš uložený profil."),20f,true))
        fun add(title: String, run:()->Unit) { body.addView(GameLingoTVUi.action(a,title,onActivate=run)) }
        add(GameLingoLanguages.ui(a, "Jazyky")){GameLingoLanguages.show(a)}
        fun openModeAreas() {
            if (GameLingoAutomaticConfig.enabled(a)) GameLingoAutomaticConfig.showZones(a)
            else GameLingoDirectTVLayout.show(a) {}
        }
        add(GameLingoLanguages.ui(a, "Režim překladu")) {
            GameLingoAutomaticConfig.mode(a, Nastaveni(a), onStandardAreas = { GameLingoDirectTVLayout.show(a) {} },
                onLanguage = { GameLingoLanguages.show(a) }, onChanged = onApplied)
        }
        add("OCR"){GameLingoOCRSettings.show(a, ::openModeAreas)}
        add(GameLingoLanguages.ui(a, "Překlad")){GameLingoSettings.showTranslation(a,Nastaveni(a),::openModeAreas,{GameLingoLanguages.show(a)})}
        add(GameLingoLanguages.ui(a, "Rozložení")){openModeAreas()}
        add(GameLingoLanguages.ui(a, "Vzhled titulků")){GameLingoTVCaptionStyle.show(a)}
        add(GameLingoLanguages.ui(a, "Herní slovník")){GameLingoGlossaryUi.edit(a,name)}
        var page:android.app.Dialog?=null
        add(GameLingoLanguages.ui(a, "Uložit změny do profilu")){
            if(!busy()) {
                val items=all(a) ?: run { profileError(a); return@add }
                if (!validGeometry(items.optJSONObject(name) ?: run { profileError(a); return@add })) { profileError(a); return@add }
                items.put(name,snapshot(a))
                if (!store(a).edit().putString("profiles",items.toString()).putString("activeProfile",name).commit()) { writeError(a); return@add }
                android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil uložen") + ": " + name,android.widget.Toast.LENGTH_SHORT).show()
                page?.dismiss()
            }
        }
        page=GameLingoTVUi.page(a,GameLingoLanguages.ui(a, "Upravit profil") + " · " + name,body,helpTopic="profiles",
            onClose = { if (!a.isFinishing && !a.isDestroyed) { onApplied(); show(a, onApplied) } })
        if(openLayout) openModeAreas()
    }
    fun show(a: Activity, onApplied: () -> Unit = {}) {
        if (receiving()) { android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(a, "Nejdřív zastav překlad a příjem.")).setPositiveButton("OK", null).show(); return }
        val items = all(a) ?: run { profileError(a); return }
        val names = items.keys().asSequence().sorted().toList()
        val body=android.widget.LinearLayout(a).apply{orientation=android.widget.LinearLayout.VERTICAL}
        var page:android.app.Dialog?=null
        body.addView(GameLingoTVUi.action(a,GameLingoLanguages.ui(a, "Uložit aktuální nastavení"),primary=true){saveCurrent(a){page?.dismiss();show(a, onApplied)}})
        if(names.isEmpty())body.addView(GameLingoTVUi.title(a,GameLingoLanguages.ui(a, "Zatím žádné profily"),20f,true))
        else body.addView(GameLingoTVUi.action(a,GameLingoLanguages.ui(a, "Nepoužívat herní slovník")){
            if(!busy()){GameLingoGlossaryStore.activate(a,null);page?.dismiss();show(a, onApplied)}
        })
        names.forEach { name ->
            val selected=store(a).getString("activeProfile",null)==name
            val row=GameLingoVisualKit.detailRow(a,"gamecontroller",name,
                if(selected)GameLingoLanguages.ui(a, "Aktivní profil") else GameLingoLanguages.ui(a, "Uložený profil")) {
                GameLingoTVUi.select(a,name,arrayOf(GameLingoLanguages.ui(a, "Použít"),GameLingoLanguages.ui(a, "Upravit rozložení"),GameLingoLanguages.ui(a, "Smazat"),GameLingoLanguages.ui(a, "Upravit další nastavení"),GameLingoLanguages.ui(a, "Herní slovník"))) { action ->
                    when(action) {
                        0,1 -> {
                            val saved = all(a)?.optJSONObject(name)
                            if(saved != null && restore(a,saved)) {
                                if (!store(a).edit().putString("activeProfile",name).commit() || !activateGlossary(a,name)) { writeError(a); return@select }
                                page?.dismiss()
                                onApplied()
                                if(action==1) editSettings(a,name,openLayout=true,onApplied=onApplied)
                                else {android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil načten"),android.widget.Toast.LENGTH_SHORT).show();show(a, onApplied)}
                            } else android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil nelze načíst"),android.widget.Toast.LENGTH_SHORT).show()
                        }
                        3 -> {
                            val saved = all(a)?.optJSONObject(name)
                            if(saved != null && restore(a,saved)) {
                                if (!store(a).edit().putString("activeProfile",name).commit() || !activateGlossary(a,name)) { writeError(a); return@select }
                                page?.dismiss()
                                onApplied()
                                editSettings(a,name,onApplied=onApplied)
                            } else android.widget.Toast.makeText(a,GameLingoLanguages.ui(a, "Profil nelze načíst"),android.widget.Toast.LENGTH_SHORT).show()
                        }
                        4 -> if (!busy()) GameLingoGlossaryUi.edit(a,name){page?.dismiss();show(a, onApplied)}
                        2 -> android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(a, "Smazat profil") + " " + name + "?").setNegativeButton(GameLingoLanguages.ui(a, "Zrušit"),null)
                            .setPositiveButton(GameLingoLanguages.ui(a, "Smazat")){_,_->
                                if(!busy()) {
                                    val latest=all(a) ?: run { profileError(a); return@setPositiveButton }; latest.remove(name)
                                    val e=store(a).edit().putString("profiles",latest.toString())
                                    if(store(a).getString("activeProfile",null)==name)e.remove("activeProfile")
                                    if (!e.commit()) { writeError(a); return@setPositiveButton }
                                    GameLingoGlossaryStore.remove(a,name)
                                    page?.dismiss()
                                    show(a, onApplied)
                                }
                            }.show()
                    }
                }
            }
            body.addView(row,android.widget.LinearLayout.LayoutParams(-1,-2).apply{topMargin=GameLingoTVUi.dp(a,10)})
        }
        page=GameLingoTVUi.page(a,GameLingoLanguages.ui(a, "Profily her a aplikací"),body,helpTopic="profiles")
    }
}
