import Foundation

/// Monotonic, per-provider breaker. Tokens from an older generation cannot
/// close a circuit opened by newer completions.
struct TranslationCircuitBreaker {
    struct Ticket {
        fileprivate let generation: UInt64
        fileprivate let probe: Bool
    }
    private var generation: UInt64 = 0
    private var failures = 0
    private var openUntil: TimeInterval?
    private var probing = false

    mutating func acquire(now: TimeInterval) -> Ticket? {
        if let until = openUntil {
            guard now >= until, !probing else { return nil }
            probing = true
            return Ticket(generation: generation, probe: true)
        }
        return Ticket(generation: generation, probe: false)
    }

    static func retryAfter(_ raw: String?, wallNow: Date = Date()) -> TimeInterval? {
        guard let value = raw?.trimmingCharacters(in: .whitespacesAndNewlines),
              !value.isEmpty, value.utf8.count <= 128 else { return nil }
        if let seconds = Double(value), seconds.isFinite, seconds >= 0 {
            return min(86400, seconds)
        }
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.timeZone = TimeZone(secondsFromGMT: 0)
        format.dateFormat = "EEE, dd MMM yyyy HH:mm:ss zzz"
        format.isLenient = false
        guard let date = format.date(from: value) else { return nil }
        return min(86400, max(0, date.timeIntervalSince(wallNow)))
    }

    mutating func limited(now: TimeInterval, retryAfter: TimeInterval?) {
        let delay = max(60, min(86400, retryAfter ?? 0))
        openUntil = max(openUntil ?? now, now + delay)
        generation &+= 1
        probing = false
    }

    /// nil is cancellation/local invalid input, not a provider error.
    mutating func complete(_ ticket: Ticket, success: Bool?, now: TimeInterval) {
        guard ticket.generation == generation else { return }
        if ticket.probe {
            guard probing else { return }
            probing = false
            generation &+= 1
            if success == true {
                failures = 0
                openUntil = nil
            } else {
                openUntil = now + 30
            }
            return
        }
        guard openUntil == nil, let success else { return }
        if success { failures = 0; return }
        failures += 1
        if failures >= 2 {
            generation &+= 1
            openUntil = now + 30
        }
    }
}
