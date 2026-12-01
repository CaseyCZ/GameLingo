#!/usr/bin/env python3
"""Check the actual TV APK carries the new UI and screen capture implementation."""
import argparse
import re
import zipfile
from pathlib import Path

REQUIRED = (
    "Lcz/caseycz/gamelingo/GameLingoTVFit;",
    "Lcz/caseycz/gamelingo/GameLingoTVSettings;",
    "Lcz/caseycz/gamelingo/GameLingoTVUpdater;",
    "Zkontrolovat aktualizace",
    "Lcz/caseycz/gamelingo/GameLingoTVProfiles;",
    "Lcz/caseycz/gamelingo/GameLingoScreenConsentActivity;",
    "Lcz/caseycz/gamelingo/GameLingoScreenTranslationService;",
    "Spustit překlad TV",
    "Diagnostika samostatného OCR",
    "GameLingo-TV-frames",
    "Aktivní · mediaProjection",
    "Foreground služba:",
    "Testovací titulek",
    "gamelingo.overlay.STOP_TEST",
    "Párovací QR kód",
    "Spárované telefony",
    "Vyber zdroj překladu",
    "Samostatná TV",
    "Rozložení oblastí",
    "Náhled na TV",
    "Uložit do profilu",
    "Přidat telefon",
    "Párování pomocí QR kódu nebo PINu",
    "Neprůhlednost pozadí",
)

def verify(apk: Path):
    with zipfile.ZipFile(apk) as archive:
        files = [n for n in archive.namelist() if re.fullmatch(r"classes(?:[0-9]+)?\.dex", n)]
        if not files:
            raise AssertionError("TV APK contains no DEX")
        data = b"".join(archive.read(n) for n in files)
        if any(marker in data for marker in (b"Lcz/caseycz/gamelingo/GameLingoSubtitleAccessibility;",
                                              b"Lcz/titulky/tv/GameLingoSubtitleAccessibility;")):
            raise AssertionError("Obsolete accessibility implementation included")
        missing = [value for value in REQUIRED if value.encode("utf8") not in data]
        if missing:
            raise AssertionError("TV APK missing new UI markers: " + ", ".join(missing))
    print("TV APK contains the new UI, QR, profiles and consent-based screen capture code")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("apk", type=Path)
    verify(parser.parse_args().apk)
