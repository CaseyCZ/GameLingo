package cz.caseycz.gamelingo

/** Same monotonic state machine as iOS. Safe across story and standard workers. */
internal class GameLingoCircuitBreaker {
    data class Ticket internal constructor(val generation: Long, val probe: Boolean)
    private var generation = 0L
    private var failures = 0
    private var openUntil: Long? = null
    private var probing = false

    companion object {
        fun retryAfterMs(raw: String?, wallNow: Long): Long? {
            val value = raw?.trim()?.takeIf { it.isNotEmpty() && it.length <= 128 } ?: return null
            value.toLongOrNull()?.let { return if (it >= 0) it.coerceAtMost(86_400L) * 1000L else null }
            val format = java.text.SimpleDateFormat("EEE, dd MMM yyyy HH:mm:ss zzz", java.util.Locale.US).apply { isLenient = false; timeZone = java.util.TimeZone.getTimeZone("GMT") }
            val position = java.text.ParsePosition(0)
            val parsed = format.parse(value, position) ?: return null
            if (position.index != value.length) return null
            return (parsed.time - wallNow).coerceIn(0L, 86_400_000L)
        }
    }

    @Synchronized fun acquire(now: Long): Ticket? {
        val until = openUntil
        if (until != null) {
            if (now < until || probing) return null
            probing = true
            return Ticket(generation, true)
        }
        return Ticket(generation, false)
    }

    // A provider throttle must immediately invalidate outstanding tickets.
    @Synchronized fun limited(now: Long, retryAfterMs: Long?) {
        val delay = (retryAfterMs ?: 0L).coerceIn(60_000L, 86_400_000L)
        openUntil = maxOf(openUntil ?: now, now + delay)
        generation++
        probing = false
    }

    @Synchronized fun complete(ticket: Ticket, success: Boolean?, now: Long) {
        if (ticket.generation != generation) return
        if (ticket.probe) {
            if (!probing) return
            probing = false
            generation++
            if (success == true) {
                failures = 0
                openUntil = null
            } else openUntil = now + 30_000L
            return
        }
        if (openUntil != null || success == null) return
        if (success) { failures = 0; return }
        failures++
        if (failures >= 2) {
            generation++
            openUntil = now + 30_000L
        }
    }
}
