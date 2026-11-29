package cz.caseycz.gamelingo

import android.app.Activity
import android.app.Dialog
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.view.Gravity
import android.view.ViewGroup
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/**
 * Own GameLingo first-run wizard for Android phone.
 * Only stores user choices and invokes the proven Xbox/PS/TV setup screens.
 * Does not fake successful console pairing or network readiness.
 */
object GameLingoFirstRun {
    private const val PREFS = "gamelingo_onboarding"
    private const val COMPLETE = "completed"
    private var activeDialog: Dialog? = null

    fun completed(activity: Activity): Boolean = activity.getSharedPreferences(
        PREFS, Activity.MODE_PRIVATE).getBoolean(COMPLETE, false)

    fun show(
        activity: Activity,
        connectXbox: () -> Unit,
        connectPlayStation: () -> Unit,
        connectTV: () -> Unit,
        finished: () -> Unit
    ) {
        if (activity.isFinishing || activity.isDestroyed || activeDialog?.isShowing == true) return
        val cyan = Color.parseColor("#02D6FF")
        val muted = Color.parseColor("#92A4C7")
        val px: (Int) -> Int = { GameLingoVisualKit.dp(activity, it) }
        fun tr(cs: String) = GameLingoLanguages.ui(activity, cs)
        val savedChoices = activity.getSharedPreferences(PREFS, Activity.MODE_PRIVATE)
        var step = savedChoices.getInt("step", 0).coerceIn(0, GameLingoUIContract.setupSteps.lastIndex)
        var consoleChoice = savedChoices.getInt("console", -1)
        var tvChoice = savedChoices.getInt("output", 0)
        // Full-screen onboarding belongs to GameLingo, not to an upstream
        // PlayCaption popup floating above the old landing page.
        val dialog = Dialog(activity, R.style.GameLingoTVFullscreen)
        activeDialog = dialog
        dialog.setOnDismissListener { if (activeDialog === dialog) activeDialog = null }

        val root = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(px(16), px(12), px(16), px(16))
            background = GameLingoVisualKit.pageBackground(activity)
        }
        val heading = TextView(activity).apply {
            gravity = Gravity.CENTER
            textSize = GameLingoVisualKit.sp(activity, 26f)
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(Color.WHITE)
        }
        val back = GameLingoTVUi.action(activity, tr("Zpět")) {}
        root.addView(GameLingoTVUi.header(activity, heading, back, GameLingoHelp.button(activity, "home")))
        root.addView(GameLingoVisualKit.wordmark(activity),
            LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                topMargin = px(4)
                bottomMargin = px(10)
            })
        val progress = LinearLayout(activity).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(0, 15, 0, 0)
        }
        root.addView(progress)
        val body = LinearLayout(activity).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(0, 20, 0, 0)
        }
        val bodyScroll = ScrollView(activity).apply { isFillViewport = false; addView(body) }
        root.addView(bodyScroll, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        val footer = LinearLayout(activity).apply {
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, 16, 0, 0)
        }
        root.addView(footer)

        fun button(text: String, checked: Boolean = false, primary: Boolean = false,
                   onClick: () -> Unit): TextView = TextView(activity).apply {
            this.text = (if (checked) "✓  " else "") + text
            textSize = GameLingoVisualKit.sp(activity, 18f)
            setTextColor(Color.WHITE)
            typeface = Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
            setPadding(px(19), px(17), px(19), px(17))
            background = if (primary)
                GameLingoVisualKit.primary(activity)
                else GameLingoVisualKit.card(activity, selected = checked)
            isFocusable = true
            setOnClickListener { onClick() }
        }
        fun item(label: String, checked: Boolean, run: () -> Unit) {
            body.addView(button(label, checked, onClick = run),
                LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MATCH_PARENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT
                ).apply { bottomMargin = px(10) })
        }

        fun consoleRegistered(): Boolean = if (consoleChoice == 2) {
            true // camera does not need a registered console
        } else if (consoleChoice == 0) {
            XboxUcet.prihlasen(activity) &&
                !activity.getSharedPreferences("gamelingo_devices", Activity.MODE_PRIVATE)
                    .getString("selectedXboxId", null).isNullOrBlank()
        } else {
            consoleChoice == 1 && GameLingoPlayStationConsoles.list(activity)
                .any { it.selected }
        }

        fun televisionPaired(): Boolean {
            if (tvChoice == 0) return true
            val store = TvProfily(activity)
            val selected = store.posledniId?.let { store.najdi(it) } ?: return false
            return tvChoice == 1 && !selected.platforma.jenZobrazovac &&
                GameLingoTVPairing.paired(activity, selected.ip)
        }

        lateinit var redraw: () -> Unit

        fun pairOrChooseTV() {
            val store = TvProfily(activity)
            val selected = store.posledniId?.let { store.najdi(it) }
            if (selected != null && selected.platforma.jenZobrazovac) {
                android.app.AlertDialog.Builder(activity, R.style.GameLingoTVAlert)
                    .setMessage(tr("Vyber nebo spáruj televizi"))
                    .setPositiveButton("OK", null).show()
            } else if (selected != null) {
                GameLingoTVPairing.show(activity, selected) { redraw() }
            } else {
                val options = arrayOf(tr("Načíst QR kód z TV"), tr("IP adresa televize"))
                fun pair(ip: String, pin: String = "") {
                    val existing = store.seznam().firstOrNull { it.ip == ip && !it.platforma.jenZobrazovac }
                    val candidate = existing ?: TvProfil("manual:" + ip, "Google TV", ip, TvPlatforma.ANDROID_TV)
                    GameLingoTVPairing.show(activity, candidate, initialPin = pin) {
                        if (existing == null) store.zapamatuj(candidate.id, candidate.jmeno, candidate.ip, candidate.platforma)
                        store.zapamatujVyber(candidate.id)
                        redraw()
                    }
                }
                android.app.AlertDialog.Builder(activity, R.style.GameLingoTVAlert).setTitle(tr("Párování televize"))
                    .setItems(options) { _, index ->
                        if (index == 0) GameLingoQRScanner.scan(activity) { qr -> pair(qr.ip, qr.pin) }
                        else {
                            val input = android.widget.EditText(activity).apply {
                                hint = tr("IP adresa televize")
                                inputType = android.text.InputType.TYPE_CLASS_TEXT or android.text.InputType.TYPE_TEXT_VARIATION_URI
                                setSingleLine()
                            }
                            val address = android.app.AlertDialog.Builder(activity, R.style.GameLingoTVAlert).setTitle(tr("IP adresa televize"))
                                .setView(input).setPositiveButton(tr("Pokračovat"), null)
                                .setNegativeButton(tr("Zrušit"), null).create()
                            address.show()
                            address.getButton(android.app.AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                                val ip = input.text.toString().trim()
                                if (!android.util.Patterns.IP_ADDRESS.matcher(ip).matches()) input.error = tr("IP adresa televize")
                                else { address.dismiss(); pair(ip) }
                            }
                        }
                    }.setNegativeButton(tr("Zrušit"), null).show()
            }
        }

        // Never treat opening Xbox/PlayStation setup as proof that a
        // console was registered, nor mark onboarding complete prematurely.
        fun finish(open: Int = 0) {
            val edit = savedChoices.edit().putBoolean(COMPLETE, open == 0)
                .putInt("step", if (open == 0) 0 else step)
            if (consoleChoice >= 0) edit.putInt("console", consoleChoice)
            if (tvChoice >= 0) {
                edit.putInt("output", tvChoice)
                TvProfily(activity).pouzeTelefon = tvChoice == 0
            }
            edit.apply()
            if (open == 0) {
                GameLingoLanguages.persistEffectiveChoices(activity)
                activity.getSharedPreferences("gamelingo_devices", Activity.MODE_PRIVATE)
                    .edit().putBoolean("cameraSourceSelected", consoleChoice == 2).apply()
                if (consoleChoice in 0..1 && consoleRegistered() && !RemotePlayService.aktivni) RemotePlayService.prepni(activity, consoleChoice == 0)
            }
            dialog.dismiss()
            finished()
            when (open) {
                1 -> connectXbox()
                2 -> connectPlayStation()
                else -> Unit
            }
        }
        redraw = {
            savedChoices.edit().putInt("step", step).putInt("console", consoleChoice).putInt("output", tvChoice).apply()
            body.removeAllViews()
            footer.removeAllViews()
            progress.removeAllViews()
            for (index in GameLingoUIContract.setupSteps.indices) {
                progress.addView(android.view.View(activity).apply {
                    background = GradientDrawable().apply {
                        setColor(if (index <= step) cyan else Color.parseColor("#23304C"))
                        cornerRadius = GameLingoVisualKit.dp(activity, 4).toFloat()
                    }
                }, LinearLayout.LayoutParams(0,
                    GameLingoVisualKit.dp(activity, 5), 1f).apply {
                    rightMargin = GameLingoVisualKit.dp(activity, 8)
                })
            }
            heading.text = tr(GameLingoUIContract.setupSteps[step])
            when (step) {
                0 -> {
                    // Same welcome composition as iOS: neon panel, wordmark,
                    // intro and three supported platform badges.
                    body.addView(LinearLayout(activity).apply {
                        orientation = LinearLayout.VERTICAL
                        gravity = Gravity.CENTER
                        background = GameLingoVisualKit.card(activity, selected = true)
                        setPadding(px(18), px(20), px(18), px(20))
                        addView(GameLingoVisualKit.icon(activity, "gamecontroller.fill", cyan),
                            LinearLayout.LayoutParams(px(60), px(60)).apply {
                                bottomMargin = px(10)
                            })
                        addView(GameLingoVisualKit.wordmark(activity))
                        addView(TextView(activity).apply {
                            text = tr("Vítej v GameLingo")
                            textSize = GameLingoVisualKit.sp(activity, 24f)
                            gravity = Gravity.CENTER
                            typeface = Typeface.DEFAULT_BOLD
                            setTextColor(Color.WHITE)
                            setPadding(0, px(12), 0, px(3))
                        })
                        addView(TextView(activity).apply {
                            text = tr("Překládej dialogy a herní texty přímo během hraní.")
                            textSize = GameLingoVisualKit.sp(activity, 14f)
                            gravity = Gravity.CENTER
                            setTextColor(muted)
                        })
                        val platforms = LinearLayout(activity).apply {
                            orientation = LinearLayout.HORIZONTAL
                            gravity = Gravity.CENTER
                            setPadding(0, px(14), 0, px(6))
                        }
                        listOf("Xbox", "PlayStation", "TV").forEachIndexed { index, family ->
                            platforms.addView(GameLingoVisualKit.platformEmblem(activity, family),
                                LinearLayout.LayoutParams(px(60), px(60)).apply {
                                    if (index < 2) rightMargin = px(17)
                                })
                        }
                        addView(platforms)
                    }, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT,
                        ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                            bottomMargin = px(12)
                        })
                    item(("🌐  " + tr("Jazyk aplikace") + "  •  ") +
                         GameLingoLanguages.name(GameLingoLanguages.appLanguages,
                             GameLingoLanguages.app(activity)), true) {
                        GameLingoLanguages.choose(activity, GameLingoLanguages.Kind.APP) {
                            redraw()
                        }
                    }
                }
                1 -> {
                    item(("🎮  " + tr("Jazyk hry") + "  •  ") +
                         GameLingoLanguages.name(GameLingoLanguages.gameLanguages,
                             GameLingoLanguages.game(activity)), true) {
                        GameLingoLanguages.choose(activity, GameLingoLanguages.Kind.GAME) {
                            redraw()
                        }
                    }
                    item(("文  " + tr("Překládat do") + "  •  ") +
                         GameLingoLanguages.name(GameLingoLanguages.targetLanguages,
                             GameLingoLanguages.target(activity)), true) {
                        GameLingoLanguages.choose(activity, GameLingoLanguages.Kind.TARGET) {
                            redraw()
                        }
                    }
                    body.addView(TextView(activity).apply {
                        gravity = Gravity.CENTER
                        text = tr("Tyto jazyky platí pro dialogy i herní texty. Změnit je můžeš později v Nastavení.")
                        textSize = GameLingoVisualKit.sp(activity, 14f)
                        setTextColor(muted)
                        setPadding(px(4), px(8), px(4), px(12))
                    })
                }
                2 -> {
                    body.addView(TextView(activity).apply {
                        text = tr("Vybrat zařízení"); gravity = Gravity.CENTER; setTextColor(Color.WHITE)
                        textSize = GameLingoVisualKit.sp(activity, 17f); typeface = Typeface.DEFAULT_BOLD
                    })
                    item("🎮  Xbox Remote Play", consoleChoice == 0) {
                        consoleChoice = 0
                        redraw()
                    }
                    item("🎮  PlayStation 5 / 4", consoleChoice == 1) {
                        consoleChoice = 1
                        redraw()
                    }
                    item("📷  " + tr("Kamera"), consoleChoice == 2) {
                        consoleChoice = 2
                        redraw()
                    }
                    if (consoleChoice != 2) body.addView(TextView(activity).apply {
                        gravity = Gravity.CENTER
                        text = if (consoleRegistered())
                            tr("Vybraná konzole je uložená. Spojení ověříme při spuštění.")
                        else tr("Po výběru můžeš konzoli připojit v posledním kroku.")
                        textSize = GameLingoVisualKit.sp(activity, 14f)
                        setTextColor(muted)
                    })
                    body.addView(TextView(activity).apply {
                        text = tr("Výstup titulků"); gravity = Gravity.CENTER; setTextColor(Color.WHITE)
                        textSize = GameLingoVisualKit.sp(activity, 17f); typeface = Typeface.DEFAULT_BOLD
                    })
                    item("📱  " + tr("Na telefonu"), tvChoice == 0) {
                        tvChoice = 0
                        redraw()
                    }
                    item("📺  Google TV / Android TV", tvChoice == 1) {
                        tvChoice = 1
                        redraw()
                    }
                    if (consoleChoice != 2) body.addView(TextView(activity).apply {
                        gravity = Gravity.CENTER
                        text = tr("Uložené zařízení neznamená aktivní Remote Play. Živé spojení a překlad se ověří až při spuštění.")
                        textSize = GameLingoVisualKit.sp(activity, 14f)
                        setTextColor(muted)
                        setPadding(px(6), px(7), px(6), px(14))
                    })
                    if (!consoleRegistered() && consoleChoice >= 0) {
                        item("🎮  " + tr("Připojit konzoli"), false) {
                            finish(open = if (consoleChoice == 0) 1 else 2)
                        }
                    }
                    if (tvChoice == 1 && !televisionPaired()) {
                        item("📺  " + tr("Spárovat TV"), false) { pairOrChooseTV() }
                    }
                }
            }
            // Skipping is offered on every step. The completed flag only
            // means the welcome flow was dismissed, never "console paired".
            item(tr("Nastavit později"), false) {
                finish()
            }
            back.visibility = if (step > 0) android.view.View.VISIBLE else android.view.View.INVISIBLE
            back.setOnClickListener { if (step > 0) { step--; redraw() } }
            bodyScroll.scrollTo(0, 0)
            val finalStep = step == GameLingoUIContract.setupSteps.lastIndex
            val canContinue = when (step) {
                2 -> consoleRegistered() && televisionPaired()
                else -> true
            }
            footer.addView(button(tr(if (finalStep) "Dokončit nastavení" else "Pokračovat"), primary = true) {
                if (!finalStep) {
                    step++
                    redraw()
                } else {
                    // iOS uses a disabled completion button until setup is valid.
                    // Pairing actions above must not pretend completion succeeded.
                    if (canContinue) finish()
                }
            }.apply {
                isEnabled = canContinue
                alpha = if (canContinue) 1f else 0.48f
            }, LinearLayout.LayoutParams(0,
                ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        }
        redraw()
        dialog.setContentView(root)
        dialog.setCancelable(false)
        dialog.show()
        dialog.window?.setBackgroundDrawableResource(android.R.color.transparent)
        dialog.window?.setLayout(
            ViewGroup.LayoutParams.MATCH_PARENT,
            ViewGroup.LayoutParams.MATCH_PARENT
        )
    }
}
