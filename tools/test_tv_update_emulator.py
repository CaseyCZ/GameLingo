#!/usr/bin/env python3
"""Isolated Android TV emulator fixture using the actual TV updater source.

No release APK, production signing key, network download, or physical device.
Only the UI/service dependencies unrelated to updating are replaced by stubs.
The cached APK is a real, newer, same-debug-signer APK. Android's system installer
must handle the permission and install it, while preserving app data.
"""
import hashlib
import pathlib
import re
import shutil
import subprocess
import tempfile
import time
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(__file__).resolve().parents[1]
EVIDENCE = ROOT / "tv-update-emulator-evidence"
EVIDENCE.mkdir(exist_ok=True)
PKG = "cz.caseycz.gamelingo.tv"
ACTIVITY = PKG + "/cz.caseycz.gamelingo.UpdateFixtureActivity"

def run(*args, data=None, timeout=60):
    return subprocess.run(args, input=data, stdout=subprocess.PIPE,
                          stderr=subprocess.PIPE, check=True, timeout=timeout).stdout

def adb(*args, data=None, timeout=60):
    return run("adb", *args, data=data, timeout=timeout)

def shell(*args, data=None):
    return adb("shell", *args, data=data).decode(errors="replace").strip()

def snapshot(name):
    (EVIDENCE / (name + ".png")).write_bytes(adb("exec-out", "screencap", "-p"))
    (EVIDENCE / (name + ".txt")).write_text(shell("dumpsys", "activity", "activities"))

def ui():
    shell("uiautomator", "dump", "/sdcard/gamelingo-ui.xml")
    raw = adb("exec-out", "cat", "/sdcard/gamelingo-ui.xml")
    return ET.fromstring(raw), raw

def wait_node(predicate, name, seconds=45):
    end = time.monotonic() + seconds
    while time.monotonic() < end:
        try:
            root, raw = ui()
            (EVIDENCE / (name + ".xml")).write_bytes(raw)
            for node in root.iter("node"):
                if predicate(node.attrib):
                    snapshot(name)
                    return node.attrib
        except (subprocess.SubprocessError, ET.ParseError):
            pass
        time.sleep(1)
    snapshot(name + "-timeout")
    raise AssertionError("UI not reached: " + name)

def click(predicate, name):
    node = wait_node(lambda n: predicate(n) and n.get("clickable") == "true" and n.get("enabled") == "true", name)
    if node.get("focused") == "true":
        shell("input", "keyevent", "KEYCODE_DPAD_CENTER")
        return
    nums = [int(x) for x in re.findall(r"\d+", node["bounds"])]
    x1, y1, x2, y2 = nums
    shell("input", "tap", str((x1+x2)//2), str((y1+y2)//2))

def text_button(value):
    return lambda n: n.get("package") == PKG and n.get("class") == "android.widget.Button" and n.get("text", "").casefold() == value.casefold()

def installer_node(n):
    p = n.get("package", "")
    return p != PKG and ("packageinstaller" in p or "permissioncontroller" in p or p.endswith(".settings"))

def version():
    return int(re.search(r"\bversionCode=(\d+)", shell("dumpsys", "package", PKG)).group(1))

def wait_version(expected):
    end = time.monotonic() + 60
    while time.monotonic() < end:
        if version() == expected:
            return
        time.sleep(1)
    raise AssertionError(f"Expected installed version {expected}; found {version()}")

def main():
    # Refuse to touch a physical device or any pre-existing app.
    devices = [l.split()[0] for l in adb("devices").decode().splitlines()[1:] if l.endswith("\tdevice")]
    assert len(devices) == 1 and devices[0].startswith("emulator-"), devices
    assert "package:" + PKG not in shell("pm", "list", "packages", PKG)
    assert shell("am", "get-current-user") == "0"
    with tempfile.TemporaryDirectory(prefix="gamelingo-tv-updater-") as tmp:
        project = pathlib.Path(tmp)
        app = project / "app"
        src = app / "src/main"
        code = src / "java/cz/caseycz/gamelingo"
        code.mkdir(parents=True)
        shutil.copy(ROOT / "vendor/playcaption/gradlew", project / "gradlew")
        shutil.copytree(ROOT / "vendor/playcaption/gradle", project / "gradle")
        wrapper = project / "gradle/wrapper/gradle-wrapper.properties"
        wrapper.write_text("distributionBase=GRADLE_USER_HOME\ndistributionPath=wrapper/dists\n"
                           "distributionUrl=https\\://services.gradle.org/distributions/gradle-8.7-bin.zip\n"
                           "zipStoreBase=GRADLE_USER_HOME\nzipStorePath=wrapper/dists\n"
                           "networkTimeout=60000\nvalidateDistributionUrl=true\n")
        (project / "gradlew").chmod(0o755)
        (project / "gradle.properties").write_text("android.useAndroidX=true\norg.gradle.jvmargs=-Xmx2048m\n")
        (project / "settings.gradle.kts").write_text(
            'pluginManagement { repositories { google(); mavenCentral(); gradlePluginPortal() } }\n'
            'dependencyResolutionManagement { repositories { google(); mavenCentral() } }\n'
            'rootProject.name = "GameLingoUpdaterFixture"\ninclude(":app")\n')
        (app / "build.gradle.kts").write_text("""
plugins {
    id("com.android.application") version "8.5.2"
    id("org.jetbrains.kotlin.android") version "1.9.24"
}
android {
    namespace = "cz.caseycz.gamelingo"
    compileSdk = 34
    defaultConfig {
        applicationId = "cz.caseycz.gamelingo.tv"
        minSdk = 26
        targetSdk = 34
        versionCode = providers.gradleProperty("fixtureVersion").get().toInt()
        versionName = versionCode.toString()
    }
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    kotlinOptions { jvmTarget = "17" }
}
dependencies { implementation("androidx.core:core-ktx:1.13.1") }
""")
        (src / "AndroidManifest.xml").write_text("""
<manifest xmlns:android="http://schemas.android.com/apk/res/android">
    <uses-permission android:name="android.permission.REQUEST_INSTALL_PACKAGES"/>
    <uses-feature android:name="android.software.leanback" android:required="false"/>
    <application android:label="GameLingo updater fixture" android:theme="@android:style/Theme.Material.NoActionBar">
        <activity android:name=".UpdateFixtureActivity" android:exported="true">
            <intent-filter><action android:name="android.intent.action.MAIN"/><category android:name="android.intent.category.LEANBACK_LAUNCHER"/></intent-filter>
        </activity>
        <provider android:name="androidx.core.content.FileProvider"
            android:authorities="cz.caseycz.gamelingo.tv.updates"
            android:exported="false" android:grantUriPermissions="true">
            <meta-data android:name="android.support.FILE_PROVIDER_PATHS" android:resource="@xml/gamelingo_update_paths"/>
        </provider>
    </application>
</manifest>
""")
        (src / "res/xml").mkdir(parents=True)
        shutil.copy(ROOT / "android/common/app/src/main/res/xml/gamelingo_update_paths.xml",
                    src / "res/xml/gamelingo_update_paths.xml")
        (src / "res/values").mkdir()
        (src / "res/values/styles.xml").write_text('<resources><style name="GameLingoTVAlert" parent="android:style/Theme.Material.Dialog.Alert"/></resources>')
        shutil.copy(ROOT / "android/tv/app/src/main/java/cz/titulky/tv/GameLingoTVUpdater.kt", code / "GameLingoTVUpdater.kt")
        (code / "UpdateFixtureActivity.kt").write_text("""
package cz.caseycz.gamelingo
import android.app.Activity
import android.os.Bundle
import android.widget.Button
object GameLingoLanguages { fun ui(a: Activity, key: String) = key }
object RemotePlayService { val aktivni = false }
object PrijemService { val bezi = false }
object GameLingoScreenTranslationService { val running = false }
class UpdateFixtureActivity : Activity() {
    override fun onCreate(state: Bundle?) {
        super.onCreate(state)
        val button = Button(this).apply {
            text = "Test update"
            setOnClickListener { GameLingoTVUpdater.show(this@UpdateFixtureActivity) }
        }
        setContentView(button)
    }
    override fun onResume() {
        super.onResume()
        GameLingoTVUpdater.resumePending(this)
    }
    override fun onWindowFocusChanged(hasFocus: Boolean) {
        super.onWindowFocusChanged(hasFocus)
        if (hasFocus) GameLingoTVUpdater.resumePending(this)
    }
}
""")
        # Build two real APKs signed by the same disposable debug key.
        for v in (100, 101):
            subprocess.run([str(project / "gradlew"), "-p", str(project), ":app:assembleDebug",
                            "-PfixtureVersion=" + str(v), "--no-daemon"], check=True, timeout=480)
            shutil.copy(app / "build/outputs/apk/debug/app-debug.apk", project / (str(v) + ".apk"))
        old, new = project / "100.apk", project / "101.apk"
        adb("install", "--user", "0", str(old), timeout=120)
        wait_version(100)
        payload = new.read_bytes()
        name = "verified-" + hashlib.sha256(payload).hexdigest() + ".apk"
        # Seed the same persisted state the real updater writes AFTER validating a download.
        # This test intentionally bypasses the remote release lookup, not the APK validation.
        prefs = ('<?xml version="1.0" encoding="utf-8" standalone="yes" ?>'
                 '<map><string name="verifiedApk">' + name + '</string>'
                 '<long name="verifiedVersionCode" value="101" /></map>').encode()
        shell("run-as", PKG, "mkdir", "-p", "cache/gamelingo-updates", "shared_prefs", "files")
        for path, data in [("cache/gamelingo-updates/" + name, payload),
                           ("shared_prefs/gamelingo-pending-update.xml", prefs),
                           ("files/keep-profile.txt", b"fixture-profile-unchanged")]:
            adb("shell", "-T", "run-as", PKG, "tee", path, data=data)
        assert adb("exec-out", "run-as", PKG, "cat", "cache/gamelingo-updates/" + name) == payload
        # Permission denied: Android, not GameLingo, must show the system permission UI.
        shell("cmd", "appops", "set", "--user", "0", PKG, "REQUEST_INSTALL_PACKAGES", "deny")
        shell("am", "start", "-W", "-n", ACTIVITY)
        click(text_button("Pokračovat"), "01-pending")
        wait_node(lambda n: installer_node(n) and any(k in (n.get("text", "") or "").lower()
                  for k in ("unknown", "security", "allow", "settings", "not allowed")),
                  "02-system-permission")
        assert version() == 100
        assert adb("exec-out", "run-as", PKG, "cat", "cache/gamelingo-updates/" + name) == payload
        # Simulate granting permission ONLY in this disposable emulator. The app cannot grant it.
        shell("input", "keyevent", "4")
        shell("cmd", "appops", "set", "--user", "0", PKG, "REQUEST_INSTALL_PACKAGES", "allow")
        shell("am", "force-stop", PKG)
        shell("am", "start", "-W", "-n", ACTIVITY)
        click(text_button("Test update"), "03-retry")
        click(text_button("Pokračovat"), "04-reuse-verified-apk")
        click(lambda n: installer_node(n) and n.get("text", "").casefold() in ("install", "update"),
              "05-system-install")
        wait_version(101)
        assert adb("exec-out", "run-as", PKG, "cat", "files/keep-profile.txt") == b"fixture-profile-unchanged"
        shell("am", "start", "-W", "-n", ACTIVITY)
        snapshot("06-installed-version-101")
        (EVIDENCE / "result.txt").write_text("PASS: system permission screen, same cached APK, system install 100 -> 101, data preserved\n")
        print("PASS: real Android TV system installer updated the fixture and preserved its data")

if __name__ == "__main__":
    try:
        main()
    finally:
        try:
            (EVIDENCE / "logcat.txt").write_bytes(adb("logcat", "-d", "-t", "1500"))
        except subprocess.SubprocessError:
            pass
