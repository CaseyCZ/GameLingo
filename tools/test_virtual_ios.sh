#!/usr/bin/env bash
# Temporary simulator build. Production project and pinned upstream pack remain unchanged.
set -euo pipefail
out="$PWD/virtual-ios-evidence"
mkdir -p "$out"
exec > >(tee "$out/runtime.txt") 2>&1
export DEVELOPER_DIR="$(xcode-select -p)"
xcodebuild -version
xcrun simctl list devices available -j > "$out/devices.txt"
udid=$(python3 - "$out/devices.txt" <<'PY'
import json,sys
d=json.load(open(sys.argv[1]))["devices"]
for k in sorted(d,reverse=True):
    for x in d[k]:
        if x.get("isAvailable") and x["name"].startswith("iPhone"):
            print(x["udid"]);sys.exit(0)
sys.exit("No iPhone simulator")
PY
)
arch="$(uname -m)"
[[ "$arch" == arm64 || "$arch" == x86_64 ]]
echo "Simulator $udid architecture $arch"
python tools/prepare_ps_sources.py 482611539977496cad047560c9bc1ebc5809a566 ps-core
brew install cmake ninja protobuf xcodegen
python -m pip install pillow
python tools/create_brand_assets.py ios ios/GameLingoIOS/App/Assets.xcassets/AppIcon.appiconset/AppIcon.png
python3 tools/sync_version.py --prepare-ios
export SIM_ARCH="$arch"
export PROTOBUF_RUNTIME="7.$(protoc --version | awk '{print $2}')"
python3 - <<'PY'
from pathlib import Path
import os
p=Path("ps-core/ios/scripts/build-core.sh")
s=p.read_text()
a='if [ "$platform" != "iphoneos" ]; then'
assert s.count(a)==1
s=s.replace(a,'if [ "$platform" != "iphonesimulator" ]; then')
s=s.replace('-DCMAKE_OSX_SYSROOT=iphoneos','-DCMAKE_OSX_SYSROOT=iphonesimulator').replace('-DCMAKE_OSX_ARCHITECTURES=arm64','-DCMAKE_OSX_ARCHITECTURES='+os.environ['SIM_ARCH']).replace('7.36.0',os.environ['PROTOBUF_RUNTIME'])
p.write_text(s)
p=Path("ios/GameLingoIOS/project.yml")
s=p.read_text();assert '.build/iphoneos' in s
p.write_text(s.replace('.build/iphoneos','.build/iphonesimulator'))
PY
bash ps-core/ios/scripts/build-core.sh iphonesimulator 2>&1 | tee "$out/core-build.txt"
test -s ps-core/ios/.build/iphonesimulator/libTPPlayCore.a
(cd ios/GameLingoIOS && xcodegen generate)
xcrun simctl boot "$udid" || true
xcrun simctl bootstatus "$udid" -b
xcodebuild -project ios/GameLingoIOS/GameLingoIOS.xcodeproj -scheme GameLingoIOS -configuration Release -destination "id=$udid" -derivedDataPath "$PWD/.build/Simulator" -clonedSourcePackagesDirPath "$PWD/.build/SourcePackages" CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO "ARCHS=$arch" ONLY_ACTIVE_ARCH=YES build 2>&1 | tee "$out/xcodebuild.txt"
app="$PWD/.build/Simulator/Build/Products/Release-iphonesimulator/GameLingoIOS.app"
test -f "$app/GameLingoIOS"
bundle=$(/usr/libexec/PlistBuddy -c 'Print CFBundleIdentifier' "$app/Info.plist")
test "$bundle" = cz.caseycz.gamelingo.ios
xcrun simctl install "$udid" "$app"
for stage in startup restart; do
  line=$(xcrun simctl launch --terminate-running-process "$udid" "$bundle")
  echo "$line"
  pid=${line##*: }; [[ "$pid" =~ ^[0-9]+$ ]]
  sleep 8
  xcrun simctl spawn "$udid" launchctl list > "$out/services-$stage.txt"
  awk -v pid="$pid" '$1==pid{found=1} END{exit !found}' "$out/services-$stage.txt"
  xcrun simctl io "$udid" screenshot "$out/$stage.png"
done
xcrun simctl terminate "$udid" "$bundle"
echo 'PASS: simulator-native GameLingo installed, launched and restarted, process remained running; screenshots captured. UI controls/OCR/Remote Play not yet asserted.'
