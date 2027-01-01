"""Run Alpine's E3 verification from a fresh ignored evidence directory."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys
import time
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
for folder in ("Alpine.E2Verify", "Alpine.Package"):
    sys.path.append(str(ROOT / "tools" / folder))
from process import Failure, launch, require
from checks import (CHECKPOINT, GATE, checkpoint, controls, day, native, pair, trial,
                    test_run, player_boundary, carrier_cpu, sha, record_file)


SUITES = {
    "fast": ("managed", "playerBoundary", "e1Replay", "shortDay", "portableCheckpoint"),
    "day": ("fullDay",),
    "trial": ("storageMatrix",),
    "production": ("managed", "playerBoundary", "e1Replay", "shortDay", "fullDay",
                   "portableCheckpoint", "localCheckpoint", "carrierCpu"),
    "native": ("playerBoundary", "carrierCpu", "nativeMarkers"),
    "controls": ("negativeControls",),
    "pair": ("portableParity",),
}
TARGETS = {"osx-arm64": ("Darwin", "Arm64"), "win-x64": ("Windows", "X64")}
TRIAL_PROJECT = "tools/Alpine.EcsTrial/Alpine.EcsTrial.csproj"
SOURCE = ("Alpine.slnx", "Directory.Build.props", "Directory.Packages.props", "global.json", ".gitattributes",
          "src", "tests", "samples", "content", "shaders", "docs/e1/examples", "docs/e3/examples",
          ".github/workflows/e3-fast.yml", "tools/Alpine.E3Verify", "tools/Alpine.E2Verify",
          "tools/Alpine.Carriers/run.py", "tools/Alpine.Package", "tools/Alpine.ShaderCook", "tools/Alpine.RigidCook")
TEXT = {".cs", ".csproj", ".props", ".slnx", ".json", ".py", ".hlsl", ".hlsli", ".cjs", ".md", ".yml"}


def env():
    result = dict(os.environ, DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER="1",
                  MSBUILDDISABLENODEREUSE="1", DOTNET_CLI_TELEMETRY_OPTOUT="1")
    for key in ("DISPLAY", "WAYLAND_DISPLAY", "SDL_GPU_DRIVER", "ALPINE_EVIDENCE_ROOT",
                "ALPINE_A08_FIXTURE_INPUT", "ALPINE_A08_FIXTURE_OUTPUT", "ALPINE_A08_RECEIPT_OUTPUT",
                "ALPINE_A08_UNCHANGED_LAYOUT_CONTROL"):
        result.pop(key, None)
    for key in ("SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER", "SDL_AUDIO_DRIVER", "SDL_AUDIODRIVER"):
        result[key] = "alpine-unavailable"
    return result


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT, timeout=30).decode("utf-8").strip("\n")


class Run:
    def __init__(self, args):
        self.args = args
        self.root = ROOT
        self.out = ROOT / "artifacts/e3-verify" / f"{args.suite}-{uuid4().hex}"
        self.out.mkdir(parents=True)
        self.build = self.out / "build"
        self.env = env()
        self.gui = dict(os.environ)
        for key in ("SDL_GPU_DRIVER", "SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER", "ALPINE_EVIDENCE_ROOT"):
            self.gui.pop(key, None)
        scratch = self.out / "scratch"
        scratch.mkdir()
        for key in ("TMP", "TEMP", "TMPDIR"):
            self.env[key] = self.gui[key] = str(scratch)
        if args.offline_cache:
            self.env["NUGET_PACKAGES"] = str(self.out / "packages")
        self.dotnet = shutil.which("dotnet")
        self.target = args.target or next((rid for rid, (os_name, _) in TARGETS.items()
                                           if platform.system() == os_name), None)
        self.arch = TARGETS[self.target][1] if self.target else None
        self.project = TRIAL_PROJECT if args.suite == "trial" else "Alpine.slnx"
        self.msbuild = [f"-p:ArtifactsPath={self.build}", "-m:1", "-nr:false"]
        if args.suite == "trial" and args.owned_only:
            self.msbuild.append("-p:TrialArch=false")
        names = ("inputs", "lockedRestore", "releaseBuild", *dict.fromkeys(sum(SUITES.values(), ())))
        self.checks = {name: {"status": "skipped", "reason": "suiteNotRequested"} for name in names}
        self.checks["inputs"]["reason"] = "prerequisiteFailed"
        for name in SUITES[args.suite]:
            self.checks[name]["reason"] = "prerequisiteFailed"
        if args.suite != "pair":
            for name in ("lockedRestore", "releaseBuild"):
                self.checks[name]["reason"] = "prerequisiteFailed"
        self.exit_code = 0
        self.step = None
        self.summary = {
            "schema": 1, "suite": args.suite, "stage": args.stage, "target": self.target,
            "utc": datetime.now(timezone.utc).isoformat(timespec="seconds"),
            "host": {"os": platform.system(), "release": platform.mac_ver()[0] or platform.release(),
                     "machine": platform.machine()},
            "tools": {"python": platform.python_version()}, "checks": self.checks,
            "settings": {"configuration": "Release", "lockedRestore": True, "offlineFeeds": len(args.offline_cache),
                         "remoteNuGetAudit": not args.offline_cache, "displayFreeByDefault": True,
                         "matrix": args.matrix if args.suite == "trial" else None,
                         "ownedOnly": args.owned_only, "serialBuild": True},
        }
        print(f"E3 verification {self.out.relative_to(ROOT).as_posix()}", flush=True)

    def json(self, name, data):
        path = self.out / name
        path.write_text(json.dumps(data, indent=2, allow_nan=False) + "\n", encoding="utf-8")
        return path

    def files(self, *paths):
        return {p.relative_to(self.out).as_posix(): record_file(p) for p in paths}

    def public_arg(self, argument):
        value = os.fspath(argument)
        for prefix, label in ((str(self.out), "<run>"), (str(ROOT), "<repo>")):
            value = value.replace(prefix, label)
        if os.path.isabs(value):
            return "<external-path>"
        return value.replace(os.sep, "/") if os.name == "nt" else value

    def command(self, name, args, timeout, *, cwd=None, environment=None, expected=0, executable=None):
        output = self.out / "commands" / name
        record = {"arguments": [self.public_arg(arg) for arg in args],
                  "privateLogs": output.relative_to(self.out).as_posix()}
        self.step.setdefault("processes", {})[name] = record
        program = executable or self.dotnet
        require(program, "missingDotnetSdk")
        launch([program, *args], output, timeout, cwd=cwd or ROOT,
               env=environment if environment is not None else self.env, expected=expected, record=record)
        return output

    def check(self, name, action):
        self.step = self.checks[name] = {"status": "fail"}
        started = time.monotonic()
        try:
            self.step["evidence"] = action()
            self.step["status"] = "pass"
        except Failure as error:
            self.step.update(reason=str(error), exitCode=error.exit_code)
            self.exit_code = self.exit_code or error.exit_code
        except (OSError, ValueError, KeyError, TypeError, IndexError, AttributeError, subprocess.SubprocessError) as error:
            # Paths and environmental details from external tools belong in private diagnostics.
            (self.out / f"{name}.private.log").write_text(str(error), encoding="utf-8")
            self.step.update(reason=f"invalidOrMissingEvidence/{type(error).__name__}", exitCode=1)
            self.exit_code = self.exit_code or 1
        except KeyboardInterrupt:
            self.step.update(reason="cancelled", exitCode=130)
            self.exit_code = 130
        finally:
            self.step["wallMilliseconds"] = round((time.monotonic() - started) * 1000, 3)
            print(f"{self.step['status']} {name}" + (f" ({self.step['reason']})" if "reason" in self.step else ""),
                  flush=True)
        return self.step["status"] == "pass"

    def assembly(self, name):
        return self.build / "bin" / name / "release" / (name + ".dll")

    def inputs(self):
        scope = SOURCE + (("tools/Alpine.EcsTrial",) if self.args.suite == "trial" else ())
        paths = git("ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", *scope).split("\0")
        manifest = {}
        for name in sorted(set(paths)):
            path = ROOT / name
            if name and path.is_file() and (self.args.suite == "trial" or "/trial/" not in name):
                manifest[name] = sha(path, normalize=path.suffix.lower() in TEXT or path.name == ".gitattributes")
        source = self.json("sources.json", manifest)
        self.summary.update(revision=git("rev-parse", "HEAD"), dirty=bool(git("status", "--porcelain")),
                            changes=git("status", "--porcelain", "--untracked-files=all").splitlines(),
                            sourceManifest=self.files(source))
        packages = {}
        for name in manifest:
            if Path(name).name.startswith("packages.") and name.endswith(".lock.json") and (
                self.args.suite == "trial" or not name.startswith("tools/")
            ):
                lock = json.loads((ROOT / name).read_bytes())
                packages[name] = {framework: {key: value["resolved"] for key, value in items.items()
                                              if value["type"] != "Project"}
                                  for framework, items in lock["dependencies"].items()}
        self.summary["packageVersions"] = packages
        if self.args.suite != "pair":
            sdk = self.command("sdk", ["--version"], 30)
            self.summary["tools"]["dotnetSdk"] = (sdk / "stdout.log").read_text(encoding="utf-8").strip()
            runtime = self.command("runtimes", ["--list-runtimes"], 30)
            self.summary["tools"]["dotnetRuntimes"] = re.findall(
                r"^(Microsoft\.[\w.]+ [\w.+-]+) \[", (runtime / "stdout.log").read_text(encoding="utf-8"), re.M)
        if self.args.suite in ("trial", "native"):
            require(self.target and platform.system() == TARGETS[self.target][0], "nativeTargetRequired")
        if self.args.stage == "production":
            decision = ROOT / "docs/e3/ECS-DECISION.md"
            require(decision.is_file(), "missingProductionStorageDecision")
            self.summary["storageDecisionSha256"] = sha(decision, normalize=True)
        return {"sourceFiles": len(manifest), "fixtures": {
            name: manifest[name] for name in (GATE.as_posix(), CHECKPOINT.as_posix())}}

    def restore(self):
        args = ["restore", self.project, "--locked-mode", *self.msbuild]
        for cache in self.args.offline_cache:
            require(cache.is_dir(), "offlineFeedMissing")
            args += ["--source", cache.resolve()]
        if self.args.offline_cache:
            args += ["-p:NuGetAudit=false"]
        self.command("restore", args, 240)

    def compile(self):
        self.command("build", ["build", self.project, "-c", "Release", "--no-restore",
                               *self.msbuild, "-p:UseSharedCompilation=false"], 240)
        names = ("Alpine.EcsTrial",) if self.args.suite == "trial" else ("Alpine.Headless", "Alpine.Desktop")
        return {"files": self.files(*(self.assembly(name) for name in names))}

    def execute(self):
        if not self.check("inputs", self.inputs):
            return
        if self.args.suite == "pair":
            self.check("portableParity", lambda: pair(self))
            return
        if not self.check("lockedRestore", self.restore) or not self.check("releaseBuild", self.compile):
            return
        actions = {
            "managed": lambda: test_run(self, full=self.args.suite == "production"),
            "playerBoundary": lambda: player_boundary(self),
            "e1Replay": lambda: self.replay(),
            "shortDay": lambda: day(self, full=False),
            "fullDay": lambda: day(self, full=True),
            "portableCheckpoint": lambda: checkpoint(self, local=False),
            "localCheckpoint": lambda: checkpoint(self, local=True),
            "carrierCpu": lambda: carrier_cpu(self),
            "nativeMarkers": lambda: native(self),
            "storageMatrix": lambda: trial(self),
            "negativeControls": lambda: controls(self),
        }
        for name in SUITES[self.args.suite]:
            if self.exit_code in (124, 130):
                break
            self.check(name, actions[name])

    def replay(self):
        reference = ROOT / GATE
        logs = self.command("gate", [self.assembly("Alpine.Headless"), "--replay", reference, "--expect", reference], 30)
        report = logs / "stdout.log"
        require(report.read_bytes() == reference.read_bytes().replace(b"\r\n", b"\n"), "gateReplayBytesDiffer")
        out = self.out / "gate.json"
        shutil.copyfile(report, out)
        return {"expectedSha256": sha(reference, normalize=True), "actual": json.loads(out.read_bytes()),
                "files": self.files(out)}

    def finish(self):
        self.summary["counts"] = {state: sum(step["status"] == state for step in self.checks.values())
                                  for state in ("pass", "fail", "skipped")}
        self.summary["exitCode"] = self.exit_code
        self.json("summary.json", self.summary)
        return self.exit_code


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("suite", nargs="?", default="fast", choices=SUITES)
    parser.add_argument("--target", choices=TARGETS)
    parser.add_argument("--offline-cache", action="append", type=Path, default=[], metavar="DIR")
    parser.add_argument("--matrix", choices=("smoke", "decision"))
    parser.add_argument("--owned-only", action="store_true")
    parser.add_argument("--conditions", type=Path, help="Local observations file for a native decision run")
    parser.add_argument("--stage", choices=("preselection", "production"))
    parser.add_argument("--shader-dir", type=Path)
    parser.add_argument("--chair-bundle", type=Path)
    parser.add_argument("--checkpoint", type=Path)
    parser.add_argument("--mac", type=Path)
    parser.add_argument("--windows", type=Path)
    args = parser.parse_args()
    if args.suite == "trial":
        args.matrix = args.matrix or "smoke"
        if args.matrix == "decision" and (args.owned_only or not args.conditions or not args.target):
            parser.error("Decision runs require all candidates, --target and a --conditions file.")
    elif args.matrix or args.owned_only or args.conditions:
        parser.error("Matrix options apply to the trial suite.")
    if args.suite == "native":
        if not args.target or not args.stage:
            parser.error("Native markers require --target and --stage.")
    elif args.stage or args.shader_dir or args.chair_bundle:
        parser.error("Stage and graphics inputs apply to the native suite.")
    if args.checkpoint and args.suite not in ("fast", "production"):
        parser.error("A supplied checkpoint applies to fast or production.")
    if (args.suite == "pair" and not (args.mac and args.windows)) or (args.suite != "pair" and (args.mac or args.windows)):
        parser.error("Pair requires --mac and --windows summaries.")
    return args


if __name__ == "__main__":
    run = Run(arguments())
    try:
        run.execute()
    finally:
        code = run.finish()
    sys.exit(code)
