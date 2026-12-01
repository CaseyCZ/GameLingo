package cz.caseycz.gamelingo

import android.annotation.SuppressLint
import android.app.Activity
import android.content.ActivityNotFoundException
import android.content.Intent
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.StateListDrawable
import android.net.Uri
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import android.text.InputType
import android.view.Gravity
import android.view.KeyEvent
import android.view.View
import android.view.ViewGroup
import android.view.inputmethod.EditorInfo
import android.webkit.CookieManager
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView

/**
 * GameLingo – hlavní obrazovka pro televizi (ovládání šipkami + OK).
 * Úvod s logem → výběr jazyka (jen poprvé) → jednoduchá hlavní obrazovka.
 * Stará obrazovka s testovacími tlačítky: VyvojActivity (podržet OK na logu).
 */
class MainActivity : Activity() {

    private val nast by lazy { Nastaveni(this) }
    private val udaje by lazy { RemotePlayUdaje(this) }
    private val ui = Handler(Looper.getMainLooper())
    private var obrazovka = ""
    private var vykreslenePovoleni: Boolean? = null
    private var vykreslenyPreklad: Pair<Boolean, Boolean>? = null
    private var posledniZpet: Long? = null
    private var navodPovoleni: android.app.AlertDialog? = null
    /** Na telefonu: vše pod sebou a překlad na bílé obrazovce (TelefonActivity). */
    private val telefon by lazy { Rezim.jeTelefon(this) }
    private val sirkaObsahu get() = if (telefon) ViewGroup.LayoutParams.MATCH_PARENT else dp(900)
    private val jazyk get() = nast.jazykNeboCs
    private fun t(klic: String) = Texty.t(jazyk, klic)

    // barvy
    private val CERNA = Color.parseColor("#070B14")
    private val KARTA = Color.parseColor("#111827")
    private val CERVENA = Color.parseColor("#0284C7")
    private val ZELENA = Color.parseColor("#14A23C")
    private val SEDA = Color.parseColor("#2A3850")
    private val TEXT2 = Color.parseColor("#94A3B8")

    companion object {
        /** QR Platba na příspěvky (bez částky – každý si zvolí sám). Prázdné = karta se neukáže. */
        /** Stažení aplikace do telefonu / tabletu (QR kód v okně „Přidat Android zařízení“). */
        // prázdné = QR kód se neukáže (doplnit odkaz ke stažení, např. Google Disk)
        const val STAHNOUT_URL = ""
        const val PODPORA_QR = ""
        /** Odkaz na Facebook skupinu GameLingo – testování. Prázdné = QR v uvítání se neukáže. */
        const val SKUPINA_URL = ""
        const val DOBA_BETA_MS = 9000L
        /** Jazyky, které jdou zatím vybrat (beta pro českou a slovenskou komunitu). */
        val AKTIVNI_JAZYKY = setOf("cs", "sk")
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        OverlayService.allowAfterAppExit()
        GameLingoTVPairing.initialize(this)
        GameLingoTVUpdater.checkAtStartup(this)
        IPhoneTVPairing.initialize(this)
        GameLingoLanguages.directTVBusy = { GameLingoScreenTranslationService.running }
        Pady.hlidej(this)
        prevezmiAccountId(intent)
        ukazUvod()
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        prevezmiAccountId(intent)
    }

    /** Záložní cesta: skript psn-account-id.ps1 v počítači pošle Account ID sem. */
    private fun prevezmiAccountId(intent: Intent?) {
        val id = intent?.getStringExtra("psn_account_id") ?: return
        udaje.accountId = id
    }

    override fun onResume() {
        GameLingoPSLoginPIN.resume(this)
        super.onResume()
        GameLingoTVUpdater.resumePending(this)
        // telefon/tablet: když běží spojení s konzolí, nenechat displej zhasnout ani tady
        // (zhasnutý displej = za minutu konec spojení, Wi-Fi usne)
        if (Rezim.jeTelefon(this) && RemotePlayService.aktivni)
            window.addFlags(android.view.WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        else window.clearFlags(android.view.WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        if (obrazovka == "hlavni") ukazHlavni()
        // Některé TV doručí změnu AppOps až po onResume. Nezobrazuj návod předčasně.
        if (!telefon && zkouselPovoleni) {
            if (Settings.canDrawOverlays(this)) potvrdPovoleni()
            else {
                ui.removeCallbacks(kontrolaNavratuPovoleni)
                ui.postDelayed(kontrolaNavratuPovoleni, 1000)
            }
        }
    }

    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) {
            GameLingoTVUpdater.resumePending(this)
            if (!telefon && Settings.canDrawOverlays(this)) {
                potvrdPovoleni()
                if (obrazovka == "hlavni" && vykreslenePovoleni != true) ukazHlavni()
            }
        }
    }

    override fun onPause() {
        GameLingoPSLoginPIN.pause(this)
        posledniZpet = null
        ui.removeCallbacks(kontrolaNavratuPovoleni)
        ui.removeCallbacks(obnova)
        super.onPause()
    }

    override fun onDestroy() {
        ui.removeCallbacks(kontrolaNavratuPovoleni)
        ui.removeCallbacks(obnova)
        navodPovoleni?.dismiss()
        navodPovoleni = null
        zastavServer()
        super.onDestroy()
    }

    @Deprecated("Deprecated in Java")
    override fun onBackPressed() {
        when (obrazovka) {
            "psn", "psnqr" -> ukazPripojeni()
            "xboxkod" -> ukazPripojeniXbox()
            "xbox" -> { xboxRelace?.zastav(); xboxRelace = null; ukazHlavni() }
            "pripojeni", "jazyk" -> if (nast.jazyk != null) ukazHlavni() else super.onBackPressed()
            "prijem" -> zpetNaVyber()
            "hlavni" -> if (telefon) super.onBackPressed() else zpetNaHlavni()
            else -> super.onBackPressed()
        }
    }

    /** Na TV teprve druhé samostatné Zpět nabídne ukončení; první nic nevypíná. */
    private fun zpetNaHlavni() {
        val ted = android.os.SystemClock.elapsedRealtime()
        val predchozi = posledniZpet
        if (predchozi == null || ted - predchozi > 3000L) {
            posledniZpet = ted
            android.widget.Toast.makeText(this,
                GameLingoLanguages.ui(this, "Stiskni Zpět ještě jednou pro ukončení."),
                android.widget.Toast.LENGTH_SHORT).show()
            return
        }
        posledniZpet = null
        android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
            .setTitle(GameLingoLanguages.ui(this, "Ukončit GameLingo?"))
            .setMessage(GameLingoLanguages.ui(this, "Probíhající překlad bude zastaven. Nastavení zůstane uložené."))
            .setNegativeButton(GameLingoLanguages.ui(this, "Zrušit"), null)
            .setPositiveButton(GameLingoLanguages.ui(this, "Ukončit")) { _, _ -> ukonciAplikaci() }
            .show()
            .getButton(android.app.AlertDialog.BUTTON_NEGATIVE)?.requestFocus()
    }

    private fun ukonciAplikaci() {
        // Explicitní ukončení, nikoli běžná navigace Zpět.
        AutoStart.nastavZapnuto(this, false)
        RemotePlayService.pozastaveno = true
        OverlayService.blockForAppExit()
        stopService(Intent(this, RemotePlayService::class.java))
        stopService(Intent(this, PrijemService::class.java))
        GameLingoScreenTranslationService.stop(this)
        stopService(Intent(this, OverlayService::class.java))
        obrazovka = ""
        ui.removeCallbacks(obnova)
        ui.removeCallbacks(kontrolaNavratuPovoleni)
        finishAndRemoveTask()
    }

    // ------------------------------------------------------------------ úvod

    private fun ukazUvod() {
        obrazovka = "uvod"
        val bar = View(this).apply { setBackgroundColor(CERVENA) }
        val drazka = FrameLayout(this).apply {
            background = zaobleni(Color.parseColor("#172033"), 999f)
            addView(bar, FrameLayout.LayoutParams(0, ViewGroup.LayoutParams.MATCH_PARENT))
        }
        val koren = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            gravity = Gravity.CENTER
            setBackgroundColor(CERNA)
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.logo)
                adjustViewBounds = true
            }, LinearLayout.LayoutParams(if (telefon) dp(380) else dp(520), ViewGroup.LayoutParams.WRAP_CONTENT))
            addView(drazka, LinearLayout.LayoutParams(dp(340), dp(10)).apply { topMargin = dp(36) })
        }
        setContentView(koren)
        // animace načítání ~1,6 s
        val start = System.currentTimeMillis()
        val krok = object : Runnable {
            override fun run() {
                if (obrazovka != "uvod") return
                val podil = ((System.currentTimeMillis() - start) / 1600f).coerceAtMost(1f)
                bar.layoutParams = bar.layoutParams.apply { width = (drazka.width * podil).toInt() }
                bar.requestLayout()
                if (podil < 1f) ui.postDelayed(this, 30)
                // poprvé: nejdřív výběr jazyka, uvítání až potom (ve zvoleném jazyce)
                else if (GameLingoTVUi.needsWelcome(this@MainActivity, nast.jazyk)) {
                    GameLingoTVUi.showWelcome(this@MainActivity) { language ->
                        nast.jazyk = language
                        ukazHlavni()
                    }
                } else ukazHlavni()
            }
        }
        ui.post(krok)
    }

    private fun pokracuj() { if (nast.jazyk == null) ukazJazyk() else ukazHlavni() }

    // ------------------------------------------------------------------ beta: uvítání

    private val verze by lazy { runCatching { packageManager.getPackageInfo(packageName, 0).versionName }.getOrNull() ?: "" }
    private val prefsBeta by lazy { getSharedPreferences("beta", MODE_PRIVATE) }

    /** Uvítání ukázat při prvních 3 spuštěních každé verze. */
    private fun maUkazatBetu(): Boolean {
        val klic = "uvitani_$verze"
        val kolikrat = prefsBeta.getInt(klic, 0)
        if (kolikrat >= 3) return false
        prefsBeta.edit().putInt(klic, kolikrat + 1).apply()
        return true
    }

    /** Malá značka "BETA 0.9" do pravého horního rohu. */
    private fun betaZnacka() = TextView(this).apply {
        text = if (verze.startsWith("NG")) "NEXT GEN ${verze.removePrefix("NG").trim()}" else "BETA $verze"
        textSize = 15f * SKALA
        typeface = Typeface.DEFAULT_BOLD
        letterSpacing = 0.15f
        setTextColor(CERVENA)
        background = GradientDrawable().apply {
            setColor(Color.TRANSPARENT); cornerRadius = 999f
            setStroke((2 * resources.displayMetrics.density).toInt(), CERVENA)
        }
        setPadding(dp(16), dp(4), dp(16), dp(4))
    }

    /** Tlačítko OK na uvítání (výběr ovladačem rovnou na něm). */
    private var okBtn: View? = null

    // ------------------------------------------------------------------ výběr jazyka

    private fun ukazJazyk() {
        obrazovka = "jazyk"
        var vybrany = nast.jazyk?.takeIf { it in AKTIVNI_JAZYKY } ?: "cs"
        val sloupec = svisle().apply { gravity = Gravity.CENTER_HORIZONTAL }
        sloupec.addView(nadpisLogo())
        sloupec.addView(text(Texty.t(vybrany, "vyberJazyk"), 30f, Color.WHITE, tucne = true).apply { gravity = Gravity.CENTER })
        val popis = text(Texty.t(vybrany, "vyberJazykPopis"), 18f, TEXT2).apply { gravity = Gravity.CENTER }
        sloupec.addView(popis, odsazeni(top = 6, bottom = 20))

        val mrizka = svisle()
        val polozky = mutableListOf<TextView>()
        lateinit var pokracovat: TextView
        fun obnov() {
            polozky.forEachIndexed { i, v ->
                val j = Texty.JAZYKY[i]
                val aktivni = j.kod in AKTIVNI_JAZYKY
                v.text = "${j.vlajka}   ${j.nazev}" + when {
                    !aktivni -> "   · " + Texty.t(vybrany, "brzy")
                    j.kod == vybrany -> "      ✔"
                    else -> ""
                }
                v.background = vyber(KARTA, if (j.kod == vybrany) CERVENA else null)
                // zatím jen čeština a slovenština – ostatní šedé, nejdou vybrat
                v.alpha = if (aktivni) 1f else 0.35f
                v.isFocusable = aktivni
                v.isClickable = aktivni
            }
            pokracovat.text = Texty.t(vybrany, "pokracovat")
        }
        // dva sloupce jazyků
        Texty.JAZYKY.chunked(if (telefon) Texty.JAZYKY.size else 4).let { sloupce ->
            val radek = vodorovne()
            sloupce.forEach { cast ->
                val s = svisle()
                cast.forEach { j ->
                    val v = tlacitko("", 22f) {
                        if (j.kod !in AKTIVNI_JAZYKY) return@tlacitko
                        vybrany = j.kod
                        obnov()
                        sloupec.getChildAt(1).let { (it as TextView).text = Texty.t(vybrany, "vyberJazyk") }
                        popis.text = Texty.t(vybrany, "vyberJazykPopis")
                    }.apply { gravity = Gravity.CENTER_VERTICAL; setPadding(dp(24), dp(14), dp(24), dp(14)) }
                    polozky += v
                    s.addView(v, LinearLayout.LayoutParams(if (telefon) ViewGroup.LayoutParams.MATCH_PARENT else dp(330), ViewGroup.LayoutParams.WRAP_CONTENT).apply { setMargins(dp(8), dp(6), dp(8), dp(6)) })
                }
                radek.addView(s)
            }
            mrizka.addView(radek)
        }
        sloupec.addView(mrizka)
        pokracovat = tlacitkoCervene("") {
            nast.jazyk = vybrany
            // první spuštění: po výběru jazyka uvítání v tom jazyce
            ukazHlavni()
        }
        sloupec.addView(pokracovat, LinearLayout.LayoutParams(if (telefon) ViewGroup.LayoutParams.MATCH_PARENT else dp(680), ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = dp(20) })
        obnov()
        nastavObsah(sloupec, sirka = if (telefon) ViewGroup.LayoutParams.MATCH_PARENT else ViewGroup.LayoutParams.WRAP_CONTENT)
        polozky[Texty.JAZYKY.indexOfFirst { it.kod == vybrany }.coerceAtLeast(0)].requestFocus()
    }

    // ------------------------------------------------------------------ hlavní obrazovka

    /** Pruh „Stav“: nadpis, pod ním podrobnost, vlevo kolečko / točící se načítání. */
    private lateinit var stavText: TextView
    private var stavPodtext: TextView? = null
    private var stavIkona: TextView? = null
    private var stavNacitani: View? = null
    private var stavVypln: View? = null
    /** Televize: malá nápověda vpravo v pruhu Stav („Zmáčkni OK pro vypnutí“). */
    private var stavOkNapoveda: TextView? = null
    private lateinit var stavKarta: FrameLayout
    private var stavUrovenPosledni: UrovenSpojeni? = null
    private var stavAnimace: android.animation.ValueAnimator? = null
    private var stavPodil = 0f
    /** Poslední použité barvy pruhu (pozadí, rámeček, nadpis) – odsud se „zhasíná“. */
    private var stavBarvy: Triple<Int, Int, Int>? = null
    private var stavZhasina: android.animation.ValueAnimator? = null

    // řádky konzolí (rozsvítí se ta, ke které se připojuje)
    private var psRadek: LinearLayout? = null
    private var psStav: TextView? = null
    private var xboxRadekBox: LinearLayout? = null
    private var xboxStav: TextView? = null

    private val ZELENA_SVETLA = Color.parseColor("#3CFF6E")
    private val ZELENA_TMAVA = Color.parseColor("#0F3D1E")
    private val ZELENA_RAMECEK = Color.parseColor("#22C55E")
    private val ZLUTA = Color.parseColor("#FFC24B")
    private val CERVENA_SVETLA = Color.parseColor("#FF6B70")

    /** Velikost písma: televize podle návrhu 0.22, telefon jako dřív. */
    private fun pismo(tv: Float, tel: Float) = if (telefon) tel else tv

    private fun ukazHlavni() {
        zastavServer()
        // Active phone reception stays in the background; its tile opens it explicitly.
        obrazovka = "hlavni"
        posledniZpet = null
        vykreslenePovoleni = if (telefon) null else Settings.canDrawOverlays(this)
        if (vykreslenePovoleni == true) potvrdPovoleni()
        vykreslenyPreklad = if (telefon) null else stavPrekladuProMenu()
        stavUrovenPosledni = null
        stavAnimace?.cancel(); stavAnimace = null
        stavZhasina?.cancel(); stavZhasina = null
        stavBarvy = null
        stavPodil = 0f

        // ---------- logo (OK = diagnostika, podržení OK = diagnostika s vývojem)
        val logoBox = FrameLayout(this).apply {
            isFocusable = true
            isClickable = true
            background = vyber(Color.TRANSPARENT, radius = 18f)
            setPadding(dp(8), dp(6), dp(8), dp(6))
            addView(ImageView(this@MainActivity).apply {
                setImageResource(R.drawable.logo)
                adjustViewBounds = true
            }, FrameLayout.LayoutParams(dp(if (telefon) 78 else 100), ViewGroup.LayoutParams.WRAP_CONTENT))
            setOnClickListener { Zaznam.ukaz(this@MainActivity) }
            setOnLongClickListener { Zaznam.ukaz(this@MainActivity, sVyvojem = true); true }
        }
        val logoRadek = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
        logoRadek.addView(logoBox)
        // Product identity is shared between Android phone and Google TV.
        // The icon still opens diagnostics on OK / long press.
        logoRadek.addView(svisle().apply {
            addView(text("GameLingo", pismo(31f, 28f), Color.WHITE, tucne = true))
            addView(text("Hraj. Rozuměj.", pismo(13f, 15f),
                Color.parseColor("#94A3B8")), odsazeni(top = 3))
        }, LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WRAP_CONTENT,
            ViewGroup.LayoutParams.WRAP_CONTENT
        ).apply { leftMargin = dp(10) })
        if (!telefon) {
            // po najetí na logo se vedle ukáže, co OK udělá
            val popisLoga = svisle().apply { visibility = View.INVISIBLE }
            popisLoga.addView(text(t("diagNadpis"), 21f, Color.WHITE, tucne = true).apply { letterSpacing = 0.1f })
            popisLoga.addView(text(t("diagLogoOk"), 15f, ZLUTA, tucne = true), odsazeni(top = 2))
            logoRadek.addView(popisLoga, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { leftMargin = dp(18) })
            logoBox.setOnFocusChangeListener { _, maFokus -> popisLoga.visibility = if (maFokus) View.VISIBLE else View.INVISIBLE }
        }

        // GameLingo permission card: only visible while subtitle overlay is unavailable.
        var povolitBtn: View? = null
        val povoleni: View? = if (!telefon && vykreslenePovoleni == false) {
            vodorovne().apply {
                gravity = Gravity.CENTER_VERTICAL
                background = GameLingoTVUi.panel(this@MainActivity)
                clipChildren = false
                clipToPadding = false
                setPadding(dp(16), dp(10), dp(16), dp(10))
                val txt = svisle().apply {
                    addView(GameLingoTVUi.title(this@MainActivity,
                        GameLingoLanguages.ui(this@MainActivity, "Vyžaduje povolení překryvu"), 19f))
                    addView(GameLingoTVUi.title(this@MainActivity, t("povolitChybi"), 15f, muted = true),
                        odsazeni(top = 3))
                    addView(GameLingoTVUi.title(this@MainActivity, t("povolitJak"), 13f, muted = true),
                        odsazeni(top = 3))
                }
                addView(txt, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
                    .apply { rightMargin = dp(16) })
                val btn = GameLingoTVUi.action(this@MainActivity, t("povolitBtn"), primary = true) {
                    pozadejOPovoleni()
                }.apply { id = View.generateViewId() }
                povolitBtn = btn
                addView(btn, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT))
            }
        } else null

        // ---------- jazyk
        val j = Texty.JAZYKY.firstOrNull { it.kod == jazyk } ?: Texty.JAZYKY[0]
        val jazykKarta = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
            background = zaobleni(KARTA, 18f)
            setPadding(dp(15), dp(12), dp(15), dp(12))
        }
        val jazykTexty = if (telefon) svisle() else vodorovne().apply { gravity = Gravity.BOTTOM }
        jazykTexty.addView(text("${j.vlajka}  ${j.nazev}", pismo(16f, 21f), Color.WHITE).jedenRadek(),
            if (telefon) plnaSirka() else LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        jazykTexty.addView(text(t("zdrojKratce"), pismo(11.5f, 14f), TEXT2),
            LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                if (telefon) topMargin = dp(2) else leftMargin = dp(8)
            })
        jazykKarta.addView(jazykTexty, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        jazykKarta.addView(tlacitkoSede(t("tvZmenitKratce")) { ukazJazyk() })

        // ---------- stav (pruh, který se při připojování plní zeleně)
        stavKarta = FrameLayout(this).apply {
            clipToOutline = true // zelená výplň se drží zaoblených rohů
            if (!telefon) {
                // televize: OK na pruhu zapne / pozastaví překlad (jako dřív)
                isFocusable = true
                setOnClickListener { prepniPreklad() }
            }
        }
        stavVypln = View(this).apply { setBackgroundColor(Color.parseColor("#4D22C55E")) }
        stavKarta.addView(stavVypln, FrameLayout.LayoutParams(0, ViewGroup.LayoutParams.MATCH_PARENT))
        val stavObsah = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(16), dp(13), dp(16), dp(13))
        }
        val ikony = FrameLayout(this)
        stavIkona = kolecko("✓", ZELENA_SVETLA, ZELENA_TMAVA).also { ikony.addView(it) }
        stavNacitani = android.widget.ProgressBar(this).apply {
            isIndeterminate = true
            indeterminateTintList = android.content.res.ColorStateList.valueOf(ZELENA_SVETLA)
            visibility = View.GONE
        }.also { ikony.addView(it, FrameLayout.LayoutParams(dp(26), dp(26), Gravity.CENTER)) }
        stavObsah.addView(ikony, LinearLayout.LayoutParams(dp(28), dp(28)))
        val stavTexty = svisle()
        stavText = text("", pismo(19f, 20f), Color.WHITE, tucne = true)
        stavPodtext = text("", pismo(12.5f, 15f), Color.parseColor("#D8D8E0")).apply {
            maxLines = 3
            ellipsize = android.text.TextUtils.TruncateAt.END
        }
        stavTexty.addView(stavText.jedenRadek(), plnaSirka())
        stavTexty.addView(stavPodtext, odsazeni(top = 2))
        stavObsah.addView(stavTexty, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { leftMargin = dp(14) })
        // televize: OK na pruhu překlad vypne / zapne – ať to lidi vědí
        stavOkNapoveda = if (telefon) null else text("", 12.5f, ZLUTA, tucne = true).apply {
            gravity = Gravity.END or Gravity.CENTER_VERTICAL
            maxLines = 2
            visibility = View.GONE
        }.also { stavObsah.addView(it, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { leftMargin = dp(12) }) }
        stavKarta.addView(stavObsah, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.CENTER_VERTICAL))
        val stavRadek = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
        stavRadek.addView(stavKarta, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MATCH_PARENT, 1f))
        // obě konzole spárované a zapnuté → malé červené tlačítko na přepnutí (po najetí bílý rámeček)
        prepnoutBtn = tlacitko("", pismo(14f, 18f)) { prepniKonzoli() }.apply {
            typeface = Typeface.DEFAULT_BOLD
            gravity = Gravity.CENTER
            background = vyber(CERVENA, radius = 999f)
            setPadding(dp(20), dp(12), dp(20), dp(12))
            visibility = View.GONE
        }
        stavRadek.addView(prepnoutBtn, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { leftMargin = dp(12) })

        // ---------- konzole
        val konzole = karta()
        val xbox = XboxUcet.konzole(this)
        psRadek = radekKonzole("PlayStation", udaje.sparovano, isPs = true) {
            if (telefon) ukazPripojeni() else upozorneniPredPrihlasenim()
        }.also { konzole.addView(it) }
        pripojitBtn = psRadek?.getChildAt(1)
        xboxRadekBox = radekKonzole("Xbox", xbox != null, isPs = false) {
            if (telefon) ukazPripojeniXbox() else upozorneniPredPrihlasenim(xbox = true)
        }.also { konzole.addView(it, odsazeni(top = 8)) }
        // ---------- co překládat
        val co = karta()
        co.addView(prepinac(t("dialogy"), { nast.dialogy }, { nast.dialogy = it }, t("ano"), t("ne"), t("dialogyPopis")))
        if (!telefon) {
            co.addView(cara())
            co.addView(prepinac(t("prekryvat"), { nast.prekryvat }, { nast.prekryvat = it }, t("ano"), t("ne"), t("prekryvatPopis")))
        }
        co.addView(cara())
        // menu a nápovědy se nepřekládají samy – v mobilní aplikaci si je každý přeloží žlutým rámečkem (Text)
        nast.napovedy = false
        run {
            val r = svisle()
            r.addView(text(t("napovedy"), pismo(16f, 20f), Color.WHITE).jedenRadek(), plnaSirka())
            r.addView(text(if (telefon) t("napovedyTelefon") else t("napovedyJenMobil"), pismo(12f, 15f), TEXT2), odsazeni(top = 2))
            co.addView(r)
        }

        // ---------- tip a poděkování (Chiaki / chiaki-ng, AGPLv3 – musí zůstat)
        val tip = text(t("tipPripojeni"), pismo(12.5f, 15f), TEXT2).apply {
            gravity = Gravity.CENTER
            setLineSpacing(0f, 1.3f)
        }
        val zasluhy = text(t("zasluhy"), pismo(11f, 13f), TEXT2).apply {
            gravity = Gravity.CENTER
            setLineSpacing(0f, 1.25f)
            alpha = 0.85f
        }

        var dlazdiceTv: View? = null
        var dlazdiceTel: View? = null
        val obsah = svisle()
        if (telefon) {
            obsah.addView(logoRadek, odsazeni(bottom = 14))
            obsah.addView(stavRadek, odsazeni(bottom = 20))
            obsah.addView(sekce("Herní konzole"))
            obsah.addView(konzole, odsazeni(bottom = 20))
            obsah.addView(sekce("Jazyk překladu"))
            obsah.addView(jazykKarta, odsazeni(bottom = 20))
            obsah.addView(sekce("Kam zobrazit titulky"))
            obsah.addView(kartaVystupuTv(), odsazeni(bottom = 20))
            obsah.addView(sekce("Co překládat"))
            obsah.addView(co, odsazeni(bottom = 22))
            obsah.addView(text(t("hratZmackni"), 19f, ZLUTA, tucne = true).apply { gravity = Gravity.CENTER }, odsazeni(bottom = 8))
            obsah.addView(tlacitkoCervene(t("hratBtn")) {
                if (nejakaKonzole) startActivity(Intent(this, TelefonActivity::class.java)) else ukazPripojeni()
            }.apply { textSize = 28f * SKALA; setPadding(dp(28), dp(18), dp(28), dp(18)) })
            obsah.addView(tip, odsazeni(top = 16))
            obsah.addView(zasluhy, odsazeni(top = 10))
            obnovTvKartu()
        } else {
            // Original GameLingo ten-foot UI, never a recoloured upstream menu.
            obsah.background = GameLingoVisualKit.pageBackground(this)
            val hlava = vodorovne().apply {
                gravity = Gravity.CENTER_VERTICAL
                clipChildren = false
            }
            hlava.addView(GameLingoTVUi.brand(this),
                LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            hlava.addView(GameLingoHelp.newsButton(this),
                GameLingoHelp.layout(this, dp(48), dp(48)))
            hlava.addView(GameLingoHelp.button(this, "home"),
                GameLingoHelp.layout(this, dp(48), dp(48)))
            obsah.addView(hlava, odsazeni(bottom = 12))
            povoleni?.let { obsah.addView(it, odsazeni(bottom = 13)) }

            obsah.addView(GameLingoTVUi.title(this,
                GameLingoLanguages.ui(this, "Hraj. Rozuměj."), 28f), odsazeni(bottom = 4))
            obsah.addView(GameLingoTVUi.title(this,
                GameLingoLanguages.ui(this, "Vyber způsob překladu nebo spravuj svá zařízení."),
                16f, muted = true), odsazeni(bottom = 12))

            obsah.addView(GameLingoTVUi.title(this, GameLingoLanguages.ui(this, "ZPŮSOB PŘEKLADU"), 16f).apply {
                setTextColor(Color.parseColor("#02D6FF"))
            }, odsazeni(bottom = 10))
            dlazdiceTel = GameLingoTVUi.tile(
                this, "▣", GameLingoLanguages.ui(this, "Překlad z telefonu"),
                if (PrijemService.bezi) GameLingoLanguages.ui(this, "Příjem běží · otevřít párování a stav") else GameLingoLanguages.ui(this, "Spustit příjem a párování telefonu.")
            ) {
                if (!android.provider.Settings.canDrawOverlays(this)) pozadejOPovoleni()
                else if (PrijemService.bezi) ukazPrijem() else hratSTelefonem()
            }
            dlazdiceTv = GameLingoTVUi.tile(
                this, "▤", GameLingoLanguages.ui(this, "Přímo na TV"),
                GameLingoLanguages.ui(this, "Xbox, PlayStation nebo aplikace přímo na televizoru.")
            ) {
                if (!android.provider.Settings.canDrawOverlays(this)) pozadejOPovoleni()
                else vyberZdrojTelevize()
            }
            dlazdiceTel.id = View.generateViewId()
            dlazdiceTv.id = View.generateViewId()
            dlazdiceTel.nextFocusRightId = dlazdiceTv.id
            dlazdiceTv.nextFocusLeftId = dlazdiceTel.id
            val volby = vodorovne().apply {
                clipChildren = false
                clipToPadding = false
                setPadding(dp(8), dp(7), dp(8), dp(8))
            }
            volby.addView(dlazdiceTel,
                LinearLayout.LayoutParams(0, dp(130), 1f).apply {
                rightMargin = dp(20)
            })
            volby.addView(dlazdiceTv,
                LinearLayout.LayoutParams(0, dp(130), 1f))
            obsah.addView(volby, odsazeni(bottom = 5))
            // The two actions are aligned with the two source cards, not one full-width button.
            val stahnoutMobil = GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Stáhnout aplikaci")) {
                GameLingoMobileDownloads.show(this)
            }.apply {
                id = View.generateViewId()
                setCompoundDrawablesWithIntrinsicBounds(GameLingoVisualKit.iconDrawable("download",Color.WHITE,dp(23)),null,null,null)
            }
            val spravaZarizeni = GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Zařízení")) {
                GameLingoDeviceCenter.show(this,
                    onXbox = { ukazPripojeniXbox() },
                    onPlayStation = { ukazPripojeni() },
                    onTV = { if (telefon) vyberVystupTv() else if (android.provider.Settings.canDrawOverlays(this)) {
                        if (PrijemService.bezi) ukazPrijem() else hratSTelefonem()
                    } else pozadejOPovoleni() },
                    onUpdated = { ukazHlavni() })
            }.apply {
                id = View.generateViewId()
                setCompoundDrawablesWithIntrinsicBounds(GameLingoVisualKit.iconDrawable("display.2",Color.WHITE,dp(23)),null,null,null)
            }
            val sourceActions = vodorovne().apply {
                clipChildren=false;clipToPadding=false
                setPadding(dp(8),dp(2),dp(8),dp(8))
                addView(stahnoutMobil,LinearLayout.LayoutParams(0,ViewGroup.LayoutParams.WRAP_CONTENT,1f).apply{rightMargin=dp(20)})
                addView(spravaZarizeni,LinearLayout.LayoutParams(0,ViewGroup.LayoutParams.WRAP_CONTENT,1f))
            }
            dlazdiceTel.nextFocusDownId=stahnoutMobil.id
            dlazdiceTv.nextFocusDownId=spravaZarizeni.id
            stahnoutMobil.nextFocusUpId=dlazdiceTel.id
            spravaZarizeni.nextFocusUpId=dlazdiceTv.id
            stahnoutMobil.nextFocusRightId=spravaZarizeni.id
            spravaZarizeni.nextFocusLeftId=stahnoutMobil.id
            obsah.addView(sourceActions, odsazeni(bottom = 9))
            // The device centre is inserted here by wire_android_devices.py.

            // Only real saved devices, never setup placeholders under "Moje konzole".
            val savedPS = GameLingoPlayStationConsoles.list(this)
            val devicePrefs = getSharedPreferences("gamelingo_devices", MODE_PRIVATE)
            val hiddenXboxIds = devicePrefs.getStringSet("hiddenXboxIds", emptySet()).orEmpty()
            val savedXbox = XboxUcet.konzole(this)?.takeIf {
                XboxUcet.prihlasen(this) && it.first !in hiddenXboxIds
            }
            val hasLegacyPS = savedPS.isEmpty() && udaje.sparovano
            val consoleCards = mutableListOf<View>()
            for (ps in savedPS) {
                consoleCards.add(GameLingoTVUi.tile(this,"PS",GameLingoDeviceCenter.consoleName(this,"ps",ps.ip,ps.name),ps.type+" · "+GameLingoLanguages.ui(this, "Uložená konzole")) {
                    vyberPrimouPS()
                })
            }
            if (hasLegacyPS) consoleCards.add(GameLingoTVUi.tile(this,"PS","PlayStation",GameLingoLanguages.ui(this, "Uložená konzole")) {
                vyberPrimouPS()
            })
            savedXbox?.let { xbox ->
                consoleCards.add(GameLingoTVUi.tile(this,"ⓧ",GameLingoDeviceCenter.consoleName(this,"xbox",xbox.first,xbox.second),"Xbox · "+GameLingoLanguages.ui(this, "Uložená konzole")) {
                    vyberPrimyXbox()
                })
            }
            if (consoleCards.isNotEmpty()) {
                obsah.addView(GameLingoTVUi.title(this,GameLingoLanguages.ui(this, "MOJE KONZOLE"),16f).apply {
                    setTextColor(Color.parseColor("#02D6FF"))
                },odsazeni(top=10,bottom=7))
                consoleCards.chunked(2).forEach { group ->
                    val row=vodorovne().apply {
                        clipChildren=false;clipToPadding=false
                        setPadding(dp(8),dp(5),dp(8),dp(7))
                    }
                    group.forEachIndexed { i, card ->
                        row.addView(card,LinearLayout.LayoutParams(0,dp(123),1f).apply {
                            if(i<group.lastIndex) rightMargin=dp(20)
                        })
                    }
                    obsah.addView(row,odsazeni(bottom=6))
                }
            } else {
                obsah.addView(GameLingoTVUi.title(this,GameLingoLanguages.ui(this, "Zatím nemáš přidanou žádnou konzoli."),17f,muted=true),
                    odsazeni(top=9,bottom=12))
            }

            // Genuine state, never imply that a saved device is connected.
            val statusy = vodorovne().apply {
                setPadding(dp(7), dp(5), dp(7), dp(5))
            }
            statusy.addView(GameLingoTVUi.statusPill(this, GameLingoLanguages.ui(this, "Konzole"),
                if (RemotePlayService.aktivni) GameLingoLanguages.ui(this, "Remote Play běží")
                else if (consoleCards.isNotEmpty()) GameLingoLanguages.ui(this, "Uložená · nepřipojena") else GameLingoLanguages.ui(this, "Nepřidána"),
                RemotePlayService.aktivni),
                LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
                    .apply { rightMargin = dp(11) })
            statusy.addView(GameLingoTVUi.statusPill(this, GameLingoLanguages.ui(this, "Překryv titulků"),
                if (vykreslenePovoleni == true) GameLingoLanguages.ui(this, "Povolen")
                else GameLingoLanguages.ui(this, "Vyžaduje povolení"),
                vykreslenePovoleni == true),
                LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            obsah.addView(statusy, odsazeni(bottom = 11))
            if (vykreslenyPreklad?.first == true) {
                obsah.addView(GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Zastavit překlad")) {
                    nabidniZastaveniPrekladu()
                }, odsazeni(bottom = 8))
            }
            obsah.addView(GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Nastavení")) {
                GameLingoTVSettings.show(this,
                    onDevices = {
                        GameLingoDeviceCenter.show(this, onXbox = { ukazPripojeniXbox() },
                            onPlayStation = { ukazPripojeni() }, onTV = {
                                if (!android.provider.Settings.canDrawOverlays(this)) pozadejOPovoleni()
                                else if (PrijemService.bezi) ukazPrijem() else hratSTelefonem()
                            },
                            onUpdated = { ukazHlavni() })
                    }, onUpdate = { ukazHlavni() })
            }, odsazeni(bottom = 8))
            obsah.addView(GameLingoTVUi.title(this,
                GameLingoLanguages.ui(this, "Ovládání: šipky pro výběr • OK potvrdit • Zpět pro návrat"),
                14f, muted = true).apply { gravity = Gravity.CENTER })

            povolitBtn?.let { permissionAction ->
                permissionAction.nextFocusDownId = dlazdiceTel.id
                dlazdiceTel.nextFocusUpId = permissionAction.id
                dlazdiceTv.nextFocusUpId = permissionAction.id
            }

        }
        nastavObsah(obsah, sirka = ViewGroup.LayoutParams.MATCH_PARENT)

        // automaticky spustit, když je vše připravené a uživatel překlad nevypnul
        if (!telefon && !PrijemService.bezi && !GameLingoScreenTranslationService.running && nejakaKonzole && Settings.canDrawOverlays(this) && AutoStart.jeZapnuto(this) && !RemotePlayService.aktivni) {
            val up = getSharedPreferences("uspora", MODE_PRIVATE)
            if (up.getBoolean("padlo", false) && prefsBeta.getString("rezimHry", "tv") == "tv") {
                // minule v režimu „Jen televize“ spadla → nepřipojovat se samo dokola, zeptat se
                up.edit().putBoolean("padlo", false).putBoolean("slaba", true).putBoolean("varovat", true).putBoolean("rychla", false).apply()
                varovaniSlabaTv(t("padloNadpis"), t("padloText"))
            } else {
                up.edit().putBoolean("padlo", false).apply()
                RemotePlayService.spustVse(this)
            }
        }
        obnovStav()
        ui.removeCallbacks(obnova)
        ui.postDelayed(obnova, 1000)
        if (!telefon) {
            // chybí povolení → ovladač rovnou na „Povolit“, jinak na naposledy zvolený způsob hraní
            if (povolitBtn != null) povolitBtn?.requestFocus()
            else (if (jeSlabaTv() || prefsBeta.getString("rezimHry", "tv") == "tel") dlazdiceTel else dlazdiceTv)?.requestFocus()
        }
    }

    /** Telefon: karta „Kde chceš titulky?“ (televize / jen tady) – obsah jako dřív. */
    private fun kartaVystupuTv(): View {
        val vystup = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
            background = vyber(KARTA, radius = 18f)
            minimumHeight = dp(88)
            setPadding(dp(22), dp(16), dp(22), dp(16))
            isFocusable = true
            setOnClickListener { vyberVystupTv() }
        }
        val popis = svisle()
        tvNazev = text("", 21f, Color.WHITE, tucne = true).apply {
            maxLines = 2
            ellipsize = android.text.TextUtils.TruncateAt.END
        }.also { popis.addView(it) }
        tvPlatforma = text("", 14f, TEXT2).also { popis.addView(it, odsazeni(top = 4)) }
        tvStav = text("", 15f, TEXT2).also { popis.addView(it, odsazeni(top = 6)) }
        popis.addView(LgDevModeView(this) {
            val p = TvProfily(this)
            if (p.pouzeTelefon && Propojeni.Vysilac.cilIp == null) null
            else (if (Propojeni.Vysilac.cilIp != null) TvProfily.aktivniId else p.posledniId)?.let { p.najdi(it) }
        })
        vystup.addView(popis, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { rightMargin = dp(16) })
        vystup.addView(tlacitkoSede(t("tvZmenitKratce")) { vyberVystupTv() })
        return vystup
    }

    /** Řádek konzole: název, stav (rozsvítí se zeleně, když je připravená) a tlačítko. */
    private fun radekKonzole(nazev: String, sparovano: Boolean, isPs: Boolean, akce: () -> Unit): LinearLayout {
        val radek = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(14), dp(10), dp(12), dp(10))
        }
        val nazevStav = if (telefon) svisle() else vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
        val jmeno = text("🎮  $nazev", pismo(16f, 21f), Color.WHITE).jedenRadek()
        val stav = text("", pismo(16f, 16f), TEXT2, tucne = true).jedenRadek()
        nazevStav.addView(jmeno, if (telefon) plnaSirka() else LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        nazevStav.addView(stav, (if (telefon) plnaSirka() else LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)).apply {
            if (telefon) topMargin = dp(2) else leftMargin = dp(8)
        })
        radek.addView(nazevStav, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { rightMargin = dp(10) })
        radek.addView(if (sparovano) tlacitkoSede(t("konZnovu"), akce) else tlacitkoZeleneMale(t("pripojit"), akce))
        if (isPs) psStav = stav else xboxStav = stav
        return radek
    }

    /** Nastaví vzhled řádku konzole: "ready" (zelený), "wait" (průhledně zelený rámeček), "chyba", "neutral", "off". */
    private fun vzhledKonzole(radek: LinearLayout?, stav: TextView?, druh: String, popis: String) {
        radek ?: return; stav ?: return
        val jmeno = ((radek.getChildAt(0) as? LinearLayout)?.getChildAt(0) as? TextView)
        stav.text = if (telefon) popis.replaceFirstChar { it.uppercase() } else "· $popis"
        when (druh) {
            "ready" -> { radek.background = zaobleni(ZELENA_TMAVA, 14f, ZELENA_RAMECEK); stav.setTextColor(ZELENA_SVETLA); jmeno?.setTextColor(Color.WHITE) }
            "wait" -> { radek.background = zaobleni(Color.parseColor("#172033"), 14f, Color.parseColor("#7322C55E")); stav.setTextColor(Color.parseColor("#9FE8B4")); jmeno?.setTextColor(Color.WHITE) }
            "chyba" -> { radek.background = zaobleni(Color.parseColor("#2A1214"), 14f, Color.parseColor("#FF4A50")); stav.setTextColor(CERVENA_SVETLA); jmeno?.setTextColor(Color.WHITE) }
            "neutral" -> { radek.background = zaobleni(Color.parseColor("#172033"), 14f); stav.setTextColor(TEXT2); jmeno?.setTextColor(Color.WHITE) }
            else -> { radek.background = zaobleni(Color.parseColor("#172033"), 14f); stav.setTextColor(Color.parseColor("#8A8A96")); jmeno?.setTextColor(Color.parseColor("#8A8A96")) }
        }
        stav.typeface = if (druh == "off" || druh == "neutral") Typeface.DEFAULT else Typeface.DEFAULT_BOLD
    }

    /** Buňka mřížky: nadpis a pod ním obsah, který se natáhne na výšku řádku. */
    private fun bunka(nadpis: String, obsah: View) = svisle().apply {
        clipChildren = false; clipToPadding = false
        addView(sekceMala(nadpis))
        addView(obsah, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
    }

    /** Řádek mřížky na televizi: vlevo a vpravo stejně vysoké buňky (vpravo o trochu širší). */
    private fun radekMrizky(vlevo: View, vpravo: View) = vodorovne().apply {
        clipChildren = false; clipToPadding = false
        addView(vlevo, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MATCH_PARENT, 1f).apply { rightMargin = dp(40) })
        addView(vpravo, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MATCH_PARENT, 1.1f))
    }

    private fun cara() = View(this).apply { setBackgroundColor(Color.parseColor("#2A3850")) }.also {
        it.layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 1).apply { setMargins(0, dp(9), 0, dp(9)) }
    }

    /** Kulaté kolečko se znakem (✓ / ! / •). */
    private fun kolecko(znak: String, barva: Int, barvaZnaku: Int) = TextView(this).apply {
        text = znak
        textSize = 14f * SKALA
        typeface = Typeface.DEFAULT_BOLD
        gravity = Gravity.CENTER
        setTextColor(barvaZnaku)
        background = zaobleni(barva, 999f)
        layoutParams = FrameLayout.LayoutParams(dp(26), dp(26), Gravity.CENTER)
    }

    /**
     * Text vždy na jednom řádku – na úzkém displeji se písmo samo zmenší (místo zalomení „An/o“).
     * Funguje jen tam, kde má text danou šířku (MATCH_PARENT nebo váha v řádku).
     */
    private fun <T : TextView> T.jedenRadek(): T = apply {
        maxLines = 1
        val sp = (textSize / resources.displayMetrics.scaledDensity).toInt()
        setAutoSizeTextTypeUniformWithConfiguration(minOf(8, sp - 1).coerceAtLeast(6), sp.coerceAtLeast(9), 1, android.util.TypedValue.COMPLEX_UNIT_SP)
    }

    private fun plnaSirka() = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT)

    /** Šedé zaoblené tlačítko (Změnit, Znovu připojit). */
    private fun tlacitkoSede(s: String, akce: () -> Unit) = tlacitko(s, pismo(14f, 18f), akce).apply {
        maxLines = 1
        gravity = Gravity.CENTER
        background = vyber(Color.parseColor("#2A2B36"), radius = 999f)
        setPadding(dp(18), dp(9), dp(18), dp(9))
    }

    private fun tlacitkoZeleneMale(s: String, akce: () -> Unit) = tlacitkoZelene(s, akce).apply {
        maxLines = 1
        if (!telefon) { textSize = 14f * SKALA; setPadding(dp(18), dp(9), dp(18), dp(9)) }
    }

    /** Nadpis sekce na hlavní obrazovce (na televizi o něco menší, ať se vše vejde). */
    private fun sekceMala(s: String) = sekce(s).apply { if (!telefon) textSize = 18f * SKALA }

    private fun obnovStav() {
        obnovTvKartu()
        if (!::stavText.isInitialized) return
        val sluzba = RemotePlayService.aktivni
        val spojeni = if (!nejakaKonzole) PrehledSpojeni("stavNesparovano", UrovenSpojeni.VYPNUTO)
            else RemotePlayService.prehledSpojeni()
        val chybaPrekryvu = if (!telefon && sluzba) OverlayService.chyba else null
        // na čem se hraje: připojeno → podle spojení, jinak podle volby
        val hrajuXbox = if (RemotePlayService.bezi || sluzba) RemotePlayService.naXboxu else RemotePlayService.preferXbox(this)
        val xboxSparovan = XboxUcet.konzole(this) != null
        // konzole, kterou pruh ukazuje (když je spárovaná jen jedna, tak ta)
        val naXboxu = when {
            !udaje.sparovano && xboxSparovan -> true
            udaje.sparovano && !xboxSparovan -> false
            else -> hrajuXbox
        }
        // telefon hraje v obrazovce Hrát – tady spárovaná konzole = připravená ke hraní
        val uroven = when {
            chybaPrekryvu != null -> UrovenSpojeni.CHYBA
            telefon && nejakaKonzole && !sluzba -> UrovenSpojeni.OK
            else -> spojeni.uroven
        }
        val podrobnosti = Texty.spojeni(nast.jazykNeboCs, spojeni) + chybaPrekryvu?.let {
            "\n" + Texty.spojeni(nast.jazykNeboCs, it)
        }.orEmpty()
        val (nadpis, podtext) = when (uroven) {
            UrovenSpojeni.OK -> t(if (naXboxu) "banOkXbox" else "banOkPs") to t("banOkText")
            UrovenSpojeni.CEKANI -> t(if (naXboxu) "banCekaXbox" else "banCekaPs") to podrobnosti
            UrovenSpojeni.CHYBA -> t(if (naXboxu) "banChybaXbox" else "banChybaPs") to podrobnosti
            else -> t(spojeni.klic) to ""
        }
        stavText.text = nadpis
        // nápověda: běží → „OK = vypnout“; vypnuto/pozastaveno už říká nadpis („zapni OK“)
        stavOkNapoveda?.let { n ->
            val bezi = nejakaKonzole && sluzba && !RemotePlayService.pozastaveno
            n.text = t("stavOkVypnout")
            n.visibility = if (bezi) View.VISIBLE else View.GONE
        }
        stavPodtext?.text = podtext
        stavPodtext?.visibility = if (podtext.isBlank()) View.GONE else View.VISIBLE

        val (pozadi, ramecek, barvaNadpisu) = when (uroven) {
            UrovenSpojeni.OK -> Triple(ZELENA_TMAVA, ZELENA_RAMECEK, ZELENA_SVETLA)
            UrovenSpojeni.CEKANI -> Triple(Color.parseColor("#14171A"), Color.parseColor("#8022C55E"), Color.WHITE)
            UrovenSpojeni.CHYBA -> Triple(Color.parseColor("#3A1012"), Color.parseColor("#FF4A50"), CERVENA_SVETLA)
            else -> Triple(KARTA, Color.parseColor("#2A3850"), Color.WHITE)
        }
        fun nastavBarvy(p: Int, r: Int, n: Int) {
            stavText.setTextColor(n)
            stavKarta.background = StateListDrawable().apply {
                addState(intArrayOf(android.R.attr.state_focused), zaobleni(p, 18f, Color.WHITE))
                addState(intArrayOf(), zaobleni(p, 18f, r))
            }
        }
        // vypnutí z běžícího stavu → pruh pomalu zhasne (jako když se stmívá světlo)
        val predchozi = stavBarvy
        val zhasnout = !telefon && uroven == UrovenSpojeni.VYPNUTO && predchozi != null &&
            (stavUrovenPosledni == UrovenSpojeni.OK || stavUrovenPosledni == UrovenSpojeni.CEKANI)
        if (zhasnout && predchozi != null) {
            stavZhasina?.cancel()
            val argb = android.animation.ArgbEvaluator()
            stavVypln?.animate()?.alpha(0f)?.setDuration(1200)?.start()
            stavZhasina = android.animation.ValueAnimator.ofFloat(0f, 1f).apply {
                duration = 1800
                interpolator = android.view.animation.AccelerateDecelerateInterpolator()
                addUpdateListener {
                    val f = it.animatedValue as Float
                    nastavBarvy(argb.evaluate(f, predchozi.first, pozadi) as Int,
                        argb.evaluate(f, predchozi.second, ramecek) as Int,
                        argb.evaluate(f, predchozi.third, barvaNadpisu) as Int)
                }
                addListener(object : android.animation.AnimatorListenerAdapter() {
                    override fun onAnimationEnd(animation: android.animation.Animator) { stavZhasina = null }
                })
                start()
            }
        } else if (stavZhasina == null) {
            nastavBarvy(pozadi, ramecek, barvaNadpisu)
        }
        stavBarvy = Triple(pozadi, ramecek, barvaNadpisu)
        stavNacitani?.visibility = if (uroven == UrovenSpojeni.CEKANI) View.VISIBLE else View.GONE
        stavIkona?.visibility = if (uroven == UrovenSpojeni.CEKANI) View.GONE else View.VISIBLE
        stavIkona?.apply {
            when (uroven) {
                UrovenSpojeni.OK -> { text = "✓"; background = zaobleni(ZELENA_SVETLA, 999f); setTextColor(ZELENA_TMAVA) }
                UrovenSpojeni.CHYBA -> { text = "!"; background = zaobleni(Color.parseColor("#FF4A50"), 999f); setTextColor(Color.parseColor("#3A1012")) }
                else -> { text = ""; background = zaobleni(Color.parseColor("#6A6A76"), 999f) }
            }
        }
        // výplň: při připojování se pomalu plní průhledně zeleně, po připojení se doplní a pruh zezelená
        if (uroven != stavUrovenPosledni) {
            stavUrovenPosledni = uroven
            stavAnimace?.cancel()
            val cil = when (uroven) { UrovenSpojeni.CEKANI -> 0.9f; UrovenSpojeni.OK -> 1f; else -> 0f }
            val doba = when (uroven) { UrovenSpojeni.CEKANI -> 15000L; UrovenSpojeni.OK -> 500L; else -> 0L }
            if (zhasnout) {
                // výplň už pomalu mizí se zhasínáním – vynulovat až potom
                ui.postDelayed({ if (stavUrovenPosledni == UrovenSpojeni.VYPNUTO) nastavVypln(0f) }, 1300)
            } else {
                stavVypln?.alpha = 1f
            }
            if (zhasnout) Unit
            else if (doba == 0L) nastavVypln(cil)
            else stavAnimace = android.animation.ValueAnimator.ofFloat(stavPodil, cil).apply {
                duration = doba
                interpolator = android.view.animation.DecelerateInterpolator()
                addUpdateListener { nastavVypln(it.animatedValue as Float) }
                if (uroven == UrovenSpojeni.OK) addListener(object : android.animation.AnimatorListenerAdapter() {
                    override fun onAnimationEnd(animation: android.animation.Animator) {
                        stavVypln?.animate()?.alpha(0f)?.setDuration(500)?.start()
                    }
                })
                start()
            }
        }

        // řádky konzolí: rozsvítí se ta, ke které se připojuje / na které se hraje
        fun radek(jeXbox: Boolean): Pair<String, String> {
            val sparovana = if (jeXbox) xboxSparovan else udaje.sparovano
            if (!sparovana) return "off" to t("konNepripojeno")
            if (jeXbox != naXboxu) return "neutral" to t("konSparovano")
            return when (uroven) {
                UrovenSpojeni.OK -> "ready" to t("konPripraveno")
                UrovenSpojeni.CEKANI -> "wait" to t("konPripravuji")
                UrovenSpojeni.CHYBA -> "chyba" to t("konChyba")
                else -> "neutral" to t("konSparovano")
            }
        }
        radek(false).let { (druh, popis) -> vzhledKonzole(psRadek, psStav, druh, popis) }
        radek(true).let { (druh, popis) -> vzhledKonzole(xboxRadekBox, xboxStav, druh, popis) }

        // tlačítko ukazuje konzoli, na které se právě hraje (kliknutím → ta druhá)
        prepnoutBtn?.text = if (hrajuXbox) "⇄ Xbox" else "⇄ PlayStation"
        // tlačítko ⇄ jen když jsou zapnuté obě konzole (zjišťuje služba každých 20 s)
        // jen když překlad běží (jinak služba konzole nekontroluje a údaj by byl starý)
        val ukazat = sluzba && RemotePlayService.obeZapnute && udaje.sparovano && xboxSparovan
        prepnoutBtn?.let { b ->
            val v = if (ukazat) View.VISIBLE else View.GONE
            if (b.visibility != v) { if (!ukazat && b.isFocused) stavKarta.requestFocus(); b.visibility = v }
        }
    }

    private fun nastavVypln(podil: Float) {
        stavPodil = podil
        val v = stavVypln ?: return
        val sirka = (stavKarta.width * podil).toInt()
        if (stavKarta.width == 0) { if (obrazovka == "hlavni") stavKarta.post { nastavVypln(podil) }; return }
        v.layoutParams = v.layoutParams.apply { width = sirka }
        v.requestLayout()
    }

    // ------------------------------------------------------------------ titulky z telefonu (televize)

    /** Zpět z čekání na telefon → hlavní obrazovka s výběrem "Jak chceš hrát?". */
    private fun zpetNaVyber() {
        // Navigation is not a request to stop the background receiver.
        obrazovka = "hlavni"
        ukazHlavni()
    }

    private fun zastavPrijemANavrat() {
        PrijemService.zastav(this)
        prefsBeta.edit().putString("rezimHry", "tv").apply()
        zpetNaVyber()
    }

    /** Velká volba na hlavní obrazovce (ikona, nadpis, popis). */
    private fun dlazdice(ikona: String, nadpis: String, popis: String, barva: Int, akce: () -> Unit) = svisle().apply {
        // obě volby stejně tmavé; ta, na které je ovladač, se rozsvítí (červeně + bílý rámeček) a trochu zvětší
        background = StateListDrawable().apply {
            addState(intArrayOf(android.R.attr.state_focused), zaobleni(CERVENA, 26f, Color.parseColor("#38BDF8")))
            addState(intArrayOf(), zaobleni(Color.parseColor("#172033"), 26f, Color.parseColor("#2A3850")))
        }
        setPadding(dp(24), dp(20), dp(24), dp(20))
        isFocusable = true
        isClickable = true
        setOnClickListener { akce() }
        setOnFocusChangeListener { v, maFokus ->
            val m = if (maFokus) 1.06f else 1f
            v.animate().scaleX(m).scaleY(m).setDuration(150).start()
            v.elevation = if (maFokus) dp(10).toFloat() else 0f
        }
        gravity = Gravity.CENTER_VERTICAL
        addView(text(ikona, 29f, Color.WHITE))
        addView(text(nadpis, 20f, Color.WHITE, tucne = true), odsazeni(top = 4))
        addView(text(popis, 12.5f, Color.parseColor("#DDDDDD")).apply { setLineSpacing(0f, 1.25f) }, odsazeni(top = 4))
    }

    /**
     * Je televize slabá? Pozná se z toho, že minule v režimu „Jen televize“ spadla ("varovat"),
     * nebo z paměti (do ~2 GB). Jedno pomalé čtení ("slaba") jen zapne úsporný režim, nevaruje.
     */
    private fun jeSlabaTv(): Boolean {
        val up = getSharedPreferences("uspora", MODE_PRIVATE)
        // po pádu v režimu „Jen televize“ → upozornit (jedno pomalé čtení ale ne – to umí i silná TV)
        if (up.getBoolean("varovat", false)) return true
        // už se při hraní ukázalo, že stíhá (10× po sobě rychlé čtení) → neupozorňovat, i když má 2 GB
        if (up.getBoolean("rychla", false)) return false
        return runCatching {
            val am = getSystemService(android.app.ActivityManager::class.java)
            val info = android.app.ActivityManager.MemoryInfo().also { am.getMemoryInfo(it) }
            // televize „2 GB“ hlásí kvůli rezervě systému jen ~1,6–1,9 GB → hranice 2,5 GB pokryje všechny 2GB televize
            am.isLowRamDevice || info.totalMem < 2_500L * 1024 * 1024
        }.getOrDefault(false)
    }

    /** Tenký žlutočerný šikmý proužek (výstražná páska). */
    private fun vystraznyPruh(): View = object : View(this) {
        private val zluta = android.graphics.Paint().apply { color = Color.parseColor("#FFC800") }
        private val cerna = android.graphics.Paint().apply { color = Color.BLACK; isAntiAlias = true }
        private val cesta = android.graphics.Path()
        override fun onDraw(c: android.graphics.Canvas) {
            val h = height.toFloat()
            c.drawRect(0f, 0f, width.toFloat(), h, zluta)
            var x = -h
            while (x < width) {
                cesta.reset()
                cesta.moveTo(x, h); cesta.lineTo(x + h, 0f); cesta.lineTo(x + 2 * h, 0f); cesta.lineTo(x + h, h); cesta.close()
                c.drawPath(cesta, cerna)
                x += 2 * h
            }
        }
    }

    /** Slabá televize a přesto "Jen televize" → upozornit a nabídnout telefon. */
    private fun varovaniSlabaTv(nadpis: String = t("slabaNadpis"), zprava: String = t("slabaText")) {
        runCatching {
            // žlutočerný výstražný proužek (jako páska na stavbě) nad textem a pod ním
            val obsah = svisle().apply { setPadding(dp(24), dp(20), dp(24), dp(4)) }
            obsah.addView(vystraznyPruh(), LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(10)))
            obsah.addView(text(nadpis, 24f, Color.parseColor("#FFC800"), tucne = true), odsazeni(top = 16))
            obsah.addView(text(zprava, 19f, Color.WHITE), odsazeni(top = 10, bottom = 16))
            obsah.addView(vystraznyPruh(), LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(10)))
            android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                .setView(obsah)
                // Zpět = jen zavřít (dlaždici „S telefonem“ si člověk vybere sám), Pokračovat = jen televize
                .setPositiveButton(t("slabaTel"), null)
                .setNegativeButton(t("slabaPresto")) { _, _ -> hratTelevizi() }
                .show()
                .getButton(android.app.AlertDialog.BUTTON_POSITIVE)?.requestFocus()
        }.onFailure { hratTelevizi() }
    }

    /** "Jen televize" = dřívější Hotovo. */
    private fun vyberZdrojTelevize() {
        GameLingoTVUi.select(this,GameLingoLanguages.ui(this, "Vyber zdroj překladu"),arrayOf("PlayStation 4 / 5", "Xbox Series / One", GameLingoLanguages.ui(this, "Samostatná TV"))) { index ->
                if (index == 2) {
                    if (RemotePlayService.aktivni || PrijemService.bezi) {
                        nabidniZastaveniPrekladu("Nejdříve zastav překlad z konzole nebo telefonu.")
                    } else {
                        AutoStart.nastavZapnuto(this, false)
                        GameLingoScreenTranslationService.open(this)
                    }
                } else if (RemotePlayService.aktivni || PrijemService.bezi || GameLingoScreenTranslationService.running) {
                    nabidniZastaveniPrekladu("Nejdříve zastav stávající překlad.")
                } else if (index == 0) vyberPrimouPS() else vyberPrimyXbox()
            }
    }

    // Include armed automatic console translation, even when it is still connecting.
    private fun stavPrekladuProMenu(): Pair<Boolean, Boolean> =
        Pair(RemotePlayService.aktivni || PrijemService.bezi ||
            GameLingoScreenTranslationService.running || AutoStart.jeZapnuto(this),
            RemotePlayService.aktivni)

    private fun nabidniZastaveniPrekladu(duvod: String? = null) {
        val zprava = listOfNotNull(duvod, "Probíhající překlad bude zastaven. Nastavení zůstane uložené.")
            .joinToString("\n\n") { GameLingoLanguages.ui(this, it) }
        android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
            .setTitle(GameLingoLanguages.ui(this, "Zastavit překlad"))
            .setMessage(zprava)
            .setNegativeButton(GameLingoLanguages.ui(this, "Zrušit"), null)
            .setPositiveButton(GameLingoLanguages.ui(this, "Zastavit")) { _, _ ->
                // Disable automatic reconnect before stopping any source.
                AutoStart.nastavZapnuto(this, false)
                RemotePlayService.pozastaveno = true
                stopService(Intent(this, RemotePlayService::class.java))
                stopService(Intent(this, PrijemService::class.java))
                GameLingoScreenTranslationService.stop(this)
                // Each source clears its own overlay on teardown; keep pairing and profiles.
                // The home refresh observes the actual service state, not an optimistic flag.
            }
            .show()
            .getButton(android.app.AlertDialog.BUTTON_NEGATIVE)?.requestFocus()
    }

    private fun spustPrimyZdroj(xbox: Boolean) {
        if (GameLingoScreenTranslationService.running || PrijemService.bezi) {
            nabidniZastaveniPrekladu("Nejdříve zastav stávající překlad.")
            return
        }
        GameLingoTVProfiles.chooseForStart(this) {
            GameLingoScreenTranslationService.stop(this)
            getSharedPreferences("gamelingo", MODE_PRIVATE).edit()
                .putString("directPlatform", if (xbox) "xbox" else "ps").apply()
            RemotePlayService.prepni(this, xbox)
            if (jeSlabaTv()) varovaniSlabaTv() else hratTelevizi()
        }
    }

    private fun vyberPrimouPS() {
        val consoles = GameLingoPlayStationConsoles.list(this)
        if (consoles.isEmpty()) {
            if (udaje.sparovano) spustPrimyZdroj(false) else ukazPripojeni()
            return
        }
        GameLingoTVUi.select(this,GameLingoLanguages.ui(this, "Vyber PlayStation"),(consoles.map { it.type + " · " + it.name } + ("+ " + GameLingoLanguages.ui(this, "Přidat PlayStation"))).toTypedArray()) { index ->
                if (index == consoles.size) ukazPripojeni()
                else if (GameLingoPlayStationConsoles.select(this, consoles[index].ip)) spustPrimyZdroj(false)
                else android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(this, "Konzoli se nepodařilo načíst.")).setPositiveButton("OK", null).show()
            }
    }

    private fun vyberPrimyXbox() {
        if (!XboxUcet.prihlasen(this)) { ukazPripojeniXbox(); return }
        val loading = android.app.ProgressDialog.show(this, "Xbox", GameLingoLanguages.ui(this, "Hledám konzole…"), true, true)
        Thread {
            val result = runCatching { XboxSpojeni.konzole(this) }
            ui.post {
                if (isFinishing || isDestroyed || !loading.isShowing) return@post
                loading.dismiss()
                if (result.isFailure) {
                    android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert).setMessage(GameLingoLanguages.ui(this, "Seznam Xboxů se nepodařilo načíst."))
                        .setPositiveButton("OK", null).show()
                    return@post
                }
                val prefs = getSharedPreferences("gamelingo_devices", MODE_PRIVATE)
                val hidden = prefs.getStringSet("hiddenXboxIds", emptySet()).orEmpty()
                val consoles = result.getOrDefault(emptyList()).filterNot { it.id in hidden }
                GameLingoTVUi.select(this,GameLingoLanguages.ui(this, "Vyber Xbox"),(consoles.map { it.jmeno } + ("+ " + GameLingoLanguages.ui(this, "Přidat Xbox"))).toTypedArray()) { index ->
                        if (index == consoles.size) ukazPripojeniXbox()
                        else {
                            val x = consoles[index]
                            prefs.edit().putString("selectedXboxId", x.id).apply()
                            XboxUcet.ulozKonzoli(this, x.id, x.jmeno)
                            spustPrimyZdroj(true)
                        }
                    }
            }
        }.start()
    }

    private fun hratTelevizi() {
        GameLingoScreenTranslationService.stop(this)
        prefsBeta.edit().putString("rezimHry", "tv").apply()
        if (nejakaKonzole && Settings.canDrawOverlays(this)) {
            PrijemService.zastav(this)
            RemotePlayService.pozastaveno = false
            AutoStart.nastavZapnuto(this, true)
            run { AutoStart.uspech(this); RemotePlayService.spustVse(this, prevzit = true) }
            Oznameni.ukaz(this, t("hratInfo"))
        } else if (!nejakaKonzole) { ukazPripojeni(); return }
        moveTaskToBack(true)
    }

    /** "S telefonem" = televize jen ukazuje titulky poslané z telefonu. */
    private fun hratSTelefonem() {
        // Opening phone reception must not silently stop an active direct source.
        if (GameLingoScreenTranslationService.running || RemotePlayService.aktivni) {
            nabidniZastaveniPrekladu("Nejdříve zastav stávající překlad.")
            return
        }
        if (!Settings.canDrawOverlays(this)) return
        prefsBeta.edit().putString("rezimHry", "tel").apply()
        // televize se od PS5 úplně odpojí (PS5 si vezme telefon)
        RemotePlayService.pozastaveno = true
        AutoStart.nastavZapnuto(this, false)
        // zastavit jen když opravdu běží – jinak by se čtečka zbytečně spouštěla (slabou TV to shodí)
        if (RemotePlayService.aktivni) runCatching { startService(Intent(this, RemotePlayService::class.java).setAction(RemotePlayService.ACTION_STOP)) }
        PrijemService.spust(this)
        ukazPrijem()
    }

    // ------------------------------------------------------------------ titulky z telefonu (televize)

    private fun ukazPrijem() {
        obrazovka = "prijem"
        val pozadi = Color.parseColor("#070B19")
        val karta = Color.parseColor("#111A33")
        val obrys = Color.parseColor("#554078")
        val akcent = Color.parseColor("#02D6FF")
        val fialova = Color.parseColor("#A329FA")
        val zelena = Color.parseColor("#35E57D")
        val cm = getSystemService(android.content.Context.CONNECTIVITY_SERVICE)
            as android.net.ConnectivityManager
        val ipTv = cm.activeNetwork?.let { cm.getLinkProperties(it) }
            ?.linkAddresses?.firstOrNull { it.address is java.net.Inet4Address }
            ?.address?.hostAddress ?: "Adresa se zjišťuje"

        fun modraKarta(): LinearLayout = svisle().apply {
            background = GameLingoTVUi.panel(this@MainActivity)
            setPadding(dp(13), dp(10), dp(13), dp(10))
        }

        val zastav = GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Zpět")) {
            zpetNaVyber()
        }
        val zastavPrijem = GameLingoTVUi.action(this, GameLingoLanguages.ui(this, "Zastavit příjem")) {
            zastavPrijemANavrat()
        }
        val logo = svisle().apply { gravity = Gravity.CENTER }
        logo.addView(GameLingoVisualKit.wordmark(this@MainActivity, compact = true))
        logo.addView(text(packageManager.getPackageInfo(packageName, 0).versionName ?: "GameLingo TV", 14f,
            Color.parseColor("#94A3B8")).apply { gravity = Gravity.CENTER })
        val vrsek = GameLingoTVUi.header(this, logo, zastav, GameLingoHelp.button(this, "tv"))

        val levá = modraKarta()
        levá.addView(GameLingoTVUi.title(this,
            GameLingoLanguages.ui(this@MainActivity, "Překlad z telefonu"), 26f), odsazeni(bottom = 5))
        levá.addView(GameLingoTVUi.title(this,
            GameLingoLanguages.ui(this@MainActivity, "Získej titulky z iPhonu nebo Androidu."), 17f, muted = true),
            odsazeni(bottom = 5))
        listOf(
            "1" to GameLingoLanguages.ui(this@MainActivity, "Otevři GameLingo na telefonu"),
            "2" to GameLingoLanguages.ui(this@MainActivity, "Spáruj TV pomocí QR nebo kódu"),
            "3" to GameLingoLanguages.ui(this@MainActivity, "Spusť překlad a vrať se ke hře")
        ).forEach { (index, title) ->
            val krok = vodorovne().apply {
                gravity = Gravity.CENTER_VERTICAL
                setPadding(0, dp(3), 0, dp(3))
            }
            krok.addView(GameLingoTVUi.title(this, index, 25f).apply {
                gravity = Gravity.CENTER
                setTextColor(akcent)
                background = GameLingoTVUi.panel(this@MainActivity)
            }, LinearLayout.LayoutParams(dp(34), dp(34)).apply {
                rightMargin = dp(13)
            })
            krok.addView(GameLingoTVUi.title(this, title, 17f),
                LinearLayout.LayoutParams(0,
                    ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            levá.addView(krok)
        }
        levá.addView(GameLingoTVUi.title(this,
            GameLingoLanguages.ui(this@MainActivity, "Titulky se zobrazí nad hrou, bez přepínání vstupu."),
            15f, muted = true), odsazeni(top = 6))

        val pravá = modraKarta()
        pravá.addView(text(GameLingoLanguages.ui(this@MainActivity, "Připojte svůj telefon"), 25f,
            Color.WHITE, tucne = true))
        pravá.addView(text(
            GameLingoLanguages.ui(this@MainActivity, "Načti QR v telefonu nebo opiš celý kód."),
            19f, Color.parseColor("#CBD5E1")), odsazeni(top = 4, bottom = 5))

        // Always show a fresh one-time code when opening the receiver.
        // Existing phones remain paired when another phone confirms a new code.
        var shownCode: String? = IPhoneTVPairing.startCode()
        // QR first; the manual secret is never rendered beside it.
        val qrImage = ImageView(this).apply {
            scaleType = ImageView.ScaleType.FIT_CENTER
            contentDescription = GameLingoLanguages.ui(this@MainActivity, "Párovací QR kód")
        }
        var displayedQR: String? = null
        pravá.addView(qrImage, LinearLayout.LayoutParams(dp(180), dp(180)).apply {
            gravity = Gravity.CENTER_HORIZONTAL
            topMargin = dp(4); bottomMargin = dp(4)
        })
        val qrActions = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
        qrActions.addView(GameLingoTVUi.action(this, GameLingoLanguages.ui(this@MainActivity, "Zobrazit QR kód")) {
            val pin = IPhoneTVPairing.activeCode()
            val address = cm.activeNetwork?.let { cm.getLinkProperties(it) }
                ?.linkAddresses?.firstOrNull { it.address is java.net.Inet4Address }?.address?.hostAddress
            if (pin != null && address != null) GameLingoQRDisplay.show(this, address, pin)
            else android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                .setMessage(GameLingoLanguages.ui(this@MainActivity, "Vygeneruj nový PIN a ověř připojení k místní síti."))
                .setPositiveButton("OK", null).show()
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { rightMargin = dp(9) })
        qrActions.addView(GameLingoTVUi.action(this, GameLingoLanguages.ui(this@MainActivity, "Párovací kód z TV")) {
            GameLingoQRDisplay.showManual(this)
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        pravá.addView(qrActions, odsazeni(bottom = 4))

        val stavParovani = text("", 18f, Color.parseColor("#94A3B8"))
        pravá.addView(stavParovani, odsazeni(top = 12))
        pravá.addView(text(GameLingoLanguages.ui(this@MainActivity, "IP televizoru:") + " " + (if (ipTv == "Adresa se zjišťuje") GameLingoLanguages.ui(this@MainActivity, "Adresa se zjišťuje") else ipTv), 17f,
            akcent), odsazeni(top = 9))
        val akce = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
        akce.addView(GameLingoTVUi.action(
            this, GameLingoLanguages.ui(this@MainActivity, "Nový párovací kód"), primary = true) {
            shownCode = IPhoneTVPairing.startCode()
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
            .apply { rightMargin = dp(9) })
        akce.addView(GameLingoTVUi.action(
            this, GameLingoLanguages.ui(this@MainActivity, "Spárované telefony")) {
            val phones = IPhoneTVPairing.phones(this)
            if (phones.isEmpty()) {
                android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                    .setTitle(GameLingoLanguages.ui(this@MainActivity, "Spárované telefony"))
                    .setMessage(GameLingoLanguages.ui(this@MainActivity, "Zatím žádný telefon."))
                    .setPositiveButton("OK", null).show()
            } else {
                val labels = phones.map { it.label + " · " + GameLingoLanguages.ui(this@MainActivity, if (it.connected) "Připojen" else "Spárován") }.toTypedArray()
                GameLingoTVUi.select(this,GameLingoLanguages.ui(this@MainActivity, "Spárované telefony"),labels) { index ->
                        val phone = phones[index]
                        android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                            .setTitle(GameLingoLanguages.ui(this@MainActivity, "Odpárovat") + " " + phone.label + "?")
                            .setMessage(GameLingoLanguages.ui(this@MainActivity, "Ostatní telefony zůstanou spárované."))
                            .setPositiveButton(GameLingoLanguages.ui(this@MainActivity, "Odpárovat")) { _, _ ->
                                if (!IPhoneTVPairing.unpair(this, phone.id)) {
                                    android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                                        .setMessage(GameLingoLanguages.ui(this@MainActivity, "Odpárování se nepodařilo uložit."))
                                        .setPositiveButton("OK", null).show()
                                }
                            }
                            .setNegativeButton(GameLingoLanguages.ui(this@MainActivity, "Zpět"), null).show()
                    }
            }
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        pravá.addView(akce, odsazeni(top = 6))

        val hlavni = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
            clipChildren = false
        }
        hlavni.addView(levá, LinearLayout.LayoutParams(0,
            ViewGroup.LayoutParams.WRAP_CONTENT, 0.80f).apply {
            rightMargin = dp(25)
        })
        hlavni.addView(pravá, LinearLayout.LayoutParams(0,
            ViewGroup.LayoutParams.WRAP_CONTENT, 1.45f))

        val prijemDiag = text("", 15f, Color.parseColor("#94A3B8")).apply {
            gravity = Gravity.CENTER
            maxLines = 5
            visibility = View.INVISIBLE
        }
        fun stavItem(ikonka: String, popisek: String, vysledek: String): LinearLayout =
            svisle().apply {
                gravity = Gravity.CENTER
                addView(text(ikonka, 28f, akcent).apply {
                    gravity = Gravity.CENTER
                })
                addView(text(popisek, 19f, Color.WHITE, tucne = true).apply {
                    gravity = Gravity.CENTER
                }, odsazeni(top = 3))
                addView(text(vysledek, 16f, zelena).apply {
                    gravity = Gravity.CENTER
                }, odsazeni(top = 3))
            }
        val statusy = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
            background = zaobleni(Color.parseColor("#151B39"), 20f, obrys)
            setPadding(dp(12), dp(5), dp(12), dp(5))
        }
        val sitStav = stavItem("⌁", GameLingoLanguages.ui(this@MainActivity, "Síť"), GameLingoLanguages.ui(this@MainActivity, "Zjišťuji"))
        val sitLabel = sitStav.getChildAt(2) as TextView
        statusy.addView(sitStav,
            LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val prijimacStav = stavItem("▣", GameLingoLanguages.ui(this@MainActivity, "Přijímač"), GameLingoLanguages.ui(this@MainActivity, "Čeká"))
        val prijimacLabel = prijimacStav.getChildAt(2) as TextView
        statusy.addView(prijimacStav,
            LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val stavTitulku = text(GameLingoLanguages.ui(this@MainActivity, "Čeká na telefon"), 16f,
            Color.parseColor("#94A3B8")).apply {
            gravity = Gravity.CENTER
        }
        statusy.addView(svisle().apply {
            gravity = Gravity.CENTER
            addView(text("▤", 28f, akcent).apply {
                gravity = Gravity.CENTER
            })
            addView(text(GameLingoLanguages.ui(this@MainActivity, "Titulky"), 19f, Color.WHITE, tucne = true).apply {
                gravity = Gravity.CENTER
            }, odsazeni(top = 3))
            addView(stavTitulku, odsazeni(top = 3))
        }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))

        val test = GameLingoTVUi.action(this, "▶  " + GameLingoLanguages.ui(this@MainActivity, "Vyzkoušet titulky")) {
            if (!android.provider.Settings.canDrawOverlays(this))
                pozadejOPovoleni()
            else OverlayService.posli(this, Intent(this, OverlayService::class.java)
                .setAction(OverlayService.ACTION_SET_TEXT)
                .putExtra(OverlayService.EXTRA_TEXT, GameLingoLanguages.ui(this@MainActivity, "GameLingo · Ukázka titulků"))
                .putExtra(OverlayService.EXTRA_DOBA, 8000L)
                .putExtra(OverlayService.EXTRA_VLASTNI,
                    floatArrayOf(0.5f, 0.84f, 0.78f, 1.10f, 1f)))
        }
        val paticka = vodorovne().apply {
            gravity = Gravity.CENTER_VERTICAL
        }
        paticka.addView(test)
        paticka.addView(View(this), LinearLayout.LayoutParams(dp(14), 1))
        paticka.addView(GameLingoTVUi.action(this, GameLingoLanguages.ui(this@MainActivity, "Podrobnosti")) {
            prijemDiag.visibility =
                if (prijemDiag.visibility == View.VISIBLE) View.INVISIBLE else View.VISIBLE
        })
        paticka.addView(prijemDiag, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply {
            leftMargin = dp(5); rightMargin = dp(5)
        })
        paticka.addView(zastavPrijem)

        val obsah = svisle().apply {
            background = android.graphics.drawable.GradientDrawable(
                android.graphics.drawable.GradientDrawable.Orientation.TL_BR,
                intArrayOf(pozadi, Color.parseColor("#111A33"),
                    Color.parseColor("#211047"))
            )
            setPadding(dp(22), dp(10), dp(22), dp(10))
            addView(vrsek, odsazeni(bottom = 8))
            if (!android.provider.Settings.canDrawOverlays(this@MainActivity)) {
                addView(GameLingoTVUi.action(this@MainActivity,
                    "⚠  " + GameLingoLanguages.ui(this@MainActivity, "Povolit titulky přes obraz hry"), primary = true) {
                    pozadejOPovoleni()
                }, odsazeni(bottom = 12))
            }
            addView(hlavni, odsazeni(bottom = 8))
            addView(statusy, odsazeni(bottom = 6))
            addView(paticka, odsazeni(bottom = 8))
        }
        setContentView(GameLingoTVFit(this, obsah))
        akce.getChildAt(0)?.requestFocus()

        val obnovaPrijmu = object : Runnable {
            override fun run() {
                if (obrazovka != "prijem" || isFinishing) return
                val zbyva = IPhoneTVPairing.remainingSeconds()
                if (zbyva == 0) shownCode = null
                val code = IPhoneTVPairing.activeCode()?.takeIf { zbyva > 0 }
                val qrKey = code?.let { "$ipTv:$it" }
                if (qrKey != displayedQR) {
                    displayedQR = qrKey
                    qrImage.setImageBitmap(code?.let { GameLingoQRDisplay.bitmap(ipTv, it) })
                    (qrImage.drawable as? android.graphics.drawable.BitmapDrawable)?.isFilterBitmap = false
                }
                val phones = IPhoneTVPairing.phones(this@MainActivity)
                val connectedCount = phones.count { it.connected }
                val spojeno = connectedCount > 0
                val networkReady = ipTv != "Adresa se zjišťuje"
                val receiverInfo = PrijemService.statistikaPrijmu()
                val receiverError = receiverInfo.startsWith("Chyba UDP")
                val receiverReady = PrijemService.bezi && !receiverError
                val overlayReady = android.provider.Settings.canDrawOverlays(this@MainActivity)
                sitLabel.text = if (networkReady) "IP: $ipTv" else GameLingoLanguages.ui(this@MainActivity, "Nepřipojeno")
                sitLabel.setTextColor(if (networkReady) zelena else Color.parseColor("#94A3B8"))
                prijimacLabel.text = when {
                    receiverError -> GameLingoLanguages.ui(this@MainActivity, "Port UDP obsazen")
                    receiverReady -> GameLingoLanguages.ui(this@MainActivity, "Aktivní · UDP") + " ${PrijemService.prijimaciPort()}"
                    else -> GameLingoLanguages.ui(this@MainActivity, "Zastaven")
                }
                prijimacLabel.setTextColor(if (receiverReady) zelena else Color.parseColor("#94A3B8"))
                stavTitulku.text = when {
                    !overlayReady -> GameLingoLanguages.ui(this@MainActivity, "Povol překryv")
                    spojeno && receiverReady -> GameLingoLanguages.ui(this@MainActivity, "Telefon připojen")
                    else -> GameLingoLanguages.ui(this@MainActivity, "Čeká na telefon")
                }
                stavTitulku.setTextColor(if (spojeno && receiverReady && overlayReady)
                    zelena else Color.parseColor("#94A3B8"))
                stavParovani.text = when {
                    receiverError -> GameLingoLanguages.ui(this@MainActivity, "Nelze přijímat: všechny UDP porty 41989–41993 jsou obsazené")
                    code != null -> GameLingoLanguages.ui(this@MainActivity, "Kód platí ještě:") + " $zbyva s · " + GameLingoLanguages.ui(this@MainActivity, "Spárováno:") + " " + phones.size
                    spojeno && receiverReady -> "✓ " + GameLingoLanguages.ui(this@MainActivity, "Připojeno:") + " $connectedCount / " + phones.size
                    phones.isNotEmpty() -> GameLingoLanguages.ui(this@MainActivity, "Spárováno:") + " " + phones.size + " · " + GameLingoLanguages.ui(this@MainActivity, "Čekám na spojení")
                    else -> GameLingoLanguages.ui(this@MainActivity, "Zvol Nový párovací kód")
                }
                // Show bind failures immediately: the user should not have to
                // find a hidden developer panel to diagnose an iPhone timeout.
                if (receiverError) prijemDiag.visibility = View.VISIBLE
                prijemDiag.text = receiverInfo
                ui.postDelayed(this, 1000)
            }
        }
        ui.post(obnovaPrijmu)
    }

    private val obnova: Runnable = object : Runnable {
        override fun run() {
            if (obrazovka != "hlavni" || isFinishing || isDestroyed) return
            // Zachytí i změnu z průhledného systémového okna, které nevyvolá onResume.
            if (!telefon && vykreslenePovoleni != Settings.canDrawOverlays(this@MainActivity)) {
                if (Settings.canDrawOverlays(this@MainActivity)) potvrdPovoleni()
                ukazHlavni()
                return // ukazHlavni již naplánuje další kontrolu
            }
            if (!telefon && hasWindowFocus() && vykreslenyPreklad != stavPrekladuProMenu()) {
                ukazHlavni()
                return
            }
            obnovStav()
            ui.postDelayed(this, 1000)
        }
    }

    private var tvNazev: TextView? = null
    private var tvPlatforma: TextView? = null
    private var tvStav: TextView? = null

    private fun obnovTvKartu() {
        if (!telefon) return
        val profily = TvProfily(this)
        val posila = Propojeni.Vysilac.cilIp != null
        val profil = (if (posila) TvProfily.aktivniId else profily.posledniId)?.let { profily.najdi(it) }
        val lokalni = !posila && profily.pouzeTelefon
        tvNazev?.text = when {
            posila -> Propojeni.Vysilac.cilJmeno.ifBlank { profil?.jmeno ?: t("tvZadnaVybrana") }
            lokalni -> t("tvJenZarizeni")
            else -> profil?.jmeno ?: t("tvZadnaVybrana")
        }
        tvPlatforma?.text = if (lokalni || profil == null) t("tvNastaveniPopis") else when (profil.platforma) {
            TvPlatforma.WEBOS -> "LG webOS"
            TvPlatforma.SAMSUNG -> "Samsung (Tizen)"
            TvPlatforma.ANDROID_TV -> "Android TV / Google TV"
            else -> t("tvPlatformaNeznama")
        }
        tvStav?.text = when {
            posila -> Texty.prenos(nast.jazykNeboCs, Propojeni.Vysilac.stavPrenosu)
            lokalni -> t("tvJenZde")
            profil != null -> t("tvPripravena")
            else -> t("tvVyberVystup")
        }
        tvStav?.setTextColor(if (!posila) TEXT2 else if (Propojeni.Vysilac.stavPrenosu.chyba != null)
            Color.parseColor("#FF7272") else Color.parseColor("#FFC24B"))
    }

    private var prepnoutBtn: TextView? = null
    private var xboxRadek: TextView? = null
    private var ps5Radek: TextView? = null
    private var xboxRadekText = ""
    private var ps5RadekText = ""

    /** Tlačítko ⇄: přepnout překlad na druhou konzoli. */
    private fun prepniKonzoli() {
        val hrajuXbox = if (RemotePlayService.bezi || RemotePlayService.aktivni) RemotePlayService.naXboxu else RemotePlayService.preferXbox(this)
        RemotePlayService.prepni(this, naXbox = !hrajuXbox)
        obnovStav()
    }

    /** Spárovaná aspoň jedna konzole (PS5 nebo Xbox). */
    private val nejakaKonzole get() = udaje.sparovano || XboxUcet.konzole(this) != null

    private fun prepniPreklad() {
        if (!nejakaKonzole) { ukazPripojeni(); return }
        if (telefon) { startActivity(Intent(this, TelefonActivity::class.java)); return }
        // vypnutí = jen pozastavit (spojení s PS5 zůstává, jinak by PS5 1–2 min hlásila "již se používá")
        if (RemotePlayService.aktivni && !RemotePlayService.pozastaveno) {
            RemotePlayService.pozastaveno = true
            AutoStart.nastavZapnuto(this, false)
        } else {
            RemotePlayService.pozastaveno = false
            AutoStart.nastavZapnuto(this, true)
            if (!RemotePlayService.aktivni) run { AutoStart.uspech(this); RemotePlayService.spustVse(this, prevzit = true) }
        }
        ui.postDelayed({ obnovStav() }, 600)
    }

    // ------------------------------------------------------------------ připojení ke konzoli

    private var nalezenaIp: String? = null
    private var nalezenaPS: HledacPS.Konzole? = null
    private var psDiscoveryGeneration = 0L

    /** Tlačítko „Připojit / Znovu spárovat“ (telefon ho schová, když najde televizi s GameLingo). */
    private var pripojitBtn: View? = null

    /**
     * Telefon: „Vyhledat televizi“ → seznam nalezených televizí → klepnout na svoji → opsat kód z televize.
     * Nenajde nic → zkusit znovu nebo zadat adresu televize ručně (je vidět v okně na televizi).
     */
    private fun vyberVystupTv() {
        TvVyber(this, { tv, platforma ->
            val profily = TvProfily(this)
            profily.zapamatuj(tv.id, tv.jmeno, tv.ip, platforma)
            profily.zapamatujVyber(tv.id)
            obnovTvKartu()
            if (Propojeni.Vysilac.cilIp != null) android.widget.Toast.makeText(this, t("tvUlozena").replace("{tv}", tv.jmeno), android.widget.Toast.LENGTH_LONG).show()
        }, {
            TvProfily(this).pouzeTelefon = true
            obnovTvKartu()
        }, { ukazHlavni() }).ukaz()
    }

    private fun zprava(s: String) {
        runCatching { android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert).setMessage(s).setPositiveButton(android.R.string.ok, null).show() }
    }

    /**
     * Televize: než se začne přihlašovat k PS účtu – upozornit, že s Android telefonem / tabletem
     * se v televizi přihlašovat nemusí (lidi na „Připojit“ kliknou automaticky).
     */
    private fun upozorneniPredPrihlasenim(xbox: Boolean = false) {
        val obsah = svisle().apply { setPadding(dp(28), dp(22), dp(28), dp(6)) }
        obsah.addView(text(t("upozorneniNadpis"), 26f, Color.parseColor("#FFC24B"), tucne = true))
        obsah.addView(text(if (xbox) t("upozorneniText").replace("PS ", "Xbox ") else t("upozorneniText"), 21f, Color.WHITE), odsazeni(top = 12))
        android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
            .setView(obsah)
            .setNegativeButton(t("upozorneniZpet")) { _, _ ->
                // bude používat mobilní aplikaci → druhá tabulka: kam kliknout; po OK výběr na dlaždici „S telefonem“
                val o2 = svisle().apply { setPadding(dp(28), dp(22), dp(28), dp(6)) }
                o2.addView(text(t("upozorneni2Text"), 22f, Color.WHITE))
                android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                    .setView(o2)
                    .setPositiveButton(android.R.string.ok, null)
                    .show()
            }
            .setPositiveButton(t("upozorneniOk")) { _, _ -> if (xbox) ukazPripojeniXbox() else ukazPripojeni() }
            .show()
            .getButton(android.app.AlertDialog.BUTTON_NEGATIVE)?.requestFocus()
    }

    private fun ukazPripojeni(ukoncitPrihlaseni: Boolean = true) {
        if (ukoncitPrihlaseni) zastavServer()
        obrazovka = "pripojeni"
        val sloupec = svisle()
        sloupec.addView(nadpisLogo())
        sloupec.addView(text("PlayStation", 28f, Color.WHITE, tucne = true), odsazeni(bottom = 8))
        sloupec.addView(GameLingoVisualKit.platformPanel(this,"PlayStation","Moje konzole","PlayStation 4 / 5 Remote Play"),odsazeni(bottom = 16))
        if (telefon && !TvProfily(this).platforma.jenZobrazovac) {
            val kTv = karta()
            kTv.addView(text(t("maTvNadpis"), 18f, Color.parseColor("#FFC24B"), tucne = true))
            kTv.addView(text(t("maTv"), 16f, Color.WHITE), odsazeni(top = 6))
            // bez televize → sjet rovnou k přihlášení pod tímhle rámečkem
            kTv.addView(tlacitko(t("nemamTv"), 15f) {
                var v: View = kTv; var y = kTv.bottom
                while (v.parent is View && v.parent !is ScrollView) { v = v.parent as View; y += v.top }
                (v.parent as? ScrollView)?.smoothScrollTo(0, y)
            }, odsazeni(top = 8))
            sloupec.addView(kTv, odsazeni(bottom = 12))
        }

        // 0) než začneš – je potřeba druhý účet na PS5
        val k0 = karta()
        k0.addView(text(t("predemNadpis"), 20f, Color.parseColor("#FFC24B"), tucne = true))
        k0.addView(text(t(if (telefon) "predemTelefon" else "predem"), 17f, Color.WHITE), odsazeni(top = 6))
        // See ? for setup prerequisites

        // 1) účet PlayStation
        val k1 = karta()
        k1.addView(text(GameLingoLanguages.ui(this, "Účet PlayStation"), 19f, Color.WHITE, tucne = true))
        val maUcet = udaje.accountIdBajty() != null
        val prihlaseni = psnPokus?.vysledek
        val overuji = prihlaseni?.stav == PsnPokus.Stav.OVERUJE
        val chybaPsn = prihlaseni?.takeIf { it.stav == PsnPokus.Stav.CHYBA }?.popisChyby(jazyk)
        val ucetStav = text(if (overuji) t("psnOveruji") else chybaPsn ?: if (maUcet) t("ucetOk") else t("nejdrivUcet"),
            17f, if (chybaPsn != null) Color.parseColor("#FF8A8A") else if (maUcet && !overuji) Color.parseColor("#7DFF9A") else TEXT2)
        k1.addView(ucetStav, odsazeni(top = 6))
        k1.addView(tlacitkoCervene(if (maUcet) t("zmenitUcet") else t("prihlasit")) { ukazPsnTelefonem() }, obal(top = 8))
        k1.addView(tlacitko(GameLingoLanguages.ui(this, "ID účtu (Base64)"), 16f) {
            val input = EditText(this).apply {
                hint = GameLingoLanguages.ui(this@MainActivity, "Base64 ID účtu")
                isSaveEnabled = false
                inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_VISIBLE_PASSWORD
                setSingleLine()
            }
            val dlg = android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                .setTitle(GameLingoLanguages.ui(this, "ID účtu (Base64)"))
                .setView(input)
                .setPositiveButton(GameLingoLanguages.ui(this, "Ověřit účet"), null)
                .setNegativeButton(GameLingoLanguages.ui(this, "Zrušit"), null)
                .create()
            dlg.show()
            dlg.getButton(android.app.AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                val bytes = runCatching { android.util.Base64.decode(input.text.toString().trim(), android.util.Base64.DEFAULT) }.getOrNull()
                if (bytes == null || bytes.size != 8) {
                    input.error = GameLingoLanguages.ui(this, "Base64 ID účtu")
                } else {
                    zastavServer()
                    udaje.accountId = android.util.Base64.encodeToString(bytes, android.util.Base64.NO_WRAP)
                    input.text.clear()
                    dlg.dismiss()
                    ukazPripojeni()
                }
            }
        }, obal(top = 8))
        sloupec.addView(k1, odsazeni(bottom = 12))

        // 2) hledání PS5
        val k2 = karta()
        k2.addView(text(GameLingoLanguages.ui(this, "Najít PlayStation"), 19f, Color.WHITE, tucne = true))
        val hledaniStav = text(t("hledam"), 17f, TEXT2)
        k2.addView(hledaniStav, odsazeni(top = 6))
        val psType = android.widget.Spinner(this).apply {
            adapter = android.widget.ArrayAdapter(this@MainActivity, android.R.layout.simple_spinner_dropdown_item, listOf("PS5", "PS4"))
        }
        val psHost = EditText(this).apply {
            hint = GameLingoLanguages.ui(this@MainActivity, "IP adresa konzole")
            setSingleLine()
            inputType = InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI
            setTextColor(Color.WHITE)
            setHintTextColor(TEXT2)
        }
        val psName = EditText(this).apply {
            hint = GameLingoLanguages.ui(this@MainActivity, "Název konzole")
            setSingleLine()
            setTextColor(Color.WHITE)
            setHintTextColor(TEXT2)
        }
        k2.addView(psType, LinearLayout.LayoutParams(-1, -2))
        k2.addView(psHost, LinearLayout.LayoutParams(-1, -2))
        k2.addView(psName, LinearLayout.LayoutParams(-1, -2))
        fun hledej() {
            hledaniStav.text = t("hledam")
            nalezenaIp = null
            nalezenaPS = null
            val generation = ++psDiscoveryGeneration
            Thread {
                val seznam = runCatching { HledacPS.hledej() }.getOrDefault(emptyList())
                runOnUiThread {
                    if (isFinishing || obrazovka != "pripojeni" || generation != psDiscoveryGeneration) return@runOnUiThread
                    val supported = seznam.filter { it.typ == "PS4" || it.typ == "PS5" }
                    fun selectPS(ps: HledacPS.Konzole) {
                        if (generation != psDiscoveryGeneration || obrazovka != "pripojeni") return
                        nalezenaPS = ps
                        nalezenaIp = ps.ip
                        psHost.setText(ps.ip)
                        psType.setSelection(if (ps.typ == "PS4") 1 else 0)
                        psName.setText(ps.jmeno)
                        hledaniStav.text = "✔ "+ps.typ+" · "+ps.jmeno+" ("+ps.ip+")"
                        hledaniStav.setTextColor(Color.parseColor("#7DFF9A"))
                    }
                    when (supported.size) {
                        0 -> {
                            hledaniStav.text = "✘ "+t("nenalezena")
                            hledaniStav.setTextColor(Color.parseColor("#FF8A8A"))
                        }
                        1 -> if (psHost.text.isBlank()) selectPS(supported.single()) else { hledaniStav.text = psHost.text.toString() }
                        else -> {
                            hledaniStav.text = "Vyber konzoli PS4 / PS5"
                            android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                                .setTitle("Vyber konzoli")
                                .setItems(supported.map { it.typ+" · "+it.jmeno+" ("+it.ip+")" }.toTypedArray()) { _, i ->
                                    selectPS(supported[i])
                                }.setNegativeButton(android.R.string.cancel, null).show()
                        }
                    }
                }
            }.start()
        }
        k2.addView(tlacitko(t("hledatZnovu"), 18f) { hledej() }.apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal(top = 8))
        sloupec.addView(k2, odsazeni(bottom = 12))

        // 3) PIN
        val k3 = karta()
        k3.addView(text(GameLingoLanguages.ui(this, "Párovací PIN"), 19f, Color.WHITE, tucne = true))
        val lzeParovat = psnPokus?.lzeParovat(maUcet) ?: maUcet
        val pin = EditText(this).apply {
            hint = GameLingoLanguages.ui(this@MainActivity, "8místný PIN z PlayStation")
            filters = arrayOf(android.text.InputFilter.LengthFilter(8))
            isSaveEnabled = false
            isEnabled = true
            textSize = 26f * SKALA
            setTextColor(Color.WHITE)
            setHintTextColor(SEDA)
            inputType = InputType.TYPE_CLASS_NUMBER
            imeOptions = EditorInfo.IME_ACTION_DONE
            setSingleLine()
            background = vyber(Color.parseColor("#172033"), CERVENA)
            setPadding(dp(18), dp(10), dp(18), dp(10))
        }
        k3.addView(pin, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply { topMargin = dp(10) })
        val parovaniStav = text("", 17f, TEXT2)
        k3.addView(tlacitkoZelene(t("sparovat")) {
            val ip = psHost.text.toString().trim().takeIf { android.util.Patterns.IP_ADDRESS.matcher(it).matches() }
            val consoleName = psName.text.toString().trim().ifBlank { if (psType.selectedItemPosition == 1) "PS4" else "PS5" }
            val target = if (psType.selectedItemPosition == 1) com.metallic.chiaki.lib.Target.PS4_10
                else com.metallic.chiaki.lib.Target.PS5_1
            val cislo = pin.text.toString().filter { it in '0'..'9' }
            when {
                udaje.accountIdBajty() == null || psnPokus?.lzeParovat(true) == false -> parovaniStav.text = t("nejdrivUcet")
                ip == null -> parovaniStav.text = t("nenalezena")
                cislo.length != 8 -> parovaniStav.text = t("pinChyba")
                else -> {
                    parovaniStav.text = t("paruji")
                    Parovani.sparuj(this, ip, cislo.toInt(), target = target, log = {}, hotovo = { ok, zprava ->
                        runOnUiThread {
                            parovaniStav.text = if (ok) "✔ ${t("sparovano")}" else "✘ $zprava"
                            if (ok) {
                                pin.text.clear()
                                RemotePlayService.prepni(this, false)
                                getSharedPreferences("gamelingo_devices", MODE_PRIVATE).edit().putBoolean("cameraSourceSelected", false).apply()
                                if (ip != null)
                                    GameLingoPlayStationConsoles.capture(this,
                                        consoleName, ip)
                                AutoStart.nastavZapnuto(this, true)
                                if (!telefon && Settings.canDrawOverlays(this)) run { AutoStart.uspech(this); RemotePlayService.spustVse(this, prevzit = true) }
                                ui.postDelayed({ ukazHlavni() }, 1200)
                            }
                        }
                    })
                }
            }
        }, obal(top = 10))
        k3.addView(parovaniStav, odsazeni(top = 6))
        sloupec.addView(k3, odsazeni(bottom = 12))

        sloupec.addView(tlacitko(t("zpet"), 18f) { ukazHlavni() }.apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal())
        nastavObsah(sloupec, sirka = sirkaObsahu)
        hledej()
    }

    // ------------------------------------------------------------------ přihlášení PSN (prohlížeč)

    @SuppressLint("SetJavaScriptEnabled")
    private fun ukazPsn() {
        val pokus = pripravPsnPokus()
        obrazovka = "psn"
        val cookies = CookieManager.getInstance()
        cookies.removeAllCookies(null)
        cookies.setAcceptCookie(true)
        val web = WebView(this).apply {
            settings.javaScriptEnabled = true
            settings.domStorageEnabled = true
            settings.databaseEnabled = true
            settings.javaScriptCanOpenWindowsAutomatically = true
            // Sony někdy odmítá vestavěný prohlížeč ("Can't connect to the server") → tvářit se jako běžný Chrome
            settings.userAgentString = settings.userAgentString
                .replace("; wv", "")
                .replace(Regex("Version/\\d+(\\.\\d+)* "), "")
            isFocusable = true
            webViewClient = object : WebViewClient() {
                override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean =
                    zachytKod(request.url.toString(), pokus)

                override fun onPageStarted(view: WebView, url: String, favicon: android.graphics.Bitmap?) {
                    zachytKod(url, pokus)
                }
            }
        }
        cookies.setAcceptThirdPartyCookies(web, true)
        setContentView(web)
        web.requestFocus()
        web.loadUrl(PsnPrihlaseni.ADRESA_PRIHLASENI)
    }

    /** Po přihlášení Sony přesměruje na adresu s kódem → vyměnit za Account ID. */
    private fun zachytKod(adresa: String, pokus: PsnPokus): Boolean {
        val kod = PsnPrihlaseni.kodZAdresy(adresa) ?: return false
        pokus.prihlas(kod)
        return true
    }

    private fun pripravPsnPokus(): PsnPokus {
        zastavServer()
        lateinit var pokus: PsnPokus
        pokus = PsnPokus(PsnPrihlaseni::accountId, udaje::ulozAccountId) {
            runOnUiThread {
                if (psnPokus !== pokus || isFinishing || isDestroyed) return@runOnUiThread
                if (pokus.stav == PsnPokus.Stav.OVERUJE && obrazovka != "pripojeni") psnStav?.text = t("psnOveruji")
                else if (obrazovka in listOf("psn", "psnqr", "pripojeni")) ukazPripojeni(ukoncitPrihlaseni = false)
            }
        }
        psnPokus = pokus
        return pokus
    }

    // ------------------------------------------------------------------ přihlášení přes telefon (QR)

    private var server: PrihlaseniTelefonem? = null
    private var psnPokus: PsnPokus? = null
    private var psnStav: TextView? = null

    private fun zastavServer() {
        psnPokus?.zrus()
        psnPokus = null
        psnStav = null
        server?.zastav()
        server = null
    }

    private fun ukazPsnTelefonem() {
        val pokus = pripravPsnPokus()
        obrazovka = "psnqr"
        val cesky = nast.jazykNeboCs in listOf("cs", "sk")
        val stranka = PrihlaseniTelefonem(cesky, pokus)
        server = stranka.also { it.spust() }
        val host = if (telefon) "127.0.0.1" else PrihlaseniTelefonem.mojeIp(this) ?: "?"
        val adresa = "http://$host:${PrihlaseniTelefonem.PORT}${stranka.cesta}"

        val sloupec = svisle()
        sloupec.addView(nadpisLogo())
        sloupec.addView(text(t("qrNadpis"), 28f, Color.WHITE, tucne = true), odsazeni(bottom = 12))
        val k = karta()
        if (telefon) {
            k.addView(text(t("qrPopisTelefon"), 18f, Color.WHITE))
            k.addView(tlacitkoCervene(t("qrOtevrit")) {
                runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(adresa))) }
            }, obal(top = 10))
        } else {
            val radek = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
            radek.addView(ImageView(this).apply {
                runCatching { setImageBitmap(PrihlaseniTelefonem.qr(adresa, 512)) }
            }, LinearLayout.LayoutParams(dp(330), dp(330)).apply { rightMargin = dp(30) })
            val popis = svisle()
            popis.addView(text(t("qrPopis"), 19f, Color.WHITE))
            popis.addView(text(adresa, 22f, Color.parseColor("#7DFF9A"), tucne = true), odsazeni(top = 12))
            radek.addView(popis, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
            k.addView(radek)
        }
        psnStav = text(t("qrCekam"), 17f, TEXT2)
        k.addView(psnStav, odsazeni(top = 14))
        sloupec.addView(k, odsazeni(bottom = 12))
        // přihlášení přímo v prohlížeči televize Sony často odmítne (chyba) → na televizi nenabízet,
        // jen přes telefon (QR kód)
        if (telefon) sloupec.addView(tlacitko(t("qrVProhlizeci"), 17f) { ukazPsn() }
            .apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal(top = 4))
        sloupec.addView(tlacitko(t("zpet"), 17f) { ukazPripojeni() }
            .apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal(top = 10))
        nastavObsah(sloupec, sirka = sirkaObsahu)
    }

    // ------------------------------------------------------------------ Xbox (stejný postup jako PS5)

    private var xboxRelace: XboxSpojeni.Relace? = null
    private var xboxNalezena: XboxSpojeni.Konzole? = null

    private fun ukazPripojeniXbox() {
        zastavServer()
        obrazovka = "xbox"
        val sloupec = svisle()
        sloupec.addView(nadpisLogo())
        sloupec.addView(text("Můj Xbox", 28f, Color.WHITE, tucne = true), odsazeni(bottom = 8))
        sloupec.addView(GameLingoVisualKit.platformPanel(this,"Xbox","Xbox Remote Play","Microsoft účet a vlastní konzole"),odsazeni(bottom = 16))
        if (telefon && !TvProfily(this).platforma.jenZobrazovac) {
            val kTv = karta()
            kTv.addView(text(t("maTvNadpis"), 18f, Color.parseColor("#FFC24B"), tucne = true))
            kTv.addView(text(t("maTv"), 16f, Color.WHITE), odsazeni(top = 6))
            // bez televize → sjet rovnou k přihlášení pod tímhle rámečkem
            kTv.addView(tlacitko(t("nemamTv"), 15f) {
                var v: View = kTv; var y = kTv.bottom
                while (v.parent is View && v.parent !is ScrollView) { v = v.parent as View; y += v.top }
                (v.parent as? ScrollView)?.smoothScrollTo(0, y)
            }, odsazeni(top = 8))
            sloupec.addView(kTv, odsazeni(bottom = 12))
        }

        // 0) než začneš – nastavení na Xboxu
        val k0 = karta()
        k0.addView(text(t("predemNadpis"), 20f, Color.parseColor("#FFC24B"), tucne = true))
        k0.addView(text(t("xboxPredem"), 17f, Color.WHITE), odsazeni(top = 6))
        // See ? for setup prerequisites

        // 1) Microsoft účet
        val prihlasen = XboxUcet.prihlasen(this)
        val k1 = karta()
        k1.addView(text(GameLingoLanguages.ui(this, "Účet Microsoft"), 19f, Color.WHITE, tucne = true))
        val jmeno = XboxUcet.jmeno(this)
        k1.addView(text(if (prihlasen) t("xboxUcetOk") + (if (jmeno.isNotEmpty()) " ($jmeno)" else "") else "", 17f, Color.parseColor("#7DFF9A")), odsazeni(top = 6))
        k1.addView(tlacitkoCervene(if (prihlasen) t("zmenitUcet") else t("prihlasit")) {
            XboxUcet.odhlas(this); ukazXboxKod()
        }, obal(top = 8))
        sloupec.addView(k1, odsazeni(bottom = 12))

        // 2) hledání Xboxu (na účtu)
        val k2 = karta()
        k2.addView(text(GameLingoLanguages.ui(this, "Najít Xbox"), 19f, Color.WHITE, tucne = true))
        val hledaniStav = text("", 17f, TEXT2)
        k2.addView(hledaniStav, odsazeni(top = 6))
        val xboxRows = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        k2.addView(xboxRows)
        var xboxListGeneration = 0L
        fun hledej() {
            xboxRows.removeAllViews()
            val generation = ++xboxListGeneration
            xboxNalezena = null
            if (!XboxUcet.prihlasen(this)) { hledaniStav.text = t("nejdrivUcet"); return }
            hledaniStav.text = t("xboxHledam"); hledaniStav.setTextColor(TEXT2)
            Thread {
                val seznam = runCatching { XboxSpojeni.konzole(this) }
                runOnUiThread {
                    if (obrazovka != "xbox" || generation != xboxListGeneration || isFinishing || isDestroyed) return@runOnUiThread
                    val prefs = getSharedPreferences("gamelingo_devices", MODE_PRIVATE)
                    val hidden = prefs.getStringSet("hiddenXboxIds", emptySet()).orEmpty()
                    val nalezene = seznam.getOrNull().orEmpty().filterNot { it.id in hidden }
                    xboxRows.removeAllViews()
                    fun zvolXbox(x: XboxSpojeni.Konzole) {
                        if (RemotePlayService.aktivni) {
                            hledaniStav.text = GameLingoLanguages.ui(this, "Nejdřív zastav překlad.")
                            return
                        }
                        xboxNalezena = x
                        prefs.edit().putString("selectedXboxId", x.id).putBoolean("cameraSourceSelected", false).apply()
                        XboxUcet.ulozKonzoli(this, x.id, x.jmeno)
                        RemotePlayService.prepni(this, true)
                        hledaniStav.text = "✔ " + x.jmeno
                        hledaniStav.setTextColor(Color.parseColor("#35E57D"))
                    }
                    when {
                        seznam.isFailure -> {
                            xboxNalezena = null
                            hledaniStav.text = "✘ " +
                                (seznam.exceptionOrNull()?.message ?: "Chyba připojení")
                            hledaniStav.setTextColor(Color.parseColor("#FF8A8A"))
                        }
                        nalezene.isEmpty() -> {
                            xboxNalezena = null
                            hledaniStav.text = "Xbox nenalezen"
                            hledaniStav.setTextColor(Color.parseColor("#FF8A8A"))
                        }
                        else -> {
                            val savedId = prefs.getString("selectedXboxId", null)
                            val predvybrany = nalezene.indexOfFirst { it.id == savedId }
                            hledaniStav.text = GameLingoLanguages.ui(this, "Nalezeno:") + " " + nalezene.size
                            fun renderXboxRows() {
                                xboxRows.removeAllViews()
                                for (x in nalezene) {
                                    val selected = xboxNalezena?.id == x.id
                                    val state = x.stav.ifBlank { "Stav konzole není známý" }
                                    xboxRows.addView(GameLingoVisualKit.detailRow(this, "gamecontroller",
                                        (if (selected) "✓ " else "") + x.jmeno,
                                        GameLingoLanguages.ui(this, state)) {
                                        zvolXbox(x)
                                        renderXboxRows()
                                    })
                                }
                            }
                            if (predvybrany >= 0) zvolXbox(nalezene[predvybrany])
                            renderXboxRows()
                        }
                    }
                }
            }.start()
        }
        k2.addView(tlacitko(t("hledatZnovu"), 18f) { hledej() }.apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal(top = 8))
        sloupec.addView(k2, odsazeni(bottom = 12))

        // 3) připojení – zkusí spojení a počká na obraz
        val k3 = karta()
        k3.addView(text(GameLingoLanguages.ui(this, "Připojit Xbox"), 19f, Color.WHITE, tucne = true))
        val pripojStav = text("", 17f, TEXT2)
        k3.addView(tlacitkoZelene(t("xboxPripojitBtn")) {
            val x = xboxNalezena
            when {
                !XboxUcet.prihlasen(this) -> pripojStav.text = t("nejdrivUcet")
                x == null -> pripojStav.text = t("xboxNenalezen")
                xboxRelace != null -> {}
                else -> {
                    pripojStav.setTextColor(TEXT2)
                    var hotovo = false
                    val r = XboxSpojeni.Relace(this, x.id, priStavu = { st ->
                        runOnUiThread {
                            if (obrazovka != "xbox" || hotovo) return@runOnUiThread
                            pripojStav.text = st
                            if (st.startsWith("✔")) {
                                hotovo = true
                                pripojStav.setTextColor(Color.parseColor("#7DFF9A"))
                                XboxUcet.ulozKonzoli(this, x.id, x.jmeno)
                                xboxRelace?.zastav(); xboxRelace = null
                                ui.postDelayed({ if (obrazovka == "xbox") ukazHlavni() }, 1500)
                            } else if (st.startsWith("✘")) {
                                pripojStav.setTextColor(Color.parseColor("#FF8A8A"))
                                xboxRelace = null
                            }
                        }
                    })
                    xboxRelace = r
                    r.spust()
                }
            }
        }, obal(top = 10))
        k3.addView(tlacitko(GameLingoLanguages.ui(this, "Hotovo"), 18f) {
            val selected = xboxNalezena
            if (RemotePlayService.aktivni) {
                pripojStav.text = GameLingoLanguages.ui(this, "Nejdřív zastav překlad.")
            } else if (selected == null || !XboxUcet.prihlasen(this)) {
                pripojStav.text = GameLingoLanguages.ui(this, "Vybrat konzoli")
            } else {
                xboxRelace?.zastav()
                xboxRelace = null
                ukazHlavni()
            }
        }, obal(top = 8))
        k3.addView(pripojStav, odsazeni(top = 6))
        sloupec.addView(k3, odsazeni(bottom = 12))

        sloupec.addView(tlacitko(t("zpet"), 18f) { xboxRelace?.zastav(); xboxRelace = null; ukazHlavni() }
            .apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal())
        nastavObsah(sloupec, sirka = sirkaObsahu)
        hledej()
    }

    /** Přihlášení Microsoft účtem: kód na microsoft.com/link (QR na televizi, odkaz v telefonu). */
    private fun ukazXboxKod() {
        obrazovka = "xboxkod"
        val sloupec = svisle()
        sloupec.addView(nadpisLogo())
        sloupec.addView(text(t("xboxKodNadpis"), 28f, Color.WHITE, tucne = true), odsazeni(bottom = 12))
        val k = karta()
        val stav = text(t("xboxKodNacitam"), 17f, TEXT2)
        k.addView(stav)
        sloupec.addView(k, odsazeni(bottom = 12))
        sloupec.addView(tlacitko(t("zpet"), 17f) { ukazPripojeniXbox() }
            .apply { setPadding(dp(20), dp(10), dp(20), dp(10)) }, obal(top = 10))
        nastavObsah(sloupec, sirka = sirkaObsahu)

        Thread {
            val kod = runCatching { XboxUcet.novyKod() }
            runOnUiThread {
                if (obrazovka != "xboxkod") return@runOnUiThread
                val kd = kod.getOrNull()
                if (kd == null) { stav.text = "✘ " + (kod.exceptionOrNull()?.message ?: ""); return@runOnUiThread }
                k.removeAllViews()
                val velkyKod = text(kd.uzivatelskyKod, 44f, Color.parseColor("#7DFF9A"), tucne = true).apply {
                    letterSpacing = 0.15f
                }
                if (telefon) {
                    k.addView(text(t("xboxKodTelefon"), 18f, Color.WHITE))
                    k.addView(velkyKod, odsazeni(top = 12))
                    k.addView(tlacitkoCervene(t("xboxOtevritOdkaz")) {
                        runCatching {
                            val cb = getSystemService(android.content.ClipboardManager::class.java)
                            cb.setPrimaryClip(android.content.ClipData.newPlainText("kod", kd.uzivatelskyKod))
                        }
                        runCatching { startActivity(Intent(Intent.ACTION_VIEW, Uri.parse(kd.adresa))) }
                    }, obal(top = 12))
                } else {
                    val radek = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
                    radek.addView(ImageView(this).apply {
                        runCatching { setImageBitmap(PrihlaseniTelefonem.qr(kd.adresa, 512)) }
                    }, LinearLayout.LayoutParams(dp(330), dp(330)).apply { rightMargin = dp(30) })
                    val popis = svisle()
                    popis.addView(text(t("xboxKodTv"), 19f, Color.WHITE))
                    popis.addView(text(kd.adresa.removePrefix("https://").removePrefix("www."), 22f, Color.WHITE, tucne = true), odsazeni(top = 12))
                    popis.addView(velkyKod, odsazeni(top = 10))
                    radek.addView(popis, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
                    k.addView(radek)
                }
                // přihlášení „klíčem“ (passkey) v prohlížeči telefonu často nejde → poradit jinou cestu
                k.addView(text(t("xboxKodTip"), 16f, Color.parseColor("#FFC24B")).apply { setLineSpacing(0f, 1.2f) }, odsazeni(top = 12))
                k.addView(text(t("qrCekam"), 17f, TEXT2), odsazeni(top = 10))
                Thread {
                    val ok = XboxUcet.cekejNaPrihlaseni(this, kd) { obrazovka != "xboxkod" || isFinishing }
                    runOnUiThread {
                        if (obrazovka != "xboxkod") return@runOnUiThread
                        if (ok) ukazPripojeniXbox()
                        else android.widget.Toast.makeText(this, t("ucetChyba"), android.widget.Toast.LENGTH_LONG).show()
                    }
                }.start()
            }
        }.start()
    }

    // ------------------------------------------------------------------ povolení

    /** Zkusil uživatel otevřít povolení? (po návratu bez povolení → ukázat návod) */
    private var zkouselPovoleni = false

    private fun potvrdPovoleni() {
        zkouselPovoleni = false
        ui.removeCallbacks(kontrolaNavratuPovoleni)
        navodPovoleni?.dismiss()
        navodPovoleni = null
    }

    private val kontrolaNavratuPovoleni = Runnable {
        if (isFinishing || isDestroyed || !zkouselPovoleni) return@Runnable
        if (Settings.canDrawOverlays(this)) {
            potvrdPovoleni()
            if (obrazovka == "hlavni" && vykreslenePovoleni != true) ukazHlavni()
        } else ukazNavodPovoleni()
    }

    private fun pozadejOPovoleni() {
        if (Settings.canDrawOverlays(this)) {
            potvrdPovoleni()
            if (obrazovka == "hlavni") ukazHlavni()
            return
        }
        zkouselPovoleni = true
        // co nejblíž k povolení: 1) stránka povolení pro GameLingo, 2) seznam aplikací s tímhle povolením,
        // 3) nastavení aplikace GameLingo (tam bývá „Zobrazovat přes jiné aplikace“), 4) až pak návod
        val pokusy = listOf(
            Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:$packageName")),
            Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION),
            Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.parse("package:$packageName"))
        )
        for (i in pokusy) {
            if (runCatching { startActivity(i) }.isSuccess) return
        }
        // televize stránku s povolením nemá vůbec (schovaná) → návod
        ukazNavodPovoleni()
    }

    /** Návod, když televize povolení "Zobrazovat přes jiné aplikace" schovává. */
    private fun ukazNavodPovoleni() {
        zkouselPovoleni = false
        if (Settings.canDrawOverlays(this) || isFinishing || isDestroyed || navodPovoleni?.isShowing == true) return
        val ip = runCatching { PrihlaseniTelefonem.mojeIp(this) }.getOrNull() ?: "IP_TELEVIZE"
        runCatching {
            navodPovoleni = android.app.AlertDialog.Builder(this, R.style.GameLingoTVAlert)
                .setTitle(t("povoleniNavodNadpis"))
                .setMessage(if (GameLingoLanguages.app(this) == "cs") "Titulky přes hru potřebují povolení\n\n" + "Nastavení TV → Aplikace → Zvláštní přístup → " + "Zobrazovat přes jiné aplikace → GameLingo → Povolit.\n\n" + "Pokud TV tuto volbu skrývá, použij ADB z počítače:\n" + "adb connect $ip:5555\n" + "adb shell appops set --user 0 $packageName SYSTEM_ALERT_WINDOW allow\n\n" + "Po změně se vrať do GameLingo. Stav oprávnění se obnoví automaticky." else t("povoleniNavod").replace("%IP%", ip).replace("cz.titulky.tv", packageName).replace("appops set ", "appops set --user 0 "))
                .setPositiveButton("OK", null)
                .show()
        }
    }

    // ------------------------------------------------------------------ pomocníci pro vzhled

    /** Zmenšení celého prostředí (televize má velké písmo už samo o sobě). */
    private val SKALA: Float get() = GameLingoTVUi.menuScale(this)
    private fun dp(x: Int) = (x * SKALA * resources.displayMetrics.density).toInt()

    /** Odsazení pro tlačítka – jen tak široká, jak je potřeba (ne přes celou šířku). */
    private fun obal(top: Int = 0, bottom: Int = 0) =
        LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
            topMargin = dp(top); bottomMargin = dp(bottom)
        }

    private fun zaobleni(barva: Int, radius: Float = 16f, ramecek: Int? = null) = GradientDrawable().apply {
        setColor(barva)
        cornerRadius = if (radius >= 999f) 999f * resources.displayMetrics.density else radius * resources.displayMetrics.density
        if (ramecek != null) setStroke(dp(3), ramecek)
    }

    /** Pozadí, které při výběru ovladačem dostane výrazný rámeček. */
    private fun vyber(barva: Int, ramecekTrvale: Int? = null, radius: Float = 16f) = StateListDrawable().apply {
        addState(intArrayOf(android.R.attr.state_focused), zaobleni(barva, radius, Color.WHITE))
        addState(intArrayOf(), zaobleni(barva, radius, ramecekTrvale))
    }

    private fun svisle() = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
    private fun vodorovne() = LinearLayout(this).apply { orientation = LinearLayout.HORIZONTAL }

    private fun odsazeni(top: Int = 0, bottom: Int = 0) =
        LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
            topMargin = dp(top); bottomMargin = dp(bottom)
        }

    private fun text(s: String, velikost: Float, barva: Int, tucne: Boolean = false) = TextView(this).apply {
        text = s
        textSize = velikost * SKALA
        setTextColor(barva)
        if (tucne) typeface = Typeface.DEFAULT_BOLD
    }

    private fun sekce(s: String) = text(s, 22f, Color.WHITE, tucne = true).apply { setPadding(0, 0, 0, dp(8)) }

    private fun karta() = svisle().apply {
        background = zaobleni(KARTA)
        setPadding(dp(22), dp(16), dp(22), dp(16))
    }

    private fun nadpisLogo(): View = vodorovne().apply {
        gravity = Gravity.CENTER_VERTICAL
        addView(ImageView(this@MainActivity).apply {
            setImageResource(R.drawable.gamelingo_ikona)
            adjustViewBounds = true
        }, LinearLayout.LayoutParams(dp(73), dp(73)))
        addView(text("GameLingo", 30f, Color.WHITE, tucne = true),
            LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
                .apply { leftMargin = dp(12) })
        addView(GameLingoHelp.button(this@MainActivity, "console"),
            GameLingoHelp.layout(this@MainActivity, dp(56), dp(56)))
        setPadding(dp(4), dp(8), dp(4), dp(10))
    }

    private fun tlacitko(s: String, velikost: Float, akce: () -> Unit) = TextView(this).apply {
        text = s
        textSize = velikost * SKALA
        setTextColor(Color.WHITE)
        isFocusable = true
        isClickable = true
        background = vyber(KARTA)
        setOnClickListener { akce() }
    }

    private fun tlacitkoCervene(s: String, akce: () -> Unit) = tlacitko(s, 24f, akce).apply {
        typeface = Typeface.DEFAULT_BOLD
        gravity = Gravity.CENTER
        background = vyber(CERVENA, radius = 999f)
        setPadding(dp(28), dp(14), dp(28), dp(14))
    }

    private fun tlacitkoZelene(s: String, akce: () -> Unit) = tlacitko(s, 20f, akce).apply {
        typeface = Typeface.DEFAULT_BOLD
        gravity = Gravity.CENTER
        background = vyber(ZELENA, radius = 999f)
        setPadding(dp(26), dp(10), dp(26), dp(10))
    }

    /** Řádek "popis …… [Ano | Ne]" – OK přepíná, zeleně svítí zvolená možnost. */
    private fun prepinac(popis: String, cti: () -> Boolean, zapis: (Boolean) -> Unit, zap: String, vyp: String, podpis: String? = null): View {
        val radek = vodorovne().apply { gravity = Gravity.CENTER_VERTICAL }
        val texty = svisle()
        texty.addView(text(popis, pismo(16f, 20f), Color.WHITE).jedenRadek(), plnaSirka())
        // malé šedé vysvětlení pod názvem (co přesně se tím překládá)
        if (!podpis.isNullOrBlank()) texty.addView(text(podpis, pismo(12f, 14f), TEXT2), odsazeni(top = 2))
        radek.addView(texty, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f).apply { rightMargin = dp(12) })
        val velikost = pismo(13.5f, 18f)
        val anoTxt = text(zap, velikost, Color.WHITE).apply { gravity = Gravity.CENTER; maxLines = 1; minWidth = dp(64); setPadding(dp(16), dp(7), dp(16), dp(7)) }
        val neTxt = text(vyp, velikost, Color.WHITE).apply { gravity = Gravity.CENTER; maxLines = 1; minWidth = dp(64); setPadding(dp(16), dp(7), dp(16), dp(7)) }
        val pill = vodorovne().apply {
            isFocusable = true
            isClickable = true
            background = vyber(Color.parseColor("#2A2B36"), radius = 999f)
            setPadding(dp(3), dp(3), dp(3), dp(3))
            addView(anoTxt, ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
            addView(neTxt, ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        }
        fun obnov() {
            val ano = cti()
            anoTxt.background = if (ano) zaobleni(ZELENA, 999f) else null
            neTxt.background = if (!ano) zaobleni(SEDA, 999f) else null
            anoTxt.typeface = if (ano) Typeface.DEFAULT_BOLD else Typeface.DEFAULT
            neTxt.typeface = if (!ano) Typeface.DEFAULT_BOLD else Typeface.DEFAULT
        }
        pill.setOnClickListener { zapis(!cti()); obnov() }
        obnov()
        radek.addView(pill)
        return radek
    }

    private fun nastavObsah(obsah: View, sirka: Int = ViewGroup.LayoutParams.WRAP_CONTENT) {
        val ram = FrameLayout(this).apply {
            setBackgroundColor(CERNA)
            clipToPadding = false // značka BETA sedí v okraji
            if (telefon) setPadding(dp(20), dp(28), dp(20), dp(28)) else setPadding(dp(56), dp(36), dp(56), dp(36))
            addView(obsah, FrameLayout.LayoutParams(sirka, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.CENTER_HORIZONTAL))
            addView(betaZnacka(), FrameLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP or Gravity.END).apply {
                topMargin = -dp(if (telefon) 16 else 20); rightMargin = -dp(if (telefon) 8 else 30)
            })
        }
        setContentView(ScrollView(this).apply {
            setBackgroundColor(CERNA)
            isFillViewport = true
            addView(ram)
        })
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        if (event.action == KeyEvent.ACTION_DOWN && event.keyCode != KeyEvent.KEYCODE_BACK) posledniZpet = null
        // tlačítko Menu na ovladači → vývojářská obrazovka
        if (event.action == KeyEvent.ACTION_UP && event.keyCode == KeyEvent.KEYCODE_MENU) {
            startActivity(Intent(this, VyvojActivity::class.java)); return true
        }
        return super.dispatchKeyEvent(event)
    }
}
