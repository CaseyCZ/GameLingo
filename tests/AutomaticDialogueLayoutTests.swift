import Foundation
import CoreGraphics

@main struct AutomaticDialogueLayoutTests {
    static func main() {
        let crop = AutomaticDialogueLayout.searchArea
        let box = AutomaticDialogueLayout.fullFrameRect(croppedVision: CGRect(x: 0.3, y: 0.1, width: 0.4, height: 0.1), crop: crop)!
        precondition(abs(box.minY - 0.93) < 0.00001)
        precondition(abs(box.width - 0.4) < 0.00001)
        let dialogue = AutomaticDialogueLayout.Line(text: "Hello", rect: box)
        let hud = AutomaticDialogueLayout.Line(text: "HUD", rect: CGRect(x: 0.02, y: 0.9, width: 0.08, height: 0.03))
        let upper = AutomaticDialogueLayout.Line(text: "Mission", rect: CGRect(x: 0.35, y: 0.70, width: 0.3, height: 0.03))
        let result = AutomaticDialogueLayout.select([hud, upper, dialogue])!
        precondition(result.text == "Hello")
        precondition(abs(result.layout.centerX - 0.5) < 0.00001)
        precondition(abs(result.layout.bottomY - 0.965) < 0.00001)
        precondition(abs(result.layout.width - 0.46) < 0.00001)
        let above = AutomaticDialogueLayout.Line(text: "First", rect: CGRect(x: 0.3, y: 0.895, width: 0.4, height: 0.03))
        precondition(AutomaticDialogueLayout.select([dialogue, above])?.text == "First Hello")
        precondition(AutomaticDialogueLayout.select([hud]) == nil)
        precondition(AutomaticDialogueLayout.fullFrameRect(croppedVision: .null, crop: crop) == nil)
        precondition(AutomaticDialogueLayout.fullFrameRect(croppedVision: CGRect(x: -0.1, y: 0, width: 0.5, height: 0.2), crop: crop) == nil)
        // Out-of-order input and separate OCR blocks form one sentence.
        let first = AutomaticDialogueLayout.Line(text: "Arthur: We need to", rect: CGRect(x: 0.25, y: 0.73, width: 0.5, height: 0.03))
        let second = AutomaticDialogueLayout.Line(text: "leave now!", rect: CGRect(x: 0.32, y: 0.765, width: 0.36, height: 0.03))
        let third = AutomaticDialogueLayout.Line(text: "John: Wait.", rect: CGRect(x: 0.32, y: 0.80, width: 0.36, height: 0.03))
        let multi = AutomaticDialogueLayout.blocks([third, second, first], centered: false)
        precondition(multi.count == 2)
        precondition(multi.contains { $0.text == "Arthur: We need to leave now!" })
        precondition(multi.contains { $0.text == "John: Wait." })
        precondition(AutomaticDialogueLayout.startsTurn("Žofie: Ano."))
        precondition(AutomaticDialogueLayout.startsTurn("太郎：はい"))
        precondition(AutomaticDialogueLayout.startsTurn("— Stop!"))
        precondition(!AutomaticDialogueLayout.startsTurn("12:30"))
        precondition(!AutomaticDialogueLayout.startsTurn("at the time: now"))
        let initial = AutomaticOCRZone.initial
        precondition(initial.count == 1 && initial[0].enabled && initial[0].valid)
        precondition(AutomaticOCRZone.validated(initial + initial).count == 1)
        var restored = initial[0]
        restored.rect = CGRect(x: 0, y: 0.02, width: 1, height: 0.16)
        restored.centered = false
        restored.enabled = false
        restored.name = "Renamed"
        restored.restoreArea()
        precondition(restored.id == initial[0].id && !restored.enabled && restored.name == "Renamed")
        precondition(restored.rect == AutomaticDialogueLayout.searchArea && restored.centered)
        var custom = AutomaticOCRZone(name: "Custom", rect: crop, dialogueDefault: false)
        custom.restoreArea()
        precondition(custom.rect == CGRect(x: 0.2, y: 0.2, width: 0.6, height: 0.25) && !custom.centered)
        let minimumAtEdge = AutomaticOCRZone(name: "Minimum", rect: CGRect(x: 0.92, y: 0.96, width: 0.08, height: 0.04))
        precondition(AutomaticOCRZone.validated([minimumAtEdge]).count == 1)
        let invalid = AutomaticOCRZone(name: "Invalid", rect: CGRect(x: 0.9, y: 0, width: 0.5, height: 1))
        precondition(AutomaticOCRZone.validated([invalid]).isEmpty)
        let many = (0..<11).map { AutomaticOCRZone(name: String($0), rect: crop) }
        precondition(AutomaticOCRZone.validated(many).count == 10)
        precondition(AutomaticDialogueLayout.select([hud], centered: false)?.text == "HUD")
        let blocks = AutomaticDialogueLayout.blocks([hud, dialogue, upper], centered: false)
        precondition(blocks.count == 3)
        let menu = AutomaticDialogueLayout.select([.init(text: "PLAY", rect: CGRect(x: 0.01, y: 0.01, width: 0.05, height: 0.03))], centered: false)!
        precondition(abs(menu.layout.width - 0.08) < 0.00001)
        precondition(abs(menu.layout.centerX - 0.04) < 0.00001)
        var styled = blocks[0]
        styled.background = 0xffff00
        styled.ink = 0
        precondition(styled.background == 0xffff00 && styled.ink == 0)
        let nearA = "Find the missing fragment of the treasure map"
        let nearB = "Find the missing fragnent of the treasure map"
        precondition(AutomaticBlockTracker.similar(nearA, nearB))
        precondition(!AutomaticBlockTracker.similar("Collect the missing fragments 1/5", "Collect the missing fragments 2/5"))
        precondition(!AutomaticBlockTracker.similar("No", "Now"))
        let testZone = UUID()
        func nearBlock(_ text: String) -> AutomaticDialogueLayout.Block {
            .init(text: text, rect: styled.rect, layout: styled.layout)
        }
        var balanced = AutomaticBlockTracker()
        balanced.observe(zone: testZone, blocks: [nearBlock(nearA)], now: 1)
        balanced.observe(zone: testZone, blocks: [nearBlock(nearA)], now: 2)
        let stableID = balanced.tracks[0].id
        balanced.observe(zone: testZone, blocks: [nearBlock(nearB)], now: 3)
        balanced.observe(zone: testZone, blocks: [nearBlock(nearB)], now: 4)
        precondition(balanced.tracks.contains { $0.id == stableID })
        balanced.observe(zone: testZone, blocks: [nearBlock(nearA)], now: 5)
        precondition(balanced.tracks.count == 1 && balanced.tracks[0].id == stableID)
        balanced.observe(zone: testZone, blocks: [nearBlock(nearB)], now: 6)
        balanced.observe(zone: testZone, blocks: [nearBlock(nearB)], now: 7)
        balanced.observe(zone: testZone, blocks: [nearBlock(nearB)], now: 8)
        precondition(balanced.tracks.count == 1 && balanced.tracks[0].confirmed && balanced.tracks[0].block.text == nearB)
        var strong = AutomaticBlockTracker()
        strong.observe(zone: testZone, blocks: [nearBlock(nearA)], now: 1, stability: .stable)
        strong.observe(zone: testZone, blocks: [nearBlock(nearA)], now: 2, stability: .stable)
        precondition(!strong.tracks[0].confirmed)
        strong.observe(zone: testZone, blocks: [nearBlock(nearA)], now: 3, stability: .stable)
        precondition(strong.tracks[0].confirmed)
        var tracker = AutomaticBlockTracker()
        let zone = UUID(), other = UUID()
        var stability = AutomaticBlockTracker()
        stability.observe(zone: zone, blocks: [styled], now: 1)
        var jittered = AutomaticDialogueLayout.Block(text: styled.text, rect: styled.rect.offsetBy(dx: 0.001, dy: 0), layout: styled.layout)
        jittered.background = 0xfbfb00
        jittered.ink = 0
        stability.observe(zone: zone, blocks: [jittered], now: 2)
        precondition(stability.tracks.first?.block == styled)
        tracker.observe(zone: zone, blocks: blocks, now: 1)
        let ids = Set(tracker.tracks.map(\.id))
        tracker.observe(zone: zone, blocks: blocks, now: 2)
        precondition(tracker.tracks.allSatisfy { $0.confirmations == 2 } && Set(tracker.tracks.map(\.id)) == ids)
        tracker.observe(zone: other, blocks: [blocks[0]], now: 2)
        tracker.observe(zone: zone, blocks: [], now: 3)
        precondition(tracker.tracks.count == 4)
        precondition(tracker.tracks.filter { $0.zone == zone }.allSatisfy { $0.missingSince == 3 && $0.lastSeen == 2 })
        tracker.observe(zone: zone, blocks: blocks, now: 3.3)
        precondition(Set(tracker.tracks.filter { $0.zone == zone }.map(\.id)) == ids)
        precondition(tracker.tracks.allSatisfy { $0.missingSince == nil })
        tracker.observe(zone: zone, blocks: [], now: 4)
        tracker.observe(zone: zone, blocks: [], now: 4.3)
        tracker.expire(now: 4.81)
        precondition(tracker.tracks.count == 4) // elapsed time is not a new OCR observation
        tracker.observe(zone: zone, blocks: [], now: 4.9)
        precondition(tracker.tracks.count == 1 && tracker.tracks[0].zone == other)
        var conflictingTracker = AutomaticBlockTracker()
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Original quest")], now: 1)
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Original quest")], now: 2)
        let staleID = conflictingTracker.tracks[0].id
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Changed quest A")], now: 3)
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Changed quest B")], now: 4)
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Changed quest C")], now: 5)
        precondition(conflictingTracker.tracks.contains { $0.id == staleID })
        conflictingTracker.expire(now: 6)
        precondition(conflictingTracker.tracks.contains { $0.id == staleID })
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Changed quest D")], now: 6)
        precondition(!conflictingTracker.tracks.contains { $0.id == staleID })
        precondition(!conflictingTracker.tracks.contains { $0.confirmed })
        conflictingTracker.observe(zone: zone, blocks: [nearBlock("Changed quest D")], now: 7)
        precondition(conflictingTracker.tracks.count == 1 && conflictingTracker.tracks[0].confirmed)
        var textTracker = AutomaticBlockTracker()
        func withText(_ text: String) -> AutomaticDialogueLayout.Block {
            .init(text: text, rect: styled.rect, layout: styled.layout)
        }
        textTracker.observe(zone: zone, blocks: [withText("Let us go."), withText("Let  us go.")], now: 1)
        precondition(textTracker.tracks.count == 1)
        let originalID = textTracker.tracks[0].id
        textTracker.observe(zone: zone, blocks: [withText("Let us\n go.")], now: 2)
        precondition(textTracker.tracks[0].id == originalID && textTracker.tracks[0].confirmations == 2)
        textTracker.observe(zone: zone, blocks: [withText("Let US go.")], now: 3)
        precondition(textTracker.tracks.contains { $0.id == originalID && $0.confirmations == 2 })
        precondition(textTracker.tracks.contains { $0.id != originalID && $0.confirmations == 1 })
        textTracker.observe(zone: zone, blocks: [withText("Let us go.")], now: 3.1)
        precondition(textTracker.tracks.count == 1 && textTracker.tracks[0].id == originalID)
        textTracker.observe(zone: zone, blocks: [withText("Let US go.")], now: 4)
        textTracker.observe(zone: zone, blocks: [withText("Let US go.")], now: 5)
        precondition(textTracker.tracks.count == 1 && textTracker.tracks[0].id != originalID && textTracker.tracks[0].confirmations == 2)
        tracker.expire(now: 8)
        precondition(tracker.tracks.count == 1)
        tracker.reset()
        precondition(tracker.tracks.isEmpty)
        // A mission can remain on screen for an entire match, even if other
        // zones monopolize OCR or the scheduler skips an unchanged frame.
        var mission = AutomaticBlockTracker()
        let quest = blocks[0]
        let otherQuest = blocks[1]
        mission.observe(zone: zone, blocks: [quest, otherQuest], now: 10)
        mission.observe(zone: zone, blocks: [quest, otherQuest], now: 11)
        let questID = mission.tracks.first { $0.block.text == quest.text }!.id
        mission.expire(now: 1811)
        precondition(mission.tracks.count == 2)
        mission.observe(zone: zone, blocks: [otherQuest], now: 1812)
        mission.expire(now: 1815)
        precondition(mission.tracks.contains { $0.id == questID })
        mission.observe(zone: zone, blocks: [quest, otherQuest], now: 1816)
        precondition(mission.tracks.contains { $0.id == questID && $0.missingSince == nil })
        mission.observe(zone: zone, blocks: [otherQuest], now: 1817)
        mission.observe(zone: zone, blocks: [otherQuest], now: 1818)
        precondition(mission.tracks.count == 1 && mission.tracks[0].block.text == otherQuest.text)
        // One full-screen custom zone must not discard all but eight menu items.
        let menuLines = (0..<24).map { i in
            AutomaticDialogueLayout.Line(text: "Menu \(i)", rect: CGRect(
                x: 0.04 + Double(i % 4) * 0.24, y: 0.05 + Double(i / 4) * 0.15,
                width: 0.16, height: 0.035))
        }
        let menuBlocks = AutomaticDialogueLayout.blocks(menuLines, centered: false)
        precondition(menuBlocks.count == 24)
        var fullScreen = AutomaticBlockTracker()
        fullScreen.observe(zone: zone, blocks: menuBlocks, now: 1)
        fullScreen.observe(zone: zone, blocks: menuBlocks, now: 2)
        precondition(fullScreen.tracks.count == 24 && fullScreen.tracks.allSatisfy { $0.confirmations == 2 })
        print("AUTOMATIC_DIALOGUE_LAYOUT_TESTS passed")
    }
}
