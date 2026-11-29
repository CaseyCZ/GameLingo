import Foundation

/// Platform-neutral analysis of an existing OCR crop. No image copies or
/// external libraries. The caller owns the image and its pixel access.
enum GameLingoOCRPreprocessor {
    static let sampleAxisLimit = 64

    struct LuminanceProfile: Equatable {
        let sampleCount: Int
        let low: Int
        let high: Int
        var spread: Int { high - low }
    }

    // Conservative candidate parameters, shared with Kotlin. These are
    // initial safety bounds, not measured OCR-quality thresholds.
    static let targetSpread = 144
    static let minimumSpread = 12
    static let minimumSamples = 16
    static let maximumGainQ8 = 512 // 2x
    static let maximumBrightnessShift = 24

    struct ContrastCurve {
        let gainQ8: Int
        let brightnessShift: Int
        private let table: [UInt8]

        fileprivate init(midpoint: Int, gainQ8: Int, brightnessShift: Int) {
            self.gainQ8 = gainQ8
            self.brightnessShift = brightnessShift
            table = (0...255).map { value in
                UInt8(clamping: midpoint + brightnessShift + (value - midpoint) * gainQ8 / 256)
            }
        }

        func map(_ value: UInt8) -> UInt8 { table[Int(value)] }

        /// Apply a shared RGB offset derived from luminance; preserve alpha and
        /// channel differences except where an RGB channel reaches its limit.
        func apply(_ argb: UInt32) -> UInt32 {
            let before = GameLingoOCRPreprocessor.luminance(argb)
            let delta = Int(table[before]) - before
            let r = UInt32(UInt8(clamping: Int((argb >> 16) & 255) + delta))
            let g = UInt32(UInt8(clamping: Int((argb >> 8) & 255) + delta))
            let b = UInt32(UInt8(clamping: Int(argb & 255) + delta))
            return (argb & 0xFF000000) | (r << 16) | (g << 8) | b
        }
    }

    /// Return no candidate for flat, undersampled, invalid or already
    /// high-contrast crops. The caller must retain the original OCR result.
    static func contrastCurve(for profile: LuminanceProfile) -> ContrastCurve? {
        guard (minimumSamples...(sampleAxisLimit * sampleAxisLimit)).contains(profile.sampleCount),
              (0...255).contains(profile.low), (0...255).contains(profile.high),
              (minimumSpread..<targetSpread).contains(profile.spread) else { return nil }
        let midpoint = (profile.low + profile.high) / 2
        let gain = min(maximumGainQ8, targetSpread * 256 / profile.spread)
        let shift = min(maximumBrightnessShift, max(-maximumBrightnessShift, 128 - midpoint))
        return ContrastCurve(midpoint: midpoint, gainQ8: gain, brightnessShift: shift)
    }

    /// ARGB/RGB integer luminance; alpha is deliberately ignored.
    static func luminance(_ argb: UInt32) -> Int {
        let r = Int((argb >> 16) & 255)
        let g = Int((argb >> 8) & 255)
        let b = Int(argb & 255)
        return (77 * r + 150 * g + 29 * b) >> 8
    }

    /// Uniform cell-center sampling, at most 4096 pixels and a 256-bin histogram.
    /// Percentiles are descriptive only; thin text can fall outside the sample.
    static func profile(width: Int, height: Int,
                        pixelAt: (Int, Int) -> UInt32) -> LuminanceProfile? {
        guard width > 0, height > 0,
              width <= Int(Int32.max), height <= Int(Int32.max) else { return nil }
        let columns = min(width, sampleAxisLimit)
        let rows = min(height, sampleAxisLimit)
        var histogram = [Int](repeating: 0, count: 256)
        for row in 0..<rows {
            let y = Int(Int64(2 * row + 1) * Int64(height) / Int64(2 * rows))
            for column in 0..<columns {
                let x = Int(Int64(2 * column + 1) * Int64(width) / Int64(2 * columns))
                histogram[luminance(pixelAt(x, y))] += 1
            }
        }
        let count = rows * columns
        func percentile(_ percent: Int) -> Int {
            let rank = (count - 1) * percent / 100
            var cumulative = 0
            for (value, frequency) in histogram.enumerated() {
                cumulative += frequency
                if cumulative > rank { return value }
            }
            return 255
        }
        return LuminanceProfile(sampleCount: count, low: percentile(5), high: percentile(95))
    }
}
