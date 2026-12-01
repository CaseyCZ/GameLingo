import sys
import unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from select_build_platforms import ALL, classify, choose

class PlatformSelectionTests(unittest.TestCase):
    def setUp(self):
        self.mapping = {"common":{"src":{"a":"tools/shared.kt"}},
                        "mobile":{"src":{"b":"tools/phone.kt"}},
                        "tv":{"src":{"c":"tools/tv.kt"}}}
    def test_isolated_changes(self):
        for path, expected in (
            ("windows/GameLingo.Windows/MainWindow.xaml", {"windows"}),
            ("ios/GameLingoIOS/App/GameLingoHome.swift", {"ios"}),
            ("tests/CaptionStabilityTests.swift", {"ios"}),
            ("android/mobile/app/src/Main.kt", {"android"}),
            ("android/tv/app/src/Main.kt", {"tv"}),
            ("tools/android-resources/tv/MainActivity.kt", {"tv"}),
            ("tools/phone.kt", {"android"}), ("tools/tv.kt", {"tv"}),
            ("tools/shared.kt", {"android","tv"}),
            ("android/common/app/Main.kt", {"android","tv"}),
            ("shared/version.json", ALL),
            (".github/workflows/audit-0.5-ci.yml", ALL),
            ("tools/new-generator.py", ALL)):
            with self.subTest(path=path):
                self.assertEqual(classify([path], self.mapping), expected)
    def test_combined_paths(self):
        self.assertEqual(classify(["windows/App.cs","ios/App.swift"], self.mapping), {"windows","ios"})
    def test_manual(self):
        for platform in ALL:
            self.assertEqual(choose("workflow_dispatch", {"inputs":{"platform":platform}}, self.mapping, None), {platform})
        self.assertEqual(choose("workflow_dispatch", {"inputs":{"platform":"all"}}, self.mapping, None), ALL)
    def test_release_scope_cannot_be_partial(self):
        for platform in ALL:
            with self.subTest(platform=platform):
                with self.assertRaises(ValueError):
                    choose("workflow_dispatch", {"inputs":{"platform":platform,
                        "release_request":"123-1"}}, self.mapping, None)
        self.assertEqual(choose("workflow_dispatch", {"inputs":{"platform":"all",
            "release_request":"123-1"}}, self.mapping, None), ALL)
    def test_push_and_pr(self):
        get = lambda before,after,event: ["windows/App.cs"]
        self.assertEqual(choose("push", {"before":"a","after":"b"}, self.mapping,get), {"windows"})
        self.assertEqual(choose("pull_request", {"pull_request":{"base":{"sha":"a"},"head":{"sha":"b"}}}, self.mapping,get), {"windows"})
    def test_fail_safe(self):
        def unavailable(*args):
            raise OSError("missing base")
        self.assertEqual(choose("push", {"before":"a","after":"b"}, self.mapping,unavailable), ALL)
        self.assertEqual(choose("push", {"before":"0"*40,"after":"b"}, self.mapping,None), ALL)
