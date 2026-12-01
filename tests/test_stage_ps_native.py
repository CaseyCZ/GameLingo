"""Regression tests for promotion of the pinned Chiaki rebuild."""
import hashlib
import json
from pathlib import Path
import struct
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from stage_ps_native import stage, ABIS, NAMES, REV, NDK, OPENSSL, OPENSSL_SHA, SUBMODULES
from android_sdk_policy import elf_load_segments


def elf(alignment=16384):
    ident = b"\x7fELF" + bytes([2, 1, 1]) + bytes(9)
    header = struct.pack("<HHIQQQIHHHHHH", 3, 183, 1, 0, 64, 0, 0, 64, 56, 1, 0, 0, 0)
    segment = struct.pack("<IIQQQQQQ", 1, 5, 0, 0, 0, 120, 120, alignment)
    return ident + header + segment


def sha(data):
    return hashlib.sha256(data).hexdigest()


class StageNativeTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        root = Path(self.tmp.name)
        self.project = root / "app"
        self.candidate = root / "candidate"
        self.native = self.project / "native"
        self.native.mkdir(parents=True)
        self.target = self.project / "app/src/main/jniLibs"
        self.baseline = {"upstream": REV, "libraries": {}}
        self.manifest = {"candidate_only": True, "source": REV, "ndk": NDK,
                         "openssl": OPENSSL, "openssl_archive_sha256": OPENSSL_SHA,
                         "submodules": SUBMODULES, "libraries": {}}
        self.new = elf()
        for abi in ABIS:
            self.baseline["libraries"][abi] = {}
            self.manifest["libraries"][abi] = {}
            (self.target / abi).mkdir(parents=True)
            (self.candidate / "jniLibs" / abi).mkdir(parents=True)
            (self.target / abi / "libpcobraz1.so").write_bytes(b"original shim")
            for name in NAMES:
                (self.target / abi / name).write_bytes(b"old")
                (self.candidate / "jniLibs" / abi / name).write_bytes(self.new)
                self.baseline["libraries"][abi][name] = sha(b"old")
                self.manifest["libraries"][abi][name] = {
                    "sha256": sha(self.new), "baseline_sha256": sha(b"old"),
                    "exports": ["Java_example"], "dependencies": ["libc.so"],
                    "segments": elf_load_segments(self.new)}
        (self.native / "chiaki-build.json").write_text(json.dumps(self.baseline))
        self.write_manifest()

    def write_manifest(self):
        (self.candidate / "manifest.json").write_text(json.dumps(self.manifest))

    def test_valid_rebuild_replaces_only_chiaki(self):
        stage(self.project, self.candidate)
        for abi in ABIS:
            for name in NAMES:
                self.assertEqual((self.target / abi / name).read_bytes(), self.new)
            self.assertEqual((self.target / abi / "libpcobraz1.so").read_bytes(), b"original shim")
        self.assertTrue((self.native / "chiaki-rebuild.json").is_file())

    def test_corrupt_or_unaligned_candidate_rejected_before_copy(self):
        abi, name = "arm64-v8a", NAMES[1]
        path = self.candidate / "jniLibs" / abi / name
        path.write_bytes(b"tampered")
        with self.assertRaises(ValueError):
            stage(self.project, self.candidate)
        self.assertEqual((self.target / abi / NAMES[0]).read_bytes(), b"old")
        bad = elf(4096)
        path.write_bytes(bad)
        self.manifest["libraries"][abi][name].update(sha256=sha(bad), segments=elf_load_segments(bad))
        self.write_manifest()
        with self.assertRaises(ValueError):
            stage(self.project, self.candidate)

    def test_wrong_toolchain_rejected(self):
        self.manifest["ndk"] = "old"
        self.write_manifest()
        with self.assertRaises(ValueError):
            stage(self.project, self.candidate)


if __name__ == "__main__":
    unittest.main()
