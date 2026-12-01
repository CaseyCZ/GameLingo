import Foundation

@main
struct OCRCadenceTests {
    static func main() {
        let automaticIgnored = OCRIgnoredLines.entries("  Inventory  \nSPEED LIMIT")
        let automaticLines = ["Inventory", "Press [A] to continue", "I need the inventory.", "No!"]
        precondition(automaticLines.filter {
            YellowOCRFilter.keepsAutomaticDialogue($0, filterMenus: true, ignored: automaticIgnored)
        } == ["I need the inventory.", "No!"])
        precondition(YellowOCRFilter.keepsAutomaticDialogue("Press [A] to continue", filterMenus: false, ignored: automaticIgnored))
        precondition(!YellowOCRFilter.keepsAutomaticDialogue("speed limit", filterMenus: false, ignored: automaticIgnored))
        precondition(YellowOCRFilter.keepsAutomaticDialogue("I pressed A to continue.", filterMenus: true, ignored: automaticIgnored))
        let stable = OCRCadence.preset("classic")
        let balanced = OCRCadence.preset("automatic")
        let fast = OCRCadence.preset("street")
        precondition(stable.dialogue > balanced.dialogue && balanced.dialogue > fast.dialogue)
        precondition(stable.frame > balanced.frame && balanced.frame > fast.frame)
        precondition(stable.gameTextInterval(asText: false, recentCost: 0) == 0.65)
        precondition(fast.gameTextInterval(asText: false, recentCost: 0) == 0.30)
        precondition(fast.gameTextInterval(asText: true, recentCost: 0) == 0.375)
        precondition(fast.gameTextInterval(asText: false, recentCost: 0.8) > 1.1)
        precondition(fast.gameTextInterval(asText: true, recentCost: 20) == 1.5)
        precondition(fast.gameTextInterval(asText: false, recentCost: .nan) == 0.30)
        precondition(OCRCadence.preset("unknown").dialogue == stable.dialogue)
        let b = OCRAdaptiveBudget.self
        precondition(b.interval(base: 0.28, recentCost: 0, pressure: 0) == 0.28)
        precondition(abs(b.interval(base: 0.28, recentCost: 0.6, pressure: 0) - 0.9) < 0.0001)
        precondition(b.interval(base: 0.28, recentCost: 0.9, pressure: 0, zones: 10) == 0.4)
        precondition(b.interval(base: 0.6, recentCost: 0.9, pressure: 0, zones: 10) == 0.6)
        precondition(b.interval(base: 0.28, recentCost: 0, pressure: 1) == 0.6)
        precondition(b.interval(base: 0.28, recentCost: 0, pressure: 2) == 1)
        precondition(b.interval(base: 0.28, recentCost: 0, pressure: 3) == 1.5)
        precondition(b.interval(base: 0.28, recentCost: .nan, pressure: 0) == 0.28)
        precondition(b.record(previous: 0, elapsed: 2) == 1)
        precondition(abs(b.record(previous: 0.8, elapsed: 0.4) - 0.7) < 0.0001)
        precondition(b.record(previous: 0.5, elapsed: -.infinity) == 0.5)
        precondition(b.allowsRetry(pressure: 0, recentCost: 0.19))
        precondition(!b.allowsRetry(pressure: 0, recentCost: 0.20))
        precondition(!b.allowsRetry(pressure: 1, recentCost: 0))
        for reply in ["OK", "NO!", "GO", "HEY", "Ja", "Не", "はい"] {
            precondition(YellowOCRFilter.isShortReply(reply))
        }
        for hud in ["HP", "NSC", "HP 50/100", "XP: 10"] {
            precondition(YellowOCRFilter.isHUD(hud))
            precondition(!YellowOCRFilter.keepsAutomaticDialogue(hud, filterMenus: true, ignored: []))
        }
        precondition(!YellowOCRFilter.isHUD("My HP is low."))
        precondition(YellowOCRFilter.keepsAutomaticDialogue("HP", filterMenus: false, ignored: []))
        for prompt in ["Press A", "Hold R2", "TAP [X] to continue.", "Press button LB to go back"] {
            precondition(YellowOCRFilter.keeps(prompt, enabled: false))
            precondition(!YellowOCRFilter.keeps(prompt, enabled: true))
        }
        for option in ["YES", "NO", "LEAVE", "Hold on", "Press X to open the door", "A", "Inventory"] {
            precondition(YellowOCRFilter.keeps(option, enabled: true))
        }
        for shortChoice in ["NO", "OK", "NE", "はい", "YES"] {
            precondition(YellowOCRFilter.hasReadableText(shortChoice))
        }
        for noise in ["", "X", "1", "A!", "..."] {
            precondition(!YellowOCRFilter.hasReadableText(noise))
        }
        let ignored = OCRIgnoredLines.entries("  SAVE  GAME\nLoading\n")
        precondition(!OCRIgnoredLines.keeps("save game", entries: ignored))
        precondition(OCRIgnoredLines.keeps("Please save game now", entries: ignored))
        precondition(OCRIgnoredLines.keeps("Loading", entries: []))
        var window = DialogueWindow()
        precondition(window.render(source: "First", translation: "První", enabled: true, now: 1) == "První")
        precondition(window.render(source: "Second", translation: "Druhý", enabled: true, now: 2) == "První\nDruhý")
        precondition(window.render(source: "Second", translation: "Druhá", enabled: true, now: 3) == "První\nDruhá")
        precondition(window.render(source: "Third", translation: "Třetí", enabled: true, now: 20) == "Třetí")
        precondition(window.render(source: "Fourth", translation: "Čtvrtý", enabled: false, now: 21) == "Čtvrtý")
        window.reset()
        _ = window.render(source: "1", translation: "A", enabled: true, now: 1, previousCount: 2)
        _ = window.render(source: "2", translation: "B", enabled: true, now: 2, previousCount: 2)
        precondition(window.render(source: "3", translation: "C", enabled: true, now: 3, previousCount: 2) == "A\nB\nC")
        precondition(window.render(source: "4", translation: "D", enabled: true, now: 4, previousCount: 1) == "C\nD")
        window.reset()
        precondition(window.render(source: "Let us go.", translation: "Pojďme.", enabled: true, now: 1) == "Pojďme.")
        precondition(window.render(source: "Let US go.", translation: "Pusťte NÁS.", enabled: true, now: 2) == "Pojďme.\nPusťte NÁS.")
        precondition(window.render(source: "Let  US go.", translation: "Pusťte nás!", enabled: true, now: 3) == "Pojďme.\nPusťte nás!")
        print("OCRCadence: mode order, independent adaptive budget, fallback and yellow filter passed")
    }
}
