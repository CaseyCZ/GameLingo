#!/usr/bin/env python3
"""CaseyCZ GameLingo native Android presentation pass.

Only UI, strings and non-functional branding are touched. Does NOT alter any
Remote Play, PS5 pairing, Xbox authentication, transport, caption packet or OCR
logic. Applied after pinned upstream + Orange V5 patch + app-id branding.
"""
from pathlib import Path
import sys

ROOT = "app/src/main/java/cz/titulky/tv"
BLUE = "#0284C7"
CYAN = "#38BDF8"
NAVY = "#070B14"
CARD = "#111827"
CARD2 = "#172033"
MUTED = "#94A3B8"

# Use verified CaseyCZ CSS palette. Preserve the semantic green/yellow/orange
# subtitles and connection statuses. Status "red" stays red on actual errors.
palette = {
    "#0B0B0E": NAVY,
    "#111114": NAVY,
    "#101016": NAVY,
    "#1A1A21": CARD,
    "#1A1C26": CARD,
    "#1C1D28": CARD,
    "#161722": CARD,
    "#22232C": CARD2,
    "#26262E": CARD2,
    "#2A2C3E": CARD2,
    "#303038": CARD2,
    "#333338": CARD2,
    "#3A3C50": CARD2,
    "#3A3A44": "#2A3850",
    "#33334A": "#2A3850",
    "#3A3D55": "#2A3850",
    "#555A78": "#2A3850",
    "#A8A8B3": MUTED,
    "#B6B6C2": MUTED,
    "#BBBBBB": MUTED,
    "#E5091A": BLUE,        # original brand red -> GameLingo action blue
    "#F51627": BLUE,
    "#FF1129": BLUE,
}

def replace_one(src, before, after, *, filename):
    count = src.count(before)
    if count != 1:
        raise RuntimeError(f"{filename}: expected one anchor, found {count}: {before[:100]!r}")
    return src.replace(before,after,1)

def theme_text(src):
    # Escape-free plain literal colors only; no protocol or data changes.
    for a,b in palette.items():
        src=src.replace(a,b)
    return src

def write(path, result):
    path.write_text(result,encoding="utf-8")
    print("GameLingo UI:",path)

def main():
    if len(sys.argv)!=2:
        raise SystemExit("Usage: polish_gamelingo.py <upstream_checkout>")
    root=Path(sys.argv[1])
    directory=root/ROOT

    phone_file=directory/"TelefonActivity.kt"
    phone=phone_file.read_text(encoding="utf-8")
    phone=theme_text(phone)
    phone=replace_one(
        phone,
        "}, LinearLayout.LayoutParams(dp(84), ViewGroup.LayoutParams.WRAP_CONTENT))",
        """}, LinearLayout.LayoutParams(dp(55), ViewGroup.LayoutParams.WRAP_CONTENT))
            addView(LinearLayout(this@TelefonActivity).apply {
                orientation = LinearLayout.VERTICAL
                addView(TextView(this@TelefonActivity).apply {
                    text = "GameLingo"
                    textSize = 20f
                    typeface = Typeface.DEFAULT_BOLD
                    setTextColor(Color.WHITE)
                })
                addView(TextView(this@TelefonActivity).apply {
                    text = "České titulky"
                    textSize = 11f
                    setTextColor(Color.parseColor("#94A3B8"))
                })
            }, LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT,
                ViewGroup.LayoutParams.WRAP_CONTENT
            ).apply { leftMargin = dp(7) })""",
        filename=phone_file.name,
    )
    # UI mode selection is now brand blue. Green remains a pairing indicator.
    phone=phone.replace('Color.parseColor(if (vybrano) "#3CFF6E" else "#172033")',
                        'Color.parseColor(if (vybrano) "#0284C7" else "#172033")')
    phone=phone.replace('Color.parseColor(if (vybrano) "#3CFF6E" else "#737380")',
                        'Color.parseColor(if (vybrano) "#38BDF8" else "#2A3850")')
    phone=phone.replace('button.setTextColor(if (vybrano) Color.BLACK else Color.WHITE)',
                        'button.setTextColor(Color.WHITE)')
    phone=phone.replace('setBackgroundColor(Color.BLACK)',
                        'setBackgroundColor(Color.parseColor("#070B14"))')
    write(phone_file,phone)

    # Secondary screens: matching navy surfaces and blue focus/action states.
    # Do not touch transport, security and recognizer service files.
    for name in (
        "VyvojActivity.kt","TvVyber.kt","VyberTitulku.kt","LgDevDialog.kt",
        "LgPruvodce.kt","SamsungPruvodce.kt","Zaznam.kt",
    ):
        p=directory/name
        if p.exists():
            s=theme_text(p.read_text(encoding="utf-8"))
            # User-facing product identity only (not protocol magic).
            s=s.replace('"PlayCaption"','"GameLingo"')
            write(p,s)
    # TV receiver diagnostics should use the new product name as well.
    receiver=directory/"PrijemService.kt"
    if receiver.exists():
        current=receiver.read_text(encoding="utf-8")
        receiver.write_text(current.replace("Zastav původní PlayCaption",
                                            "Zastav druhý přijímač titulků"),
                            encoding="utf-8")
    # Source language/translation table contains only display strings.
    translations=directory/"Texty.kt"
    s=translations.read_text(encoding="utf-8").replace("PlayCaption","GameLingo")
    write(translations,s)

    # The Android and TV app both keep PS5 and Xbox capabilities from the
    # pinned upstream. No fake iOS PS5 mode is introduced.
    print("GameLingo shared UI skin applied without changes to PS5/Xbox/TV engine")

if __name__ == "__main__":
    main()
