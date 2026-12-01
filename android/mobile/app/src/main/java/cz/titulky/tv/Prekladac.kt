package cz.caseycz.gamelingo

import android.os.Handler
import android.os.Looper
import org.json.JSONArray
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder
import java.util.concurrent.Executors

/**
 * Online providers and local translation cache only.
 * The on-device translation SDK is not shipped.
 */
class Prekladac(context: android.content.Context? = null, cilovy: String = "cs", zdrojovy: String = "en") {

    /** Cílový jazyk překladu (kód: cs, sk, de, pl, fr, es, it). */
    @Volatile var cil: String = cilovy
        private set
    @Volatile var zdrojovyJazyk: String = zdrojovy
        private set

    private fun upravVstup(text: String): String =
        if (zdrojovyJazyk == "en" && zdrojovyJazyk != cil) upravSlang(text.trim()) else text.trim()

    @Volatile private var zavreno = false

    fun nastavZdroj(kod: String) { zdrojovyJazyk = kod }
    fun nastavJazyk(kod: String) { cil = kod }

    private val ui = Handler(Looper.getMainLooper())
    private val sit = java.util.concurrent.ThreadPoolExecutor(
        1, 1, 0L, java.util.concurrent.TimeUnit.MILLISECONDS,
        java.util.concurrent.ArrayBlockingQueue<Runnable>(8),
        java.util.concurrent.ThreadPoolExecutor.AbortPolicy())
    private val pribehSit = Executors.newSingleThreadExecutor()
    private val pribehObsazen = java.util.concurrent.atomic.AtomicBoolean(false)

    /** Story má jeden výsledek a vlastní omezenou online práci; Standardní cesta zůstává oddělená. */
    fun prelozPribeh(text: String, hotovo: (String) -> Unit, chyba: (String) -> Unit) {
        val vstup = upravVstup(text)
        if (vstup.isEmpty()) { chyba("Prázdný vstup"); return }
        val jazyk = cil
        val source = zdrojovyJazyk
        val cacheRevision = GameLingoTranslationCache.revision()
        cachedOrRun(vstup, source, jazyk, hotovo, chyba) {
            prelozPribehMiss(vstup, source, jazyk, hotovo, chyba, cacheRevision)
        }
    }

    private fun prelozPribehMiss(vstup: String, source: String, jazyk: String,
                                 hotovo: (String) -> Unit, chyba: (String) -> Unit, cacheRevision: Long) {
        val strategie = PrekladPribehu({ t, callback ->
            if (!pribehObsazen.compareAndSet(false, true)) false
            else try {
                pribehSit.execute {
                    val vysledek = try { guardedGoogle(t, jazyk, source) }
                    finally { pribehObsazen.set(false) }
                    ui.post {
                        if (!currentPair(source, jazyk)) { callback(null); return@post }
                        if (!vysledek.isNullOrBlank()) remember("google-gtx-v1", source, jazyk, t, vysledek, cacheRevision)
                        callback(vysledek)
                    }
                }
                true
            } catch (_: java.util.concurrent.RejectedExecutionException) { pribehObsazen.set(false); false }
        }, { t, ok, err -> prelozOnlineMiss(t, source, jazyk, ok, { err() }, cacheRevision, skipGoogle = true) }, { ms, block -> ui.postDelayed({ block() }, ms) })
        strategie.preloz(vstup, {
            if (!currentPair(source, jazyk)) chyba("Změna jazyka nebo relace") else hotovo(it)
        }, { chyba("Překlad není dostupný v časovém rozpočtu") })
    }

    /** Paměť na už přeložené věty – ve hrách se věty často opakují. */
    private val cacheContext = context?.applicationContext
    private val offline = GameLingoMobileOffline(cacheContext)

    private fun currentPair(source: String, target: String) =
        !zavreno && zdrojovyJazyk == source && cil == target

    private fun cachedOrRun(text: String, source: String, target: String,
                            hotovo: (String) -> Unit, chyba: (String) -> Unit,
                            miss: () -> Unit) {
        if (!currentPair(source, target)) { chyba("Změna jazyka nebo relace"); return }
        if (text.isBlank()) { chyba("Prázdný vstup"); return }
        if (source == target) { zdroj = "originál"; hotovo(text); return }
        val lookupRevision = GameLingoTranslationCache.revision()
        GameLingoTranslationCache.lookup(cacheContext, source, target, text) { cached ->
            ui.post {
                if (!currentPair(source, target)) chyba("Změna jazyka nebo relace")
                else if (cached != null && GameLingoTranslationCache.revision() == lookupRevision &&
                    GameLingoControllerSymbols.valid(text, cached)) { zdroj = "paměť"; hotovo(cached) }
                else miss()
            }
        }
    }

    private fun remember(engine: String, source: String, target: String, text: String, result: String, cacheRevision: Long) {
        GameLingoTranslationCache.remember(cacheContext, engine, source, target, text, result, cacheRevision)
    }

    var pripraven = false
        private set

    /** Provider posledního úspěšného překladu (pro diagnostiku). */
    @Volatile var zdroj = ""
        private set

    /** Když Google selže, chvíli ho nezkoušet (ať každá věta nečeká na chybu). */
    private val googleBreaker = GameLingoCircuitBreaker()
    private val edgeBreaker = GameLingoCircuitBreaker()
    private val myMemoryBreaker = GameLingoCircuitBreaker()

    private fun guardedProvider(breaker: GameLingoCircuitBreaker, call: () -> String?): String? {
        val ticket = breaker.acquire(android.os.SystemClock.elapsedRealtime()) ?: return null
        var success: Boolean? = null
        try {
            val result = runCatching { call() }.getOrNull()?.takeIf { it.isNotBlank() }
            success = result != null
            return result
        } finally {
            breaker.complete(ticket, success, android.os.SystemClock.elapsedRealtime())
        }
    }

    private fun guardedGoogle(text: String, target: String, source: String): String? =
        guardedProvider(googleBreaker) {
            val result = runCatching { google(text, target, source) }.getOrNull()
            if (result.isNullOrBlank()) chybGooglu++
            result
        }
    @Volatile private var edgeToken: String? = null
    @Volatile private var edgeTokenDo = 0L
    /** Kolikrát Google selhal (pro záznam). */
    @Volatile var chybGooglu = 0
        private set

    /** Online path is configured; this does not prove network/provider reachability. */
    fun priprav(hotovo: () -> Unit, chyba: (String) -> Unit) {
        if (zavreno) { chyba("Překladač je zavřený"); return }
        offline.prepare(zdrojovyJazyk, cil)
        pripraven = true
        hotovo()
    }

    /** Přeloží anglický text do češtiny. */
    fun preloz(text: String, hotovo: (String) -> Unit, chyba: (String) -> Unit) {
        val vstup = upravVstup(text)
        if (vstup.isEmpty()) { chyba("Prázdný vstup"); return }
        val source = zdrojovyJazyk
        val target = cil
        val cacheRevision = GameLingoTranslationCache.revision()
        cachedOrRun(vstup, source, target, hotovo, chyba) {
            prelozOnlineMiss(vstup, source, target, hotovo, chyba, cacheRevision)
        }
    }

    private fun prelozOnlineMiss(vstup: String, source: String, target: String,
                                 hotovo: (String) -> Unit, chyba: (String) -> Unit, cacheRevision: Long,
                                 skipGoogle: Boolean = false) {
        offline.prepare(source, target)
        val queuedAt = android.os.SystemClock.elapsedRealtime()
        val queuedLanguageRevision = GameLingoLanguages.revision
        if (runCatching { sit.execute {
            val waited = android.os.SystemClock.elapsedRealtime() - queuedAt
            GameLingoNetworkPerformance.waitMs(waited)
            if (queuedLanguageRevision != GameLingoLanguages.revision || waited > 5000L) {
                GameLingoNetworkPerformance.discard()
                ui.post { chyba("Překlad čekal příliš dlouho") }
                return@execute
            }
            if (!currentPair(source, target)) { ui.post { chyba("Změna jazyka nebo relace") }; return@execute }
            var vysledek = if (skipGoogle) null else guardedGoogle(vstup, target, source)
            var odkud = if (vysledek != null) "google" else ""
            if (vysledek.isNullOrBlank()) {
                vysledek = guardedProvider(edgeBreaker) {
                    val result = runCatching { edge(vstup, target, source) }.getOrNull()
                    if (result.isNullOrBlank()) edgeToken = null
                    result
                }
                if (!vysledek.isNullOrBlank()) odkud = "microsoft"
            }
            if (vysledek.isNullOrBlank() && vstup.toByteArray(Charsets.UTF_8).size <= 500) {
                vysledek = guardedProvider(myMemoryBreaker) { myMemory(vstup, target, source) }
                if (!vysledek.isNullOrBlank()) odkud = "mymemory"
            }
            val hotovyText = vysledek
            ui.post {
                if (!currentPair(source, target)) { chyba("Změna jazyka nebo relace"); return@post }
                if (!hotovyText.isNullOrBlank()) {
                    zdroj = odkud
                    val engine = when (odkud) {
                        "google" -> "google-gtx-v1"
                        "microsoft" -> "microsoft-edge-v1"
                        else -> "mymemory-v1"
                    }
                    remember(engine, source, target, vstup, hotovyText, cacheRevision)
                    hotovo(hotovyText)
                } else {
                    // All enabled online providers failed.
                    offlineResult(vstup, source, target, cacheRevision, true, hotovo, chyba)
                }
            }
        } }.isFailure) chyba("Překladová fronta je plná nebo uzavřená")
    }

    /** Rychlý náhled z lokální cache; síťový překlad běží samostatně. */
    fun prelozRychle(text: String, hotovo: (String) -> Unit, chyba: (String) -> Unit) {
        val vstup = upravVstup(text)
        if (vstup.isEmpty()) { chyba("Prázdný vstup"); return }
        val source = zdrojovyJazyk
        val target = cil
        val cacheRevision = GameLingoTranslationCache.revision()
        cachedOrRun(vstup, source, target, hotovo, chyba) {
            offlineResult(vstup, source, target, cacheRevision, false, hotovo, chyba)
        }
    }

    /** Neoficiální adresa Google Překladače (stejnou používají rozšíření do prohlížečů). */
    // Local fallback shares request language and cache epochs with the online pipeline.
    private fun offlineResult(vstup: String, source: String, target: String, cacheRevision: Long,
                              cacheResult: Boolean, hotovo: (String) -> Unit, chyba: (String) -> Unit) {
        if (!currentPair(source, target)) { chyba("Změna jazyka nebo relace"); return }
        val languageRevision = GameLingoLanguages.revision
        val shield = GameLingoControllerSymbols(vstup)
        offline.translate(shield.input, source, target) { raw ->
            val result = raw?.let { shield.restore(it) }
            if (!currentPair(source, target) || GameLingoLanguages.revision != languageRevision) {
                chyba("Změna jazyka nebo relace")
            } else if (result.isNullOrBlank() || !GameLingoTranslationLanguage.accepts(result, target)) {
                chyba("Offline překlad není připraven nebo dostupný")
            } else {
                zdroj = "mlkit"
                if (cacheResult) remember("mlkit-v1", source, target, vstup, result, cacheRevision)
                hotovo(result)
            }
        }
    }

    private fun providerConnection(address: String): HttpURLConnection {
        val url = URL(address)
        val permitted = when (url.host) {
            "translate.googleapis.com" -> url.path == "/translate_a/single"
            "edge.microsoft.com" -> url.path == "/translate/auth"
            "api-edge.cognitive.microsofttranslator.com" -> url.path == "/translate"
            "api.mymemory.translated.net" -> url.path == "/get"
            else -> false
        }
        require(url.protocol == "https" && permitted && url.userInfo == null &&
            (url.port == -1 || url.port == 443) && url.ref == null) { "Nepovolená adresa překladače" }
        return (url.openConnection() as HttpURLConnection).apply {
            instanceFollowRedirects = false
            useCaches = false
            setRequestProperty("Cache-Control", "no-store")
        }
    }

    private fun providerStatus(connection: HttpURLConnection, breaker: GameLingoCircuitBreaker): Int {
        val status = connection.responseCode
        if (status == 429 || status == 503) {
            breaker.limited(android.os.SystemClock.elapsedRealtime(),
                GameLingoCircuitBreaker.retryAfterMs(connection.getHeaderField("Retry-After"), System.currentTimeMillis()))
        }
        return status
    }

    private fun boundedBody(connection: HttpURLConnection, limit: Int = 65536): String {
        val output = java.io.ByteArrayOutputStream()
        val buffer = ByteArray(4096)
        val deadline = android.os.SystemClock.elapsedRealtime() + 5000L
        connection.inputStream.use { stream ->
            while (true) {
                if (android.os.SystemClock.elapsedRealtime() >= deadline) throw java.io.IOException("Provider response timeout")
                val count = stream.read(buffer)
                if (count < 0) break
                if (output.size() + count > limit) throw java.io.IOException("Oversized provider response")
                output.write(buffer, 0, count)
            }
        }
        return output.toString("UTF-8")
    }

    private fun google(text: String, cilJazyk: String = cil, sourceJazyk: String = zdrojovyJazyk): String? {
        val shield = GameLingoControllerSymbols(text)
        return googleRaw(shield.input, cilJazyk, sourceJazyk)?.let { shield.restore(it) }?.takeIf { GameLingoTranslationLanguage.accepts(it, cilJazyk) }
    }

    private fun googleRaw(text: String, cilJazyk: String = cil, sourceJazyk: String = zdrojovyJazyk): String? {
        val adresa = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=$sourceJazyk&tl=$cilJazyk&dt=t&q=" +
            URLEncoder.encode(text, "UTF-8")
        val spojeni = providerConnection(adresa)
        try {
            spojeni.connectTimeout = 1500
            spojeni.readTimeout = 2000
            spojeni.setRequestProperty("User-Agent", "Mozilla/5.0")
            if (providerStatus(spojeni, googleBreaker) != 200) { spojeni.disconnect(); return null }
            val json = boundedBody(spojeni)
            // odpověď: [[["přeložená věta","původní",…],["další věta",…]],…]
            val kusy = JSONArray(json).getJSONArray(0)
            val sb = StringBuilder()
            for (i in 0 until kusy.length()) {
                val kus = kusy.optJSONArray(i) ?: return null
                val segment = kus.opt(0) as? String ?: return null
                sb.append(segment)
            }
            return sb.toString().trim().ifEmpty { null }
        } catch (e: Exception) {
            spojeni.disconnect()
            throw e
        }
        // úspěch: spojení NEzavírat – další překlad ho použije znovu (ušetří ~0,3 s na navázání)
    }

    /**
     * Microsoft Translator přes token prohlížeče Edge (neoficiální, bez registrace).
     * Token platí ~10 min, bereme ho znovu po 8 minutách.
     */
    private fun edge(text: String, target: String, source: String): String? {
        val shield = GameLingoControllerSymbols(text)
        return edgeRaw(shield.input, target, source)?.let { shield.restore(it) }?.takeIf { GameLingoTranslationLanguage.accepts(it, target) }
    }

    private fun edgeRaw(text: String, target: String, source: String): String? {
        val ted = System.currentTimeMillis()
        var token = edgeToken
        if (token == null || ted > edgeTokenDo) {
            val s = providerConnection("https://edge.microsoft.com/translate/auth")
            s.connectTimeout = 1500; s.readTimeout = 2000
            s.setRequestProperty("User-Agent", "Mozilla/5.0")
            try {
                if (providerStatus(s, edgeBreaker) != 200) return null
                token = boundedBody(s, 16384).trim()
            } finally { s.disconnect() }
            if (token.isNullOrEmpty() || token.any { it.code !in 33..126 }) return null
            edgeToken = token
            edgeTokenDo = ted + 8 * 60_000L
        }
        val spojeni = providerConnection("https://api-edge.cognitive.microsofttranslator.com/translate?from=$source&to=$target&api-version=3.0")
        try {
        spojeni.connectTimeout = 1500; spojeni.readTimeout = 2500
        spojeni.requestMethod = "POST"
        spojeni.doOutput = true
        spojeni.setRequestProperty("Authorization", "Bearer $token")
        spojeni.setRequestProperty("Content-Type", "application/json; charset=UTF-8")
        val telo = JSONArray().put(org.json.JSONObject().put("Text", text)).toString()
        spojeni.outputStream.use { it.write(telo.toByteArray(Charsets.UTF_8)) }
        val status = providerStatus(spojeni, edgeBreaker)
        if (status == 401 || status == 403) edgeToken = null
        if (status != 200) return null
        val json = boundedBody(spojeni)
        val rows = JSONArray(json)
        if (rows.length() != 1) return null
        val translations = rows.getJSONObject(0).getJSONArray("translations")
        for (i in 0 until translations.length()) {
            val item = translations.optJSONObject(i) ?: continue
            if (item.optString("to").equals(target, ignoreCase = true))
                return (item.opt("text") as? String)?.trim()?.ifEmpty { null }
        }
        return null
        } finally { spojeni.disconnect() }
    }

    /** MyMemory – veřejná překladová služba zdarma bez registrace (s denním limitem). */
    private fun myMemory(text: String, target: String, source: String): String? {
        val shield = GameLingoControllerSymbols(text)
        return myMemoryRaw(shield.input, target, source)?.let { shield.restore(it) }?.takeIf { GameLingoTranslationLanguage.accepts(it, target) }
    }

    private fun myMemoryRaw(text: String, target: String, source: String): String? {
        val adresa = "https://api.mymemory.translated.net/get?langpair=$source%7C$target&q=" + URLEncoder.encode(text, "UTF-8")
        val spojeni = providerConnection(adresa)
        try {
        spojeni.connectTimeout = 1500; spojeni.readTimeout = 3000
        if (providerStatus(spojeni, myMemoryBreaker) != 200) return null
        val json = org.json.JSONObject(boundedBody(spojeni))
        val status = json.optInt("responseStatus", 0)
        if (status == 429 || status == 503) myMemoryBreaker.limited(android.os.SystemClock.elapsedRealtime(), null)
        if (status != 200) return null
        val preklad = (json.getJSONObject("responseData").opt("translatedText") as? String)?.trim()
            ?: return null
        // po vyčerpání limitu vrací místo překladu varování
        if (preklad.isEmpty() || preklad.uppercase().startsWith("MYMEMORY WARNING")) return null
        return preklad
        } finally { spojeni.disconnect() }
    }

    /** Udržuje spojení s Googlem "teplé", aby první věta po pauze nečekala na připojení. */
    fun udrzujSpojeni() {
        // The real next caption is the only half-open probe.
        // Avoid synthetic requests that would reset real failure counts.
        return
    }

    fun zavri() {
        zavreno = true
        offline.close()
        sit.shutdown()
        pribehSit.shutdown()
    }

    companion object {
        /** Hovorová angličtina ze her → spisovná, ať překladač rozumí. */
        private val SLANG = listOf(
            "gonna" to "going to",
            "wanna" to "want to",
            "gotta" to "got to",
            "ain't" to "is not",
            "'em" to "them",
            "y'all" to "you all",
            "kinda" to "kind of",
            "sorta" to "sort of",
            "outta" to "out of",
            "lemme" to "let me",
            "gimme" to "give me",
            "dunno" to "don't know",
            "c'mon" to "come on",
            "y'know" to "you know",
            "'cause" to "because",
            "cuz" to "because",
            "'til" to "until",
            "'round" to "around",
            "ol'" to "old",
            "fixing to" to "going to",
            "fixin' to" to "going to",
            "fora" to "for a"
        ).map { (z, na) ->
            Regex("(?i)(?<![\\p{L}'])" + Regex.escape(z) + "(?![\\p{L}])") to na
        }

        /**
         * Časté chyby čtení z obrazu (ozdobné písmo ve hrách) → správné slovo.
         * Velikost písmen se bere přesně (např. "Im" opravit, ale ne "im" uvnitř jiného textu).
         */
        private val OCR = listOf(
            // ztracený apostrof
            "Im" to "I'm", "Ive" to "I've", "Ill" to "I'll", "Itl" to "It'll", "Itll" to "It'll",
            "dont" to "don't", "Dont" to "Don't", "cant" to "can't", "Cant" to "Can't",
            "didnt" to "didn't", "Didnt" to "Didn't", "doesnt" to "doesn't", "Doesnt" to "Doesn't",
            "isnt" to "isn't", "Isnt" to "Isn't", "wasnt" to "wasn't", "Wasnt" to "Wasn't",
            "werent" to "weren't", "arent" to "aren't", "havent" to "haven't", "hasnt" to "hasn't",
            "couldnt" to "couldn't", "wouldnt" to "wouldn't", "shouldnt" to "shouldn't",
            "thats" to "that's", "Thats" to "That's", "whats" to "what's", "Whats" to "What's",
            "theres" to "there's", "Theres" to "There's", "youre" to "you're", "Youre" to "You're",
            "theyre" to "they're", "Theyre" to "They're", "youve" to "you've", "Youve" to "You've",
            "Lets" to "Let's",
            // písmeno navíc / záměna m ↔ rn ↔ nm
            "somneone" to "someone", "Somneone" to "Someone", "sorneone" to "someone", "Sorneone" to "Someone",
            "somnething" to "something", "sornething" to "something", "Sornething" to "Something",
            "tirne" to "time", "corne" to "come", "Corne" to "Come", "rnore" to "more", "rnoney" to "money",
            "frorn" to "from", "Frorn" to "From", "sorne" to "some", "Sorne" to "Some",
            "nmy" to "my", "rny" to "my", "Rny" to "My"
        ).map { (z, na) -> Regex("(?<![\\p{L}'])" + Regex.escape(z) + "(?![\\p{L}'])") to na }

        fun upravSlang(text: String): String {
            var t = text
            // nula uprostřed/na konci slova je písmeno o ("to0" → "too", "s0" → "so", "y0u" → "you")
            t = t.replace(Regex("(?<=\\p{L})0|(?<![\\p{L}\\p{N}])0(?=\\p{L})"), "o")
            for ((r, na) in OCR) t = r.replace(t, na)
            for ((r, na) in SLANG) t = r.replace(t, na)
            // "huntin'", "nothin'" → "hunting", "nothing"
            t = t.replace(Regex("(?<=\\p{L}{2})in'(?![\\p{L}])"), "ing")
            return t
        }
    }
}
