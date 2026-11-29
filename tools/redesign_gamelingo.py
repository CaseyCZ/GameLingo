#!/usr/bin/env python3
"""Install GameLingo OCR and caption controls in the prepared Android app."""
from pathlib import Path
import sys

SRC = "app/src/main/java/cz/titulky/tv"

def wire_dialogue_menu_filter(source: str) -> str:
    # The user-facing blue-area menu switch also controls the upstream
    # short-row column rejection. Keep hint extraction and OCR quality
    # checks separate, and never modify prectiVolby (yellow area).
    before = "if (vybrane.size >= 3 && vybrane.count { VyberTitulku.pocetSlov(it.text) <= 2 } >= vybrane.size - 1) {"
    after = "if (GameLingoOCRConfig.filterMenuText && vybrane.size >= 3 && vybrane.count { VyberTitulku.pocetSlov(it.text) <= 2 } >= vybrane.size - 1) {"
    if source.count(before) != 1:
        raise RuntimeError("Android dialogue menu column anchor changed")
    return source.replace(before, after, 1)

def wire_yellow_control_filter(source: str) -> str:
    # Filter the paired text/rectangle result before either consumer computes
    # the highlighted index. Dialogue OCR and its existing filters are untouched.
    start = source.index("    fun prectiVolby(")
    end = source.index("    class Titulek(", start)
    before = "                })\n            }\n            .addOnFailureListener"
    after = "                }.filter { GameLingoYellowOCRFilter.keeps(it.first, GameLingoOCRConfig.filterChoiceControls) && GameLingoIgnoredLines.keeps(it.first, GameLingoOCRConfig.ignoredYellowEntries) && (GameLingoOCRConfig.minYellowHeight == 0 || it.second.height().toLong() * 100 >= obraz.height.toLong() * GameLingoOCRConfig.minYellowHeight) })\n            }\n            .addOnFailureListener"
    lane = source[start:end]
    if lane.count(before) != 1:
        raise RuntimeError("Android yellow OCR result anchor changed")
    return source[:start] + lane.replace(before, after, 1) + source[end:]

def wire_blue_minimum_height(source: str) -> str:
    before = "OcrKus(l.text.trim(), it.left, it.top, it.right, it.bottom, blok)"
    after = "if (GameLingoOCRConfig.minBlueHeight == 0 || (it.bottom - it.top).toLong() * 100 >= obraz.height.toLong() * GameLingoOCRConfig.minBlueHeight) OcrKus(l.text.trim(), it.left, it.top, it.right, it.bottom, blok) else null"
    if source.count(before) != 1:
        raise RuntimeError("Android blue OCR height anchor changed")
    return source.replace(before, after, 1)

def main():
    if len(sys.argv)!=3 or sys.argv[1] not in ("mobile","tv"):
        raise SystemExit("Usage: redesign_gamelingo.py mobile|tv <upstream_checkout>")
    mode,base=sys.argv[1],Path(sys.argv[2])
    # Shared direct OCR settings; never change receiver-only TV transport.
    select=base/SRC/"VyberTitulku.kt"
    code=select.read_text(encoding="utf8")
    before='''        }.filter { it.text.count(Char::isLetter) >= 3 }
            .filter { (it.left + it.right) / 2f / sirka in 0.3f..0.7f }
            .filterNot { jeMenu(it.text) }'''
    after='''        }.filter { GameLingoDialogueText.readableLine(it.text, GameLingoOCRConfig.mode == "street") }
            .filter { (it.left + it.right) / 2f / sirka in
                (if (GameLingoOCRConfig.expandSearch &&
                     GameLingoOCRConfig.mode != "classic")
                    0.15f..0.85f else 0.3f..0.7f) }
            .filterNot { GameLingoOCRConfig.filterMenuText && (GameLingoYellowOCRFilter.isHUD(it.text) || (!GameLingoDialogueText.isShortReply(it.text) && jeMenu(it.text))) }
            .filter { GameLingoIgnoredLines.keeps(it.text, GameLingoOCRConfig.ignoredBlueEntries) }'''
    if code.count(before)!=1:
        raise RuntimeError("Android OCR native reader source changed")
    select.write_text(code.replace(before,after,1),encoding="utf8")
    reader=base/SRC/"Ctecka.kt"
    reader.write_text(wire_blue_minimum_height(wire_yellow_control_filter(wire_dialogue_menu_filter(reader.read_text(encoding="utf8")))),encoding="utf8")

    service=base/SRC/"RemotePlayService.kt"
    code=service.read_text(encoding="utf8")
    checks=(
        ('        super.onCreate()\n        ui.post(pribehHlidac)',
         '        super.onCreate()\n        GameLingoOCRConfig.load(this)\n        ui.post(pribehHlidac)'),
        ('if (telefon) INTERVAL_MS_TELEFON else if (uspora) INTERVAL_MS_USPORA else INTERVAL_MS',
         'if (telefon) GameLingoOCRConfig.intervalMs() else GameLingoOCRConfig.tvIntervalMs(uspora)'),
    )
    for old,new in checks:
        if code.count(old)!=1:
            raise RuntimeError("Android OCR sampler source changed: "+old[:70])
        code=code.replace(old,new,1)
    service.write_text(code,encoding="utf8")

    for module in ("GameLingoOCRConfig.kt", "GameLingoOCRCadence.kt", "GameLingoYellowOCRFilter.kt"):
        source=Path(__file__).with_name(module)
        (base/SRC/source.name).write_text(source.read_text(encoding="utf8"),encoding="utf8")
    if mode=="mobile":
        # Apply the same locally selected font, foreground and background to
        # the actual in-game captions on the Android phone (not a fake preview).
        phone=base/SRC/"TelefonActivity.kt"
        code=phone.read_text(encoding="utf8")
        changes=(
            ('''    private fun nastavVelikost(t: TextView) {
        t.setAutoSizeTextTypeUniformWithConfiguration(
            14, VELIKOSTI[velikost].toInt(), 1, android.util.TypedValue.COMPLEX_UNIT_SP)
    }''',
             '''    private fun nastavVelikost(t: TextView) {
        val scale = if (Propojeni.Vysilac.cilIp == null)
            GameLingoPhoneSubtitleStyle.scale(this) else 1f
        t.setAutoSizeTextTypeUniformWithConfiguration(
            1, (VELIKOSTI[velikost] * scale).toInt().coerceAtLeast(2),
            1, android.util.TypedValue.COMPLEX_UNIT_SP)
    }'''),
            ('''            nastavVelikost(this)
            setOnClickListener {''',
             '''            nastavVelikost(this)
            GameLingoPhoneSubtitleStyle.apply(this@TelefonActivity, this)
            setOnClickListener {'''),
            ('''                    titulek.text = obarviJmena(text, TelefonTitulky.barvy)
                    titulek.setTextColor(Color.WHITE)''',
             '''                    titulek.text = obarviJmena(text, TelefonTitulky.barvy)
                    GameLingoPhoneSubtitleStyle.apply(this@TelefonActivity, titulek)
                    nastavVelikost(titulek)'''),
            ('''                addView(titulek, FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT))''',
             '''                addView(titulek, FrameLayout.LayoutParams(
                    ViewGroup.LayoutParams.WRAP_CONTENT,
                    ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.CENTER))'''),
        )
        for old,new in changes:
            if code.count(old)!=1:
                raise RuntimeError("Android phone caption renderer anchor changed: "+old[:65])
            code=code.replace(old,new,1)
        code=code.replace('posuvnik(t("tvPismo"), 50, 250,', 'posuvnik(t("tvPismo"), 10, 200,')
        code=code.replace('(9f * rozvrh[3]).coerceIn(7f, 20f)', '(9f * rozvrh[3]).coerceIn(0.9f, 18f)')
        phone.write_text(code,encoding="utf8")

        # Independent native UI belongs only to GameLingo's Android mobile
        # build, never to the Google TV remote-control receiver application.
        for module in ("GameLingoProfiles.kt", "GameLingoSettings.kt",
                       "GameLingoSubtitleAppearance.kt", "GameLingoDiagnostics.kt",
                       "GameLingoRegions.kt", "GameLingoOCRConfig.kt",
                       "GameLingoOCRSettings.kt",
                       "GameLingoPhoneSubtitleStyle.kt"):
            source=Path(__file__).with_name(module)
            (base/SRC/source.name).write_text(source.read_text(encoding="utf8"),encoding="utf8")
    print("GameLingo",mode,"OCR and caption controls installed")

if __name__=="__main__":
    main()
