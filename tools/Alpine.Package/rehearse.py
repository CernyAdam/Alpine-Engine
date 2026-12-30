"""Run an E2 package from an unrelated directory and retain native evidence."""
import argparse
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import tempfile
import time
import uuid

from build import ARTIFACTS, ROOT, app_paths, digest, file_record, json_bytes, read_json, require


DRIVERS = {"osx-arm64": "metal", "win-x64": "direct3d12"}
HILLSIDE_MARKERS = ("fixed-front", "fixed-reordered", "fixed-moving", "fixed-high", "fixed-depth-control",
                    "orbit-east", "orbit-center", "orbit-west")
CASES = (
    ("probe-cold", "gpuProbe", ("--gpu-probe",), 0),
    ("probe-warm", "gpuProbe", ("--gpu-probe",), 0),
    ("triangle", "triangleSummary", ("--triangle",), 0),
    ("a03-cube", "cubeSummary", ("--cube-probe",), 0),
    ("a03-sphere", "materialSummary", ("--material-probe",), 0),
    ("a03-chair", "chairSummary", ("--chair-probe",), 0),
    ("a03-wrong-anchor", "chairSummary", ("--chair-probe", "--exercise", "wrong-anchor"), 1),
    ("a04-reload", "triangleSummary", ("--triangle-reload",), 0),
    ("hillside", "hillsideSummary", ("--hillside-probe",), 0),
    ("hillside-repeat", "hillsideSummary", ("--hillside-probe",), 0),
    ("hillside-stress", "hillsideStressSummary", ("--hillside-stress",), 0),
    ("a05-close", "uploadRecoverySummary", ("--hillside-probe", "--exercise", "close-during-upload"), 0),
    ("a05-recover", "uploadRecoverySummary", ("--hillside-probe", "--exercise", "recover-during-upload"), 0),
    ("a05-fail-recreation", "uploadRecoverySummary", ("--hillside-probe", "--exercise", "fail-recreation"), 1),
)


def verify_files(root, files):
    paths = {path.relative_to(root).as_posix(): path for path in root.rglob("*") if path.is_file()}
    require(set(paths) == files.keys() | {"inventory.json"}, "package inventory file list differs")
    for name, item in files.items():
        require(file_record(paths[name]) == item, f"installed file differs: {name}")


def sandbox(work, hidden, headless):
    if sys.platform != "darwin":
        return []
    lines = ["(version 1)", "(allow default)", "(deny network*)"]
    lines += [f"(deny file-read* (subpath {json.dumps(str(path), ensure_ascii=False)}))" for path in hidden]
    lines += [f"(deny file-write* (subpath {json.dumps(str(work), ensure_ascii=False)}))"]
    if headless:
        lines += ["(deny mach-lookup)", "(deny iokit-open)"]
    return ["/usr/bin/sandbox-exec", "-p", "\n".join(lines)]


def launch(name, executable, arguments, root, work, env, hidden, runs, expected=0, headless=False):
    output = root / name
    output.mkdir()
    cwd = output / "Unrelated directory"
    scratch = output / "Writable captures"
    cwd.mkdir()
    scratch.mkdir()
    env = dict(env, ALPINE_EVIDENCE_ROOT=str(scratch))
    if headless:
        for mode in ("AUDIO", "VIDEO"):
            env[f"SDL_{mode}_DRIVER"] = env[f"SDL_{mode}DRIVER"] = "alpine-unavailable"
        if sys.platform == "darwin":
            env["DYLD_PRINT_INITIALIZERS"] = "1"
    command = [*sandbox(work, hidden, headless), str(executable), *map(str, arguments)]
    with (output / "stdout.log").open("wb") as out, (output / "stderr.log").open("wb") as err:
        started = time.monotonic()
        result = subprocess.run(command, cwd=cwd, env=env, stdout=out, stderr=err, timeout=90, check=False)
    runs[name] = {"command": command, "cwd": str(cwd), "evidenceRoot": str(scratch),
                  "exitCode": result.returncode, "wallMilliseconds": round((time.monotonic() - started) * 1000, 3)}
    require(result.returncode == expected,
            f"{name}: expected exit {expected}, observed {result.returncode} (see stderr.log)")
    lines = (output / "stderr.log").read_text(encoding="utf-8", errors="replace").splitlines()
    require(not any(cwd.iterdir()), f"{name}: process wrote in its current directory")
    return output, [json.loads(line) for line in lines if line.startswith("{")]


def event(rows, name):
    matches = [row for row in rows if row.get("event") == name]
    require(len(matches) == 1, f"expected one {name}, observed {len(matches)}")
    return matches[0]


def verify_case(name, event_name, output, rows, expected, target, run):
    row = event(rows, event_name)
    cycle = event(rows, "windowCycleEnded")
    require(cycle["opened"] == cycle["closed"] == 1 and not any(cycle["outstandingOwnedHandles"].values()),
            f"{name}: unbalanced window lifetime")
    if event_name == "gpuProbe":
        require(row["reason"] == "probeCompleted" and row["target"] == target
                and row["actualDriver"] == DRIVERS[target] and row["swapchainColorTargetSupported"]
                and not any(row["outstandingOwnedHandles"].values()), "GPU probe failed")
        run["device"] = {key: row[key] for key in ("adapter", "actualDriver", "swapchainFormat",
                                                   "nativeValidation", "sdlDebugMode", "supportedShaderFormats")}
        run["operationId"] = row["operationId"]
        return None
    report = row["report"]
    require(report["target"] == target and report["passed"] == (expected == 0)
            and not report["outstandingOwnedResources"], f"{name}: failed fixture or leaked resources")
    if event_name == "uploadRecoverySummary":
        drivers = [entry["device"]["driver"] for entry in report["devices"]]
        injection = report["injection"]
        require(injection["overlapObserved"] and injection["fenceAtInjection"] == "unsignaled"
                and not report["invalidSubmissions"], f"{name}: missing overlap or invalid submission")
        if name == "a05-close":
            require(report["fenceAtRetirement"] == "signaled" and report["recreationAttempts"] == 0,
                    "close did not retire the in-flight upload")
        elif name == "a05-recover":
            require(report["recreatedFrameMatched"] and report["recreationAttempts"] == 1
                    and report["rejectedStaleSubmissions"] == report["rejectedStaleCompletions"] == 1,
                    "recovery did not match the frame and reject stale work")
        else:
            require(report["restartRequired"] and report["recreationAttempts"] == 1,
                    "failed recreation did not report restart")
    elif event_name == "triangleSummary":
        drivers = [report["actualDriver"]]
        require((report["reload"] is not None) == (name == "a04-reload"), "unexpected reload evidence")
    else:
        drivers = [report["device"]["driver"]]
    require(drivers and all(driver == DRIVERS[target] for driver in drivers), f"{name}: wrong native backend")
    reports = list((output / "Writable captures").rglob("summary.json"))
    require(len(reports) == 1 and read_json(reports[0]) == report, f"{name}: disk and process evidence differ")
    run.update(operationId=report["operationId"], summary=reports[0].relative_to(output).as_posix(),
               captureSha256={p.name: digest(p) for p in reports[0].parent.glob("*.png")})
    expected_images = {"triangle": 1, "a03-cube": 8, "a03-sphere": 4, "a03-chair": 6, "a03-wrong-anchor": 6,
                       "a04-reload": 3, "hillside": 8, "hillside-repeat": 8, "hillside-stress": 1,
                       "a05-close": 1, "a05-recover": 2, "a05-fail-recreation": 1}
    require(len(run["captureSha256"]) == expected_images[name], f"{name}: missing or extra PNG captures")
    if name.startswith("a03-"):
        images = [image["image"] for capture in report["captures"] for image in capture.get("passes", [capture])]
        require(len(images) == len(set(images)) and set(images).issubset(run["captureSha256"])
                and len(images) == expected_images[name] - int(name == "a03-sphere"),
                f"{name}: incomplete capture references")
    if name == "a03-wrong-anchor":
        require(all(len(capture["anchors"]) == 4 and
                    all(anchor["passed"] == (anchor["name"] == "Body") for anchor in capture["anchors"])
                    for capture in report["captures"]), "wrong-anchor control did not isolate the Grip error")
    return report


def rehearse(args, root):
    inventory = read_json(args.package / "inventory.json")
    target = inventory["target"]
    system = (platform.system(), platform.machine().lower())
    require({("Darwin", "arm64"): "osx-arm64", ("Windows", "amd64"): "win-x64"}.get(system) == target,
            f"native {target} host required")
    evidence = {"target": target, "platform": system, "osVersion": platform.version(),
                "buildIdentity": inventory["buildIdentity"], "hostBytes": inventory["hostBytes"],
                "inventorySha256": digest(args.package / "inventory.json"),
                "buildSetupSeconds": inventory["setupSeconds"], "runs": {}, "failures": []}
    runs, failures = evidence["runs"], evidence["failures"]
    with tempfile.TemporaryDirectory(prefix="Alpine répétition ") as directory:
        temp = Path(directory).resolve()
        require(not temp.is_relative_to(ROOT), "temporary directory must be outside the checkout")
        try:
            setup = time.monotonic()
            package = temp / "Installation été"
            verify_files(args.package, inventory["files"])
            shutil.copytree(args.package, package)
            verify_files(package, inventory["files"])
            desktop, resources, headless, suffix = app_paths(package, target)
            player = desktop / ("Alpine.Desktop" + suffix)
            server = headless / ("Alpine.Headless" + suffix)
            output = temp / "Run evidence"
            output.mkdir()
            evidence["copyAndVerifySeconds"] = round(time.monotonic() - setup, 3)
            home = temp / "Empty home and PATH"
            home.mkdir()
            scratch = temp / "Process temporary"
            scratch.mkdir()
            env = {key: os.environ[key] for key in ("SystemRoot", "WINDIR", "COMSPEC") if key in os.environ}
            env.update(PATH=str(home), HOME=str(home), USERPROFILE=str(home), TMP=str(scratch), TEMP=str(scratch),
                       TMPDIR=str(scratch), DOTNET_CLI_HOME=str(home))
            hidden = [ROOT, *args.deny_read]
            dotnet = shutil.which("dotnet")
            if dotnet:
                hidden.append(Path(dotnet).resolve().parent)
            evidence["isolation"] = ("macOS sandbox denies network, checkout and declared tool paths"
                                     if target == "osx-arm64" else
                                     "minimal environment; network isolation is host-managed")
            evidence["operatorCleanHost"] = args.clean_host
            reference = headless / "Replays" / "gate-reference.json"
            for temperature in ("cold", "warm"):
                name = f"replay-{temperature}"
                try:
                    folder, _ = launch(name, server, ["--replay", reference, "--expect", reference,
                                                     "--report", output / name / "Writable captures" / "replay.json"],
                                       output, package, env, hidden, runs, headless=True)
                    require((folder / "stdout.log").read_bytes() == reference.read_bytes() ==
                            (folder / "Writable captures" / "replay.json").read_bytes(), "E1 replay bytes differ")
                    trace = (folder / "stderr.log").read_text(encoding="utf-8", errors="replace")
                    require(not re.search(r"SDL|AppKit|Cocoa|CoreGraphics|Metal|OpenGL|CoreAudio|AudioToolbox|AVFoundation",
                                          trace, re.I), "graphics or audio initializer in Headless replay")
                    runs[name]["replaySha256"] = digest(reference)
                except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
                    failures.append(f"{name}: {error}")
            reports = {}
            for name, summary, flags, expected in CASES:
                try:
                    folder, rows = launch(name, player, flags, output, package, env, hidden, runs, expected)
                    reports[name] = verify_case(name, summary, folder, rows, expected, target, runs[name])
                except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
                    failures.append(f"{name}: {error}")
            try:
                folder, _ = launch("headless-diagnostics", server, ["--diagnostics"], output, package,
                                   env, hidden, runs, headless=True)
                diag = read_json(folder / "stdout.log")
                architecture = "Arm64" if target == "osx-arm64" else "X64"
                require(diag["osArchitecture"] == diag["processArchitecture"] == architecture and
                        diag["runtime"] == f".NET {inventory['runtime']}" and
                        diag["build"] == inventory["buildIdentity"], "Headless diagnostics differ from inventory")
                runs["headless-diagnostics"]["observed"] = diag
                _, rows = launch("desktop-diagnostics", player, ["--diagnostics"], output, package, env, hidden, runs)
                diag = event(rows, "sdlNativeProbe")
                require(diag["target"] == target and diag["osArchitecture"] == diag["processArchitecture"] == architecture
                        and diag["nativeVersion"] == inventory["sdl"] and diag["build"] == inventory["buildIdentity"],
                        "Desktop diagnostics differ from inventory")
                runs["desktop-diagnostics"]["observed"] = {key: diag[key] for key in (
                    "build", "target", "osArchitecture", "processArchitecture", "nativeVersion", "expectedLibrary")}
            except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
                failures.append(f"diagnostics: {error}")
            try:
                require(runs["hillside"]["captureSha256"] == runs["hillside-repeat"]["captureSha256"],
                        "hillside captures differ between processes")
                stress, = reports["hillside-stress"]["captures"]
                require(stress["visible"] == 10000 and stress["actual"]["draws"] == 80, "stress workload differs")
                capture_lists = [reports[name]["captures"] for name in ("hillside", "hillside-repeat")]
                for captures in capture_lists:
                    require(tuple(capture["marker"] for capture in captures) == HILLSIDE_MARKERS,
                            "wrong hillside capture sequence")
                for first, second in zip(*capture_lists, strict=True):
                    require(first["samples"] == second["samples"] and first["rgbaSha256"] == second["rgbaSha256"],
                            f"hillside sample or readback mismatch at {first['marker']}")
                orbit = capture_lists[0][-1]
                for name in ("a05-close", "a05-recover", "a05-fail-recreation"):
                    for capture in reports[name]["captures"]:
                        require(all(capture[key] == orbit[key] for key in ("marker", "samples", "rgbaSha256")),
                                f"{name}: mismatch against the packaged hillside reference")
            except (ValueError, KeyError, TypeError) as error:
                failures.append(f"hillside comparison: {error}")

            other = args.other_target.resolve()
            alternate_inventory = read_json(other / "inventory.json")
            require(alternate_inventory["target"] in DRIVERS and alternate_inventory["target"] != target,
                    "other package must have the opposite target")
            _, other_resources, _, _ = app_paths(other, alternate_inventory["target"])
            for name, flags, operation, message in (
                ("missing-shaders", ("--triangle",), "loadTriangleShaders", "cooked shader set"),
                ("wrong-target-shaders", ("--triangle",), "loadTriangleShaders", "target expected"),
                ("damaged-content", ("--chair-probe",), "loadChairBundle", "failed length or SHA-256 verification"),
                ("missing-sdl", ("--diagnostics",), None, "nativeLoadFailed"),
            ):
                try:
                    with tempfile.TemporaryDirectory(prefix=name + " ", dir=temp) as copy:
                        broken = Path(copy) / "Installation été"
                        shutil.copytree(package, broken)
                        bin_dir, inputs, _, _ = app_paths(broken, target)
                        if name == "missing-shaders":
                            (inputs / "shaders" / target / "current.json").unlink()
                        elif name == "wrong-target-shaders":
                            shaders = inputs / "shaders" / target
                            shutil.rmtree(shaders)
                            shutil.copytree(other_resources / "shaders" / alternate_inventory["target"], shaders)
                        elif name == "damaged-content":
                            bundle, = (inputs / "content").glob("*.rigid")
                            # Flip one byte in the first stored member's payload without damaging the directory.
                            data = bytearray(bundle.read_bytes())
                            payload = 30 + int.from_bytes(data[26:28], "little") + int.from_bytes(data[28:30], "little")
                            data[payload] ^= 1
                            bundle.write_bytes(data)
                        else:
                            for native in bin_dir.glob("*.dylib" if not suffix else "SDL3.dll"):
                                if "sdl" in native.name.lower():
                                    native.unlink()
                        _, rows = launch(name, bin_dir / player.name, flags, output, broken, env, hidden, runs, 1)
                        if operation:
                            row = event(rows, "windowPlatformFailed")
                            require(row["operation"] == operation and message in row["message"],
                                    f"{name}: unexpected diagnostic: {row}")
                            cycle = event(rows, "windowCycleEnded")
                            require(not any(cycle["outstandingOwnedHandles"].values()), f"{name}: leaked handles")
                            runs[name]["diagnostic"] = row["message"]
                        else:
                            row = event(rows, "sdlNativeProbe")
                            require(row["error"] == message, f"{name}: expected {message}")
                            runs[name]["diagnostic"] = row["error"]
                except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
                    failures.append(f"{name}: {error}")
            verify_files(package, inventory["files"])
            verify_files(args.package, inventory["files"])
        finally:
            if (temp / "Run evidence").is_dir():
                shutil.copytree(temp / "Run evidence", root / "runs")
            (root / "rehearsal.json").write_bytes(json_bytes(evidence))
    for failure in failures:
        print(failure, file=sys.stderr)
    return int(bool(failures))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path)
    parser.add_argument("--other-target", type=Path, required=True, help="opposite RID package for the shader control")
    parser.add_argument("--deny-read", type=Path, action="append", default=[], help="additional SDK or tool directory to block on macOS")
    parser.add_argument("--clean-host", action="store_true", help="operator attests an offline clean native host")
    parser.add_argument("--evidence-dir", type=Path, default=ARTIFACTS / "rehearsals")
    args = parser.parse_args()
    args.package = args.package.resolve()
    args.deny_read = [path.resolve() for path in args.deny_read]
    root = args.evidence_dir.resolve() / uuid.uuid4().hex
    root.mkdir(parents=True)
    print(root, flush=True)
    try:
        return rehearse(args, root)
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        print(f"package rehearsal failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
