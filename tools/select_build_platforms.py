#!/usr/bin/env python3
"""Select only impacted platform builds; unknown/shared paths fail safe to all."""
import json
import os
import subprocess
from pathlib import Path

ALL = {"ios", "android", "tv", "windows"}

def classify(paths, source_map):
    selected = set()
    mapped = {}
    for group, directories in source_map.items():
        for files in directories.values():
            if not isinstance(files, dict):
                continue
            for path in files.values():
                if isinstance(path, str):
                    mapped.setdefault(path, set()).update(
                        {"android", "tv"} if group == "common" else
                        {"android"} if group == "mobile" else {"tv"})
    for path in paths:
        if path.startswith("windows/"):
            selected.add("windows")
        elif path.startswith("ios/") or (path.startswith("tests/") and path.endswith(".swift")):
            selected.add("ios")
        elif path.startswith(("android/mobile/", "tools/android-resources/mobile/")):
            selected.add("android")
        elif path.startswith(("android/tv/", "tools/android-resources/tv/")):
            selected.add("tv")
        elif path.startswith("android/common/"):
            selected.update(("android", "tv"))
        elif path in mapped:
            selected.update(mapped[path])
        else:
            # Shared catalogs, code generators, CI, unknown files, and new dependencies.
            selected.update(ALL)
    return selected

def choose(event_name, event, source_map, get_paths):
    if event_name == "workflow_dispatch":
        inputs = event.get("inputs") or {}
        platform = inputs.get("platform", "all")
        if inputs.get("release_request") and platform != "all":
            raise ValueError("A release candidate requires all four platforms")
        return {platform} if platform in ALL else set(ALL)
    if event_name == "push":
        before, after = event.get("before"), event.get("after")
    elif event_name == "pull_request":
        pr = event.get("pull_request", {})
        before, after = pr.get("base", {}).get("sha"), pr.get("head", {}).get("sha")
    else:
        return set(ALL)
    if not before or not after or before == "0" * 40:
        return set(ALL)
    try:
        return classify(get_paths(before, after, event_name), source_map)
    except (OSError, subprocess.CalledProcessError, ValueError):
        return set(ALL)

def changed_paths(before, after, event_name):
    # No rename detection: both the old and new paths must be classified.
    comparison = before + "..." + after if event_name == "pull_request" else before + ".." + after
    raw = subprocess.check_output(["git", "diff", "--name-only", "--no-renames", "-z", comparison])
    return [os.fsdecode(p) for p in raw.split(b"\0") if p]

def main():
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text(encoding="utf-8"))
    source_map = json.loads(Path("android/source-files.json").read_text(encoding="utf-8"))
    selected = choose(os.environ["GITHUB_EVENT_NAME"], event, source_map, changed_paths)
    print("Selected platforms:", ", ".join(sorted(selected)) or "none")
    with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as out:
        for key in sorted(ALL):
            out.write(f"{key}={str(key in selected).lower()}\n")
        out.write(f"all={str(selected == ALL).lower()}\n")
        out.write(f"mobile={str(bool(selected & {'ios','android','tv'})).lower()}\n")

if __name__ == "__main__":
    main()
