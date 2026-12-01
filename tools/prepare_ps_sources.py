"""Materialize one pinned PS core and its build-time gitlinks from GameLingo."""
import argparse
from pathlib import Path
import subprocess


PACKS = Path(__file__).resolve().parents[1] / "vendor/ps-sources"
SHARED = ("third-party/gf-complete", "third-party/jerasure", "third-party/nanopb")
MODULES = {
    "482611539977496cad047560c9bc1ebc5809a566": (*SHARED, "third-party/curl"),
    "f814cf69d636f149ad5a3cfffd19cb22da90beda": (*SHARED, "android/app/src/main/cpp/oboe"),
}


def git(root, *args, **kwargs):
    return subprocess.run(["git", "-C", root, *args], check=True, **kwargs)


def checkout(root, revision):
    with (PACKS / (revision + ".pack")).open("rb") as pack:
        root.mkdir(parents=True, exist_ok=True)
        if any(root.iterdir()):
            raise ValueError(f"Expected an empty checkout directory: {root}")
        git(root, "init", "--quiet")
        # Each pack holds a complete tree and its original commit, without history.
        (root / ".git/shallow").write_text(revision + "\n", encoding="ascii")
        git(root, "index-pack", "--stdin", stdin=pack)
        git(root, "checkout", "--quiet", "--detach", revision)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("revision", choices=MODULES)
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    root = args.destination.resolve()
    checkout(root, args.revision)
    for path in MODULES[args.revision]:
        entry = git(root, "ls-tree", "HEAD", "--", path, capture_output=True, text=True).stdout
        mode, kind, revision, name = entry.split()
        if (mode, kind, name) != ("160000", "commit", path):
            raise ValueError(f"Expected a pinned submodule at {path}")
        checkout(root / path, revision)
        git(root, "config", f"submodule.{path}.active", "true")
        git(root, "submodule", "absorbgitdirs", "--", path)


if __name__ == "__main__":
    main()
