import Foundation

/// Shared preset meaning: stable, balanced, fast. Platform-specific floors
/// account for different recognition engines and device capabilities.
struct OCRCadence {
    let dialogue: TimeInterval
    let frame: TimeInterval
    let gameText: TimeInterval

    static func preset(_ key: String) -> OCRCadence {
        switch key {
        case "automatic": return OCRCadence(dialogue: 0.42, frame: 0.37, gameText: 0.45)
        case "street": return OCRCadence(dialogue: 0.28, frame: 0.26, gameText: 0.30)
        default: return OCRCadence(dialogue: 0.60, frame: 0.55, gameText: 0.65)
        }
    }

    /// A separate budget for the yellow area. A slow read stretches only
    /// its own interval. The busy/actor gate still prevents overlapping OCR.
    func gameTextInterval(asText: Bool, recentCost: TimeInterval) -> TimeInterval {
        let floor = gameText * (asText ? 1.25 : 1)
        let cost = recentCost.isFinite ? max(0, recentCost) : 0
        return max(floor, min(1.5, cost * 1.5))
    }
}

/// Start-to-start budget. Pressure: 0 normal, 1 constrained, 2 hot, 3 critical.
enum OCRAdaptiveBudget {
    static func record(previous: TimeInterval, elapsed: TimeInterval) -> TimeInterval {
        let old = previous.isFinite ? min(1, max(0, previous)) : 0
        guard elapsed.isFinite, elapsed >= 0 else { return old }
        let cost = min(1, elapsed)
        return old == 0 ? cost : old * 0.75 + cost * 0.25
    }
    static func interval(base: TimeInterval, recentCost: TimeInterval,
                         pressure: Int, zones: Int = 1) -> TimeInterval {
        let floor = base.isFinite ? min(1.5, max(0.05, base)) : 0.6
        let cost = recentCost.isFinite ? min(1, max(0, recentCost)) : 0
        // Limit round-robin delay under normal conditions. Heat overrides it.
        let cap = max(floor, min(1.5, 4.0 / Double(max(1, min(10, zones)))))
        let thermalFloor: TimeInterval = pressure >= 3 ? 1.5 : pressure == 2 ? 1 : pressure == 1 ? 0.6 : 0
        return max(thermalFloor, max(floor, min(cap, cost * 1.5)))
    }
    static func allowsRetry(pressure: Int, recentCost: TimeInterval) -> Bool {
        pressure == 0 && recentCost.isFinite && recentCost >= 0 && recentCost < 0.20
    }
    static func devicePressure() -> Int {
        #if os(iOS) || os(macOS)
        let info = ProcessInfo.processInfo
        switch info.thermalState {
        case .critical: return 3
        case .serious: return 2
        case .fair: return 1
        case .nominal: return info.isLowPowerModeEnabled ? 1 : 0
        @unknown default: return 1
        }
        #else
        return 0
        #endif
    }
}
