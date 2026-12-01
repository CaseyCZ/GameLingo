"""Adapt imported Kotlin sources to GameLingo while retaining the packaged shim's JNI class."""
import argparse
from pathlib import Path


def prepare(root):
    source = root / "app/src"
    legacy_package = "package cz.titulky.tv"
    game_package = "package cz.caseycz.gamelingo"
    # Other native code calls the unchanged com.metallic.chiaki.lib API.
    chiaki = source / "main/java/com/metallic/chiaki/lib/Chiaki.kt"
    text = chiaki.read_text(encoding="utf-8")
    old_mode = "cz.titulky.tv.Rezim.ulozeny()"
    if text.count(old_mode) != 1:
        raise ValueError("Unexpected Chiaki mode lookup")
    chiaki.write_text(text.replace(old_mode, "cz.caseycz.gamelingo.Rezim.ulozeny()"), encoding="utf-8")

    for source_set in ("main", "test", "androidTest"):
        folder = source / source_set / "java/cz/titulky/tv"
        for path in folder.rglob("*.kt"):
            # libpcobraz1.so resolves three methods on this exact JVM class
            # and looks up its static video-frame callback on the same class.
            if source_set == "main" and path == folder / "PametObraz.kt":
                continue
            text = path.read_text(encoding="utf-8")
            if legacy_package not in text.splitlines():
                continue
            declaration = game_package
            if path == folder / "RemotePlayService.kt":
                declaration += "\n\nimport cz.titulky.tv.PametObraz"
            path.write_text(text.replace(legacy_package + "\n", declaration + "\n", 1), encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    prepare(parser.parse_args().root)
