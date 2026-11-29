#!/usr/bin/env python3
"""Validate and bundle one offline release-note catalog on every platform."""
import argparse
import json
from pathlib import Path
import re
import zipfile

ROOT = Path(__file__).resolve().parents[1]
CATALOG = ROOT / "shared/release-notes.json"
PLATFORMS = {"common", "ios", "android", "tv", "windows"}
ASSET = "GameLingoReleaseNotes.json"


def load_catalog(required_version=None):
    catalog = json.loads(CATALOG.read_text(encoding="utf-8"))
    locale_manifest = json.loads((ROOT / "shared/locales/manifest.json").read_text(encoding="utf-8"))
    locales = {entry["code"] for entry in locale_manifest["languages"]}
    current = required_version if required_version is not None else json.loads(
        (ROOT / "shared/version.json").read_text(encoding="utf-8"))["version"]
    if current not in catalog:
        raise ValueError("Missing release notes for " + current +
                         "; add localized entries to shared/release-notes.json before advancing the version")
    for version, languages in catalog.items():
        if not re.fullmatch(r"\d+\.\d+\.\d+", version) or set(languages) != locales:
            raise ValueError("Invalid release note version or locale coverage: " + version)
        reference = languages[locale_manifest["fallback"]]
        for locale, groups in languages.items():
            if set(groups) != PLATFORMS or not groups["common"]:
                raise ValueError("Missing release note groups: " + version + "/" + locale)
            for platform, entries in groups.items():
                if (not isinstance(entries, list) or len(entries) != len(reference[platform])
                        or len(entries) > 30 or not all(isinstance(item, str) and item.strip()
                                                       and len(item) <= 500 for item in entries)):
                    raise ValueError("Invalid release note entries: " + version + "/" + locale + "/" + platform)
    if not all(groups["windows"] for groups in catalog[current].values()):
        raise ValueError("Missing Windows release notes for " + current)
    return catalog


def stage(destination):
    load_catalog()
    destination.mkdir(parents=True, exist_ok=True)
    (destination / ASSET).write_bytes(CATALOG.read_bytes())


def verify(package):
    load_catalog()
    expected = CATALOG.read_bytes()
    with zipfile.ZipFile(package) as archive:
        if package.suffix == ".ipa":
            paths = [name for name in archive.namelist()
                     if re.fullmatch(r"Payload/[^/]+\.app/" + ASSET, name)]
        elif package.suffix == ".zip":
            paths = [name for name in archive.namelist() if name == ASSET]
        else:
            paths = [name for name in archive.namelist() if name == "assets/" + ASSET]
        if len(paths) != 1 or archive.read(paths[0]) != expected:
            raise RuntimeError("Missing or mismatched bundled release notes: " + str(package))
    print("Bundled release notes verified:", package)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    action = parser.add_mutually_exclusive_group(required=True)
    action.add_argument("--check", action="store_true")
    action.add_argument("--verify", type=Path)
    args = parser.parse_args()
    if args.verify:
        verify(args.verify)
    else:
        load_catalog()
        print("Release notes catalog validated")
