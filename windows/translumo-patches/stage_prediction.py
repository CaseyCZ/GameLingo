"""Extract only the original local prediction files from the verified upstream archive."""
import sys
from pathlib import Path, PurePosixPath
import zipfile
import shutil
archive, destination = Path(sys.argv[1]), Path(sys.argv[2])
destination.mkdir(parents=True, exist_ok=True)
total = 0
seen = set()
with zipfile.ZipFile(archive) as z:
    for info in z.infolist():
        if info.is_dir():
            continue
        parts = PurePosixPath(info.filename.replace("\\", "/")).parts
        low = tuple(p.casefold() for p in parts)
        try:
            i = low.index("prediction")
        except ValueError:
            continue
        if i == 0 or low[i-1] != "models":
            continue
        suffix = parts[i+1:]
        if not suffix or any(p in (".", "..", "") or ":" in p for p in suffix):
            raise ValueError("Unsafe model path")
        key = "/".join(p.casefold() for p in suffix)
        if key in seen:
            raise ValueError("Duplicate model path")
        seen.add(key)
        total += info.file_size
        if total > 200 * 1024 * 1024:
            raise ValueError("Prediction payload exceeds limit")
        target = destination.joinpath(*suffix)
        target.parent.mkdir(parents=True, exist_ok=True)
        with z.open(info) as source, target.open("xb") as out:
            shutil.copyfileobj(source, out)
for name in ("eng", "rus", "chi", "jap", "kor"):
    if not (destination / name).exists():
        raise ValueError("Missing original prediction model: " + name)
print("Original local models extracted:", total, "bytes")
