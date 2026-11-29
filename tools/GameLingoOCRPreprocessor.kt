package cz.caseycz.gamelingo

import android.graphics.Bitmap

/** Platform-neutral analysis of an existing OCR crop. The caller owns the pixels. */
internal object GameLingoOCRPreprocessor {
    const val SAMPLE_AXIS_LIMIT = 64

    data class LuminanceProfile(val sampleCount: Int, val low: Int, val high: Int,
        val median: Int? = null, val colorfulSamples: Int = 0, val middleSamples: Int? = null) {
        val spread: Int get() = high - low
    }

    // Initial safety bounds, shared with Swift; not measured OCR thresholds.
    const val TARGET_SPREAD = 144
    const val MINIMUM_SPREAD = 12
    const val MINIMUM_SAMPLES = 16
    const val MAXIMUM_GAIN_Q8 = 512 // 2x
    const val MAXIMUM_BRIGHTNESS_SHIFT = 24

    class ContrastCurve internal constructor(midpoint: Int, val gainQ8: Int, val brightnessShift: Int) {
        private val table = IntArray(256) { value ->
            (midpoint + brightnessShift + (value - midpoint) * gainQ8 / 256).coerceIn(0, 255)
        }

        fun map(value: Int): Int = table[value.coerceIn(0, 255)]

        /** Preserve alpha and RGB channel differences unless a channel clips. */
        fun apply(argb: Int): Int {
            val before = luminance(argb)
            val delta = table[before] - before
            val r = (((argb ushr 16) and 255) + delta).coerceIn(0, 255)
            val g = (((argb ushr 8) and 255) + delta).coerceIn(0, 255)
            val b = ((argb and 255) + delta).coerceIn(0, 255)
            return (argb and 0xFF000000.toInt()) or (r shl 16) or (g shl 8) or b
        }
    }

    /** No candidate for flat, undersampled, invalid or high-contrast crops.
     * The caller must retain the original OCR result. */
    fun contrastCurve(profile: LuminanceProfile): ContrastCurve? {
        if (profile.sampleCount !in MINIMUM_SAMPLES..(SAMPLE_AXIS_LIMIT * SAMPLE_AXIS_LIMIT) ||
            profile.low !in 0..255 || profile.high !in 0..255 ||
            profile.spread !in (MINIMUM_SPREAD until TARGET_SPREAD)) return null
        val midpoint = (profile.low + profile.high) / 2
        val gain = minOf(MAXIMUM_GAIN_Q8, TARGET_SPREAD * 256 / profile.spread)
        val shift = (128 - midpoint).coerceIn(-MAXIMUM_BRIGHTNESS_SHIFT, MAXIMUM_BRIGHTNESS_SHIFT)
        return ContrastCurve(midpoint, gain, shift)
    }

    const val TARGET_LINE_HEIGHT = 24
    const val MAXIMUM_RESIZE_SIDE = 2048
    const val MAXIMUM_RESIZE_PIXELS = 1_048_576

    data class ResizePlan(val width: Int, val height: Int)

    /** Only enlarge the existing OCR crop. Output is at most 4 MiB in RGBA.
     * Use actual output-to-input ratios for pixel-coordinate remapping. */
    fun resizePlan(width: Int, height: Int, lineHeight: Int): ResizePlan? {
        if (width !in 2..MAXIMUM_RESIZE_SIDE || height !in 2..MAXIMUM_RESIZE_SIDE ||
            lineHeight !in (1 until TARGET_LINE_HEIGHT) || lineHeight > height) return null
        val factors = if (lineHeight < 16) intArrayOf(4, 3) else intArrayOf(3)
        for (numerator in factors) {
            val w = width * numerator / 2
            val h = height * numerator / 2
            if (w <= MAXIMUM_RESIZE_SIDE && h <= MAXIMUM_RESIZE_SIDE &&
                w * h <= MAXIMUM_RESIZE_PIXELS) return ResizePlan(w, h)
        }
        return null
    }

    /** Native filtered resampling. The caller owns and must recycle the
     * returned bitmap separately; this method never recycles the source. */
    fun enlargedCrop(crop: Bitmap, lineHeight: Int): Bitmap? {
        if (crop.isRecycled) return null
        val plan = resizePlan(crop.width, crop.height, lineHeight) ?: return null
        // Limit output to the normal 4-byte pixel formats used by our OCR.
        if (crop.config != Bitmap.Config.ARGB_8888 && crop.config != Bitmap.Config.RGB_565) return null
        return Bitmap.createScaledBitmap(crop, plan.width, plan.height, true)
    }

    fun retryBitmap(image: Bitmap, pixels: IntArray, width: Int, height: Int,
                            lineHeight: Int, confidence: Double?): Bitmap? {
        val p = this
        if (width !in 2..p.MAXIMUM_RESIZE_SIDE || height !in 2..p.MAXIMUM_RESIZE_SIDE ||
            width*height > p.MAXIMUM_RESIZE_PIXELS || confidence == null ||
            !confidence.isFinite() || confidence <= 0 || confidence >= .75) return null
        val profile = p.profile(width,height) { x,y -> pixels[y*width+x] } ?: return null
        val choice = p.chooseRetry(width,height,lineHeight,confidence,profile) ?: return null
        return when (choice) {
            is GameLingoOCRPreprocessor.RetryChoice.Resize -> p.enlargedCrop(image,lineHeight)
            GameLingoOCRPreprocessor.RetryChoice.Contrast -> {
                val curve = p.contrastCurve(profile) ?: return null
                val copy = IntArray(pixels.size) { curve.apply(pixels[it]) }
                Bitmap.createBitmap(copy,width,height,Bitmap.Config.ARGB_8888)
            }
            is GameLingoOCRPreprocessor.RetryChoice.Filter -> {
                val copy = pixels.copyOf()
                if (!p.applyFilter(choice.filter,copy,width,height)) return null
                Bitmap.createBitmap(copy,width,height,Bitmap.Config.ARGB_8888)
            }
        }
    }
    /** Read only an already selected, bounded crop. No whole-screen fallback. */
    fun retryBitmap(image: Bitmap, lineHeight: Int, confidence: Double?): Bitmap? {
        if (image.isRecycled || image.width !in 32..MAXIMUM_RESIZE_SIDE ||
            image.height !in 32..MAXIMUM_RESIZE_SIDE ||
            image.width * image.height > MAXIMUM_RESIZE_PIXELS ||
            confidence == null || !confidence.isFinite() || confidence <= 0 || confidence >= .75) return null
        val pixels = IntArray(image.width * image.height)
        image.getPixels(pixels,0,image.width,0,0,image.width,image.height)
        return retryBitmap(image,pixels,image.width,image.height,lineHeight,confidence)
    }

    sealed class PixelFilter {
        object Grayscale : PixelFilter()
        data class Threshold(val level: Int) : PixelFilter() {
            init { require(level in 0..255) }
        }
        object Inverted : PixelFilter()

        /** Straight (non-premultiplied) ARGB. Alpha is never changed. */
        fun apply(argb: Int): Int {
            if (this === Inverted) return argb xor 0x00FFFFFF
            val luma = luminance(argb)
            val value = when (this) {
                is Threshold -> if (luma >= level) 255 else 0
                else -> luma
            }
            return (argb and 0xFF000000.toInt()) or (value shl 16) or (value shl 8) or value
        }
    }

    sealed class RetryChoice {
        data class Resize(val plan: ResizePlan) : RetryChoice()
        object Contrast : RetryChoice()
        data class Filter(val filter: PixelFilter) : RetryChoice()
    }

    /** Select ONE candidate for an actual weak OCR line. No reliable confidence
     * means no retry, and an empty frame is not evidence of text.
     * The second OCR must validate the candidate; initial cutoffs need device QA. */
    fun chooseRetry(width: Int, height: Int, lineHeight: Int, confidence: Double?,
                    profile: LuminanceProfile, alreadyRetried: Boolean = false,
                    lowPower: Boolean = false): RetryChoice? {
        if (alreadyRetried || lowPower || confidence == null || !confidence.isFinite() ||
            confidence <= 0.0 || confidence >= 0.75 ||
            width !in 2..MAXIMUM_RESIZE_SIDE || height !in 2..MAXIMUM_RESIZE_SIDE ||
            width * height > MAXIMUM_RESIZE_PIXELS || lineHeight !in 1..height ||
            profile.sampleCount !in MINIMUM_SAMPLES..(SAMPLE_AXIS_LIMIT * SAMPLE_AXIS_LIMIT) ||
            profile.low !in 0..255 || profile.high !in 0..255 || profile.spread < MINIMUM_SPREAD ||
            profile.colorfulSamples !in 0..profile.sampleCount) return null
        val median = profile.median
        val middle = profile.middleSamples
        if (median != null && median !in profile.low..profile.high) return null
        if (middle != null && middle !in 0..profile.sampleCount) return null
        resizePlan(width, height, lineHeight)?.let { return RetryChoice.Resize(it) }
        if (profile.spread < TARGET_SPREAD) return RetryChoice.Contrast
        if (profile.colorfulSamples * 4 >= profile.sampleCount) return RetryChoice.Filter(PixelFilter.Grayscale)
        if (median != null && median >= 200 && profile.low <= 80) return RetryChoice.Filter(PixelFilter.Inverted)
        if (middle != null && middle * 10 <= profile.sampleCount &&
            profile.low <= 80 && profile.high >= 176) {
            return RetryChoice.Filter(PixelFilter.Threshold((profile.low + profile.high) / 2))
        }
        return null
    }


    // Confidence must come from the same OCR engine and comparable
    // aggregation on the same crop. These are initial heuristic bounds.
    data class OCRQuality(val text: String, val confidence: Double?)

    private fun textEvidence(text: String): Int? {
        var index = 0
        var count = 0
        var evidence = 0
        while (index < text.length) {
            val point = Character.codePointAt(text, index)
            index += Character.charCount(point)
            if (++count > 4096) return null
            if (Character.isLetterOrDigit(point)) evidence++
        }
        return evidence.takeIf { it > 0 }
    }

    private fun weakEvidence(quality: OCRQuality): Int? {
        val confidence = quality.confidence ?: return null
        if (!confidence.isFinite() || confidence <= 0 || confidence >= 0.75) return null
        return textEvidence(quality.text)
    }

    /** Keep the original unless the second result provides materially better
     * confidence without implausible text loss or expansion. Not semantic proof. */
    fun shouldAcceptRetry(original: OCRQuality, candidate: OCRQuality): Boolean {
        val before = weakEvidence(original) ?: return false
        val initial = original.confidence ?: return false
        val after = textEvidence(candidate.text) ?: return false
        val revised = candidate.confidence ?: return false
        return revised.isFinite() && revised >= 0.75 && revised <= 1 &&
            revised - initial >= 0.08 &&
            after * 4 >= before * 3 && after * 2 <= before * 3
    }

    /** One optional OCR operation. Adapter owns cleanup, cancellation and
     * coordinate mapping; return null on a recoverable retry failure. */
    fun <T> retryOnce(original: T, choice: RetryChoice?, quality: (T) -> OCRQuality,
                      recognize: (RetryChoice) -> T?): T {
        if (choice == null) return original
        val baseline = quality(original)
        if (weakEvidence(baseline) == null) return original
        val candidate = recognize(choice) ?: return original
        return if (shouldAcceptRetry(baseline, quality(candidate))) candidate else original
    }

    /** Mutate only the caller-owned, tightly packed crop. Reject malformed
     * or oversized buffers before touching any pixel. No raster allocation
     * or geometry changes; never chain filters implicitly. */
    fun applyFilter(filter: PixelFilter, pixels: IntArray, width: Int, height: Int): Boolean {
        if (width !in 1..MAXIMUM_RESIZE_SIDE || height !in 1..MAXIMUM_RESIZE_SIDE ||
            width * height > MAXIMUM_RESIZE_PIXELS || pixels.size != width * height) return false
        for (index in pixels.indices) pixels[index] = filter.apply(pixels[index])
        return true
    }

    /** ARGB/RGB integer luminance; alpha is deliberately ignored. */
    fun luminance(argb: Int): Int {
        val r = (argb ushr 16) and 255
        val g = (argb ushr 8) and 255
        val b = argb and 255
        return (77 * r + 150 * g + 29 * b) shr 8
    }

    /** Uniform cell-center sampling: at most 4096 pixels and a 256-bin histogram.
     * Percentiles are descriptive only; thin text can fall outside the sample. */
    fun profile(width: Int, height: Int, pixelAt: (Int, Int) -> Int): LuminanceProfile? {
        if (width <= 0 || height <= 0) return null
        val columns = minOf(width, SAMPLE_AXIS_LIMIT)
        val rows = minOf(height, SAMPLE_AXIS_LIMIT)
        val histogram = IntArray(256)
        var colorful = 0
        for (row in 0 until rows) {
            val y = ((2L * row + 1) * height / (2L * rows)).toInt()
            for (column in 0 until columns) {
                val x = ((2L * column + 1) * width / (2L * columns)).toInt()
                val pixel = pixelAt(x, y)
                histogram[luminance(pixel)]++
                val r = (pixel ushr 16) and 255
                val g = (pixel ushr 8) and 255
                val b = pixel and 255
                if (maxOf(r, g, b) - minOf(r, g, b) >= 48) colorful++
            }
        }
        val count = columns * rows
        fun percentile(percent: Int): Int {
            val rank = (count - 1) * percent / 100
            var cumulative = 0
            for (value in histogram.indices) {
                cumulative += histogram[value]
                if (cumulative > rank) return value
            }
            return 255
        }
        val low = percentile(5)
        val high = percentile(95)
        val midpoint = (low + high) / 2
        var middle = 0
        for (value in maxOf(0, midpoint - 24)..minOf(255, midpoint + 24)) middle += histogram[value]
        return LuminanceProfile(count, low, high, percentile(50), colorful, middle)
    }
}
