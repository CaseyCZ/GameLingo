#!/usr/bin/env bash
# Temporary virtual-device validation. No APK modifications and no signing keys.
set -euo pipefail
out="$PWD/virtual-evidence"
mkdir -p "$out"
exec > >(tee "$out/runtime.txt") 2>&1
sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:?}}"
manager="$sdk/cmdline-tools/latest/bin/sdkmanager"
avd="$sdk/cmdline-tools/latest/bin/avdmanager"
export PATH="$sdk/emulator:$sdk/platform-tools:$PATH"
"$manager" --list > "$out/sdk-images.txt"
if [[ "$TARGET" == phone ]]; then
  image='system-images;android-35;google_apis;x86_64'
  category=android.intent.category.LAUNCHER
else
  image=$(awk -F'|' '{gsub(/^[ \t]+|[ \t]+$/, "", $1);print $1}' "$out/sdk-images.txt" | grep -E '^system-images;android-[0-9]+;(android-tv|google-tv);x86_64$' | sort -t';' -k2,2V | tail -1 || true)
  category=android.intent.category.LEANBACK_LAUNCHER
fi
test -n "$image" || { echo 'BLOCKED: no official TV x86_64 image'; exit 2; }
echo "IMAGE=$image"
test -e /dev/kvm || { echo 'BLOCKED: KVM unavailable'; exit 2; }
sudo chmod a+rw /dev/kvm
"$manager" "emulator" "platform-tools" "$image"
printf 'no\n' | "$avd" create avd --force --name gamelingo-audit --package "$image"
emulator -avd gamelingo-audit -no-window -no-audio -no-snapshot -no-boot-anim -gpu swiftshader_indirect -accel on > "$out/emulator.txt" 2>&1 &
emu=$!
cleanup(){ adb logcat -d -t 1500 > "$out/logcat.txt" 2>&1 || true; adb emu kill >/dev/null 2>&1 || true; kill "$emu" 2>/dev/null || true; }
trap cleanup EXIT
timeout 240 adb wait-for-device
for i in $(seq 1 120); do [[ "$(adb shell getprop sys.boot_completed | tr -d '\r')" == 1 ]] && break; sleep 2; done
[[ "$(adb shell getprop sys.boot_completed | tr -d '\r')" == 1 ]] || { echo 'BLOCKED: boot timeout'; exit 2; }
adb shell getprop ro.product.cpu.abilist
adb shell getprop ro.dalvik.vm.native.bridge
adb shell input keyevent KEYCODE_WAKEUP
adb shell wm dismiss-keyguard || true
if [[ "$TARGET" == tv ]]; then adb shell pm list features | grep 'android.software.leanback' || { echo 'BLOCKED: not a TV system image'; exit 2; }; fi
if ! adb install "$out/$ASSET"; then echo 'FAIL/BLOCKED: APK installation failed; check native ABI compatibility'; exit 2; fi
adb shell pm path "$PACKAGE"
component=$(adb shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c "$category" "$PACKAGE" | tr -d '\r' | tail -1)
[[ "$component" == "$PACKAGE/"* ]] || { echo "FAIL: no launcher activity: $component"; exit 1; }
adb logcat -c
snapshot(){
  local stage="$1"
  adb shell dumpsys activity activities > "$out/activity-$stage.txt"
  grep -E 'mResumedActivity|topResumedActivity' "$out/activity-$stage.txt" | grep -F "$PACKAGE" || { echo "FAIL: app not foreground ($stage)"; return 1; }
  adb shell pidof "$PACKAGE" || return 1
  adb exec-out screencap -p > "$out/$stage.png"
  adb shell uiautomator dump /sdcard/gamelingo-audit.xml >/dev/null
  adb pull /sdcard/gamelingo-audit.xml "$out/$stage.xml" >/dev/null
  grep -F "package=\"$PACKAGE\"" "$out/$stage.xml" || { echo "FAIL: app UI not visible"; return 1; }
}
adb shell am start -W -n "$component"
sleep 8
snapshot startup
adb shell input keyevent KEYCODE_HOME
sleep 2
adb shell am start -W -n "$component"
sleep 4
snapshot resumed
if [[ "$TARGET" == tv ]]; then
  adb shell input keyevent KEYCODE_DPAD_DOWN
  adb shell input keyevent KEYCODE_DPAD_UP
  sleep 2
  snapshot dpad
fi
adb shell am force-stop "$PACKAGE"
adb shell am start -W -n "$component"
sleep 5
snapshot restart
adb logcat -d -b crash > "$out/crash.txt"
if grep -F "Process: $PACKAGE" "$out/crash.txt"; then echo 'FAIL: app crash'; exit 1; fi
echo 'PASS: signed published APK installed, launched, foreground UI visible, resumed and cold restarted. TV D-pad input sent where applicable. No OCR/pairing assertion yet.'
