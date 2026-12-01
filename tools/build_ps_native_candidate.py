#!/usr/bin/env python3
"""Experimental source build only. Never copies libraries into an APK or vendor tree."""
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
from android_sdk_policy import elf_load_segments

ROOT = Path(__file__).resolve().parents[1]
BASE = ROOT / "vendor/playcaption"
NATIVE = BASE / "native"
REV = "f814cf69d636f149ad5a3cfffd19cb22da90beda"
NDK = "28.2.13676358"
OPENSSL = "3.5.9"
OPENSSL_SHA = "603f5602e2eef00d77fbd429d34dcd5822bb301757a1bc9cdb24c670f1eb859a"
SUBMODULES = {
    "android/app/src/main/cpp/oboe": "0ab5b12a5bc3630a3d6c83b20eed2a669ebf7a24",
    "third-party/gf-complete": "fa54a4670a5705c84abf6c24b92b0cd479625478",
    "third-party/jerasure": "505ccb4bc69eee8d7ea40a6089a056b99671134f",
    "third-party/nanopb": "ae9901f2a31500e8fdc93fa9804d24851c58bb1e",
}
ABIS = {"arm64-v8a": "aarch64-linux-android", "armeabi-v7a": "armv7a-linux-androideabi"}

def run(*args):
    subprocess.run(list(map(str, args)), check=True)

def output(*args):
    return subprocess.check_output(list(map(str, args)), text=True).strip()

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def once(text, old, new):
    if text.count(old) != 1:
        raise ValueError("Unexpected native source anchor: " + old[:100])
    return text.replace(old, new, 1)

def patch_crypto(text):
    text = once(text, "https://www.openssl.org/source/openssl-1.1.1d.tar.gz",
                "https://github.com/openssl/openssl/releases/download/openssl-" + OPENSSL + "/openssl-" + OPENSSL + ".tar.gz")
    text = once(text, "1e3a91bc1f9dfce01af26026f856e064eab4c8ee0a8f457b5ae30b40b8b711f2", OPENSSL_SHA)
    # OpenSSL 3.x uses ANDROID_NDK_ROOT/ANDROID_NDK, not the old HOME
    # variable. Override the runner's default NDK for every external step.
    text = once(text, '"ANDROID_NDK_HOME=${ANDROID_NDK}"',
                '"ANDROID_NDK_ROOT=${ANDROID_NDK}" "ANDROID_NDK=${ANDROID_NDK}" "CC=clang"')
    return once(text, '"--prefix=<INSTALL_DIR>" no-shared',
                '"--prefix=<INSTALL_DIR>" --libdir=lib no-shared no-tests no-module')

def patch_oboe_asserts(oboe):
    # Old libc++ happened to expose assert transitively. Modern clang does
    # not. Add only the missing standard header, not a compiler workaround.
    entries = {
        "PolyphaseResampler.cpp": "#include <math.h>",
        "PolyphaseResamplerMono.cpp": '#include "PolyphaseResamplerMono.h"',
        "PolyphaseResamplerStereo.cpp": '#include "PolyphaseResamplerStereo.h"',
        "SincResampler.cpp": "#include <math.h>",
        "SincResamplerStereo.cpp": "#include <math.h>",
    }
    for name, anchor in entries.items():
        path = oboe / "src/flowgraph/resampler" / name
        path.write_text(once(path.read_text(), anchor, "#include <cassert>\n" + anchor))

def exports(readelf, path, pattern):
    # Dynamic symbols actually defined by this library (not its imports).
    return {line.split()[-1].split("@")[0] for line in
            output(readelf, "--dyn-syms", "--wide", path).splitlines()
            if len(line.split()) >= 8 and line.split()[6] != "UND"
            and re.fullmatch(pattern, line.split()[-1].split("@")[0])}

def deps(readelf, path):
    return sorted(re.findall(r"\(NEEDED\).*?\[(.*?)\]", output(readelf, "-d", path)))

def verify_library(readelf, path, old, pattern):
    segments = elf_load_segments(path.read_bytes())
    old_exports, new_exports = exports(readelf, old, pattern), exports(readelf, path, pattern)
    if not old_exports or old_exports != new_exports:
        raise ValueError(f"Native exports differ for {path.name}: {sorted(old_exports-new_exports)} / {sorted(new_exports-old_exports)}")
    if not all(segment["aligned_16kb"] for segment in segments):
        raise ValueError(f"PT_LOAD alignment failed: {path}")
    old_deps, new_deps = deps(readelf, old), deps(readelf, path)
    if old_deps != new_deps:
        raise ValueError(f"Native dependencies differ for {path.name}: {old_deps} / {new_deps}")
    return {"sha256": sha(path), "dependencies": new_deps, "exports": sorted(new_exports),
            "segments": segments, "baseline_sha256": sha(old)}

def main():
    if len(sys.argv) != 4:
        sys.exit("Usage: build_ps_native_candidate.py <fresh Chiaki checkout> <NDK> <new output directory>")
    source, ndk, build = (Path(x).resolve() for x in sys.argv[1:])
    if source.is_relative_to(ROOT) or build.is_relative_to(ROOT) or build.is_relative_to(source) or source.is_relative_to(build):
        sys.exit("Use independent temporary directories outside GameLingo")
    if build.exists():
        sys.exit("Use a fresh output directory")
    if output("git", "-C", source, "rev-parse", "HEAD") != REV or output("git", "-C", source, "status", "--porcelain"):
        sys.exit("Unexpected or dirty Chiaki checkout")
    for path, revision in SUBMODULES.items():
        if output("git", "-C", source / path, "rev-parse", "HEAD") != revision or output("git", "-C", source / path, "status", "--porcelain"):
            sys.exit("Unexpected or dirty submodule: " + path)
    if "Pkg.Revision = " + NDK not in (ndk / "source.properties").read_text().splitlines():
        sys.exit("Unexpected NDK")
    if output("protoc", "--version") != "libprotoc 3.20.3":
        sys.exit("Unexpected host protobuf generator")
    lock = json.loads((NATIVE / "chiaki-build.json").read_text())
    for name, key in [("chiaki-audio-unlock.patch", "patchSha256"), ("chiaki-silent-audio.patch", "playbackPatchSha256")]:
        patch = NATIVE / name
        if sha(patch) != lock[key]:
            sys.exit("Audio patch hash mismatch")
        run("git", "-C", source, "apply", "--unidiff-zero", patch)
    run(sys.executable, NATIVE / "test/audio_shutdown.py", source)
    crypto = source / "cmake/OpenSSLExternalProject.cmake"
    crypto.write_text(patch_crypto(crypto.read_text()))
    oboe = source / "android/app/src/main/cpp/oboe"
    patch_oboe_asserts(oboe)
    tools = ndk / "toolchains/llvm/prebuilt/linux-x86_64/bin"
    readelf = tools / "llvm-readelf"
    build.mkdir(parents=True)
    manifest = {"candidate_only": True, "source": REV, "submodules": SUBMODULES, "ndk": NDK,
                "openssl": OPENSSL, "openssl_archive_sha256": OPENSSL_SHA,
                "protoc_sha256": sha(Path(shutil.which("protoc"))),
                "shim_source_sha256": sha(NATIVE / "pcobraz.c"), "libraries": {}}
    for abi, triple in ABIS.items():
        target = build / "jniLibs" / abi
        target.mkdir(parents=True)
        old = BASE / "app/src/main/jniLibs" / abi
        shim = target / "libpcobraz1.so"
        run(tools / (triple + "26-clang"), "-shared", "-fPIC", "-O2",
            "-Wl,-soname,libpcobraz1.so", "-Wl,--no-undefined", "-Wl,-z,max-page-size=16384",
            NATIVE / "pcobraz.c", "-ldl", "-llog", "-o", shim)
        run(tools / "llvm-strip", "--strip-unneeded", shim)
        manifest["libraries"][abi] = {shim.name: verify_library(readelf, shim, old / shim.name,
            r"(?:Java_\w+|JNI_OnLoad|AMedia\w+|AMEDIAFORMAT_KEY_\w+)")}
        directory = build / ("cmake-" + abi)
        run("cmake", "-S", source, "-B", directory, "-G", "Ninja",
            "-DCMAKE_TOOLCHAIN_FILE=" + str(ndk / "build/cmake/android.toolchain.cmake"),
            "-DCMAKE_AR=" + str(tools / "llvm-ar"), "-DCMAKE_RANLIB=" + str(tools / "llvm-ranlib"),
            "-DPYTHON_EXECUTABLE=" + sys.executable, "-DANDROID_ABI=" + abi,
            "-DANDROID_PLATFORM=android-26", "-DANDROID_STL=c++_static", "-DCMAKE_BUILD_TYPE=Release",
            "-DCMAKE_SHARED_LINKER_FLAGS=-Wl,-z,max-page-size=16384",
            "-DCHIAKI_ENABLE_TESTS=OFF", "-DCHIAKI_ENABLE_CLI=OFF", "-DCHIAKI_ENABLE_GUI=OFF",
            "-DCHIAKI_ENABLE_SETSU=OFF", "-DCHIAKI_ENABLE_ANDROID=ON", "-DCHIAKI_LIB_ENABLE_OPUS=OFF",
            "-DCHIAKI_LIB_OPENSSL_EXTERNAL_PROJECT=ON", "-DCHIAKI_ENABLE_FFMPEG_DECODER=OFF",
            "-DCHIAKI_ENABLE_PI_DECODER=OFF", "-DCHIAKI_USE_SYSTEM_JERASURE=OFF", "-DCHIAKI_USE_SYSTEM_NANOPB=OFF")
        run("cmake", "--build", directory, "--target", "chiaki-jni", "-j", "4")
        library = target / "libchiaki-jni.so"
        shutil.copyfile(directory / "android/app/libchiaki-jni.so", library)
        run(tools / "llvm-strip", "--strip-unneeded", library)
        data = library.read_bytes()
        if data.count(b"libmediandk.so") != 1:
            sys.exit("Unexpected MediaCodec dependency")
        phone = target / "libchiaki-pc.so"
        phone.write_bytes(data.replace(b"libmediandk.so", b"libpcobraz1.so"))
        for path in (library, phone):
            manifest["libraries"][abi][path.name] = verify_library(readelf, path, old / path.name, r"Java_\w+")
        (build / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
    (build / "source-changes.patch").write_text(output("git", "-C", source, "diff", "HEAD") + "\n")
    (build / "oboe-changes.patch").write_text(output("git", "-C", oboe, "diff", "HEAD") + "\n")
    print("Candidate built; no installation or release authorized.")

if __name__ == "__main__":
    main()
