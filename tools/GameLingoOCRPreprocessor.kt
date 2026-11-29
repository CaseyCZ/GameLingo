package cz.titulky.tv

/** Platform-neutral analysis of an existing OCR crop. The caller owns the pixels. */
internal object GameLingoOCRPreprocessor {
    const val SAMPLE_AXIS_LIMIT = 64

    data class LuminanceProfile(val sampleCount: Int, val low: Int, val high: Int) {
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
        for (row in 0 until rows) {
            val y = ((2L * row + 1) * height / (2L * rows)).toInt()
            for (column in 0 until columns) {
                val x = ((2L * column + 1) * width / (2L * columns)).toInt()
                histogram[luminance(pixelAt(x, y))]++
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
        return LuminanceProfile(count, percentile(5), percentile(95))
    }
}
