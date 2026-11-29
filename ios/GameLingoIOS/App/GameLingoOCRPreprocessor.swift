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
