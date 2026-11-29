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
                     P.LuminanceProfile(sampleCount: 1, low: 128, high: 128))
        let split = P.profile(width: 64, height: 64) { x, _ in x < 32 ? 0xFF404040 : 0xFFC0C0C0 }
        precondition(split == P.LuminanceProfile(sampleCount: 4096, low: 64, high: 192))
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
        print("OCRPreprocessor: luminance, robust percentiles and bounded sampling passed")
    }
}
