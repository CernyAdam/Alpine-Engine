"""Collect and compare native E2-10 evidence from the engine Git root."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import subprocess
import sys
import uuid


PLAYER = Path("src/Alpine.Desktop/bin/Release/net10.0/Alpine.Desktop.dll")
ROOT = Path("artifacts/e2-10")
MARKERS = ("fixed-front", "fixed-reordered", "fixed-moving", "fixed-high", "fixed-depth-control",
           "orbit-east", "orbit-center", "orbit-west")
WORK = ("draws", "instancedDraws", "triangles", "pipelineBinds", "pipelineChanges", "uploadBytes")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_run(target, stress, log):
    command = ["dotnet", str(PLAYER), "--hillside-stress" if stress else "--hillside-probe"]
    event = "hillsideStressSummary" if stress else "hillsideSummary"
    env = os.environ.copy()
    for key in ("SDL_GPU_DRIVER", "SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER"):
        env.pop(key, None)
    with log.open("w") as stream:
        process = subprocess.run(command, env=env, stdout=stream, stderr=subprocess.STDOUT, timeout=60, check=False)
    rows = (json.loads(line) for line in log.read_text(encoding="utf-8").splitlines() if line.startswith("{"))
    report = next((row.get("report") for row in rows if row.get("event") == event), None)
    if report is None:
        raise ValueError(f"{log}: missing {event}")
    if process.returncode != 0 or not report["passed"]:
        raise ValueError(f"{log}: native run exited {process.returncode}: {report['failure']}")
    folder = ROOT / ("stress" if stress else "hillside") / target / uuid.UUID(report["operationId"]).hex
    summary = folder / "summary.json"
    if json.loads(summary.read_text(encoding="utf-8")) != report:
        raise ValueError(f"{summary}: disk and process reports differ")
    driver = {"osx-arm64": "metal", "win-x64": "direct3d12"}[target]
    if report["target"] != target or report["device"]["driver"] != driver or report["outstandingOwnedResources"]:
        raise ValueError(f"{log}: wrong backend or outstanding resource")
    for resource in report["resources"]:
        if resource["outstanding"] or resource["created"] != resource["retired"]:
            raise ValueError(f"{log}: unbalanced resource {resource['kind']}")
    peaks = {resource["kind"]: resource["peak"] for resource in report["resources"]}
    if not all(1 <= peaks[name] <= 3 for name in ("fence", "readback", "downloadBuffer", "instanceBuffer")):
        raise ValueError(f"{log}: fenced frame resource peak exceeded the three-context ring")
    captures = report["captures"]
    markers = ("stress-grid",) if stress else MARKERS
    if tuple(capture["marker"] for capture in captures) != markers:
        raise ValueError(f"{log}: wrong capture sequence")

    signatures = []
    timings = []
    for capture in captures:
        marker = capture["marker"]
        counts = {key: capture["actual"][key] for key in WORK}
        if (not capture["passed"] or not capture["samples"] or
                (capture["candidates"], capture["visible"]) != ((10_000, 10_000) if stress else (10, 9)) or
                any(counts[key] != capture["expected"][key] for key in WORK) or
                any(sample["maxError"] > sample["tolerance"] for sample in capture["samples"])):
            raise ValueError(f"{log}: invalid workload or sample at {marker}")
        samples = {sample["name"]: sample for sample in capture["samples"]}
        if stress:
            witnesses = {f"instance-{i:05d}-cap" for i in (0, 1, 255, 256, 257, 511, 512, 8191, 8192, 9984, 9999)}
            if (witnesses != samples.keys() or counts["draws"] != 80 or counts["triangles"] != 120_000
                    or counts["uploadBytes"] != 320_032):
                raise ValueError(f"{log}: missing stress index witnesses or unexpected draw count")
        else:
            depth_sample = "cyan-witness-in-front" if capture["depthControl"] else "foreground-occludes-cyan"
            if (len(samples) != 16 or depth_sample not in samples or counts["draws"] != 11 or
                    counts["triangles"] != 3_312 or counts["uploadBytes"] != 320):
                raise ValueError(f"{log}: missing regions, depth witness or expected workload at {marker}")
        image = folder / capture["image"]
        signatures.append(dict(marker=marker, tick=capture["tick"], camera=capture["camera"],
                               candidates=capture["candidates"], visible=capture["visible"], work=counts,
                               batches=capture["batches"], samples=capture["samples"],
                               rgbaSha256=capture["rgbaSha256"], pngSha256=digest(image)))
        timings.append(dict(marker=marker, recordCpuMilliseconds=capture["actual"]["recordCpuMilliseconds"],
                            fenceWaitCpuMilliseconds=capture["fenceWaitCpuMilliseconds"],
                            recordToReadbackCpuMilliseconds=capture["recordToReadbackCpuMilliseconds"]))

    if not stress and signatures[0]["pngSha256"] != signatures[1]["pngSha256"]:
        raise ValueError(f"{log}: fixed-front and fixed-reordered pixels differ")
    if not stress:
        by_marker = {capture["marker"]: {sample["name"]: sample for sample in capture["samples"]} for capture in captures}
        front = by_marker["fixed-front"]["foreground-occludes-cyan"]
        control = by_marker["fixed-depth-control"]["cyan-witness-in-front"]
        if (front["x"], front["y"]) != (control["x"], control["y"]) or front["actual"] == control["actual"]:
            raise ValueError(f"{log}: the foreground control did not change the same ray's observed color")
        for i in range(9):
            name = f"instance-{i:02d}-cap"
            first, moved = by_marker["fixed-front"][name], by_marker["fixed-moving"][name]
            if (first["x"], first["y"]) == (moved["x"], moved["y"]):
                raise ValueError(f"{log}: {name} did not move in the fixed camera")
    return dict(command=command, exitCode=process.returncode, summary=summary.as_posix(), summarySha256=digest(summary),
                driver=driver, shaderKey=report["shaderKey"], bundleSha256=report["bundleSha256"], seed=report["seed"],
                startupBytes=report["meshUploadBytes"] + report["textureUploadBytes"],
                captures=signatures, resourcePeaks=peaks, timings=timings,
                totalWaitCpuMilliseconds=report["waitCpuMilliseconds"], gpuTimingStatus=report["gpuTimingStatus"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stress", action="store_true", help="collect the separate 10,000-transform grid")
    args = parser.parse_args()
    target = {("Darwin", "arm64"): "osx-arm64", ("Windows", "amd64"): "win-x64"}.get(
        (platform.system(), platform.machine().lower()))
    if target is None:
        parser.error("use native Apple Silicon macOS or Windows x64")
    root = ROOT / "verification" / ("stress" if args.stress else "small") / target / uuid.uuid4().hex
    root.mkdir(parents=True)
    print(root, flush=True)
    runs = []
    failure = None
    try:
        for i in range(1, 2 if args.stress else 3):
            runs.append(read_run(target, args.stress, root / f"native-{i}.log"))
        if len(runs) == 2:
            fields = ("shaderKey", "bundleSha256", "seed", "startupBytes", "captures")
            if any(runs[0][field] != runs[1][field] for field in fields):
                raise ValueError("the two runs differ in fixture inputs, workload, samples or lossless captures")
    except (ValueError, KeyError, OSError, subprocess.TimeoutExpired) as error:
        failure = str(error)
        print(failure, file=sys.stderr)
    report = dict(target=target, playerSha256=digest(PLAYER), passed=failure is None, failure=failure, runs=runs)
    (root / "verification.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return int(failure is not None)


if __name__ == "__main__":
    sys.exit(main())
