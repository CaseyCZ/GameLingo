import Foundation

@main
struct OCRPreprocessorTests {
    static func main() {
        typealias P = GameLingoOCRPreprocessor
        precondition(P.luminance(0xFF000000) == 0)
        precondition(P.luminance(0xFFFFFFFF) == 255)
        precondition(P.luminance(0x00FF0000) == 76)
        precondition(P.luminance(0xFF00FF00) == 149)
        precondition(P.luminance(0xFF0000FF) == 28)
        precondition(P.profile(width: 0, height: 10) { _, _ in fatalError("invalid crop read") } == nil)
        precondition(P.profile(width: 1, height: -1) { _, _ in fatalError("invalid crop read") } == nil)
        precondition(P.profile(width: 1, height: 1) { _, _ in 0xFF808080 } ==
                     P.LuminanceProfile(sampleCount: 1, low: 128, high: 128, median: 128, middleSamples: 1))
        let split = P.profile(width: 64, height: 64) { x, _ in x < 32 ? 0xFF404040 : 0xFFC0C0C0 }
        precondition(split == P.LuminanceProfile(sampleCount: 4096, low: 64, high: 192, median: 64, middleSamples: 0))
        precondition(split?.spread == 128)
        // Two isolated outliers must not determine the percentile contrast.
        let outliers = P.profile(width: 64, height: 64) { x, y in
            if x == 0 && y == 0 { return 0 }
            if x == 63 && y == 63 { return 0xFFFFFFFF }
            return 0xFF606060
        }
        precondition(outliers?.spread == 0)
        var samples = 0
        let maximum = Int(Int32.max)
        let large = P.profile(width: maximum, height: maximum) { x, y in
            precondition(x >= 0 && x < maximum && y >= 0 && y < maximum)
            samples += 1
            return 0xFF808080
        }
        precondition(samples == 4096 && large?.sampleCount == 4096)
        // Identical fixtures on both platforms. Low contrast must be expanded,
        // brightness bounded, and flat/high-contrast images left alone.
        let curve = P.contrastCurve(for: .init(sampleCount: 4096, low: 64, high: 128))!
        precondition(curve.gainQ8 == 512 && curve.brightnessShift == 24)
        precondition(curve.map(64) == 56 && curve.map(128) == 184)
        precondition(curve.apply(0x80404040) == 0x80383838)
        precondition(curve.apply(0xFF604020) == 0xFF5E3E1E)
        precondition(curve.map(0) == 0 && curve.map(255) == 255)
        let dark = P.contrastCurve(for: .init(sampleCount: 16, low: 10, high: 30))!
        precondition(dark.brightnessShift == 24 && dark.map(10) == 24 && dark.map(30) == 64)
        let bright = P.contrastCurve(for: .init(sampleCount: 16, low: 190, high: 230))!
        precondition(bright.brightnessShift == -24 && bright.map(190) == 146 && bright.map(230) == 226)
        for rejected in [(15, 64, 128), (4097, 64, 128), (16, 40, 40), (16, 40, 51),
                         (16, 0, 144), (16, 0, 255), (16, -1, 64), (16, 0, 256),
                         (16, 200, 50), (16, Int.min, Int.max)] {
            precondition(P.contrastCurve(for: .init(sampleCount: rejected.0, low: rejected.1, high: rejected.2)) == nil)
        }
        for candidate in [curve, dark, bright] {
            for value in 1...255 {
                precondition(candidate.map(UInt8(value)) >= candidate.map(UInt8(value - 1)))
            }
        }
        precondition(P.resizePlan(width: 640, height: 120, lineHeight: 12) ==
                     P.ResizePlan(width: 1280, height: 240))
        precondition(P.resizePlan(width: 641, height: 121, lineHeight: 20) ==
                     P.ResizePlan(width: 961, height: 181))
        // A 2x output would exceed the pixel budget; try 1.5x instead.
        precondition(P.resizePlan(width: 1000, height: 400, lineHeight: 10) ==
                     P.ResizePlan(width: 1500, height: 600))
        precondition(P.resizePlan(width: 512, height: 512, lineHeight: 12) ==
                     P.ResizePlan(width: 1024, height: 1024))
        for rejected in [(1920, 1080, 12), (2048, 100, 12), (640, 100, 24),
                         (640, 100, 0), (640, 5, 6), (1, 100, 12),
                         (Int.max, 100, 12), (640, -1, 12)] {
            precondition(P.resizePlan(width: rejected.0, height: rejected.1, lineHeight: rejected.2) == nil)
        }
        // Shared exact pixel vectors; no geometry or alpha changes.
        let original: [UInt32] = [0x80FF0000, 0xFF00FF00, 0x000000FF, 0xFF808080]
        var gray = original
        precondition(P.applyFilter(.grayscale, to: &gray, width: 2, height: 2))
        precondition(gray == [0x804C4C4C, 0xFF959595, 0x001C1C1C, 0xFF808080])
        var binary = original
        precondition(P.applyFilter(.threshold(128), to: &binary, width: 2, height: 2))
        precondition(binary == [0x80000000, 0xFFFFFFFF, 0x00000000, 0xFFFFFFFF])
        precondition(P.PixelFilter.threshold(0).apply(0x80000000) == 0x80FFFFFF)
        precondition(P.PixelFilter.threshold(255).apply(0xFFFEFEFE) == 0xFF000000)
        precondition(P.PixelFilter.threshold(255).apply(0xFFFFFFFF) == 0xFFFFFFFF)
        var inverted = original
        precondition(P.applyFilter(.inverted, to: &inverted, width: 2, height: 2))
        precondition(inverted == [0x8000FFFF, 0xFFFF00FF, 0x00FFFF00, 0xFF7F7F7F])
        precondition(P.applyFilter(.inverted, to: &inverted, width: 2, height: 2))
        precondition(inverted == original)
        for dimensions in [(0, 2), (-1, 2), (1, 3), (2048, 2048), (Int.max, 2)] {
            var unchanged = original
            precondition(!P.applyFilter(.inverted, to: &unchanged, width: dimensions.0, height: dimensions.1))
            precondition(unchanged == original)
        }
        precondition(original == [0x80FF0000, 0xFF00FF00, 0x000000FF, 0xFF808080])
        let weak = P.LuminanceProfile(sampleCount: 100, low: 64, high: 128)
        let colorful = P.profile(width: 10, height: 10) { x, _ in x < 5 ? 0xFFFF0000 : 0xFFFFFF00 }!
        precondition(colorful.colorfulSamples == 100 && colorful.spread == 150)
        let brightInk = P.profile(width: 10, height: 10) { x, _ in x < 2 ? 0xFF202020 : 0xFFE0E0E0 }!
        precondition(brightInk.median == 224 && brightInk.middleSamples == 0)
        let twoClusters = P.profile(width: 10, height: 10) { x, _ in x < 8 ? 0xFF202020 : 0xFFE0E0E0 }!
        let mixed = P.LuminanceProfile(sampleCount: 100, low: 16, high: 240, median: 128, middleSamples: 30)
        func choose(_ p: P.LuminanceProfile, _ line: Int = 30, _ confidence: Double? = 0.60,
                    retried: Bool = false, lowPower: Bool = false) -> P.RetryChoice? {
            P.chooseRetry(width: 640, height: 120, lineHeight: line, confidence: confidence,
                          profile: p, alreadyRetried: retried, lowPower: lowPower)
        }
        precondition(choose(weak, 12) == .resize(.init(width: 1280, height: 240)))
        precondition(choose(weak) == .contrast)
        precondition(choose(colorful) == .filter(.grayscale))
        precondition(choose(brightInk) == .filter(.inverted))
        precondition(choose(twoClusters) == .filter(.threshold(128)))
        precondition(choose(mixed) == nil)
        let invalidConfidences: [Double?] = [nil, 0, -1, 0.75, 1, .nan, .infinity]
        for confidence in invalidConfidences {
            precondition(choose(weak, 12, confidence) == nil)
        }
        precondition(choose(weak, retried: true) == nil && choose(weak, lowPower: true) == nil)
        precondition(choose(.init(sampleCount: 100, low: 40, high: 40), 12) == nil)
        precondition(choose(.init(sampleCount: 100, low: Int.min, high: Int.max)) == nil)
        precondition(choose(.init(sampleCount: 100, low: 32, high: 224, median: 255)) == nil)
        precondition(P.chooseRetry(width: 1920, height: 1080, lineHeight: 12, confidence: 0.6, profile: weak) == nil)

        // Retry selection is independent of language; reject invalid confidence
        // and severe text loss, and invoke the alternate OCR at most once.
        let baseline = P.OCRQuality(text: "Příliš žluťoučký", confidence: 0.60)
        let improved = P.OCRQuality(text: "Příliš žluťoučký", confidence: 0.90)
        precondition(P.shouldAcceptRetry(original: baseline, candidate: improved))
        for candidate in [
            P.OCRQuality(text: "", confidence: 0.99),
            P.OCRQuality(text: "...", confidence: 0.99),
            P.OCRQuality(text: "Příliš", confidence: 0.99),
            P.OCRQuality(text: "Příliš žluťoučký Příliš žluťoučký", confidence: 0.99),
            P.OCRQuality(text: baseline.text, confidence: nil),
            P.OCRQuality(text: baseline.text, confidence: .nan),
            P.OCRQuality(text: baseline.text, confidence: 1.01),
            P.OCRQuality(text: baseline.text, confidence: 0.70),
            P.OCRQuality(text: String(repeating: "a", count: 4097), confidence: 0.99)
        ] {
            precondition(!P.shouldAcceptRetry(original: baseline, candidate: candidate))
        }
        precondition(!P.shouldAcceptRetry(original: .init(text: "Test", confidence: 0.73),
                                          candidate: .init(text: "Test", confidence: 0.78)))
        precondition(P.shouldAcceptRetry(original: .init(text: "字幕認識", confidence: 0.60),
                                         candidate: .init(text: "字幕認識", confidence: 0.90)))
        var attempts = 0
        func retry(_ original: P.OCRQuality, _ choice: P.RetryChoice?, _ output: P.OCRQuality?) -> P.OCRQuality {
            P.retryOnce(original: original, choice: choice, quality: { $0 }) { _ in
                attempts += 1
                return output
            }
        }
        precondition(retry(baseline, nil, improved).confidence == baseline.confidence && attempts == 0)
        precondition(retry(improved, .contrast, baseline).confidence == improved.confidence && attempts == 0)
        precondition(retry(.init(text: "", confidence: 0.60), .contrast, improved).text.isEmpty && attempts == 0)
        precondition(retry(baseline, .contrast, nil).confidence == baseline.confidence && attempts == 1)
        precondition(retry(baseline, .contrast, .init(text: "?", confidence: 0.99)).text == baseline.text && attempts == 2)
        precondition(retry(baseline, .contrast, improved).confidence == improved.confidence && attempts == 3)
        print("OCRPreprocessor: bounded analysis, filters and single retry selection passed")
    }
}
