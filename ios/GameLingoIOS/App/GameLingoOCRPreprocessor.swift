import Foundation
#if canImport(CoreImage)
import CoreImage
import Vision
#endif

/// Platform-neutral analysis of an existing OCR crop. No image copies or
/// external libraries. The caller owns the image and its pixel access.
enum GameLingoOCRPreprocessor {
    static let sampleAxisLimit = 64

    struct LuminanceProfile: Equatable {
        let sampleCount: Int
        let low: Int
        let high: Int
        let median: Int?
        let colorfulSamples: Int
        let middleSamples: Int?
        var spread: Int { high - low }

        init(sampleCount: Int, low: Int, high: Int, median: Int? = nil,
             colorfulSamples: Int = 0, middleSamples: Int? = nil) {
            self.sampleCount = sampleCount
            self.low = low
            self.high = high
            self.median = median
            self.colorfulSamples = colorfulSamples
            self.middleSamples = middleSamples
        }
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

    // Initial, deliberately bounded retry size. Only a measured OCR line in
    // the existing crop can request enlargement; no whole-screen fallback.
    static let targetLineHeight = 24
    static let maximumResizeSide = 2048
    static let maximumResizePixels = 1_048_576

    struct ResizePlan: Equatable {
        let width: Int
        let height: Int
    }

    /// A 1.5x or 2x candidate with a maximum 4 MiB RGBA output.
    /// Round output dimensions down; callers must map pixel coordinates back
    /// using the actual width/height ratios, not a nominal scaling factor.
    static func resizePlan(width: Int, height: Int, lineHeight: Int) -> ResizePlan? {
        guard (2...maximumResizeSide).contains(width),
              (2...maximumResizeSide).contains(height),
              (1..<targetLineHeight).contains(lineHeight),
              lineHeight <= height else { return nil }
        let factors = lineHeight < 16 ? [4, 3] : [3]
        for numerator in factors {
            let w = width * numerator / 2
            let h = height * numerator / 2
            if w <= maximumResizeSide && h <= maximumResizeSide &&
                w * h <= maximumResizePixels {
                return ResizePlan(width: w, height: h)
            }
        }
        return nil
    }

    #if canImport(CoreImage)
    /// Native, lazy resampling of an already cropped image. Output is local
    /// to that crop with a zero origin; the original image stays untouched.
    static func enlargedCrop(_ crop: CIImage, lineHeight: Int) -> CIImage? {
        let bounds = crop.extent
        guard !bounds.isInfinite, !bounds.isNull,
              bounds.minX.isFinite, bounds.minY.isFinite,
              bounds.width.isFinite, bounds.height.isFinite,
              bounds.width >= 2, bounds.height >= 2,
              bounds.width <= CGFloat(maximumResizeSide),
              bounds.height <= CGFloat(maximumResizeSide),
              bounds.width.rounded(.down) == bounds.width,
              bounds.height.rounded(.down) == bounds.height,
              let plan = resizePlan(width: Int(bounds.width), height: Int(bounds.height),
                                    lineHeight: lineHeight) else { return nil }
        let local = crop.transformed(by: CGAffineTransform(translationX: -bounds.minX, y: -bounds.minY))
        let output = local.transformed(by: CGAffineTransform(scaleX: CGFloat(plan.width) / bounds.width,
                                                            y: CGFloat(plan.height) / bounds.height))
        return output.cropped(to: CGRect(x: 0, y: 0, width: CGFloat(plan.width), height: CGFloat(plan.height)))
    }
    #endif

#if canImport(CoreImage) && canImport(Vision)
    /// Retry only an unambiguous single line in the already selected zone.
    /// Keep the original Vision observation for all overlay geometry.
    static func refinedVisionText(_ observation: VNRecognizedTextObservation,
                                      original: VNRecognizedText, crop: CIImage,
                                      request: VNRecognizeTextRequest, started: TimeInterval,
                                      context: CIContext) -> String? {
        typealias P = GameLingoOCRPreprocessor
        let extent = crop.extent
        guard !ProcessInfo.processInfo.isLowPowerModeEnabled,
              ProcessInfo.processInfo.systemUptime - started < 0.15,
              original.confidence > 0, original.confidence < 0.75,
              extent.width.isFinite, extent.height.isFinite,
              extent.width >= 2, extent.height >= 2,
              extent.width <= CGFloat(P.maximumResizeSide), extent.height <= CGFloat(P.maximumResizeSide)
        else { return nil }
        let width = Int(extent.width), height = Int(extent.height)
        guard width * height <= P.maximumResizePixels,
              observation.boundingBox.height.isFinite,
              observation.boundingBox.height > 0, observation.boundingBox.height <= 1
        else { return nil }
        let lineHeight = max(1, Int((observation.boundingBox.height * CGFloat(height)).rounded()))
        let colorSpace = CGColorSpaceCreateDeviceRGB()
        // One bounded CPU raster, allocated only for a weak, eligible line.
        var rgba = [UInt8](repeating: 0, count: width * height * 4)
        let local = crop.transformed(by: CGAffineTransform(translationX: -extent.minX, y: -extent.minY))
        let bounds = CGRect(x: 0, y: 0, width: CGFloat(width), height: CGFloat(height))
        rgba.withUnsafeMutableBytes { buffer in
            guard let address = buffer.baseAddress else { return }
            context.render(local, toBitmap: address, rowBytes: width * 4,
                                         bounds: bounds, format: .RGBA8, colorSpace: colorSpace)
        }
        func argb(_ i: Int) -> UInt32 {
            (UInt32(rgba[i+3]) << 24) | (UInt32(rgba[i]) << 16) |
            (UInt32(rgba[i+1]) << 8) | UInt32(rgba[i+2])
        }
        guard let profile = P.profile(width: width, height: height, pixelAt: { x, y in
            argb((y * width + x) * 4)
        }), let choice = P.chooseRetry(width: width, height: height, lineHeight: lineHeight,
                                       confidence: Double(original.confidence), profile: profile),
              ProcessInfo.processInfo.systemUptime - started < 0.15 else { return nil }

        let candidate: CIImage
        switch choice {
        case .resize(let plan):
            candidate = local.cropped(to: bounds)
                .transformed(by: CGAffineTransform(scaleX: CGFloat(plan.width)/CGFloat(width),
                                                  y: CGFloat(plan.height)/CGFloat(height)))
        case .contrast, .filter:
            let transform: (UInt32) -> UInt32
            switch choice {
            case .contrast:
                guard let curve = P.contrastCurve(for: profile) else { return nil }
                transform = curve.apply
            case .filter(let filter): transform = filter.apply
            case .resize: return nil
            }
            for i in stride(from: 0, to: rgba.count, by: 4) {
                let value = transform(argb(i))
                rgba[i] = UInt8(truncatingIfNeeded: value >> 16)
                rgba[i+1] = UInt8(truncatingIfNeeded: value >> 8)
                rgba[i+2] = UInt8(truncatingIfNeeded: value)
            }
            candidate = CIImage(bitmapData: Data(rgba), bytesPerRow: width * 4,
                                size: CGSize(width: CGFloat(width), height: CGFloat(height)),
                                format: .RGBA8, colorSpace: colorSpace)
        }
        guard ProcessInfo.processInfo.systemUptime - started < 0.20 else { return nil }
        let retry = VNRecognizeTextRequest()
        retry.recognitionLevel = request.recognitionLevel
        retry.recognitionLanguages = request.recognitionLanguages
        retry.usesLanguageCorrection = request.usesLanguageCorrection
        retry.automaticallyDetectsLanguage = request.automaticallyDetectsLanguage
        retry.minimumTextHeight = request.minimumTextHeight
        guard (try? VNImageRequestHandler(ciImage: candidate, options: [:]).perform([retry])) != nil,
              let rows = retry.results, rows.count == 1,
              let revised = rows.first?.topCandidates(1).first,
              P.shouldAcceptRetry(original: .init(text: original.string, confidence: Double(original.confidence)),
                                  candidate: .init(text: revised.string, confidence: Double(revised.confidence)))
        else { return nil }
        return revised.string
    }

#endif

    enum PixelFilter: Equatable {
        case grayscale
        case threshold(UInt8)
        case inverted

        /// Straight (non-premultiplied) ARGB. Alpha is never changed.
        func apply(_ argb: UInt32) -> UInt32 {
            let alpha = argb & 0xFF000000
            switch self {
            case .inverted:
                return argb ^ 0x00FFFFFF
            case .grayscale, .threshold:
                let luma = UInt32(GameLingoOCRPreprocessor.luminance(argb))
                let value: UInt32
                if case .threshold(let level) = self {
                    value = luma >= UInt32(level) ? 255 : 0
                } else {
                    value = luma
                }
                return alpha | (value << 16) | (value << 8) | value
            }
        }
    }

    enum RetryChoice: Equatable {
        case resize(ResizePlan)
        case contrast
        case filter(PixelFilter)
    }

    /// Select ONE alternative only for an actual weak OCR line. No reliable
    /// confidence means no retry; an empty frame is not evidence of text.
    /// Heuristic candidates must be validated by the second OCR (not assumed
    /// better). These initial cutoffs require real-device evaluation.
    static func chooseRetry(width: Int, height: Int, lineHeight: Int,
                            confidence: Double?, profile: LuminanceProfile,
                            alreadyRetried: Bool = false, lowPower: Bool = false) -> RetryChoice? {
        guard !alreadyRetried, !lowPower, let confidence, confidence.isFinite,
              confidence > 0, confidence < 0.75,
              (2...maximumResizeSide).contains(width), (2...maximumResizeSide).contains(height),
              width * height <= maximumResizePixels, (1...height).contains(lineHeight),
              (minimumSamples...(sampleAxisLimit * sampleAxisLimit)).contains(profile.sampleCount),
              (0...255).contains(profile.low), (0...255).contains(profile.high),
              profile.spread >= minimumSpread,
              (0...profile.sampleCount).contains(profile.colorfulSamples) else { return nil }
        if let median = profile.median, !(profile.low...profile.high).contains(median) { return nil }
        if let middle = profile.middleSamples, !(0...profile.sampleCount).contains(middle) { return nil }
        if let plan = resizePlan(width: width, height: height, lineHeight: lineHeight) { return .resize(plan) }
        if profile.spread < targetSpread { return .contrast }
        if profile.colorfulSamples * 4 >= profile.sampleCount { return .filter(.grayscale) }
        if let median = profile.median, median >= 200, profile.low <= 80 {
            return .filter(.inverted)
        }
        // Only try a binary candidate for a strong two-cluster signal.
        if let middle = profile.middleSamples, middle * 10 <= profile.sampleCount,
           profile.low <= 80, profile.high >= 176 {
            return .filter(.threshold(UInt8((profile.low + profile.high) / 2)))
        }
        return nil
    }


    // Initial conservative retry acceptance policy. Confidence must be from
    // the same OCR engine and comparable aggregation on the same crop.
    struct OCRQuality {
        let text: String
        let confidence: Double?
    }

    private static func textEvidence(_ text: String) -> Int? {
        var count = 0
        var evidence = 0
        for scalar in text.unicodeScalars {
            count += 1
            if count > 4096 { return nil }
            switch scalar.properties.generalCategory {
            case .uppercaseLetter, .lowercaseLetter, .titlecaseLetter,
                 .modifierLetter, .otherLetter, .decimalNumber:
                evidence += 1
            default: break
            }
        }
        return evidence > 0 ? evidence : nil
    }

    private static func weakEvidence(_ quality: OCRQuality) -> Int? {
        guard let confidence = quality.confidence, confidence.isFinite,
              confidence > 0, confidence < 0.75 else { return nil }
        return textEvidence(quality.text)
    }

    /// Never replace a usable original with empty, implausibly shortened or
    /// expanded text, unknown confidence, or a marginal confidence increase.
    /// This is a heuristic, not proof of semantic correctness.
    static func shouldAcceptRetry(original: OCRQuality, candidate: OCRQuality) -> Bool {
        guard let before = weakEvidence(original), let initial = original.confidence,
              let after = textEvidence(candidate.text), let revised = candidate.confidence,
              revised.isFinite, revised >= 0.75, revised <= 1,
              revised - initial >= 0.08,
              after * 4 >= before * 3, after * 2 <= before * 3 else { return false }
        return true
    }

    /// One optional OCR operation, with the original result as the fallback.
    /// The adapter owns image cleanup, cancellation and coordinate mapping;
    /// return nil on a recoverable retry failure. Never recursively retry.
    static func retryOnce<Result>(original: Result, choice: RetryChoice?,
                                  quality: (Result) -> OCRQuality,
                                  recognize: (RetryChoice) -> Result?) -> Result {
        guard let choice else { return original }
        let baseline = quality(original)
        guard weakEvidence(baseline) != nil,
              let candidate = recognize(choice),
              shouldAcceptRetry(original: baseline, candidate: quality(candidate))
        else { return original }
        return candidate
    }

    /// Only mutate a caller-owned, tightly packed crop. Reject malformed or
    /// oversized buffers before touching any pixel. No additional raster
    /// allocation, no geometry changes, and no implicit filter chaining.
    @discardableResult
    static func applyFilter(_ filter: PixelFilter, to pixels: inout [UInt32],
                            width: Int, height: Int) -> Bool {
        guard (1...maximumResizeSide).contains(width),
              (1...maximumResizeSide).contains(height),
              width * height <= maximumResizePixels,
              pixels.count == width * height else { return false }
        for index in pixels.indices {
            pixels[index] = filter.apply(pixels[index])
        }
        return true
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
        var colorful = 0
        for row in 0..<rows {
            let y = Int(Int64(2 * row + 1) * Int64(height) / Int64(2 * rows))
            for column in 0..<columns {
                let x = Int(Int64(2 * column + 1) * Int64(width) / Int64(2 * columns))
                let pixel = pixelAt(x, y)
                histogram[luminance(pixel)] += 1
                let r = Int((pixel >> 16) & 255), g = Int((pixel >> 8) & 255), b = Int(pixel & 255)
                if max(r, max(g, b)) - min(r, min(g, b)) >= 48 { colorful += 1 }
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
        let low = percentile(5), high = percentile(95)
        let midpoint = (low + high) / 2
        let middle = histogram[max(0, midpoint - 24)...min(255, midpoint + 24)].reduce(0, +)
        return LuminanceProfile(sampleCount: count, low: low, high: high,
                                median: percentile(50), colorfulSamples: colorful, middleSamples: middle)
    }
}
