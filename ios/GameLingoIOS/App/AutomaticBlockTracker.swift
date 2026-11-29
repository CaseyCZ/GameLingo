import Foundation
import CoreGraphics

/// A successful read replaces only that zone's observations. A failed or
/// skipped OCR call must never be submitted as an empty read.
struct AutomaticBlockTracker {
    struct Track: Equatable, Identifiable {
        let id: UUID
        let zone: UUID
        var block: AutomaticDialogueLayout.Block
        var confirmations: Int
        var lastSeen: TimeInterval
        var missingSince: TimeInterval? = nil
    }
    private(set) var tracks: [Track] = []
    static let maxTracks = 64
    static let disappearanceGrace: TimeInterval = 0.8
    static func normalized(_ text: String) -> String {
        text.split(whereSeparator: \.isWhitespace).joined(separator: " ")
    }
    static func overlaps(_ a: CGRect, _ b: CGRect) -> Bool {
        let i = a.intersection(b)
        guard !i.isNull, !i.isEmpty else { return false }
        let intersection = i.width * i.height
        let union = a.width * a.height + b.width * b.height - intersection
        return union > 0 && intersection / union >= 0.35
    }
    private static func stableColor(_ previous: UInt32?, _ next: UInt32?) -> UInt32? {
        guard let a = previous, let b = next else { return next }
        let mask: UInt32 = 0xff
        var distance: Int = 0
        for shift in [16, 8, 0] {
            let first = Int((a >> shift) & mask)
            let second = Int((b >> shift) & mask)
            distance = max(distance, abs(first - second))
        }
        return distance <= 20 ? a : b
    }
    private static func stabilized(_ old: AutomaticDialogueLayout.Block, _ new: AutomaticDialogueLayout.Block) -> AutomaticDialogueLayout.Block {
        let a = old.rect, b = new.rect
        let dx0: CGFloat = abs(a.minX - b.minX)
        let dy0: CGFloat = abs(a.minY - b.minY)
        let dx1: CGFloat = abs(a.maxX - b.maxX)
        let dy1: CGFloat = abs(a.maxY - b.maxY)
        let jitter = max(max(dx0, dy0), max(dx1, dy1))
        let tolerance = min(0.005, max(0.002, min(a.height, a.width) * 0.12))
        return .init(text: new.text, rect: jitter <= tolerance ? a : b,
                     layout: jitter <= tolerance ? old.layout : new.layout,
                     background: stableColor(old.background, new.background),
                     ink: stableColor(old.ink, new.ink))
    }
    mutating func reset() { tracks.removeAll() }
    mutating func expire(now: TimeInterval) {
        // Wall time alone is not evidence of disappearance. The video/session
        // watchdog separately clears the tracker when the source disconnects.
        tracks.removeAll { now < $0.lastSeen || ($0.missingSince.map { now < $0 } ?? false) }
    }
    mutating func observe(zone: UUID, blocks: [AutomaticDialogueLayout.Block], now: TimeInterval) {
        expire(now: now)
        let priorOrder = Dictionary(uniqueKeysWithValues: tracks.enumerated().map { ($0.element.id, $0.offset) })
        var previous = tracks.filter { $0.zone == zone }
        tracks.removeAll { $0.zone == zone }
        for raw in blocks.prefix(32) where tracks.count < Self.maxTracks {
            let text = Self.normalized(raw.text)
            guard !text.isEmpty else { continue }
            let block = AutomaticDialogueLayout.Block(text: text, rect: raw.rect, layout: raw.layout,
                                                       background: raw.background, ink: raw.ink)
            if tracks.contains(where: {
                $0.zone == zone && Self.normalized($0.block.text) == Self.normalized(block.text) &&
                Self.overlaps($0.block.rect, block.rect)
            }) { continue }
            if let i = previous.firstIndex(where: {
                Self.normalized($0.block.text) == Self.normalized(block.text) &&
                Self.overlaps($0.block.rect, block.rect)
            }) {
                var old = previous.remove(at: i)
                old.block = Self.stabilized(old.block, block)
                old.confirmations = min(2, old.confirmations + 1)
                old.lastSeen = now
                old.missingSince = nil
                tracks.append(old)
            } else {
                tracks.append(Track(id: UUID(), zone: zone, block: block, confirmations: 1, lastSeen: now))
            }
        }
        // Preserve a confirmed block missed by a single OCR read, including
        // partial reads of a zone. A different block in its place is a change.
        let observed = tracks.filter { $0.zone == zone }
        for var old in previous where old.confirmations >= 2 && tracks.count < Self.maxTracks {
            let conflicting = observed.filter { Self.overlaps($0.block.rect, old.block.rect) }
            // One inconsistent OCR read is not a confirmed replacement.
            // Preserve the last translated block until the new reading repeats.
            if conflicting.contains(where: { $0.confirmations >= 2 }) { continue }
            if !conflicting.isEmpty {
                old.missingSince = old.missingSince ?? now
                tracks.append(old)
                continue
            }
            if let since = old.missingSince {
                if now - since >= Self.disappearanceGrace { continue }
            } else { old.missingSince = now }
            tracks.append(old)
        }
        // Preserve existing display order even if Vision returns blocks in a different order.
        tracks = tracks.enumerated().sorted {
            let lhs = priorOrder[$0.element.id] ?? (priorOrder.count + $0.offset)
            let rhs = priorOrder[$1.element.id] ?? (priorOrder.count + $1.offset)
            return lhs < rhs
        }.map(\.element)
    }
}
