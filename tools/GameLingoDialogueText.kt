package cz.titulky.tv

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
