"""Cook a tracked rigid GLB sidecar to an atomic, versioned CPU asset bundle."""
import argparse
from contextlib import contextmanager
import hashlib
import json
import os
from pathlib import Path
import stat
import subprocess
import sys
import tempfile
import zipfile

from importer import convert
from rigid_profile import name, parse_json, require, stable_ids

ROOT = Path(__file__).resolve().parents[2]
SOURCE_LIMIT = 4 * 1024 * 1024
SIDECAR_LIMIT = 16 * 1024
WORKER_SECONDS = 10


def snapshot(path, limit):
    require(path.is_file(), path.name, "expected regular file")
    with path.open("rb") as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_size <= limit, path.name, "input exceeds file limit")
        data = stream.read(limit + 1)
        require(len(data) <= limit, path.name, "input grew beyond limit")
        return data


def source_path(sidecar, filename):
    filename = name(filename, "sidecar.source")
    require(filename.lower().endswith(".glb") and not any(c in filename for c in '/\\:<>"|?*'),
            "sidecar.source", "expected a local GLB filename")
    return sidecar.with_name(filename)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def encode(obj):
    return (json.dumps(obj, sort_keys=True, separators=(",", ":"), allow_nan=False) + "\n").encode()


def worker(sidecar, candidate):
    side_data = snapshot(sidecar, SIDECAR_LIMIT)
    side = parse_json(side_data, "sidecar")
    stable_ids(side)
    raw = snapshot(source_path(sidecar, side["source"]), SOURCE_LIMIT)
    files, scene, skipped = convert(raw, side)
    files["scene.json"] = encode(scene)
    manifest = dict(schema=1, importer=side["importer"], assetId=side["assetId"], rights=side["rights"],
                    sourceSha256=digest(raw), sidecarSha256=digest(side_data), skippedOptionalExtensions=skipped,
                    files={k: dict(bytes=len(v), sha256=digest(v)) for k, v in files.items()})
    files["manifest.json"] = encode(manifest)
    with zipfile.ZipFile(candidate, "x", allowZip64=False) as bundle:
        for key in sorted(files):
            member = zipfile.ZipInfo(key)  # fixed epoch, stored bytes, no host paths
            member.create_system = 3
            member.external_attr = 0o100644 << 16
            bundle.writestr(member, files[key])
    return dict(assetId=side["assetId"], source=side["source"], sourceSha256=digest(raw),
                sidecarSha256=digest(side_data), skippedOptionalExtensions=skipped)


@contextmanager
def publication_lock(cache):
    # The OS releases this lock even when a publisher dies. Only publication is serialized.
    with (cache / ".publish.lock").open("a+b") as lock:
        if os.name == "nt":
            import msvcrt
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        else:
            import fcntl
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield


def cook(sidecar, cache):
    cache.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=cache, prefix=".stage-") as stage:
        candidate = Path(stage) / "candidate.zip"
        run = subprocess.run([sys.executable, __file__, str(sidecar), "--worker", str(candidate)],
                             capture_output=True, text=True, timeout=WORKER_SECONDS)
        require(run.returncode == 0, "worker", run.stderr.strip() or f"exit {run.returncode}")
        receipt = json.loads(run.stdout)
        output = cache / (receipt["assetId"] + ".rigid")
        with publication_lock(cache):
            require(digest(snapshot(sidecar, SIDECAR_LIMIT)) == receipt["sidecarSha256"], "sidecar", "changed during cook")
            source = source_path(sidecar, receipt["source"])
            require(digest(snapshot(source, SOURCE_LIMIT)) == receipt["sourceSha256"], source.name, "changed during cook")
            os.replace(candidate, output)
    return dict(output=str(output), **receipt)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sidecar", type=Path)
    parser.add_argument("--cache", type=Path, default=ROOT / "artifacts" / "rigid")
    parser.add_argument("--worker", type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    try:
        result = worker(args.sidecar, args.worker) if args.worker else cook(args.sidecar, args.cache)
        print(json.dumps(result, sort_keys=True))
    except (OSError, ValueError, RecursionError, subprocess.TimeoutExpired) as error:
        sys.exit(str(error))


if __name__ == "__main__":
    main()
