import json
from pathlib import Path
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
from release_notes import load_catalog, stage, verify, ASSET, CATALOG


class ReleaseNotesTests(unittest.TestCase):
    def test_current_version_notes_in_every_ui_language(self):
        version = json.loads((ROOT / "shared/version.json").read_text())["version"]
        catalog = load_catalog()
        for language, groups in catalog[version].items():
            self.assertGreaterEqual(len(groups["common"]), 1, language)
            for platform in ("ios", "android", "tv", "windows"):
                self.assertTrue(groups["common"] + groups[platform])
        swift = (ROOT / "ios/GameLingoIOS/App/GameLingoSupport.swift").read_text()
        kotlin = (ROOT / "tools/GameLingoHelp.kt").read_text()
        self.assertIn('release[appLanguage]', swift)
        self.assertIn('GameLingoLanguages.app(a)', kotlin)
        self.assertIn('v.substringBefore', kotlin)
        self.assertNotIn('== "0.5.9"', swift)
        self.assertNotIn('=="0.5.9"', kotlin)

    def test_version_without_notes_is_rejected_before_publish(self):
        with self.assertRaisesRegex(ValueError, "Missing release notes"):
            load_catalog(required_version="999.999.999")
        publisher = (ROOT / ".github/workflows/publish-gamelingo-current.yml").read_text()
        self.assertLess(publisher.index("python3 tools/release_notes.py --check"),
                        publisher.index("git add shared/version.json"))
        sync = (ROOT / "tools/sync_version.py").read_text()
        self.assertLess(sync.index('load_catalog(required_version=result["version"])'),
                        sync.index("VERSION_FILE.write_text"))

    def test_asset_staging_and_package_verification(self):
        with tempfile.TemporaryDirectory() as tmp:
            directory = Path(tmp)
            stage(directory)
            self.assertEqual((directory / ASSET).read_bytes(), CATALOG.read_bytes())
            for name, asset in (("test.apk", "assets/" + ASSET),
                                ("test.ipa", "Payload/GameLingoIOS.app/" + ASSET),
                                ("test.zip", ASSET)):
                package = directory / name
                with zipfile.ZipFile(package, "w") as archive:
                    archive.writestr(asset, CATALOG.read_bytes())
                verify(package)
                with zipfile.ZipFile(package, "w") as archive:
                    archive.writestr(asset, CATALOG.read_bytes().replace(b"\n", b"\r\n"))
                with self.assertRaises(RuntimeError):
                    verify(package)
                with zipfile.ZipFile(package, "w") as archive:
                    archive.writestr(asset, b"{}")
                with self.assertRaises(RuntimeError):
                    verify(package)


if __name__ == "__main__":
    unittest.main()
