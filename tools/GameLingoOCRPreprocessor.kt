package cz.titulky.tv

/** Platform-neutral analysis of an existing OCR crop. The caller owns the pixels. */
internal object GameLingoOCRPreprocessor {
    const val SAMPLE_AXIS_LIMIT = 64

    data class LuminanceProfile(val sampleCount: Int, val low: Int, val high: Int) {
        val spread: Int get() = high - low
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
