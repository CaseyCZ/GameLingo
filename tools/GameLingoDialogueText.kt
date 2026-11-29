package cz.caseycz.gamelingo

/** Canonicalize layout whitespace only. Case and punctuation can change meaning.
 * Used for a recognized dialogue episode, not to suppress a later repetition. */
internal object GameLingoDialogueText {
    private val whitespace = Regex("[\\s\\p{Z}]+")
    fun normalize(raw: String): String = raw.replace(whitespace, " ").trim().take(240)

    // Keep classic geometry untouched. The explicitly selected short-dialogue
    // mode can pass two-letter lines; numeric noise and isolated glyphs cannot.
    private val shortReplies = setOf("OK","NO","GO","HI","HEY","YES","RUN","HELP","WAIT","STOP","JA","NE","DA","SI","SÍ","OUI","NON","НЕ","ДА","はい","いいえ")
    fun isShortReply(text: String): Boolean =
        text.trim().trim('.', '!', '?', '…').uppercase(java.util.Locale.ROOT) in shortReplies
    fun readableLine(text: String, shortMode: Boolean): Boolean =
        isShortReply(text) || text.count(Char::isLetter) >= (if (shortMode) 2 else 3)
}


/** Shield explicit controller labels and numeric literals, not guessed names. */
internal class GameLingoControllerSymbols(private val original: String) {
    companion object {
        private val pattern = Regex("""\[(?:A|B|X|Y|LB|RB|LT|RT|LS|RS|L1|L2|L3|R1|R2|R3|START|SELECT|OPTIONS|MENU|SHARE|VIEW)\]|[△○×□]""")
        fun symbols(text: String): List<String> = pattern.findAll(text).map { it.value }.sorted().toList()
        private val numeric = Regex("""[+\-−]?\p{Nd}+(?:[.,:/٫٬]\p{Nd}+)*(?:[%‰٪])?""")
        private val protectedPattern = Regex(pattern.pattern + "|" + numeric.pattern)
        fun numericLiterals(text: String): List<String> =
            numeric.findAll(pattern.replace(text," ")).map { it.value }.sorted().toList()
        fun valid(original: String, translated: String): Boolean {
            if (translated.isBlank() || translated.length > 32768 ||
                translated.any { it == '\uFFFD' || (it.code < 32 && it !in "\t\n\r") }) return false
            val buttons = symbols(original)
            val numbers = numericLiterals(original)
            return (buttons.isEmpty() || buttons == symbols(translated)) &&
                (numbers.isEmpty() || numbers == numericLiterals(translated))
        }
    }
    val input: String
    private val pairs: List<Pair<String,String>>
    private val markerPrefix: String
    init {
        var prefix = "GLBUTTON"
        while (original.contains(prefix, ignoreCase = true)) prefix += "Z"
        markerPrefix = prefix
        val tokens = mutableListOf<Pair<String,String>>()
        var index = 0
        input = protectedPattern.replace(original) { match ->
            val marker = prefix + index++ + "TOKEN"
            tokens.add(marker to match.value)
            marker
        }
        pairs = tokens
    }
    fun restore(translated: String): String? {
        var result = translated
        for ((marker,symbol) in pairs) {
            val start = result.indexOf(marker, ignoreCase = true)
            if (start < 0 || result.indexOf(marker, start + marker.length, ignoreCase = true) >= 0) return null
            result = result.replaceRange(start, start+marker.length, symbol)
        }
        if (pairs.isNotEmpty() && Regex(Regex.escape(markerPrefix) + """\d+TOKEN""",
                RegexOption.IGNORE_CASE).containsMatchIn(result)) return null
        if (!valid(original,result)) return null
        return result
    }
}

/** Conservative offline check; unknown/ambiguous short text remains valid. */
internal object GameLingoTranslationLanguage {
    private val markers = mapOf(
        "en" to "the and with from your you have this that what where when should would could please must don't not",
        "cs" to "jsem jsme jste jsou který která které něco všechno ještě příště protože můžeš tady teď proč když nebo",
        "sk" to "som sme ste sú ktorý ktorá ktoré niečo všetko ešte nabudúce pretože môžeš tu prečo keď alebo",
        "de" to "der die das und nicht ich du wir ihr sie mit für haben müssen können bitte jetzt noch warum",
        "pl" to "jest jesteś jesteśmy są który która które coś wszystko jeszcze ponieważ możesz musisz tutaj dlaczego kiedy albo nie",
        "fr" to "vous nous avec dans cette que qui quoi quand pourquoi pour votre avez êtes devons veuillez maintenant encore",
        "es" to "usted ustedes nosotros contigo donde cuando pero nuestro vuestro tienes tenemos puedes debes ahora todavía",
        "it" to "sono siamo siete questo questa questi queste quello quella perché come dove possiamo dobbiamo adesso ancora",
        "pt" to "você vocês conosco consigo onde porém nosso nossa temos podemos devemos agora ainda"
    ).mapValues { (_, value) -> value.split(' ').toSet() }
    private val words = Regex("""[\p{L}']+""")
    fun accepts(text: String, target: String): Boolean {
        if (target !in markers) return true
        val tokens = words.findAll(text.lowercase(java.util.Locale.ROOT)).map { it.value }.toList()
        if (tokens.size < 5) return true
        val unique = tokens.toSet()
        val scores = markers.mapValues { (_, value) -> value.count { it in unique } }
        val targetScore = scores[target] ?: 0
        if (targetScore > 1) return true
        val candidates = scores.filterKeys { it != target }.values.sortedDescending()
        val best = candidates.firstOrNull() ?: return true
        return best < 3 || best - maxOf(targetScore, candidates.getOrElse(1) { 0 }) < 2
    }
}
