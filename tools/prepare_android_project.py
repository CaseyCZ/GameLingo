"""Stage the checked-in GameLingo Android project for one platform."""
import argparse
import json
import os
from pathlib import Path
import shutil
import tempfile

from sync_version import load_release
from release_notes import stage as stage_release_notes

ROOT = Path(__file__).resolve().parents[1]
ANDROID = ROOT / "android"


def write_version(module):
    release = load_release()
    run = int(os.environ.get("GITHUB_RUN_NUMBER", "0"))
    attempt = int(os.environ.get("GITHUB_RUN_ATTEMPT", "1"))
    if not (0 <= run < 10000 and 1 <= attempt < 100):
        raise ValueError("Build counter outside reserved range")
    code = release["build"] * 1000000 + run * 100 + attempt
    revision = os.environ.get("GITHUB_SHA", "local")[:8]
    template = module.with_suffix(".kts.in")
    content = template.read_text(encoding="utf-8")
    for key, value in (("@VERSION_CODE@", str(code)),
                       ("@VERSION_NAME@", f'{release["version"]}-dev.{code}-{revision}')):
        if content.count(key) != 1:
            raise ValueError(f"Expected one {key} in {template}")
        content = content.replace(key, value)
    module.write_text(content, encoding="utf-8")
    template.unlink()


def prepare(variant, destination):
    destination = destination.resolve()
    if destination.exists():
        raise FileExistsError(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    sources = json.loads((ANDROID / "source-files.json").read_text(encoding="utf-8"))
    with tempfile.TemporaryDirectory(dir=destination.parent) as temp:
        project = Path(temp) / "project"
        for group in ("common", variant):
            shutil.copytree(ANDROID / group, project, dirs_exist_ok=True)
            for directory, files in sources[group].items():
                target = project / directory
                target.mkdir(parents=True, exist_ok=True)
                for name, source in files.items():
                    if (target / name).exists():
                        raise ValueError(f"Duplicate {variant} source: {directory}/{name}")
                    shutil.copyfile(ROOT / source, target / name)
        stage_release_notes(project / "app/src/main/assets")
        write_version(project / "app/build.gradle.kts")
        project.rename(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("variant", choices=("mobile", "tv"))
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    prepare(args.variant, args.destination)
