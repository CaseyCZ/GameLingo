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

    @Test fun adaptiveContrastAndBrightnessMatchesSwift() {
        val p = GameLingoOCRPreprocessor
        val curve = p.contrastCurve(GameLingoOCRPreprocessor.LuminanceProfile(4096, 64, 128))!!
        assertEquals(512, curve.gainQ8)
        assertEquals(24, curve.brightnessShift)
        assertEquals(56, curve.map(64))
        assertEquals(184, curve.map(128))
        assertEquals(0x80383838.toInt(), curve.apply(0x80404040.toInt()))
        assertEquals(0xFF5E3E1E.toInt(), curve.apply(0xFF604020.toInt()))
        assertEquals(0, curve.map(0))
        assertEquals(255, curve.map(255))
        val dark = p.contrastCurve(GameLingoOCRPreprocessor.LuminanceProfile(16, 10, 30))!!
        assertEquals(24, dark.brightnessShift)
        assertEquals(24, dark.map(10))
        assertEquals(64, dark.map(30))
        val bright = p.contrastCurve(GameLingoOCRPreprocessor.LuminanceProfile(16, 190, 230))!!
        assertEquals(-24, bright.brightnessShift)
        assertEquals(146, bright.map(190))
        assertEquals(226, bright.map(230))
        for ((count, low, high) in listOf(Triple(15, 64, 128), Triple(4097, 64, 128),
            Triple(16, 40, 40), Triple(16, 40, 51), Triple(16, 0, 144), Triple(16, 0, 255),
            Triple(16, -1, 64), Triple(16, 0, 256), Triple(16, 200, 50),
            Triple(16, Int.MIN_VALUE, Int.MAX_VALUE))) {
            assertNull(p.contrastCurve(GameLingoOCRPreprocessor.LuminanceProfile(count, low, high)))
        }
        for (candidate in listOf(curve, dark, bright)) {
            for (value in 1..255) assertTrue(candidate.map(value) >= candidate.map(value - 1))
        }
    }

    @Test fun adaptiveResizeUsesSameBoundedPlansAsSwift() {
        val p = GameLingoOCRPreprocessor
        assertEquals(GameLingoOCRPreprocessor.ResizePlan(1280, 240), p.resizePlan(640, 120, 12))
        assertEquals(GameLingoOCRPreprocessor.ResizePlan(961, 181), p.resizePlan(641, 121, 20))
        assertEquals(GameLingoOCRPreprocessor.ResizePlan(1500, 600), p.resizePlan(1000, 400, 10))
        assertEquals(GameLingoOCRPreprocessor.ResizePlan(1024, 1024), p.resizePlan(512, 512, 12))
        for ((width, height, line) in listOf(Triple(1920, 1080, 12), Triple(2048, 100, 12),
            Triple(640, 100, 24), Triple(640, 100, 0), Triple(640, 5, 6),
            Triple(1, 100, 12), Triple(Int.MAX_VALUE, 100, 12), Triple(640, -1, 12))) {
            assertNull(p.resizePlan(width, height, line))
        }
    }

    @Test fun pixelFiltersPreserveGeometryAlphaAndSource() {
        val p = GameLingoOCRPreprocessor
        val original = intArrayOf(0x80FF0000.toInt(), 0xFF00FF00.toInt(), 0x000000FF, 0xFF808080.toInt())
        val gray = original.copyOf()
        assertTrue(p.applyFilter(GameLingoOCRPreprocessor.PixelFilter.Grayscale, gray, 2, 2))
        assertArrayEquals(intArrayOf(0x804C4C4C.toInt(), 0xFF959595.toInt(), 0x001C1C1C, 0xFF808080.toInt()), gray)
        val binary = original.copyOf()
        assertTrue(p.applyFilter(GameLingoOCRPreprocessor.PixelFilter.Threshold(128), binary, 2, 2))
        assertArrayEquals(intArrayOf(0x80000000.toInt(), 0xFFFFFFFF.toInt(), 0, 0xFFFFFFFF.toInt()), binary)
        assertEquals(0x80FFFFFF.toInt(), GameLingoOCRPreprocessor.PixelFilter.Threshold(0).apply(0x80000000.toInt()))
        assertEquals(0xFF000000.toInt(), GameLingoOCRPreprocessor.PixelFilter.Threshold(255).apply(0xFFFEFEFE.toInt()))
        assertEquals(0xFFFFFFFF.toInt(), GameLingoOCRPreprocessor.PixelFilter.Threshold(255).apply(0xFFFFFFFF.toInt()))
        for (invalid in listOf(-1, 256, Int.MAX_VALUE)) {
            assertTrue(runCatching { GameLingoOCRPreprocessor.PixelFilter.Threshold(invalid) }.isFailure)
        }
        val inverted = original.copyOf()
        assertTrue(p.applyFilter(GameLingoOCRPreprocessor.PixelFilter.Inverted, inverted, 2, 2))
        assertArrayEquals(intArrayOf(0x8000FFFF.toInt(), 0xFFFF00FF.toInt(), 0x00FFFF00, 0xFF7F7F7F.toInt()), inverted)
        assertTrue(p.applyFilter(GameLingoOCRPreprocessor.PixelFilter.Inverted, inverted, 2, 2))
        assertArrayEquals(original, inverted)
        for ((width, height) in listOf(0 to 2, -1 to 2, 1 to 3, 2048 to 2048, Int.MAX_VALUE to 2)) {
            val unchanged = original.copyOf()
            assertFalse(p.applyFilter(GameLingoOCRPreprocessor.PixelFilter.Inverted, unchanged, width, height))
            assertArrayEquals(original, unchanged)
        }
        assertArrayEquals(intArrayOf(0x80FF0000.toInt(), 0xFF00FF00.toInt(), 0x000000FF, 0xFF808080.toInt()), original)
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
