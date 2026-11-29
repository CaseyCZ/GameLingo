package cz.titulky.tv

import org.junit.Assert.*
import org.junit.Test

class GameLingoOCRPreprocessorTest {
    @Test fun luminanceIgnoresAlphaAndMatchesSwift() {
        val p = GameLingoOCRPreprocessor
        assertEquals(0, p.luminance(0xFF000000.toInt()))
        assertEquals(255, p.luminance(0xFFFFFFFF.toInt()))
        assertEquals(76, p.luminance(0x00FF0000))
        assertEquals(149, p.luminance(0xFF00FF00.toInt()))
        assertEquals(28, p.luminance(0xFF0000FF.toInt()))
    }

    @Test fun invalidAndSmallCrops() {
        val p = GameLingoOCRPreprocessor
        assertNull(p.profile(0, 10) { _, _ -> error("invalid crop read") })
        assertNull(p.profile(1, -1) { _, _ -> error("invalid crop read") })
        assertEquals(GameLingoOCRPreprocessor.LuminanceProfile(1, 128, 128),
            p.profile(1, 1) { _, _ -> 0xFF808080.toInt() })
    }

    @Test fun robustPercentileContrast() {
        val p = GameLingoOCRPreprocessor
        val split = p.profile(64, 64) { x, _ ->
            if (x < 32) 0xFF404040.toInt() else 0xFFC0C0C0.toInt()
        }
        assertEquals(GameLingoOCRPreprocessor.LuminanceProfile(4096, 64, 192), split)
        assertEquals(128, split!!.spread)
        val outliers = p.profile(64, 64) { x, y ->
            when {
                x == 0 && y == 0 -> 0
                x == 63 && y == 63 -> 0xFFFFFFFF.toInt()
                else -> 0xFF606060.toInt()
            }
        }
        assertEquals(0, outliers!!.spread)
    }

    @Test fun largeCropUsesBoundedSamplesWithoutOverflow() {
        var samples = 0
        val max = Int.MAX_VALUE
        val result = GameLingoOCRPreprocessor.profile(max, max) { x, y ->
            assertTrue(x in 0 until max && y in 0 until max)
            samples++
            0xFF808080.toInt()
        }
        assertEquals(4096, samples)
        assertEquals(4096, result!!.sampleCount)
    }
}
