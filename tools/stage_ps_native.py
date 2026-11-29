#!/usr/bin/env python3
"""Adopt verified source-built Chiaki in a staged app, preserving vendor baselines."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

from android_sdk_policy import elf_load_segments
from build_ps_native_candidate import ABIS, REV, NDK, OPENSSL, OPENSSL_SHA, SUBMODULES

NAMES = ("libchiaki-jni.so", "libchiaki-pc.so")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def check_manifest(manifest, baseline):
    pins = {"candidate_only": True, "source": REV, "ndk": NDK,
            "openssl": OPENSSL, "openssl_archive_sha256": OPENSSL_SHA,
            "submodules": SUBMODULES}
    if any(manifest.get(key) != value for key, value in pins.items()):
        raise ValueError("Unexpected Chiaki source or toolchain")
    if baseline["upstream"] != REV or set(manifest["libraries"]) != set(ABIS):
        raise ValueError("Unexpected Chiaki baseline or ABIs")
    for abi in ABIS:
        for name in NAMES:
            record = manifest["libraries"][abi][name]
            if record["baseline_sha256"] != baseline["libraries"][abi][name]:
                raise ValueError("Chiaki baseline changed: " + abi + "/" + name)
            if not record["exports"] or not record["dependencies"]:
                raise ValueError("Missing JNI ABI verification evidence")


def check_binary(path, record):
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != record["sha256"]:
        raise ValueError("Chiaki binary hash mismatch: " + str(path))
    segments = elf_load_segments(data)
    if segments != record["segments"] or not all(s["aligned_16kb"] for s in segments):
        raise ValueError("Chiaki ELF alignment mismatch: " + str(path))


def stage(project, candidate):
    native = project / "native"
    evidence = native / "chiaki-rebuild.json"
    if evidence.exists():
        raise ValueError("Chiaki already staged")
    baseline = json.loads((native / "chiaki-build.json").read_text())
    manifest = json.loads((candidate / "manifest.json").read_text())
    check_manifest(manifest, baseline)
    target = project / "app/src/main/jniLibs"
    # Validate every input before changing the staging tree.
    replacements = []
    for abi in ABIS:
        for name in NAMES:
            old = target / abi / name
            new = candidate / "jniLibs" / abi / name
            record = manifest["libraries"][abi][name]
            if digest(old) != record["baseline_sha256"]:
                raise ValueError("Staged legacy library differs from baseline: " + str(old))
            check_binary(new, record)
            replacements.append((new, old))
    for new, old in replacements:
        shutil.copyfile(new, old)
    # Keep the original, already-compatible pcobraz shim and its provenance.
    evidence.write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("project", type=Path)
    parser.add_argument("candidate", type=Path)
    args = parser.parse_args()
    stage(args.project, args.candidate)
