"""Contracts for the isolated native candidate, independent of app packaging."""
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
TOOLS = ROOT/"tools"

def code(path):
    return path.read_text(encoding="utf-8")

class NativeCandidateTests(unittest.TestCase):
    def test_ps_native_candidate_is_isolated(self):
        import importlib.util
        sys.path.insert(0, str(TOOLS))
        try:
            spec = importlib.util.spec_from_file_location("native_candidate", TOOLS/"build_ps_native_candidate.py")
            candidate = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(candidate)
        finally:
            sys.path.pop(0)
        sample = 'https://www.openssl.org/source/openssl-1.1.1d.tar.gz\n1e3a91bc1f9dfce01af26026f856e064eab4c8ee0a8f457b5ae30b40b8b711f2\n"--prefix=<INSTALL_DIR>" no-shared\n"ANDROID_NDK_HOME=${ANDROID_NDK}"'
        patched = candidate.patch_crypto(sample)
        self.assertIn("openssl-3.5.9.tar.gz", patched)
        self.assertIn(candidate.OPENSSL_SHA, patched)
        self.assertIn("--libdir=lib", patched)
        self.assertIn('"ANDROID_NDK_ROOT=${ANDROID_NDK}"', patched)
        self.assertIn('"CC=clang"', patched)
        self.assertNotIn("ANDROID_NDK_HOME", patched)
        self.assertNotIn("1.1.1d", patched)
        with self.assertRaises(ValueError):
            candidate.patch_crypto("unexpected")
        workflow = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        job = workflow.split("  ps_native_rebuild:", 1)[1].split("  ios:", 1)[0]
        self.assertIn("contents: read", job)
        self.assertIn("GameLingo-PS-native-rebuild", job)
        self.assertNotIn("secrets.", job)
        self.assertIn("elf_load_segments", code(TOOLS/"build_ps_native_candidate.py"))
        import tempfile
        with tempfile.TemporaryDirectory() as tmp:
            oboe = Path(tmp)
            folder = oboe/"src/flowgraph/resampler"
            folder.mkdir(parents=True)
            for name, header in (("PolyphaseResampler.cpp", "#include <math.h>"),
                                 ("PolyphaseResamplerMono.cpp", '#include "PolyphaseResamplerMono.h"'),
                                 ("PolyphaseResamplerStereo.cpp", '#include "PolyphaseResamplerStereo.h"'),
                                 ("SincResampler.cpp", "#include <math.h>"),
                                 ("SincResamplerStereo.cpp", "#include <math.h>")):
                (folder/name).write_text(header + "\n", encoding="utf-8")
            candidate.patch_oboe_asserts(oboe)
            for file in folder.glob("*.cpp"):
                self.assertEqual(file.read_text().count("#include <cassert>"), 1)
        self.assertIn("oboe-changes.patch", job)

    def test_native_rebuild_is_integrated_without_duplicate_workflow(self):
        main = code(ROOT/".github/workflows/audit-0.5-ci.yml")
        push = main.split("  push:", 1)[1].split("  pull_request:", 1)[0]
        self.assertNotIn("feature/independence", push)
        for platform in ("ios", "android", "tv", "windows"):
            self.assertIn("needs.scope.outputs." + platform + " == 'true'", main)
        native = main.split("  ps_native_rebuild:", 1)[1].split("  ios:", 1)[0]
        self.assertIn("needs.scope.outputs.android == 'true' || needs.scope.outputs.tv == 'true'", native)
        self.assertIn("needs: [scope, quick]", native)
        self.assertFalse((ROOT/".github/workflows/ps-native-candidate.yml").exists())
        self.assertFalse((ROOT/".github/workflows/import-android-base.yml").exists())
        job = main.split("  ps_native_rebuild:", 1)[1].split("  ios:", 1)[0]
        self.assertNotIn("assembleDebug", job)
        self.assertNotIn("xcodebuild", job)
        self.assertEqual(main.count("needs: [scope, quick, ps_native_rebuild]"), 2)
        self.assertEqual(main.count("stage_ps_native.py upstream"), 2)
        quick = main.split("  quick:", 1)[1].split("  ps_native_rebuild:", 1)[0]
        self.assertIn("test_ps_native_candidate.py", quick)
