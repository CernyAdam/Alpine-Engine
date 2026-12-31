"""Verify E3-11 across the managed Headless and native Desktop entry points."""
import hashlib
import json
import os
from pathlib import Path
import platform
import subprocess
import sys
import uuid


ROOT = Path("artifacts/e3-11")
HEADLESS = Path("src/Alpine.Headless/bin/Release/net10.0/Alpine.Headless.dll")
DESKTOP = Path("src/Alpine.Desktop/bin/Release/net10.0/Alpine.Desktop.dll")
MARKERS = {
    "departure": 1, "approach-blend": 4, "midpoint": 5, "stop-start": 6, "stop-hold": 9,
    "resumed": 10, "save-mid-ride": 11, "after-reload": 12, "next-dispatch": 13,
    "loop-midpoint": 17, "third-dispatch": 22, "before-wrap": 28, "wraparound": 29,
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run(command, log, error_log, env):
    with log.open("w", encoding="utf-8") as output, error_log.open("w", encoding="utf-8") as error:
        return subprocess.run(command, env=env, stdout=output, stderr=error, timeout=60, check=False).returncode


def compare(baseline, candidate, name):
    require(candidate["fixtureVersion"] == baseline["fixtureVersion"] == 1 and
            candidate["seed"] == baseline["seed"] == 41011, f"{name}: fixture version or seed differs")
    require(len(candidate["markers"]) == len(MARKERS), f"{name}: incomplete marker sequence")
    for marker, expected, actual in zip(MARKERS, baseline["markers"], candidate["markers"], strict=True):
        require(expected["marker"] == actual["marker"] == marker and
                expected["committed"]["tick"] == actual["committed"]["tick"] == MARKERS[marker],
                f"{name}: wrong tick or marker at {marker}")
        for key in ("assignments", "dispatches", "ledger", "appliedCommands"):
            require(actual["committed"][key] == expected["committed"][key],
                    f"{name}: first discrete divergence at {marker} tick {MARKERS[marker]}, {key}")

    require(baseline["framePartitionsMilliseconds"] != candidate["framePartitionsMilliseconds"] and
            baseline["largestTickAdvance"] == 1 < candidate["largestTickAdvance"],
            f"{name}: frame partitions did not exercise different tick batch sizes")
    require(candidate["initialLayout"] == {"chunkBudget": 16384, "slots": [0, 1, 2], "workers": 1} and
            candidate["reloadedLayout"] == {"chunkBudget": 65536, "slots": [2, 1, 0], "workers": 2},
            f"{name}: replay did not use the required layouts")
    require(candidate["pausedTick"] == 6 and candidate["pausedWallMilliseconds"] == 750 and
            candidate["skippedViews"] == 3 and candidate["dispatchWithoutViewTick"] == 21 and
            candidate["heldViewSurvivedStall"] and candidate["heldViewSurvivedReload"] and
            candidate["reloadLeasesBefore"] == 1 and candidate["reloadLeasesAfter"] == 0 and
            candidate["heldViewSurvivedShutdown"] and
            candidate["shutdownLeasesBefore"] == candidate["shutdownLeasesAtClose"] == 1 and
            candidate["shutdownLeasesAfter"] == 0, f"{name}: missing pause, stall, dispatch or lease evidence")

    poses = [pose for marker in candidate["markers"] for pose in marker["poses"]]
    errors = {key: max(pose[key] or 0 for pose in poses)
              for key in ("positionErrorMeters", "bodyErrorMeters", "socketErrorMeters")}
    require(all(error <= .00001 for error in errors.values()), f"{name}: pose tolerance exceeded")
    return errors


def collect_native(report, target, driver):
    require(report["target"] == target and report["device"]["driver"] == driver and
            report["resizeEvents"] > 0 and report["resizedDrawable"]["hasArea"] and
            not report["outstandingOwnedResources"], "Desktop: wrong backend, missing resize or outstanding GPU owners")
    require(any(owner["kind"] == "readback" for owner in report["gpuOwnersAtClose"]) and
            all(resource["outstanding"] == 0 and resource["created"] == resource["retired"]
                for resource in report["resources"]), "Desktop: missing or unbalanced graphics ownership")

    folder = ROOT / "carriers" / uuid.UUID(report["evidenceId"]).hex
    summary = folder / "summary.json"
    require(json.loads(summary.read_text(encoding="utf-8")) == report, "Desktop: saved and emitted reports differ")
    captures = report["captures"]
    require([(frame["marker"], frame["tick"]) for frame in captures] == list(MARKERS.items()),
            "Desktop: incomplete or out-of-order captures")
    hashes = {frame["marker"]: frame["rgbaSha256"] for frame in captures}
    require(hashes["midpoint"] == hashes["stop-start"] == hashes["stop-hold"] and
            hashes["midpoint"] != hashes["resumed"], "Desktop: stopped and resumed pixels did not match their controls")
    require(report["simulation"]["forcedStallMilliseconds"] >= 100, "Desktop: missing forced wall stall")
    return {
        "summary": summary.as_posix(),
        "summarySha256": digest(summary),
        "checkpointSha256": digest(folder / "mid-ride.alpine"),
        "pngSha256": {frame["image"]: digest(folder / frame["image"]) for frame in captures},
        "maxSocketImageErrorPixels": max(socket["errorPixels"] for frame in captures for socket in frame["sockets"]),
        "maxFabricErrorCodes": max(fabric["maxError"] for frame in captures for fabric in frame["fabric"]),
    }


def main():
    targets = {("Darwin", "arm64"): ("osx-arm64", "metal"), ("Windows", "amd64"): ("win-x64", "direct3d12")}
    native = targets.get((platform.system(), platform.machine().lower()))
    if native is None:
        raise SystemExit("Native comparison requires Apple Silicon macOS or Windows x64. Run --carriers for CPU evidence.")
    target, driver = native
    output = ROOT / "verification" / target / uuid.uuid4().hex
    output.mkdir(parents=True)
    print(output, flush=True)

    cpu = os.environ.copy()
    for key in ("DISPLAY", "WAYLAND_DISPLAY"):
        cpu.pop(key, None)
    for key in ("SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER", "SDL_AUDIO_DRIVER", "SDL_AUDIODRIVER"):
        cpu[key] = "alpine-unavailable"

    baseline = output / "headless.json"
    resumed = output / "headless-reloaded.json"
    checkpoint = output / "headless.alpine"
    headless = ["dotnet", str(HEADLESS), "--carriers"]
    require(run(headless, baseline, output / "headless.log", cpu) == 0, "Headless fixture failed")
    require(run([*headless, "--checkpoint", str(checkpoint)], resumed, output / "headless-reloaded.log", cpu) == 0,
            "Headless save/reload fixture failed")
    reference = json.loads(baseline.read_text(encoding="utf-8"))
    reloaded_errors = compare(reference, json.loads(resumed.read_text(encoding="utf-8")), "Headless reloaded")

    desktop = os.environ.copy()
    for key in ("SDL_GPU_DRIVER", "SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER"):
        desktop.pop(key, None)
    desktop_log = output / "desktop.log"
    code = run(["dotnet", str(DESKTOP), "--carriers-probe"], output / "desktop.stdout", desktop_log, desktop)
    events = (json.loads(line) for line in desktop_log.read_text(encoding="utf-8").splitlines() if line.startswith("{"))
    report = next((event["report"] for event in events if event.get("event") == "carrierSummary"), None)
    require(report is not None, f"Desktop exited {code} without a carrier report")
    require(code == 0 and report["passed"], f"Desktop exited {code}: {report['failure']}")

    native_errors = compare(reference, report["simulation"], "Desktop")
    receipt = collect_native(report, target, driver)
    receipt.update(verifiedMarkers=MARKERS, target=target, actualDriver=report["device"]["driver"],
                   headlessSha256=digest(baseline), headlessReloadedSha256=digest(resumed),
                   headlessCheckpointSha256=digest(checkpoint), headlessReloadedMaxErrors=reloaded_errors,
                   desktopMaxErrors=native_errors)
    (output / "comparison.json").write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(error, file=sys.stderr)
        sys.exit(1)
