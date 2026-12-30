"""Collect one native A03 evidence set. Run from the engine Git root after a Release build and cook."""
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import uuid


PLAYER = Path("src/Alpine.Desktop/bin/Release/net10.0/Alpine.Desktop.dll")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def collect(root, target, name, task, event, args, image_count, negative=False):
    folder = root / name
    folder.mkdir()
    env = os.environ.copy()
    for key in ("SDL_GPU_DRIVER", "SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER"):
        env.pop(key, None)
    command = ["dotnet", str(PLAYER), *args]
    with (folder / "native.log").open("w") as log:
        process = subprocess.run(command, env=env, stdout=log, stderr=subprocess.STDOUT, timeout=60, check=False)
    report = None
    for line in (folder / "native.log").read_text().splitlines():
        if line.startswith("{"):
            row = json.loads(line)
            if row.get("event") == event:
                report = row.get("report")
    if report is None:
        raise ValueError(f"{name}: no native fixture report")
    source = Path("artifacts", task, uuid.UUID(report["operationId"]).hex)
    shutil.copy2(source / "summary.json", folder)
    if json.loads((folder / "summary.json").read_text()) != report:
        raise ValueError(f"{name}: disk and process reports differ")
    captures = report["captures"]
    images = [p["image"] for c in captures for p in c.get("passes", [c])]
    if len(set(images)) != image_count or len(images) != image_count:
        raise ValueError(f"{name}: expected {image_count} distinct captures")
    hashes = {}
    for image in source.glob("*.png"):
        shutil.copy2(image, folder)
        hashes[image.name] = digest(image)
    if any(image not in hashes for image in images):
        raise ValueError(f"{name}: missing lossless capture")
    driver = {"osx-arm64": "metal", "win-x64": "direct3d12"}[target]
    if (report["target"] != target or report["device"]["driver"] != driver or report["outstandingOwnedResources"]
            or process.returncode != int(negative) or report["passed"] == negative):
        raise ValueError(f"{name}: unexpected native outcome: {report['failure']}")
    if negative:
        for capture in captures:
            expected_anchors = {(instance, name) for instance in ("chair", "mirror") for name in ("Body", "Grip")}
            if {(a["instance"], a["name"]) for a in capture["anchors"]} != expected_anchors:
                raise ValueError("Wrong-anchor control is missing an expected witness")
            for anchor in capture["anchors"]:
                if anchor["passed"] != (anchor["name"] == "Body"):
                    raise ValueError("Wrong-anchor control must fail Grip and pass Body")
            if any(s["maxError"] > s["tolerance"] for s in capture["swatches"]):
                raise ValueError("Wrong-anchor control disturbed unrelated swatches")
    return dict(command=args, exitCode=process.returncode, operationId=report["operationId"],
                report=f"{name}/summary.json", summarySha256=digest(folder / "summary.json"), pngSha256=hashes)


def main():
    target = {("Darwin", "arm64"): "osx-arm64", ("Windows", "amd64"): "win-x64"}.get(
        (platform.system(), platform.machine().lower()))
    if target is None:
        raise SystemExit("A03 requires a native Apple Silicon or Windows x64 desktop.")
    root = Path("artifacts", "e2-09", "a03", target, uuid.uuid4().hex)
    root.mkdir(parents=True)
    print(root, flush=True)
    # Store the reference contract before launching any fixture.
    shutil.copy2("docs/e2/chair-a03.md", root / "reference.md")
    shutil.copy2("docs/e2/cube-projection.md", root / "cube-reference.md")
    shutil.copy2("docs/e2/material-readback.md", root / "material-reference.md")
    files = [Path("src/Alpine.Desktop", f) for f in ("CubeFixture.cs", "MaterialFixture.cs", "ChairPose.cs")]
    files += list(Path("content/fixtures/chair").glob("chair.*"))
    runs = {}
    failures = []
    for name, task, event, args, count, negative in [
        ("cube", "e2-06", "cubeSummary", ["--cube-probe"], 8, False),
        ("sphere", "e2-07", "materialSummary", ["--material-probe"], 3, False),
        ("chair", "e2-09", "chairSummary", ["--chair-probe"], 6, False),
        ("wrong-anchor", "e2-09", "chairSummary", ["--chair-probe", "--exercise", "wrong-anchor"], 6, True),
    ]:
        try:
            runs[name] = collect(root, target, name, task, event, args, count, negative)
        except (ValueError, KeyError, OSError, subprocess.TimeoutExpired) as error:
            failures.append(f"{name}: {error}")
            print(failures[-1], file=sys.stderr)
    report = dict(target=target, playerSha256=digest(PLAYER), passed=not failures, failures=failures, runs=runs,
                  fixtureSources={p.as_posix(): digest(p) for p in files})
    (root / "a03.json").write_text(json.dumps(report, indent=2) + "\n")
    return int(bool(failures))


if __name__ == "__main__":
    sys.exit(main())
