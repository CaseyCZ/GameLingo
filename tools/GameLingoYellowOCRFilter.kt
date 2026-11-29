package cz.caseycz.gamelingo

/** Opt-in filter for explicit controller prompts, never generic menu labels. */
internal object GameLingoIgnoredLines {
    private fun normalize(text: String): String =
        text.trim().replace(Regex("\\s+"), " ").lowercase(java.util.Locale.ROOT)
    fun entries(raw: String): Set<String> =
        raw.take(8192).lineSequence().take(100).map(::normalize).filter { it.isNotEmpty() }.toSet()
    fun keeps(text: String, entries: Set<String>): Boolean = normalize(text) !in entries
}

internal object GameLingoYellowOCRFilter {
    private val prompt = Regex("""(?i)^(?:press|hold|tap) +(?:button +)?(?:A|B|X|Y|LB|RB|LT|RT|L1|L2|L3|R1|R2|R3|START|SELECT|OPTIONS|MENU|\[(?:A|B|X|Y|LB|RB|LT|RT|L1|L2|L3|R1|R2|R3|START|SELECT|OPTIONS|MENU)\])(?: +to +(?:continue|confirm|skip|select|go back))?[.!]?$""")

    private val numericHUD = Regex("""^(?:hp|xp)\s*[:+]?\s*\d+(?:\s*/\s*\d+)?%?$""")
    fun isHUD(text: String): Boolean {
        val value = text.trim().lowercase(java.util.Locale.ROOT)
        return value == "hp" || value == "nsc" || numericHUD.matches(value)
    }
    private val controllerLabels = setOf("LB", "RB", "LT", "RT", "L1", "L2", "L3", "R1", "R2", "R3")
    // The explicit list is independent of the optional controller prompt filter.
    fun meetsMinimumHeight(lineHeight: Int, cropHeight: Int, percent: Int): Boolean =
        percent <= 0 || (lineHeight > 0 && cropHeight > 0 && lineHeight.toLong() * 100 >= cropHeight.toLong() * percent.coerceIn(1, 5))

    fun keepsAutomaticDialogue(text: String, filterMenus: Boolean, ignored: Set<String>): Boolean =
        GameLingoIgnoredLines.keeps(text, ignored) &&
            text.trim().uppercase(java.util.Locale.ROOT) !in controllerLabels &&
            (!filterMenus || !isHUD(text)) && keeps(text, filterMenus)

    fun keeps(text: String, enabled: Boolean): Boolean =
        !enabled || !prompt.matches(text.trim())
}
