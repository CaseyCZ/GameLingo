package cz.caseycz.gamelingo

import android.app.Activity
import android.app.AlertDialog
import android.content.Context
import android.content.DialogInterface
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import org.json.JSONArray
import org.json.JSONObject

/**
 * Real, device-local game profiles for GameLingo Android.
 * Saves/restores subtitle/choice rectangles and selected translation settings.
 * No accounts, passwords, PSN or Xbox credentials are stored in game profiles.
 */
object GameLingoProfiles {
    private val navy = Color.parseColor("#070B19")
    private val card = Color.parseColor("#111A33")
    private val cyan = Color.parseColor("#02D6FF")
    private val muted = Color.parseColor("#92A4C7")

    private fun prefs(c: Context) =
        c.getSharedPreferences("gamelingo_game_profiles", Context.MODE_PRIVATE)

    // Do not replace malformed entries, including unexpected SharedPreferences types.
    private fun readable(raw: Any?): JSONObject? = runCatching {
        require(raw is String && raw.length in 2..524288)
        JSONObject(raw).also { data ->
            require(data.length() > 0)
            for (key in listOf("volbyOblast", "dialogOblast")) {
                if (data.has(key)) {
                    val a = data.getJSONArray(key)
                    require(a.length() == 4)
                    val r = FloatArray(4) { a.optDouble(it, Double.NaN).toFloat() }
                    require(r.all { it.isFinite() && it in 0f..1f } && r[2] >= r[0]+0.10f && r[3] >= r[1]+0.05f)
                }
            }
            if (data.has("orangeOutput")) {
                val a = data.getJSONArray("orangeOutput")
                require(a.length() == 5 && GameLingoOrangeOutput.valid(FloatArray(5) { a.optDouble(it, Double.NaN).toFloat() }))
            }
            if (data.has("automatic")) require(data.optJSONObject("automatic") != null && GameLingoAutomaticConfig.validProfile(data.optJSONObject("automatic")))
        }
    }.getOrNull()
    private fun profileError(a: Activity) {
        android.widget.Toast.makeText(a, GameLingoLanguages.ui(a, "Profil nelze načíst"), android.widget.Toast.LENGTH_LONG).show()
    }

    private fun box(fill: Int = card, outline: Int? = null, radius: Float = 18f) =
        GradientDrawable().apply {
            setColor(fill)
            cornerRadius = radius
            if (outline != null) setStroke(2, outline)
        }

    private fun text(c: Context, label: String, size: Float = 16f,
                     color: Int = Color.WHITE, bold: Boolean = false): TextView =
        TextView(c).apply {
            gravity = android.view.Gravity.CENTER
            this.text = label
            textSize = GameLingoVisualKit.sp(c, size)
            setTextColor(color)
            if (bold) setTypeface(null, Typeface.BOLD)
            setPadding(GameLingoVisualKit.dp(c,14), GameLingoVisualKit.dp(c,10), GameLingoVisualKit.dp(c,14), GameLingoVisualKit.dp(c,10))
        }

    private fun button(c: Context, label: String, action: () -> Unit): TextView =
        text(c, label, 15f, Color.WHITE, true).apply {
            gravity = Gravity.CENTER
            background = GameLingoVisualKit.card(c, selected = true)
            setOnClickListener { action() }
            isClickable = true
            isFocusable = true
            minHeight = GameLingoVisualKit.dp(c,50)
        }

    private fun array(values: FloatArray) = JSONArray().apply {
        values.forEach { put(it.toDouble()) }
    }

    private fun readArray(o: JSONObject, key: String, fallback: FloatArray): FloatArray {
        val a = o.optJSONArray(key) ?: return fallback
        if (a.length() != 4) return fallback
        val r = FloatArray(4) { index -> a.optDouble(index, Double.NaN).toFloat() }
        if (r.any { !it.isFinite() || it < 0f || it > 1f } ||
            r[2] < r[0] + 0.10f || r[3] < r[1] + 0.05f) return fallback
        return r
    }

    // The dashboard may have a saved receiver while no live receiver is active.
    // Resolve its preferences without connecting or changing TvProfily.aktivniId.
    private fun layoutPrefs(c: Context): android.content.SharedPreferences {
        val store = TvProfily(c)
        val id = if (store.pouzeTelefon) null else store.posledniId
        return if (id != null && store.najdi(id) != null) store.nastaveni(id)
            else c.getSharedPreferences("gamelingo", Context.MODE_PRIVATE)
    }

    private fun rect(p: android.content.SharedPreferences, prefix: String, fallback: FloatArray): FloatArray =
        FloatArray(4) { i -> p.getFloat(prefix + listOf("L", "T", "R", "B")[i], fallback[i]) }

    private fun snapshot(c: Context, settings: Nastaveni) = JSONObject().apply {
        put("automatic",GameLingoAutomaticConfig.profile(c))
        put("dialogy", settings.dialogy)
        put("showPreviousDialogue", GameLingoOCRConfig.showPreviousDialogue(c))
        put("previousDialogueCount", GameLingoOCRConfig.previousDialogueCount(c))
        put("hideOnSourceGone", GameLingoOCRConfig.hideOnSourceGone(c))
        put("sourceGoneDelay", GameLingoOCRConfig.sourceGoneDelay(c))
        put("autoRegion", GameLingoOCRConfig.region(c))
        put("fixedTiming", GameLingoOCRConfig.fixedTiming(c))
        put("seconds", GameLingoOCRConfig.seconds(c))
        put("skipOld", GameLingoOCRConfig.skipOld(c))
        put("maxAge", GameLingoOCRConfig.maxAge(c))
        put("pribehovy", settings.pribehovy)
        put("cas", settings.casPribehuProcenta)
        put("prekryvat", settings.prekryvat)
        put("napovedy", settings.napovedy)
        put("phoneTextSize", c.getSharedPreferences("gamelingo", Context.MODE_PRIVATE).getInt("telefonPismo", 1))
        put("gameLanguage", GameLingoLanguages.game(c))
        put("targetLanguage", GameLingoLanguages.target(c))
        if (!GameLingoLanguages.translationSettingsBusy()) GameLingoOCRConfig.load(c)
        put("ocrMode", GameLingoOCRConfig.mode)
        put("ocrFilter", GameLingoOCRConfig.filterMenuText)
        put("filterChoiceControls", GameLingoOCRConfig.filterChoiceControls)
        put("minYellowHeight", GameLingoOCRConfig.minYellowHeight)
        put("yellowOCRMode", GameLingoOCRConfig.yellowOCRMode)
        put("minBlueHeight", GameLingoOCRConfig.minBlueHeight)
        put("ignoredBlueLines", GameLingoOCRConfig.ignoredBlueLines); put("ignoredYellowLines", GameLingoOCRConfig.ignoredYellowLines)
        put("ocrExpand", GameLingoOCRConfig.expandSearch)
        put("phoneScale", GameLingoPhoneSubtitleStyle.scale(c).toDouble())
        put("phoneColor", GameLingoPhoneSubtitleStyle.color(c))
        put("phoneBackground", GameLingoPhoneSubtitleStyle.background(c))
        put("tvColor", GameLingoTVPairing.captionColor(c))
        put("tvBackground", GameLingoTVPairing.captionBackground(c))
        val p = layoutPrefs(c)
        put("volbyZap", p.getBoolean("volbyZap", false))
        put("volbyText", p.getBoolean("volbyRezimText", false))
        put("volbyZamek", p.getBoolean("volbyZamek", false))
        put("volbyOblast", array(rect(p, "volby", Volby.VYCHOZI)))
        put("dialogRucne", p.getBoolean("titRucne", false))
        put("dialogZamek", p.getBoolean("titZamek", false))
        put("dialogOblast", array(rect(p, "tit", OblastTitulku.VYCHOZI)))
        put("tvX", p.getFloat("tvX", 0.5f).toDouble())
        put("tvY", p.getFloat("tvY", 0.9f).toDouble())
        put("tvSirka", p.getFloat("tvSirka", 0.75f).toDouble())
        put("tvPismo", p.getFloat("tvPismo", 1f).toDouble())
        put("greenLocked", p.getBoolean("rozvrhZamek", false))
        put("yellowPreview", p.getBoolean("volbyUkazat", false))
        put("orangeOutput", array(GameLingoOrangeOutput.readFrom(p)))
        put("orangeLocked", GameLingoOrangeOutput.lockedFrom(p))
    }

    private fun restore(c: Context, settings: Nastaveni, data: JSONObject): Boolean {
        if (!GameLingoAutomaticConfig.restore(c,data.optJSONObject("automatic"))) return false
        settings.dialogy = data.optBoolean("dialogy", settings.dialogy)
        GameLingoOCRConfig.setShowPreviousDialogue(c, data.optBoolean("showPreviousDialogue", false))
        GameLingoOCRConfig.setPreviousDialogueCount(c, data.optInt("previousDialogueCount", 1))
        GameLingoOCRConfig.setHideOnSourceGone(c, data.optBoolean("hideOnSourceGone", false))
        GameLingoOCRConfig.setSourceGoneDelay(c, data.optInt("sourceGoneDelay", 0))
        val autoRegion = data.optString("autoRegion", "")
        if (autoRegion in GameLingoOCRConfig.regionKeys) GameLingoOCRConfig.setRegion(c, autoRegion)
        GameLingoOCRConfig.saveTiming(c,
            fixed = data.optBoolean("fixedTiming", GameLingoOCRConfig.fixedTiming(c)),
            duration = data.optInt("seconds", GameLingoOCRConfig.seconds(c)),
            skip = data.optBoolean("skipOld", GameLingoOCRConfig.skipOld(c)),
            age = data.optInt("maxAge", GameLingoOCRConfig.maxAge(c)))
        settings.pribehovy = data.optBoolean("pribehovy", settings.pribehovy)
        settings.casPribehuProcenta = data.optInt("cas", settings.casPribehuProcenta).coerceIn(CasovaniPribehu.MIN_PROCENT, CasovaniPribehu.MAX_PROCENT)
        settings.prekryvat = data.optBoolean("prekryvat", settings.prekryvat)
        settings.napovedy = data.optBoolean("napovedy", settings.napovedy)
        val phoneSize = data.optInt("phoneTextSize", -1)
        if (phoneSize in 0..2 && !c.getSharedPreferences("gamelingo", Context.MODE_PRIVATE)
            .edit().putInt("telefonPismo", phoneSize).commit()) return false
        // Old profiles omit these keys: retain the current setting in that case.
        GameLingoLanguages.restoreProfile(c, data.optString("gameLanguage", ""), data.optString("targetLanguage", ""))
        val mode = data.optString("ocrMode", "")
        if (mode in setOf("classic", "automatic", "street")) GameLingoOCRConfig.setMode(c, mode)
        if (data.has("ocrFilter")) GameLingoOCRConfig.setFilterMenu(c, data.optBoolean("ocrFilter", GameLingoOCRConfig.filterMenuText))
        GameLingoOCRConfig.setFilterChoiceControls(c, data.optBoolean("filterChoiceControls", false))
        GameLingoOCRConfig.setMinYellowHeight(c, data.optInt("minYellowHeight", 0))
        GameLingoOCRConfig.setYellowOCRMode(c, data.optString("yellowOCRMode", "follow"))
        GameLingoOCRConfig.setMinBlueHeight(c, data.optInt("minBlueHeight", 0))
        GameLingoOCRConfig.setIgnoredLines(c, false, data.optString("ignoredBlueLines", ""))
        GameLingoOCRConfig.setIgnoredLines(c, true, data.optString("ignoredYellowLines", ""))
        if (data.has("ocrExpand")) GameLingoOCRConfig.setExpandSearch(c, data.optBoolean("ocrExpand", GameLingoOCRConfig.expandSearch))
        val phoneScale = data.optDouble("phoneScale", Double.NaN).toFloat()
        if (phoneScale.isFinite() && phoneScale in 0.1f..2f) GameLingoPhoneSubtitleStyle.setScale(c, phoneScale)
        val phoneColor = data.optString("phoneColor", "")
        if (phoneColor in GameLingoPhoneSubtitleStyle.colors) GameLingoPhoneSubtitleStyle.setColor(c, phoneColor)
        val phoneBackground = data.optString("phoneBackground", "")
        if (phoneBackground in GameLingoPhoneSubtitleStyle.backgrounds) GameLingoPhoneSubtitleStyle.setBackground(c, phoneBackground)

        val tvColor = data.optString("tvColor", GameLingoTVPairing.captionColor(c))
        val tvBackground = data.optString("tvBackground", GameLingoTVPairing.captionBackground(c))
        GameLingoTVPairing.saveCaptionStyle(c, tvColor, tvBackground)
        val p = layoutPrefs(c)
        val output = p.edit()
        for ((key, prefKey) in listOf(
            "volbyZap" to "volbyZap", "volbyText" to "volbyRezimText",
            "volbyZamek" to "volbyZamek", "yellowPreview" to "volbyUkazat",
            "dialogRucne" to "titRucne", "dialogZamek" to "titZamek",
            "greenLocked" to "rozvrhZamek"
        )) {
            if (data.has(key)) output.putBoolean(prefKey, data.optBoolean(key, p.getBoolean(prefKey, false)))
        }
        for ((key, prefix, fallback) in listOf(
            Triple("volbyOblast", "volby", Volby.VYCHOZI),
            Triple("dialogOblast", "tit", OblastTitulku.VYCHOZI)
        )) {
            val values = readArray(data, key, rect(p, prefix, fallback))
            listOf("L", "T", "R", "B").forEachIndexed { i, suffix ->
                output.putFloat(prefix + suffix, values[i])
            }
        }
        for ((key, min, max) in listOf(
            Triple("tvX", 0f, 1f), Triple("tvY", 0f, 1f),
            Triple("tvSirka", 0.15f, 1f), Triple("tvPismo", 0.1f, 2f)
        )) {
            val v = data.optDouble(key, Double.NaN).toFloat()
            if (v.isFinite() && v in min..max) output.putFloat(key, v)
        }
        if (!output.commit()) return false
        val currentOrange = GameLingoOrangeOutput.readFrom(p)
        val orange = data.optJSONArray("orangeOutput")?.takeIf { it.length() == 5 }
            ?.let { a -> FloatArray(5) { a.optDouble(it, Double.NaN).toFloat() } }
            ?.takeIf(GameLingoOrangeOutput::valid) ?: currentOrange
        GameLingoOrangeOutput.saveTo(p, orange, data.optBoolean("orangeLocked", GameLingoOrangeOutput.lockedFrom(p)))
        // Reload only the actual active layout; a later receiver selection loads its own prefs.
        Volby.nacti(c)
        OblastTitulku.nacti(c)
        return true
    }

    private fun canChangeProfile(activity: Activity): Boolean {
        if (!GameLingoLanguages.translationSettingsBusy()) return true
        AlertDialog.Builder(activity)
            .setMessage(GameLingoLanguages.ui(activity, "Profil hry změň před spuštěním překladu."))
            .setPositiveButton(GameLingoLanguages.ui(activity, "Rozumím"), null).show()
        return false
    }

    fun show(activity: Activity, settings: Nastaveni, onApplied: () -> Unit) {
        // Saving is read-only for the running translation. Applying/deleting is not.
        val saved = prefs(activity)
        val outer = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            val pad = GameLingoVisualKit.dp(activity, 8)
            setPadding(pad, pad, pad, pad)
        }
         val dialog = android.app.Dialog(activity,
            android.R.style.Theme_Material_NoActionBar_Fullscreen)
        val input = EditText(activity).apply {
            gravity=Gravity.CENTER;hint=GameLingoLanguages.ui(activity, "Název hry");setSingleLine(true);setTextColor(Color.WHITE);setHintTextColor(muted)
            background=box(Color.parseColor("#172033"),radius=GameLingoVisualKit.dp(activity,11).toFloat())
            val pad=GameLingoVisualKit.dp(activity,10);setPadding(pad,pad,pad,pad)
        }
        val form=LinearLayout(activity).apply {
            orientation=LinearLayout.VERTICAL;background=GameLingoVisualKit.card(activity)
            val pad=GameLingoVisualKit.dp(activity,13);setPadding(pad,pad,pad,pad)
            addView(input,LinearLayout.LayoutParams(-1,-2))
        }
        val save=GameLingoVisualKit.cta(activity,GameLingoLanguages.ui(activity, "Uložit profil")) {
            run {
                val entered=input.text.toString().trim()
                val matches=saved.all.keys.filter { it.equals(entered, ignoreCase=true) }
                if (matches.size > 1) { profileError(activity); return@cta }
                val name=matches.firstOrNull() ?: entered
                if(name.isEmpty()||name.length>64||name.any { it.isISOControl() })input.error=GameLingoLanguages.ui(activity, "Zadej název hry (max. 64 znaků)")
                else {
                    fun persist() {
                        if (saved.contains(name) && readable(saved.all[name]) == null) { profileError(activity); return }
                        if (!saved.edit().putString(name,snapshot(activity,settings).toString()).commit()) {
                            android.widget.Toast.makeText(activity, GameLingoLanguages.ui(activity, "Neznámá chyba."), android.widget.Toast.LENGTH_LONG).show()
                            return
                        }
                        android.widget.Toast.makeText(activity, GameLingoLanguages.ui(activity, "Profil uložen") + ": " + name, android.widget.Toast.LENGTH_SHORT).show()
                        dialog.dismiss();show(activity,settings,onApplied)
                    }
                    if(saved.contains(name))AlertDialog.Builder(activity).setMessage(GameLingoLanguages.ui(activity, "Přepsat profil") + " „" + name + "“?")
                        .setNegativeButton(GameLingoLanguages.ui(activity, "Zrušit"),null).setPositiveButton(GameLingoLanguages.ui(activity, "Přepsat")){_,_->persist()}.show()
                    else persist()
                }
            }
        }
        form.addView(save,LinearLayout.LayoutParams(-1,-2).apply{topMargin=GameLingoVisualKit.dp(activity,10)})
        outer.addView(form)
        val names = saved.all.keys.sorted()
        if(names.isNotEmpty())outer.addView(button(activity,GameLingoLanguages.ui(activity, "Nepoužívat herní slovník")) {
            if(canChangeProfile(activity)) {GameLingoGlossaryStore.activate(activity,null);dialog.dismiss();show(activity,settings,onApplied)}
        })
        names.forEach { name ->
            val row = LinearLayout(activity).apply {
                orientation = LinearLayout.VERTICAL
                background = GameLingoVisualKit.card(activity)
                val pad=GameLingoVisualKit.dp(activity,13);setPadding(pad,pad,pad,pad)
            }
            val title=LinearLayout(activity).apply {gravity=Gravity.CENTER_VERTICAL
                addView(GameLingoVisualKit.icon(activity,"gamecontroller",cyan),LinearLayout.LayoutParams(GameLingoVisualKit.dp(activity,25),GameLingoVisualKit.dp(activity,25)))
                addView(text(activity,name,16f,Color.WHITE,true),LinearLayout.LayoutParams(0,-2,1f))
                addView(TextView(activity).apply {
                    text = if (GameLingoGlossaryStore.active(activity) == name) "✓" else ""
                    gravity = Gravity.CENTER
                    textSize = GameLingoVisualKit.sp(activity, 18f)
                    setTextColor(Color.parseColor("#35E57D"))
                }, LinearLayout.LayoutParams(GameLingoVisualKit.dp(activity,25),GameLingoVisualKit.dp(activity,25)))
            }
            row.addView(title)
            row.addView(GameLingoVisualKit.detailRow(activity,"character.book.closed.fill",GameLingoLanguages.ui(activity, "Herní slovník"),"") { if(canChangeProfile(activity)) GameLingoGlossaryUi.edit(activity,name) })
            val actions=LinearLayout(activity).apply{orientation=LinearLayout.HORIZONTAL}
            actions.addView(button(activity, GameLingoLanguages.ui(activity, "Použít")) {
                if (!canChangeProfile(activity)) return@button
                val data = readable(saved.all[name])
                if (data != null) {
                    if (!restore(activity, settings, data)) { profileError(activity); return@button }
                    if (!GameLingoGlossaryStore.activate(activity, name)) { profileError(activity); return@button }
                    dialog.dismiss()
                    onApplied()
                } else {
                    android.widget.Toast.makeText(activity, GameLingoLanguages.ui(activity, "Profil nelze načíst"), android.widget.Toast.LENGTH_LONG).show()
                }
            },LinearLayout.LayoutParams(0,-2,1f))
            actions.addView(button(activity, GameLingoLanguages.ui(activity, "Smazat")) {
                AlertDialog.Builder(activity)
                    .setMessage(GameLingoLanguages.ui(activity, "Smazat profil") + " „" + name + "“?")
                    .setPositiveButton(GameLingoLanguages.ui(activity, "Smazat")) { _: DialogInterface, _: Int ->
                        if (!canChangeProfile(activity)) return@setPositiveButton
                        if (!saved.edit().remove(name).commit()) {
                            android.widget.Toast.makeText(activity, GameLingoLanguages.ui(activity, "Neznámá chyba."), android.widget.Toast.LENGTH_LONG).show()
                            return@setPositiveButton
                        }
                        GameLingoGlossaryStore.remove(activity, name)
                        dialog.dismiss()
                        show(activity, settings, onApplied)
                    }
                    .setNegativeButton(GameLingoLanguages.ui(activity, "Zrušit"), null)
                    .show()
            },LinearLayout.LayoutParams(0,-2,1f))
            row.addView(actions)
            outer.addView(row, LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT
            ).apply { topMargin = 10 })
        }
        if (names.isEmpty()) {
            outer.addView(text(activity, GameLingoLanguages.ui(activity, "Zatím nemáš uložený žádný profil."), 14f, muted))
        }
        GameLingoTVUi.mountPage(activity, dialog, GameLingoLanguages.ui(activity, "Profily her"), outer, helpTopic = "profiles")
    }
}
