"""Record restored package metadata and actual distributed file hashes.

Inventory is evidence for manual license/security review, not a license approval.
Only copy declared or recognizable license/notice text from restored packages.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import xml.etree.ElementTree as ET

MANIFEST = "WindowsProvenance.json"
PIN = "dc7fe322d68ec5d7d2664a0fa044770bdfe0141d"
MODEL_SHA = "cd2999b5db179d8ebc13069a1397d1b81e612ea327978a356def132dba324535"

def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()

def contained(root, relative):
    p = (root / relative).resolve()
    if not p.is_relative_to(root.resolve()):
        raise ValueError("Path escapes root: " + str(relative))
    return p

def inventory(assets_path, publish):
    publish = publish.resolve()
    assets = json.loads(assets_path.read_text(encoding="utf-8-sig"))
    records = []
    notices = publish / "licenses" / "nuget"
    for key, entry in sorted(assets["libraries"].items()):
        if entry.get("type") != "package":
            continue
        name, version = key.split("/", 1)
        if not re.fullmatch(r"[A-Za-z0-9_.-]+", name) or not re.fullmatch(r"[A-Za-z0-9_.+-]+", version):
            raise ValueError("Invalid package identity")
        package_path = entry["path"]
        candidates = [contained(Path(folder), package_path) for folder in assets["packageFolders"]]
        root = next((p for p in candidates if p.is_dir()), None)
        if root is None:
            raise ValueError("Restored package missing: " + key)
        specs = list(root.glob("*.nuspec"))
        if len(specs) != 1:
            raise ValueError("Missing/ambiguous nuspec: " + key)
        metadata = ET.parse(specs[0]).getroot().find("{*}metadata")
        if metadata is None:
            raise ValueError("Invalid nuspec: " + key)
        license_node = metadata.find("{*}license")
        kind = license_node.get("type", "") if license_node is not None else ""
        value = (license_node.text or "").strip() if license_node is not None else ""
        docs = set()
        if kind == "file" and value:
            declared = contained(root, value)
            if declared.is_file():
                docs.add(declared)
        for relative in entry.get("files", []):
            if re.fullmatch(r"(?:license|licence|copying|notice|third[ _.-]*party[ _.-]*notices)(?:[_.-].*)?", Path(relative).name, re.I):
                candidate = contained(root, relative)
                if candidate.is_file():
                    docs.add(candidate)
        copied = []
        for source in sorted(docs):
            # Do not ship arbitrary binary files or unbounded package material as notices.
            if source.stat().st_size > 2 * 1024 * 1024:
                continue
            data = source.read_bytes()
            if b"\x00" in data[:4096] and not data.startswith((b"\xff\xfe", b"\xfe\xff")):
                continue
            target = contained(notices / name / version, source.relative_to(root))
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
            copied.append(target.relative_to(publish).as_posix())
        records.append({
            "name": name, "version": version, "nugetContentHash": entry.get("sha512", ""),
            "licenseType": kind, "licenseValue": value,
            "licenseUrl": metadata.findtext("{*}licenseUrl", ""),
            "projectUrl": metadata.findtext("{*}projectUrl", ""),
            "notices": copied, "review": "required",
        })
    if not records:
        raise ValueError("Empty dependency inventory")
    if any(p["name"].casefold() == "extended.wpf.toolkit" for p in records):
        raise ValueError("Restricted Extended.Wpf.Toolkit remains in restored dependencies")
    return records

def file_records(root):
    return [{"path": p.relative_to(root).as_posix(), "size": p.stat().st_size, "sha256": digest(p)}
            for p in sorted(root.rglob("*")) if p.is_file() and p != root / MANIFEST]

def create(assets, publish, commit, run):
    if not re.fullmatch(r"[0-9a-f]{40}", commit) or run <= 0:
        raise ValueError("Invalid build identity")
    packages = inventory(assets, publish)
    models = publish / "models" / "Prediction"
    if not models.is_dir() or not any(p.is_file() for p in models.rglob("*")):
        raise ValueError("Prediction payload missing")
    report = {
        "schema": 1, "sourceCommit": commit, "runId": run, "upstreamCommit": PIN,
        "predictionArchiveSha256": MODEL_SHA,
        "distributionStatus": "UNREVIEWED_DEVELOPMENT_ONLY",
        "packages": packages, "files": file_records(publish),
        "releaseBlockers": [
            "Prediction model redistribution rights and training provenance unverified",
            "Review package license expressions, notices and native runtime assets",
            "Confirm remaining third-party license compatibility and notices",
            "Physical acceptance and publisher authenticity not established",
        ],
    }
    (publish / MANIFEST).write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")

def verify(root):
    report = json.loads((root / MANIFEST).read_text(encoding="utf-8"))
    if report.get("schema") != 1 or report.get("upstreamCommit") != PIN or report.get("distributionStatus") != "UNREVIEWED_DEVELOPMENT_ONLY":
        raise ValueError("Unexpected provenance schema/status")
    if report.get("files") != file_records(root):
        raise ValueError("Package provenance mismatch")
    if not report.get("packages"):
        raise ValueError("Missing dependency records")
    print("Verified provenance:", len(report["files"]), "files;", len(report["packages"]), "restored packages")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    sub = parser.add_subparsers(dest="command", required=True)
    build = sub.add_parser("create")
    build.add_argument("assets", type=Path)
    build.add_argument("publish", type=Path)
    build.add_argument("commit")
    build.add_argument("run", type=int)
    check = sub.add_parser("verify")
    check.add_argument("publish", type=Path)
    args = parser.parse_args()
    if args.command == "create":
        create(args.assets, args.publish, args.commit, args.run)
    else:
        verify(args.publish)
