"""Run E2 verification and write redacted evidence in a fresh ignored directory."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import shutil
import sys
import tempfile
from uuid import uuid4
from xml.etree import ElementTree

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Alpine.Package"))
from build import ROOT, REFERENCE, app_paths, digest, file_record, json_bytes, read_json, snapshot
from rehearse import CASES, DRIVERS, event, verify_files

from evidence import hillside_facts, native_record
from process import Failure, launch, require


ARTIFACTS = ROOT / "artifacts/e2-verify"
CHAIR = Path("content/fixtures/chair/chair.glb")
INPUTS = ("Alpine.slnx", "Directory.Build.props", "Directory.Packages.props", "global.json", ".gitattributes",
          "src", "tests", "tools", "shaders", "content", REFERENCE.as_posix())
TEXT = {".cs", ".csproj", ".props", ".slnx", ".json", ".py", ".hlsl", ".hlsli", ".cjs", ".md"}
CLASSES = ("DesktopWindowHostTests", "CubeProjectionTests", "MaterialTests", "ChairTests", "HillsideTests")
E1 = ("sdk", "lockedRestore", "releaseBuild", "tests", "headlessDependencyBoundary",
      "isolatedPackage", "repeatableReplay", "nativeDiagnostics", "desktop-window", "desktop-cycles", "desktop-input")
GROUPS = {
    "probe": ("packaged-replay-cold", "packaged-replay-warm", "probe-cold", "probe-warm"),
    "resize": ("resize",),
    "triangle": ("triangle",),
    "a03": ("a03-cube", "a03-sphere", "a03-chair", "a03-wrong-anchor"),
    "a04": ("a04-reload",),
    "a05": ("a05-close", "a05-recover", "a05-fail-recreation"),
    "hillside": ("hillside", "hillside-repeat", "hillside-stress", "hillside-repeat-match"),
}
NATIVE_PREFIX = ("package-inputs", "desktop-architecture")
NATIVE_CASES = (*NATIVE_PREFIX, *(name for group in GROUPS.values() for name in group), "recovery-reference-match")
DISPLAY_FREE = ("verifier-bootstrap", *("e1-" + name for name in E1), "managed-graphics")
OTHER = ("clean-source", "shader-cook", "glb-cook", "glb-validator", "package-build", "pair", "controls")
DISPLAY_OVERRIDES = ("DISPLAY", "WAYLAND_DISPLAY", "SDL_GPU_DRIVER", "SDL_VIDEO_DRIVER", "SDL_VIDEODRIVER",
                     "SDL_AUDIO_DRIVER", "SDL_AUDIODRIVER", "ALPINE_EVIDENCE_ROOT")


def normalized(path):
    data = path.read_bytes()
    if path.suffix.lower() in TEXT or path.name == ".gitattributes":
        data = data.replace(b"\r\n", b"\n")
    return data


class Run:
    def __init__(self, args):
        self.args = args
        self.root = ARTIFACTS / uuid4().hex
        self.root.mkdir(parents=True)
        self.exit_code = 0
        self.checks = {name: {"status": "skipped", "reason": "suiteNotRequested"}
                       for name in ("source", *DISPLAY_FREE, *OTHER, *NATIVE_CASES)}
        planned = {
            "default": DISPLAY_FREE, "clean": ("clean-source", *DISPLAY_FREE),
            "shader": ("shader-cook",), "package": ("package-build",),
            "rigid": ("glb-cook", "glb-validator"), "controls": ("controls",), "pair": ("pair",),
        }
        if args.suite == "native":
            selected = NATIVE_CASES if args.case == "all" else (*NATIVE_PREFIX, *GROUPS[args.case])
        else:
            selected = planned[args.suite]
        for name in selected:
            self.checks[name]["reason"] = "prerequisiteFailed"
        self.report = {"schema": 1, "suite": args.suite, "target": getattr(args, "target", None),
                       "host": {"os": platform.system(), "osVersion": platform.mac_ver()[0] or platform.release()},
                       "tools": {"python": platform.python_version()}, "checks": self.checks}
        self.env = dict(os.environ, DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER="1", MSBUILDDISABLENODEREUSE="1",
                        PYTHONDONTWRITEBYTECODE="1")
        print(self.root.relative_to(ROOT).as_posix(), flush=True)

    def check(self, name, action):
        step = self.checks[name] = {"status": "fail"}
        print(f"RUN {name}", flush=True)
        try:
            step.update(evidence=action(step), status="pass")
            print(f"PASS {name}", flush=True)
            return True
        except (ValueError, KeyError, TypeError, OSError, StopIteration, IndexError) as error:
            code = error.exit_code if isinstance(error, Failure) else 1
            step.update(reason=str(error) if isinstance(error, Failure) else type(error).__name__, exitCode=code)
            (self.root / (name + "-failure.log")).write_text(str(error) + "\n", encoding="utf-8")
            self.exit_code = self.exit_code or code
            print(f"FAIL {name} ({step['reason']}, exit {code})", flush=True)
            if code == 130:
                raise KeyboardInterrupt() from error
            return False

    def command(self, name, command, timeout, step, *, cwd=ROOT, env=None, expected=0):
        directory = self.root / name
        launch(command, directory, timeout, cwd=cwd, env=self.env if env is None else env, expected=expected,
               record=step.setdefault("process", {}))
        return directory

    def git(self, name, *args):
        path = self.command("git-" + name, ["git", *args], 30, {})
        return (path / "stdout.log").read_bytes()

    def source(self, suffix=""):
        revision = self.git("revision" + suffix, "rev-parse", "HEAD").decode().strip()
        require(bool(re.fullmatch(r"[a-f0-9]{40,64}", revision)), "invalidGitRevision")
        status = self.git("status" + suffix, "status", "--porcelain", "-z")
        paths = self.git("inputs" + suffix, "ls-files", "-z", "--cached", "--others", "--exclude-standard",
                         "--", *INPUTS).decode("utf-8").split("\0")
        records = {}
        for name in sorted(set(filter(None, paths))):
            path = ROOT / name
            require(not path.is_symlink() and path.resolve().is_relative_to(ROOT), "invalidSourceInputPath")
            if not path.exists():  # A local deletion is reflected by its absence and the dirty flag.
                continue
            require(path.is_file(), "invalidSourceInputType")
            data = normalized(path)
            records[name] = {"sha256": hashlib.sha256(data).hexdigest(), "bytes": len(data)}
        require(REFERENCE.as_posix() in records and CHAIR.as_posix() in records, "missingSourceFixtures")
        return {"revision": revision, "workingTreeDirty": bool(status),
                "inputSha256": hashlib.sha256(json_bytes(records)).hexdigest(), "inputs": records}

    def artifact(self, path):
        return {"path": path.relative_to(self.root).as_posix(), **file_record(path)}

    def finish(self):
        counts = {status: sum(step["status"] == status for step in self.checks.values())
                  for status in ("pass", "fail", "skipped")}
        self.report.update(counts=counts, exitCode=self.exit_code)
        (self.root / "summary.json").write_bytes(json_bytes(self.report))
        print(f"{counts['pass']} passed, {counts['fail']} failed, {counts['skipped']} skipped. Exit {self.exit_code}.")
        for name, step in self.checks.items():
            if step["status"] == "skipped":
                print(f"SKIPPED {name} ({step['reason']})")
        return self.exit_code


def tool(value, reason):
    found = shutil.which(os.fspath(value))
    require(found, reason)
    return Path(found).resolve()


def managed_evidence(counts):
    require(counts["total"] > 0 and counts["executed"] > 0 and counts["passed"] > 0, "noTestsRan")
    require(counts["failed"] == counts["skipped"] == 0 and
            counts["total"] == counts["executed"] == counts["passed"], "incompleteManagedTestRun")
    classes = {name: counts["passedByClass"].get("Alpine.Tests." + name, 0) for name in CLASSES}
    require(all(classes.values()), "missingManagedGraphicsTests")
    return classes


def foundation(run, identity):
    args = run.args
    cwd = ROOT
    if args.suite == "clean":
        cwd = run.root / "Clean source checkout"

        def copy(_):
            cwd.mkdir()
            for name, record in identity["inputs"].items():
                data = normalized(ROOT / name)
                require(hashlib.sha256(data).hexdigest() == record["sha256"], "sourceChangedDuringCopy")
                output = cwd / name
                output.parent.mkdir(parents=True, exist_ok=True)
                output.write_bytes(data)
            return {"inputSha256": identity["inputSha256"], "mode": "fresh source and build outputs"}

        if not run.check("clean-source", copy):
            return
    env = {key: value for key, value in run.env.items() if key not in DISPLAY_OVERRIDES}
    for mode in ("AUDIO", "VIDEO"):
        env[f"SDL_{mode}_DRIVER"] = env[f"SDL_{mode}DRIVER"] = "alpine-unavailable"
    if args.suite == "clean":
        env["NUGET_PACKAGES"] = str(run.root / "Fresh NuGet packages")
        env["NUGET_HTTP_CACHE_PATH"] = str(run.root / "Fresh NuGet HTTP cache")
    dotnet = None

    def bootstrap(step):
        nonlocal dotnet
        dotnet = tool("dotnet", "missingDotnetSdk")
        flags = []
        if args.offline_cache:
            require(args.offline_cache.is_dir(), "missingOfflineNuGetCache")
            flags = ["--source", args.offline_cache, "-p:NuGetAudit=false"]
            if args.suite == "clean":
                # Scope the alternate feed to the source copy. E1's external consumer has its own feed.
                config = ElementTree.Element("configuration")
                sources = ElementTree.SubElement(config, "packageSources")
                ElementTree.SubElement(sources, "clear")
                ElementTree.SubElement(sources, "add", key="e2OfflineCache", value=str(args.offline_cache))
                ElementTree.ElementTree(config).write(cwd / "NuGet.Config", encoding="utf-8")
                env["NuGetAudit"] = "false"
                run.report["restoreMode"] = "offlineFeedIntoFreshCache"
            else:
                flags += ["--packages", args.offline_cache]
        run.command("e1-bootstrap", [dotnet, "restore", "tools/Alpine.Verify", "--locked-mode",
                                      "-m:1", "-nr:false", *flags], 360, step, cwd=cwd, env=env)

    if not run.check("verifier-bootstrap", bootstrap):
        return
    e1_artifacts = cwd / "artifacts/e1-verify"
    existing = set(e1_artifacts.glob("*.json"))
    flags = ["--require-target", args.target] if args.target else []
    if args.offline_cache and args.suite != "clean":
        flags += ["--offline-cache", args.offline_cache]
    step = {"process": {}}
    folder = run.command("e1-run", [dotnet, "run", "--project", "tools/Alpine.Verify",
                                    "--configuration", "Release", "--no-restore", "-p:UseSharedCompilation=false",
                                    "--", *flags], 1500, step, cwd=cwd, env=env, expected=None)
    log = (folder / "stdout.log").read_text(encoding="utf-8", errors="replace")
    matches = re.findall(r"^Summary written to artifacts/e1-verify/([a-f0-9]{32}\.json)$", log, re.M)

    def collect(_):
        require(len(matches) == 1, "missingE1Summary")
        source = e1_artifacts / matches[0]
        require(source not in existing and source.is_file(), "staleE1Summary")
        result = read_json(source)
        require(result["schema"] == 1 and result["mode"] == "automation" and
                result["exitCode"] == step["process"]["childExitCode"] and result["requiredTarget"] == args.target,
                "invalidE1Summary")
        copy = run.root / "foundation.json"
        shutil.copyfile(source, copy)
        run.report["foundation"] = run.artifact(copy)
        run.report["tools"].update(dotnetSdk=result["sdkVersion"], dotnetRuntime=result["runtime"])
        run.report["host"].update(osArchitecture=result["osArchitecture"],
                                  processArchitecture=result["processArchitecture"])
        for name in E1:
            run.checks["e1-" + name] = result["checks"][name]
        return result

    try:
        result = collect(step)
    except (ValueError, OSError, KeyError) as error:
        # A bootstrap or verifier crash has no usable child summary.
        def failed(_):
            raise Failure("missingOrInvalidE1Summary", step["process"]["childExitCode"] or 1) from error
        run.check("e1-sdk", failed)
        return
    run.exit_code = run.exit_code or result["exitCode"]
    for name in E1:
        print(f"{run.checks['e1-' + name]['status'].upper()} e1-{name}", flush=True)
    required = E1[:7] + (("nativeDiagnostics",) if args.target else ())
    if result["exitCode"] == 0:
        def verify_managed(_):
            require(all(result["checks"][name]["status"] == "pass" for name in required), "missingRequiredE1Check")
            return managed_evidence(result["checks"]["tests"]["evidence"])
        run.check("managed-graphics", verify_managed)


def shader_or_package(run, identity):
    args = run.args
    name = "shader-cook" if args.suite == "shader" else "package-build"
    def cook(step):
        dxc = tool(args.dxc, "missingDxc")
        flags = ["--target", args.target, "--dxc", dxc]
        if args.target == "osx-arm64":
            flags += ["--spirv-cross", tool(args.spirv_cross, "missingSpirvCross")]
        if name == "shader-cook":
            script = ROOT / "tools/Alpine.ShaderCook/verify.py"
            env = dict(run.env, PYTHONUTF8="1")
            folder = run.command(name, [sys.executable, script, *flags], 1500, step, env=env)
            log = (folder / "stdout.log").read_text(encoding="utf-8")
            match = re.search(r"^Evidence directory (artifacts/e2-03/verification/cook-[a-zA-Z0-9_-]+)$", log, re.M)
            require(match, "missingShaderEvidence")
            output = ROOT / match[1] / "clean-a" / args.target
            pointer = read_json(output / "current.json")
            manifest = output / pointer["manifest"]
            saved = run.root / "shader-manifest.json"
            shutil.copyfile(manifest, saved)
            run.report["tools"]["shader"] = read_json(saved)["tools"]
            return {"manifest": run.artifact(saved), "cleanCookKey": pointer["key"]}
        objdump = tool(args.objdump, "missingObjdump")
        if args.feed:
            require(args.feed.is_dir(), "missingPinnedNuGetFeed")
            flags += ["--feed", args.feed]
        folder = run.command(name, [sys.executable, ROOT / "tools/Alpine.Package/build.py", *flags,
                                    "--dotnet", tool("dotnet", "missingDotnetSdk"), "--objdump", objdump],
                             1800, step, env=dict(run.env, PYTHONUTF8="1"))
        log = (folder / "stdout.log").read_text(encoding="utf-8").replace("\\", "/")
        match = re.search(rf"^artifacts/e2-12/packages/{args.target}/[a-f0-9]{{32}}$", log, re.M)
        require(match, "missingPublishedPackage")
        package = ROOT / match[0]
        inventory = package_inputs(run, package, identity)
        print(f"Package {match[0]}", flush=True)
        return {"packageRepositoryPath": match[0], "buildIdentity": inventory["buildIdentity"]}

    run.check(name, cook)


def rigid(run):
    def cook(step):
        run.command("glb-tests", [sys.executable, ROOT / "tools/Alpine.RigidCook/verify.py"], 180, step)
        cache = run.root / "rigid"
        run.command("glb-cook", [sys.executable, ROOT / "tools/Alpine.RigidCook/cook.py",
                                ROOT / CHAIR.with_suffix(".asset.json"), "--cache", cache], 90, {})
        bundles = list(cache.glob("*.rigid"))
        require(len(bundles) == 1, "missingCookedChair")
        return run.artifact(bundles[0])

    def validate(step):
        node = tool("node", "missingNode")
        require(run.args.validator.is_dir(), "missingKhronosValidator")
        folder = run.command("glb-validator", [node, ROOT / "tools/Alpine.RigidCook/validate.cjs",
                                               run.args.validator, ROOT / CHAIR], 90, step)
        result = read_json(folder / "stdout.log")
        require(result["validatorVersion"] == "2.0.0-dev.3.10" and
                result["issues"]["numErrors"] == result["issues"]["numWarnings"] == 0, "invalidGltfValidatorEvidence")
        path = run.root / "validator.json"
        path.write_bytes(json_bytes(result))
        run.report["tools"]["gltfValidator"] = result["validatorVersion"]
        return run.artifact(path)

    run.check("glb-cook", cook)
    run.check("glb-validator", validate)


def package_inputs(run, package, identity):
    inventory = read_json(package / "inventory.json")
    require(inventory["schema"] == 1 and inventory["target"] == run.args.target, "wrongPackageTarget")
    require(inventory["revision"] == identity["revision"] and inventory["inputs"] == snapshot(),
            "stalePackageInputs")
    verify_files(package, inventory["files"])
    saved = run.root / "package-inventory.json"
    shutil.copyfile(package / "inventory.json", saved)
    run.report["package"] = run.artifact(saved)
    run.report["tools"].update(dotnetSdk=inventory["sdk"], dotnetRuntime=inventory["runtime"],
                               sdl=inventory["sdl"], shader=inventory["shader"]["tools"])
    return inventory


def diagnostic_rows(folder):
    return [json.loads(line) for line in (folder / "stderr.log").read_text(encoding="utf-8").splitlines()
            if line.startswith("{")]


def native(run, identity):
    args = run.args
    run.report["timingScope"] = {
        "processWall": "launch, setup, execution, evidence writing and cleanup",
        "coldWarm": "first and repeated launches after copying and inventory hashing",
        "captureCpu": "engine record, explicit fence wait and record-to-readback scopes",
        "gpu": "engine-reported GPU timing availability",
    }
    selected = tuple(name for group in GROUPS.values() for name in group) if args.case == "all" else GROUPS[args.case]
    inventory = None

    def check_package(_):
        nonlocal inventory
        require(args.package.is_dir(), "missingNativePackage")
        inventory = package_inputs(run, args.package, identity)
        return {"buildIdentity": inventory["buildIdentity"], "content": inventory["content"],
                "shaderKey": inventory["shader"]["key"], "buildSetupSeconds": inventory["setupSeconds"]}

    if not run.check("package-inputs", check_package):
        return
    with tempfile.TemporaryDirectory(prefix="Alpine verification ") as temporary:
        package = Path(temporary).resolve() / "Installation été"
        shutil.copytree(args.package, package)
        verify_files(package, inventory["files"])
        desktop, _, headless, suffix = app_paths(package, args.target)
        app = desktop / ("Alpine.Desktop" + suffix)
        server = headless / ("Alpine.Headless" + suffix)
        cwd = package.parent / "Unrelated directory"
        cwd.mkdir()
        env = {key: value for key, value in run.env.items() if key not in DISPLAY_OVERRIDES}
        # Preserve the graphical session environment while removing user backend and display-driver overrides.
        for key in ("DISPLAY", "WAYLAND_DISPLAY"):
            if key in run.env:
                env[key] = run.env[key]
        architecture = "Arm64" if args.target == "osx-arm64" else "X64"

        def check_architecture(step):
            system = "Darwin" if args.target == "osx-arm64" else "Windows"
            require(platform.system() == system, "wrongNativeOperatingSystem")
            folder = run.command("desktop-architecture", [app, "--diagnostics"], 25, step, cwd=cwd, env=env)
            diag = event(diagnostic_rows(folder), "sdlNativeProbe")
            require(diag["osArchitecture"] == diag["processArchitecture"] == architecture and
                    diag["target"] == args.target and diag["error"] is None and
                    diag["nativeVersion"] == inventory["sdl"] and
                    diag["build"] == inventory["buildIdentity"], "wrongNativeArchitectureOrBuild")
            result = {key: diag[key] for key in ("osArchitecture", "processArchitecture", "target", "nativeVersion")}
            run.report["host"].update(result)
            if "packaged-replay-cold" in selected:
                folder = run.command("headless-architecture", [server, "--diagnostics"], 25, {}, cwd=cwd, env=env)
                headless_diag = read_json(folder / "stdout.log")
                require(headless_diag["osArchitecture"] == headless_diag["processArchitecture"] == architecture and
                        headless_diag["runtime"] == f".NET {inventory['runtime']}" and
                        headless_diag["build"] == inventory["buildIdentity"], "wrongHeadlessArchitectureOrBuild")
                result["headlessProcessArchitecture"] = headless_diag["processArchitecture"]
            return result

        if not run.check("desktop-architecture", check_architecture):
            return
        seen = set()
        cases = {name: (marker, flags, expected) for name, marker, flags, expected in CASES}
        cases["resize"] = ("renderSummary", ("--resize-probe",), 0)

        def replay(name, step):
            reference = headless / "Replays" / REFERENCE.name
            report = run.root / name / "replay.json"
            replay_env = {key: value for key, value in env.items() if key not in DISPLAY_OVERRIDES}
            for mode in ("AUDIO", "VIDEO"):
                replay_env[f"SDL_{mode}_DRIVER"] = replay_env[f"SDL_{mode}DRIVER"] = "alpine-unavailable"
            folder = run.command(name, [server, "--replay", reference, "--expect", reference, "--report", report],
                                 45, step, cwd=cwd, env=replay_env)
            require((folder / "stdout.log").read_bytes() == reference.read_bytes() == report.read_bytes() and
                    digest(reference) == identity["inputs"][REFERENCE.as_posix()]["sha256"], "packagedReplayMismatch")
            return run.artifact(report)

        def graphics(name, step):
            marker, flags, expected = cases[name]
            folder = run.root / name
            output = folder / "Writable captures"
            run.command(name, [app, *flags], 90, step, cwd=cwd, expected=expected,
                        env=dict(env, ALPINE_EVIDENCE_ROOT=str(output)))
            result = native_record(name, marker, folder, diagnostic_rows(folder), expected, args.target, inventory)
            require(result["operationId"] not in seen and not any(cwd.iterdir()), "staleOperationOrUnexpectedOutput")
            seen.add(result["operationId"])
            if "files" in result:
                result["files"] = {(folder / path).relative_to(run.root).as_posix(): record
                                   for path, record in result["files"].items()}
                result["captureSummary"] = (folder / result["captureSummary"]).relative_to(run.root).as_posix()
            return result

        def compare_hillside(_):
            first, second = (capture_report(run.root, run.checks, n) for n in ("hillside", "hillside-repeat"))
            for left, right in zip(first["captures"], second["captures"], strict=True):
                require(hillside_facts(left) == hillside_facts(right) and
                        all(left[key] == right[key] for key in ("samples", "rgbaSha256")), "hillsideRepeatMismatch")
            return {"markers": len(first["captures"]), "comparison": "same-host counters, samples and RGBA bytes"}

        for name in selected:
            if name.startswith("packaged-replay-"):
                run.check(name, lambda step: replay(name, step))
            elif name == "hillside-repeat-match":
                run.check(name, compare_hillside)
            else:
                run.check(name, lambda step: graphics(name, step))

        if args.case == "all":
            def recovery_reference(_):
                orbit = capture_report(run.root, run.checks, "hillside")["captures"][-1]
                for name in GROUPS["a05"]:
                    for capture in capture_report(run.root, run.checks, name)["captures"]:
                        require(hillside_facts(orbit) == hillside_facts(capture) and
                                all(orbit[key] == capture[key] for key in ("samples", "rgbaSha256")),
                                "recoveryReferenceMismatch")
                return {"marker": "orbit-west", "rgbaSha256": orbit["rgbaSha256"]}
            run.check("recovery-reference-match", recovery_reference)
        verify_files(package, inventory["files"])
        verify_files(args.package, inventory["files"])


def capture_report(root, checks, name):
    step = checks[name]
    require(step["status"] == "pass", "missingRequiredCase")
    evidence = step["evidence"]
    require(evidence["captureSummary"] in evidence["files"], "unregisteredCaptureSummary")
    for relative, expected in evidence["files"].items():
        path = root / relative
        require(path.resolve().is_relative_to(root) and path.is_file() and file_record(path) == expected,
                "missingOrChangedEvidenceArtifact")
    return read_json(root / evidence["captureSummary"])


def pair(run, _):
    reports = []
    for path, target in zip((run.args.mac, run.args.windows), DRIVERS, strict=True):
        report = read_json(path)
        root = path.parent
        require(report["schema"] == 1 and report["target"] == target and report["suite"] == "native" and
                report["exitCode"] == 0 and all(report["checks"][name]["status"] == "pass" for name in NATIVE_CASES),
                "incompleteNativeRun")
        require(report["host"]["osArchitecture"] == report["host"]["processArchitecture"] ==
                ("Arm64" if target == "osx-arm64" else "X64"), "incompatibleNativeArchitecture")
        cases = report["checks"]
        for name in GROUPS["probe"][:2]:
            record = cases[name]["evidence"]
            replay = root / record["path"]
            require(replay.resolve().is_relative_to(root) and file_record(replay) ==
                    {key: record[key] for key in ("bytes", "sha256")}, "missingOrChangedReplayArtifact")
        inventory = root / report["package"]["path"]
        require(inventory.resolve().is_relative_to(root) and
                file_record(inventory) == {key: report["package"][key] for key in ("bytes", "sha256")},
                "missingOrChangedPackageInventory")
        graphics = {name: capture_report(root, cases, name) for name, marker, _, _ in CASES if marker != "gpuProbe"}
        reports.append((path, report, read_json(inventory), graphics))
    (mac_path, mac, mac_package, a), (win_path, win, win_package, b) = reports
    require(all(mac["source"][key] == win["source"][key] for key in ("revision", "inputSha256", "inputs")) and
            all(mac["source"][key] == run.report["source"][key] for key in ("revision", "inputSha256")) and
            mac_package["inputs"] == win_package["inputs"] and mac_package["content"] == win_package["content"] and
            mac_package["sdk"] == win_package["sdk"] and mac_package["runtime"] == win_package["runtime"] and
            mac_package["sdl"] == win_package["sdl"], "sharedInputsDiffer")
    for name in ("hillside", "hillside-repeat", "hillside-stress", *GROUPS["a05"]):
        require([hillside_facts(c) for c in a[name]["captures"]] == [hillside_facts(c) for c in b[name]["captures"]],
                "sharedHillsideExpectationsDiffer")
    return {"sourceInputSha256": mac["source"]["inputSha256"], "chairSha256": mac_package["content"]["sha256"],
            "nativeSummarySha256": {mac["target"]: digest(mac_path), win["target"]: digest(win_path)}}


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="suite")
    for mode in ("default", "clean"):
        suite = sub.add_parser(mode, help="display-free locked .NET verification")
        suite.add_argument("--target", choices=DRIVERS, required=mode == "clean")
        suite.add_argument("--offline-cache", type=lambda p: Path(p).resolve())
    for mode in ("shader", "package"):
        suite = sub.add_parser(mode)
        suite.add_argument("--target", choices=DRIVERS, required=True)
        suite.add_argument("--dxc", default="dxc")
        suite.add_argument("--spirv-cross", default="spirv-cross")
        if mode == "package":
            suite.add_argument("--objdump", default="objdump" if sys.platform == "darwin" else "llvm-objdump")
            suite.add_argument("--feed", type=lambda p: Path(p).resolve())
    suite = sub.add_parser("rigid")
    suite.add_argument("--validator", type=lambda p: Path(p).resolve(), required=True)
    suite = sub.add_parser("native")
    suite.add_argument("--target", choices=DRIVERS, required=True)
    suite.add_argument("--package", type=lambda p: Path(p).resolve(), required=True)
    suite.add_argument("--case", choices=("all", *GROUPS), default="all")
    suite = sub.add_parser("pair")
    suite.add_argument("--mac", type=lambda p: Path(p).resolve(), required=True)
    suite.add_argument("--windows", type=lambda p: Path(p).resolve(), required=True)
    sub.add_parser("controls")
    return parser.parse_args(sys.argv[1:] or ["default"])


def main():
    args = arguments()
    if Path.cwd().resolve() != ROOT or not (ROOT / "Alpine.slnx").is_file():
        print("Run from the Alpine Engine Git root.", file=sys.stderr)
        return 2
    run = Run(args)
    try:
        if run.check("source", lambda _: run.source()):
            identity = run.report["source"] = run.checks["source"].pop("evidence")
            if args.suite in ("default", "clean"):
                foundation(run, identity)
            elif args.suite in ("shader", "package"):
                shader_or_package(run, identity)
            elif args.suite == "rigid":
                rigid(run)
            elif args.suite == "native":
                native(run, identity)
            elif args.suite == "pair":
                run.check("pair", lambda step: pair(run, step))
            else:
                from controls import verify
                run.check("controls", lambda _: verify(run.root, managed_evidence))
            if args.suite not in ("pair", "controls"):
                def confirm_source(_):
                    current = run.source("-end")
                    require(all(current[key] == identity[key] for key in ("revision", "inputSha256")),
                            "sourceChangedDuringRun")
                run.check("source", confirm_source)
    except KeyboardInterrupt:
        run.exit_code = 130
    except (ValueError, KeyError, TypeError, OSError, StopIteration, IndexError) as error:
        def unhandled(_):
            raise error
        run.check("suite-setup-or-cleanup", unhandled)
    return run.finish()


if __name__ == "__main__":
    sys.exit(main())
