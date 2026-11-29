#!/usr/bin/env python3
"""Final GameLingo UI pass: compact screens, optional help on Android and TV.

Runs after brand_android, polish_gamelingo and redesign_gamelingo.
Changes activity layouts ONLY. Does not alter PSN/Microsoft auth, Remote Play,
OCR, signed UDP, consent, overlay service, receiver, or security logic.
"""
from pathlib import Path
import sys

ROOT = Path("app/src/main/java/cz/titulky/tv")

def one(s, old, new, area):
    n=s.count(old)
    if n != 1:
        raise RuntimeError(f"{area}: expected unique UI anchor {old[:90]!r}, found {n}")
    return s.replace(old,new,1)

def polish_phone_activity(s):
    # This second phone screen was originally a black captions viewer.
    # Keep its running subtitle area, mode switching and all four regions,
    # but move instructional text to optional Help.
    s=one(s,'        val horni = LinearLayout(this).apply {',
      '''        lista.addView(GameLingoHelp.button(this, "phone", 20f),
            GameLingoHelp.layout(this, dp(48), dp(48)).apply {
                leftMargin = dp(9)
            })
        val horni = LinearLayout(this).apply {''',"phone caption header")
    s=one(s, '            text = t("telefonTip")',
          '            text = ""', "old help caption")
    s=s.replace('text = "100 % = výchozí čas · méně % = kratší zobrazení. Platí od další stránky."',
                'text = ""')
    # The actual Android OCR editor follows the iPhone's four-zone palette.
    # Do not replace its drag coordinates, slider values, locks or UDP output.
    s=one(s,
        '                setImageResource(R.drawable.logo)\n                adjustViewBounds = true',
        '                setImageResource(R.drawable.gamelingo_ikona)\n                adjustViewBounds = true',
        "GameLingo live OCR header emblem")
    s=one(s,
        '            setBackgroundColor(Color.parseColor("#070B14"))\n'
        '            addView(lista, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))',
        '            background = GameLingoVisualKit.pageBackground(this@TelefonActivity)\n'
        '            addView(lista, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))',
        "GameLingo native OCR toolbar")
    s=one(s,
        '            text = "⚙ " + t("tvNastaveni") + " · " + Propojeni.Vysilac.cilJmeno',
        '            text = "▣  Oblasti na obrazovce · " + Propojeni.Vysilac.cilJmeno',
        "GameLingo OCR section heading")
    s=one(s,
        '            background = zaobleni(Color.parseColor("#172033"))\n'
        '            setPadding(dp(12), dp(10), dp(12), dp(10))\n'
        '            setOnClickListener { spravaTelevize() }',
        '            background = GameLingoVisualKit.card(this@TelefonActivity)\n'
        '            setPadding(dp(12), dp(10), dp(12), dp(10))\n'
        '            setOnClickListener { spravaTelevize() }',
        "GameLingo OCR header card")
    s=one(s,
        '                setColor(Color.parseColor("#111827"))',
        '                setColor(Color.parseColor("#111A33"))',
        "GameLingo OCR preview")
    s=one(s,
        '                setStroke(dp(2), Color.parseColor("#2A3850"))',
        '                setStroke(dp(2), Color.parseColor("#A329FA"))',
        "GameLingo OCR preview border")
    s=one(s,
        '                    button.setTextColor(Color.WHITE)\n'
        '                    button.background = zaobleni(Color.parseColor(if (vybrano) "#0284C7" else "#172033")).apply {\n'
        '                        setStroke(dp(2), Color.parseColor(if (vybrano) "#38BDF8" else "#2A3850"))\n'
        '                    }',
        '                    button.setTextColor(Color.WHITE)\n'
        '                    button.background = GameLingoVisualKit.card(this@TelefonActivity, selected = vybrano)',
        "GameLingo translation modes")
    # Match iPhone: four meaningfully colored, individually configured regions.
    legend = '''        val glRegions = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            setPadding(0, dp(13), 0, dp(12))
        }
        listOf(
            "Modrá" to Color.parseColor("#3557FF"),
            "Zelená" to Color.parseColor("#3CFF6E"),
            "Žlutá" to Color.parseColor("#FFD54A"),
            "Oranžová" to Color.parseColor("#FF9E34")
        ).forEach { (name, color) ->
            glRegions.addView(TextView(this).apply {
                text = name
                textSize = 11f
                gravity = Gravity.CENTER
                setTextColor(color)
                setTypeface(null, Typeface.BOLD)
                minHeight = dp(43)
                background = GameLingoVisualKit.card(this@TelefonActivity)
                contentDescription = "Oblast " + name
            }, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
                .apply { rightMargin = dp(4) })
        }
        obal.addView(glRegions)
'''
    s=one(s,
        '        obal.addView(LgDevModeView(this) {',
        legend + '        obal.addView(LgDevModeView(this) {',
        "GameLingo four OCR zone legend")
    # Dynamic errors and actual status indicators remain in napoveda.
    return s

def main():
    if len(sys.argv)!=3 or sys.argv[1] not in ("mobile","tv"):
        raise SystemExit("Usage: polish_all_screens.py mobile|tv <checkout>")
    mode,root=sys.argv[1],Path(sys.argv[2])
    loc=root/ROOT
    h=Path(__file__).with_name("GameLingoHelp.kt")
    (loc/h.name).write_text(h.read_text(encoding="utf-8"),encoding="utf-8")
    if mode=="mobile":
        q=loc/"TelefonActivity.kt"
        q.write_text(polish_phone_activity(q.read_text(encoding="utf-8")),encoding="utf-8")
    print("GameLingo",mode,"compact page layouts and optional help: OK")

if __name__=="__main__":
    main()
