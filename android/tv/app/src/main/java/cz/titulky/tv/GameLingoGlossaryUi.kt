package cz.caseycz.gamelingo

import android.app.Activity
import android.app.AlertDialog
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.ScrollView
import android.widget.Button

internal object GameLingoGlossaryUi {
    private fun stopped(a: Activity): Boolean {
        if (!GameLingoLanguages.translationSettingsBusy()) return true
        android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(a, "Nejdřív zastav probíhající překlad."))
            .setPositiveButton("OK", null).show()
        return false
    }
    fun edit(a: Activity, name: String, onSaved: () -> Unit = {}) {
        if (!stopped(a)) return
        val saved = GameLingoGlossaryStore.read(a, name)
        var source = saved?.source ?: GameLingoLanguages.game(a)
        var target = saved?.target ?: GameLingoLanguages.target(a)
        val body = LinearLayout(a).apply { orientation = LinearLayout.VERTICAL; setPadding(20, 10, 20, 10) }
        val pair = TextView(a).apply { gravity = android.view.Gravity.CENTER; text = GameLingoLanguages.ui(a, "Jazyky slovníku") + ": $source → $target" }
        body.addView(pair)
        body.addView(TextView(a).apply {
            text = GameLingoLanguages.ui(a, "Pro jiné jazyky změň jazyk hry a překladu, poté použij nový slovník. Změna páru nahradí předchozí slovník tohoto profilu.")
        })
        body.addView(TextView(a).apply {
            gravity = android.view.Gravity.CENTER
            text = GameLingoLanguages.ui(a, "Max. 50 řádků: originál | chybný překlad | správný překlad. Prázdný prostředek opraví jen celý přesný originál. Rozlišuje velikost písmen.")
        })
        val input = EditText(a).apply {
            setText(saved?.text.orEmpty())
            hint = GameLingoLanguages.ui(a, "Originál | chybný překlad | správný překlad")
            minLines = 4
            maxLines = 9
            setSingleLine(false)
            typeface = android.graphics.Typeface.MONOSPACE
            inputType = android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_FLAG_MULTI_LINE or android.text.InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            filters = arrayOf(android.text.InputFilter.LengthFilter(25_000))
        }
        body.addView(input)
        body.addView(TextView(a).apply {
            text = GameLingoLanguages.ui(a, "Příklad pravidla (angličtina → čeština)") + "\n" +
                "Save game | Zachránit hru | Uložit hru"
            gravity = android.view.Gravity.CENTER
        })
        body.addView(TextView(a).apply {
            text = GameLingoLanguages.ui(a, "Jeden řádek = jedno pravidlo. Prostřední část je překlad, který chceš opravit.")
        })
        val status = TextView(a)
        body.addView(status)
        body.addView(Button(a).apply {
            text = GameLingoLanguages.ui(a, "Nový slovník pro aktuální jazyky")
            setOnClickListener {
                if (!stopped(a)) return@setOnClickListener
                source = GameLingoLanguages.game(a); target = GameLingoLanguages.target(a)
                pair.text = GameLingoLanguages.ui(a, "Jazyky slovníku") + ": $source → $target"
                input.setText("")
                status.text = GameLingoLanguages.ui(a, "Změny se uloží až tlačítkem Uložit slovník.")
            }
        })
        val error = TextView(a)
        body.addView(error)
        run {
            var page:android.app.Dialog?=null
            GameLingoTVUi.controlFocus(a,input)
            body.addView(GameLingoTVUi.action(a,GameLingoLanguages.ui(a, "Uložit slovník"),primary=true) {
                if(stopped(a)) {
                    if(GameLingoGlossary.parse(input.text.toString(),source,target)==null)
                        error.text=GameLingoLanguages.ui(a, "Neplatný formát, duplicita originálu nebo překročený limit.")
                    else if(!GameLingoGlossaryStore.save(a,name,source,target,input.text.toString()))
                        error.text=GameLingoLanguages.ui(a, "Neznámá chyba.")
                    else {
                        android.widget.Toast.makeText(a, GameLingoLanguages.ui(a, "Slovník uložen. Použij tento profil před hraním."), android.widget.Toast.LENGTH_LONG).show()
                        page?.dismiss();onSaved()
                    }
                }
            })
            page=GameLingoTVUi.page(a,GameLingoLanguages.ui(a, "Herní slovník") + " · " + name,body,helpTopic="glossary")
        }
    }
    // TV does not have the mobile geometry-profile screen; choose local named
    // dictionary contexts explicitly for direct-on-TV OCR.
    fun show(a: Activity) {
        if (!stopped(a)) return
        val names = GameLingoGlossaryStore.names(a)
        val labels = listOf(GameLingoLanguages.ui(a, "Bez slovníku"), GameLingoLanguages.ui(a, "Nový herní slovník")) + names.map {
            it + if (GameLingoGlossaryStore.active(a) == it) " · " + GameLingoLanguages.ui(a, "aktivní") else ""
        }
        var page: android.app.Dialog?=null
        fun refresh() { page?.dismiss(); show(a) }
        fun choose(i: Int) {
            if (!stopped(a)) return
            when (i) {
                0 -> { GameLingoGlossaryStore.activate(a, null); refresh() }
                1 -> {
                    val name = EditText(a).apply { hint = GameLingoLanguages.ui(a, "Název hry"); setSingleLine(true) }
                    android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setTitle(GameLingoLanguages.ui(a, "Nový herní slovník")).setView(name)
                        .setNegativeButton(GameLingoLanguages.ui(a, "Zrušit"), null).setPositiveButton(GameLingoLanguages.ui(a, "Pokračovat")) { _, _ ->
                            val value = name.text.toString().trim()
                            if (value.isNotEmpty() && value.length <= 64) {
                                val canonical = names.firstOrNull { it.equals(value, ignoreCase = true) } ?: value
                                edit(a, canonical) { refresh() }
                            } else android.widget.Toast.makeText(a, GameLingoLanguages.ui(a, "Zadej název hry (max. 64 znaků)"), android.widget.Toast.LENGTH_SHORT).show()
                        }.show()
                }
                else -> {
                    val name = names[i-2]
                    fun action(option: Int) {
                        if (!stopped(a)) return
                        when(option) {
                            0 -> { GameLingoGlossaryStore.activate(a, name); refresh() }
                            1 -> edit(a, name) { refresh() }
                            2 -> android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(a, "Smazat slovník") + " " + name + "?")
                                .setNegativeButton(GameLingoLanguages.ui(a, "Zrušit"), null).setPositiveButton(GameLingoLanguages.ui(a, "Smazat")) { _, _ ->
                                    if (stopped(a)) { GameLingoGlossaryStore.remove(a, name); refresh() }
                                }.show()
                        }
                    }
                    val options=arrayOf(GameLingoLanguages.ui(a, "Použít"),GameLingoLanguages.ui(a, "Upravit"),GameLingoLanguages.ui(a, "Smazat"))
                    if(GameLingoTVUi.isTV(a)) GameLingoTVUi.select(a,name,options,onSelect=::action)
                    else android.app.AlertDialog.Builder(a, R.style.GameLingoTVAlert).setTitle(name).setItems(options){_,option->action(option)}.show()
                }
            }
        }
        val body=LinearLayout(a).apply { orientation=LinearLayout.VERTICAL }
        labels.forEachIndexed { index,label ->
            body.addView(GameLingoTVUi.action(a,label) { choose(index) })
        }
        page=GameLingoTVUi.page(a,GameLingoLanguages.ui(a,"Herní slovník"),body,helpTopic="glossary")
    }
}
