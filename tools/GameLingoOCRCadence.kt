package cz.caseycz.gamelingo

internal object GameLingoOCRCadence {
    fun dialogue(mode: String, phone: Boolean, lowPower: Boolean): Long {
        if (lowPower && !phone) return 600L
        return when (mode) {
            "automatic" -> if (phone) 85L else 200L
            "street" -> if (phone) 70L else 150L
            else -> if (phone) 100L else 250L
        }
    }
    /** Automatic zones share one reader. TV uses a conservative capture floor. */
    fun automaticZones(mode: String, phone: Boolean): Long =
        if (phone) dialogue(mode, true, false)
        else when (mode) {
            "automatic" -> 300L
            "street" -> 250L
            else -> 350L
        }

    /** Two dialogue opportunities per game-text opportunity, with bounded
     * yellow starvation under slow capture/OCR. A single reader still owns the work. */
    fun standaloneRegion(blue: Boolean, yellow: Boolean, blueSinceYellow: Int, yellowAgeMs: Long): Int {
        if (!yellow) return 1
        if (!blue) return 2
        return if (blueSinceYellow >= 2 || (blueSinceYellow > 0 && yellowAgeMs >= 1200L)) 2 else 1
    }

    // Direct-on-TV uses a single shared reader. This is a minimum gap,
    // not a guarantee that OCR can complete at this rate.
    fun standaloneYellowInterval(mode: String): Long = when (mode) {
        "classic" -> 800L
        "automatic" -> 500L
        "street" -> 250L
        else -> 0L
    }

    fun gameText(mode: String, asText: Boolean, lowPower: Boolean, recentCostMs: Long): Long {
        val base = when (mode) { "automatic" -> 200L; "street" -> 150L; else -> 250L }
        val floor = maxOf(if (lowPower) 600L else 0L, if (asText) base * 5 / 4 else base)
        return maxOf(floor, (recentCostMs.coerceIn(0L, 1000L) * 3 / 2))
    }
}

/** Only reports absence or a slow operation; it never releases an active reader. */
internal object GameLingoCaptureWatchdog {
    // Stop the session rather than release/reuse a reader with work in flight.
    fun mustStop(busy: Boolean, ocrAgeMs: Long) = busy && ocrAgeMs >= 30_000L
    fun state(frameAgeMs: Long, busy: Boolean, ocrAgeMs: Long): String = when {
        busy && ocrAgeMs >= 15000L -> "OCR bez odpovědi – další čtení nespouštím"
        frameAgeMs >= 5000L -> "Nepřicházejí snímky (obraz může být neměnný)"
        busy && ocrAgeMs >= 5000L -> "OCR trvá déle než 5 s"
        else -> "Bez zjištěného výpadku"
    }
}

/** Start-to-start scheduling; the existing busy gate still owns the reader. */
internal object GameLingoOCRAdaptiveBudget {
    fun record(previousMs: Long, elapsedMs: Long): Long {
        val old = previousMs.coerceIn(0L,1000L)
        if (elapsedMs < 0L) return old
        val cost = elapsedMs.coerceAtMost(1000L)
        return if (old == 0L) cost else (old*3 + cost)/4
    }
    fun interval(baseMs: Long, recentCostMs: Long, pressure: Int, zones: Int = 1): Long {
        val floor = baseMs.coerceIn(50L,1500L)
        val cap = maxOf(floor,minOf(1500L,4000L/zones.coerceIn(1,10)))
        val thermalFloor = when {
            pressure >= 3 -> 1500L
            pressure == 2 -> 1000L
            pressure == 1 -> 600L
            else -> 0L
        }
        return maxOf(thermalFloor,floor,minOf(cap,recentCostMs.coerceIn(0L,1000L)*3/2))
    }
    fun allowsRetry(pressure: Int, recentCostMs: Long): Boolean =
        pressure == 0 && recentCostMs in 0L until 200L
}

// Source-driven dialogue uses the existing Hide on source gone setting.
internal object GameLingoSourceLifetime {
    fun followsSource(fixed: Boolean, hideOnGone: Boolean, story: Boolean) = !fixed && hideOnGone && !story
    fun deadline(now: Long, duration: Long, follows: Boolean) = if (follows) Long.MAX_VALUE else now + duration
    fun overlayDuration(duration: Long, follows: Boolean) = if (follows) 0L else duration
}
internal class GameLingoOCRFailureRecovery {
    private var failures = 0
    private var replacements = 0
    fun success() { failures = 0; replacements = 0 }
    // Only completed failures qualify, never an in-flight call.
    fun failed(): Int {
        if (++failures < 3) return 0
        failures = 0
        return if (++replacements <= 2) 1 else 2
    }
}
