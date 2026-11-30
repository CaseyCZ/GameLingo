import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("package_provenance", Path(__file__).resolve().parents[1] / "windows/translumo-patches/package_provenance.py")
mod = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mod)

class ProvenanceTests(unittest.TestCase):
    def test_package_inventory_and_tampering(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            cache = root / "cache"
            package = cache / "example" / "1.0.0"
            package.mkdir(parents=True)
            (package / "example.nuspec").write_text('<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><license type="file">LICENSE.txt</license></metadata></package>')
            (package / "LICENSE.txt").write_text("Example license")
            assets = root / "project.assets.json"
            assets.write_text(json.dumps({"packageFolders": {str(cache): {}}, "libraries": {"Example/1.0.0": {"type":"package", "path":"example/1.0.0", "files":["LICENSE.txt"], "sha512":"example"}}}))
            publish = root / "publish"
            model = publish / "models" / "Prediction"
            model.mkdir(parents=True)
            (model / "model.bin").write_bytes(b"example model")
            (publish / "Translumo.exe").write_bytes(b"test")
            import os
            # Exercise the relative path used by CI, not only absolute temporary paths.
            old = Path.cwd()
            try:
                os.chdir(root)
                mod.create(Path("project.assets.json"), Path("publish"), "a"*40, 1)
            finally:
                os.chdir(old)
            mod.verify(publish)
            report = json.loads((publish / mod.MANIFEST).read_text())
            self.assertEqual(report["packages"][0]["review"], "required")
            self.assertEqual(report["distributionStatus"], "UNREVIEWED_DEVELOPMENT_ONLY")
            self.assertTrue((publish / report["packages"][0]["notices"][0]).is_file())
            (publish / "Translumo.exe").write_bytes(b"altered")
            with self.assertRaises(ValueError):
                mod.verify(publish)
    def test_escape_rejected(self):
        with tempfile.TemporaryDirectory() as temp:
            with self.assertRaises(ValueError):
                mod.contained(Path(temp), "../outside")
