"""E3 evidence predicates and checked fixtures."""
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import re
import shutil
import sys
from uuid import UUID
from xml.etree import ElementTree
from zipfile import ZipFile

from controls import rejected, timeout_control
from evidence import check_captures
from process import Failure, require

GATE = Path("docs/e1/examples/gate-reference.json")
CHECKPOINT = Path("docs/e3/examples/checkpoints/a08-conformance-v1.alpine")
CHECKPOINT_DIGEST = "29d96fcdd51cf90694a518932158bbd830660c3a3cbe961d53a264b5a9685bca"
DAY_EXPECTED = {
    "fast": (12, "c4d98abcae0ae0f246b4458cf1b651a9d180c4655f0ed4ef9e97170696cd2bf2",
             {"parties": 30, "people": 68, "boardedPeople": 18, "credits": 186,
              "dispatches": 10, "blockedDispatches": 2, "committedEvents": 15, "acceptedCommands": 39}),
    "full": (288, "708c5c6d87c078de606f33cb06a8b3696caf22bcb4825df5a2579a036360d748",
             {"parties": 582, "people": 1431, "boardedPeople": 653, "credits": 6813,
              "dispatches": 252, "blockedDispatches": 36, "committedEvents": 360, "acceptedCommands": 936}),
}
DAY_REVERSE = (25, 115, 40, 390, 1290)
VERIFICATION_ASSEMBLIES = {"alpine.ecstrial", "alpine.e3verify", "alpine.verify"}
TRIAL_PACKAGE_ASSEMBLIES = {"arch", "arch.lowlevel", "zeroallocjobscheduler", "collections.pooled",
                            "communitytoolkit.highperformance", "microsoft.extensions.objectpool"}
A06 = "A06RecycledSlotRejectsStaleHandleAndPreservesBothEntities"
SCENE = "ActivatedSceneRetainsAllFieldsAndLinksAcrossChunkBoundaries"
SAVE = "DepartureAtTickTenSurvivesReloadAndRetry"
PORTABLE = "PortableFixtureContinuesWithoutPriorIngress"
TEST_GROUPS = {"DependencyTests": 2, "WorldSchedulerTests": 1, "SceneDocumentTests": 1,
               "SceneActivationTests": 1, A06: 3, SCENE: 2, SAVE: 2}
A06_LINE = re.compile(r"A06 budget=(\d+) seed=(\d+) index=(\d+) expiredGeneration=(\d+) "
                      r"replacementGeneration=(\d+) movedNeighborIndex=(\d+) live=(\d+)")
SCENE_LINE = re.compile(r"A08 scene (\d+) -> (\d+) KiB: row capacities (\d+) -> (\d+), "
                        r"first filler \(chunk,row\) \((\d+),(\d+)\) -> \((\d+),(\d+)\), "
                        r"(\d+) -> (\d+) occupied chunks, (\d+)/900 filler rows moved, 12 scene nodes, 6 links\.")
HEX = re.compile(r"[a-f0-9]{64}")


def sha(path, *, normalize=False):
    if normalize:
        return hashlib.sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def json_sha(value):
    return hashlib.sha256(json.dumps(value, separators=(",", ":"), ensure_ascii=False,
                                     allow_nan=False).encode("utf-8")).hexdigest()


def record_file(path):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size > 0, "requiredArtifactMissing")
    return {"bytes": path.stat().st_size, "sha256": sha(path)}


def read(path):
    return json.loads(path.read_bytes())


def load_tool(root, folder, module):
    spec = importlib.util.spec_from_file_location(module, root / "tools" / folder / "run.py")
    loaded = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(loaded)
    return loaded


def trx_rows(path):
    tree = ElementTree.parse(path)
    rows = tree.findall(".//{*}UnitTestResult")
    definitions = {test.attrib["id"]: test.find("{*}TestMethod").attrib
                   for test in tree.findall(".//{*}UnitTest")}
    return tree, rows, definitions


def executed_tests(path, required):
    require(path.is_file(), "noTestReceipt")
    tree, rows, definitions = trx_rows(path)
    counters = tree.find(".//{*}Counters").attrib
    counts = {"total": int(counters["total"]), "executed": int(counters["executed"]),
              "pass": int(counters["passed"]), "fail": int(counters["failed"]),
              "skipped": int(counters.get("notExecuted", 0))}
    require(counts["pass"] > 0, "noTestsRan")
    require(counts["total"] == counts["executed"] == counts["pass"] == len(rows) and
            not counts["fail"] and not counts["skipped"] and
            all(row.attrib["outcome"] == "Passed" for row in rows), "incompleteManagedTestRun")
    observed = dict.fromkeys(required, 0)
    for row in rows:
        test = definitions[row.attrib["testId"]]
        for group in (test["className"].split(".")[-1], test["name"]):
            if group in observed:
                observed[group] += 1
    require(all(observed[group] >= count for group, count in required.items()), "requiredManagedTestMissing")
    return counts, observed


def dotnet_tests(run, name, filters=(), *, additions=None, expected=0):
    folder = run.out / "tests" / name
    folder.mkdir(parents=True)
    args = ["test", "tests/Alpine.Tests/Alpine.Tests.csproj", "-c", "Release", "--no-build",
            *run.msbuild, "--results-directory", folder, "--logger", "trx;LogFileName=results.trx"]
    if filters:
        args += ["--filter", "|".join(f"FullyQualifiedName~{group}" for group in filters)]
    run.command(name, [*args, "--", "RunConfiguration.TreatNoTestsAsError=true"], 120,
                environment=run.env | (additions or {}), expected=expected)
    return folder / "results.trx"


def layout_facts(text):
    rows = []
    for line in SCENE_LINE.findall(text):
        source, target, old_cap, new_cap, c1, r1, c2, r2, old_chunks, new_chunks, moved = map(int, line)
        require(old_cap != new_cap and old_chunks != new_chunks and (c1, r1) != (c2, r2) and
                0 < moved <= 900, "unchangedMeasuredLayout")
        rows.append({"fromKiB": source, "toKiB": target, "capacity": [old_cap, new_cap],
                     "firstPlacement": [[c1, r1], [c2, r2]], "occupiedChunks": [old_chunks, new_chunks],
                     "moved": moved, "fillerRows": 900, "nodes": 12, "links": 6})
    require(sorted((row["fromKiB"], row["toKiB"]) for row in rows) == [(16, 64), (64, 16)],
            "missingMeasuredLayouts")
    return sorted(rows, key=lambda row: row["fromKiB"])


def test_run(run, *, full):
    required = TEST_GROUPS | ({"EntireRemainingDayJournalAndStateMatchAfterMiddayReload": 1,
                               "CarrierSampleTests": 1, "WorldCheckpointTests": 1} if full else {})
    path = dotnet_tests(run, "managed", () if full else tuple(required))
    counts, groups = executed_tests(path, required)
    _, rows, _ = trx_rows(path)
    text = "\n".join(row.text or "" for test in rows for row in test.findall(".//{*}StdOut"))
    a06 = [list(map(int, row)) for row in A06_LINE.findall(text)]
    require(sorted(a06) == [[budget, 41002, 0, 1, 2, 1, 2] for budget in (16384, 32768, 65536)],
            "missingA06LifetimeEvidence")
    keys = ("budget", "seed", "index", "expiredGeneration", "replacementGeneration", "movedNeighborIndex", "live")
    return {"expectedMinimumByGroup": required, "testCounts": counts, "observedByGroup": groups,
            "a06": [dict(zip(keys, row, strict=True)) for row in sorted(a06)], "a08Layouts": layout_facts(text),
            "files": run.files(path)}


def player_boundary(run):
    result = {}
    for name in ("Alpine.Headless", "Alpine.Desktop"):
        folder = run.assembly(name).parent
        manifest = folder / (name + ".deps.json")
        deps = read(manifest)
        entries = deps["libraries"]
        lock = read(run.root / "src" / name / "packages.lock.json")["dependencies"]
        allowed = {f"{package}/{item['resolved']}".lower() for framework in lock.values()
                   for package, item in framework.items() if item["type"] != "Project"}
        unexpected = {item for item, metadata in entries.items() if metadata["type"] == "package"
                      and item.lower() not in allowed}
        target = deps["targets"][deps["runtimeTarget"]["name"]]
        runtime_assemblies = {Path(path).stem.lower() for item, assets in target.items() if item.lower() in allowed
                              for kind in ("runtime", "runtimeTargets") for path in assets.get(kind, {})}
        forbidden = VERIFICATION_ASSEMBLIES | (TRIAL_PACKAGE_ASSEMBLIES - runtime_assemblies)
        leaked = {path.stem.lower() for path in folder.rglob("*.dll")} & forbidden
        require(not unexpected and not leaked and all(item.split("/")[0].lower() not in forbidden
                                                       for item in entries), "trialDependenciesInPlayer")
        result[name] = {"libraries": sorted(entries), "files": run.files(manifest)}
    return result


def day_report(run, scenario, label, workers, reverse=False, irregular=False, reference=None, expected=0):
    args = [run.assembly("Alpine.Headless"), "--day", scenario, "--workers", str(workers)]
    if reverse:
        args.append("--reverse")
    if irregular:
        args.append("--irregular-frames")
    if reference:
        args += ["--expect", reference]
    logs = run.command(label, args, 45, expected=expected)
    if expected:
        return logs
    path = run.out / f"{label}.json"
    shutil.copyfile(logs / "stdout.log", path)
    result = read(path)
    work, outcome = result["execution"], result["outcome"]
    ticks, digest, totals = DAY_EXPECTED[scenario]
    require(result["schema"] == 1 and outcome["input"]["scenario"] == scenario and
            (outcome["input"]["worldSeed"], outcome["input"]["arrivalSeed"], outcome["input"]["ticks"])
            == (41007, 7007, ticks), "wrongDayInputs")
    if run.target:
        require((work["platform"], work["architecture"], work["osArchitecture"]) ==
                (run.target, run.arch, run.arch), "wrongHeadlessProcessArchitecture")
    order = work["stagingOrder"] if reverse else sorted(work["stagingOrder"])
    expected_order = list(range(workers - 1, -1, -1) if reverse else range(workers))
    require((work["workerLimit"], work["peakConcurrentJobs"], work["observedThreads"],
             work["decisionJobs"], work["completionProbeTick"]) == (workers, workers, workers, ticks * workers, 1) and
            work["reversed"] is reverse and order == expected_order and
            work["frameMilliseconds"] == (list(DAY_REVERSE) if irregular else []) and
            (work["frameCount"] > 0 if irregular else work["frameCount"] == 0),
            "wrongDayWorkerOrFrameWork")
    trace = outcome["trace"]
    require([row["tick"] for row in trace] == list(range(ticks + 1)) and trace[-1]["checkpoint"] and
            sum(len(row["events"]) for row in trace) == totals["committedEvents"] and
            all(outcome["totals"][key] == value for key, value in totals.items()), "wrongDayCounts")
    first = trace[1]["events"][0]["event"]
    winner = first["assignments"][1]
    require((first["station"], first["command"], winner["party"], winner["firstSeat"], winner["seats"]) ==
            (1, 100011, 20, 3, 1), "wrongFirstSeatWinner")
    closure = [(event["event"]["kind"], event["event"]["command"]) for event in trace[4]["events"]]
    require(closure[:2] == [("closed", 200004), ("blocked", 100041)] and
            trace[4]["events"][2]["event"]["assignments"][0]["party"] == 30, "wrongClosureDispatch")
    require(json_sha(outcome) == digest, "dayCanonicalOutcomeDiffers")
    return path, result


def day(run, *, full):
    scenario = "full" if full else "fast"
    cases = [(1, False, False)]
    cases += [(3, False, False), (3, True, False), (3, True, True), (1, False, True)] if full else [(3, True, True)]
    reference = None
    samples = []
    for index, (workers, reverse, irregular) in enumerate(cases, 1):
        path, report = day_report(run, scenario, f"{scenario}-day-{index}", workers, reverse, irregular, reference)
        if reference is None:
            reference, outcome = path, report["outcome"]
        require(report["outcome"] == outcome, "dayDiscreteParityMismatch")
        samples.append({"execution": report["execution"], "files": run.files(path)})
    ticks, digest, totals = DAY_EXPECTED[scenario]
    return {"scenario": scenario, "worldSeed": 41007, "arrivalSeed": 7007, "ticks": ticks,
            "expectedOutcomeSha256": digest, "actualOutcomeSha256": json_sha(outcome), "expectedTotals": totals,
            "actualTotals": outcome["totals"], "firstSeatWinner": 20, "closureTick": 4,
            "samples": samples}


def portable_receipt(path, save):
    data = read(path)
    require((data["schema"], data["worldSeed"], data["loadedTick"], data["completedTick"],
             data["checkpointSha256"]) == (1, 41007, 11, 20, sha(save)), "wrongCheckpointInputOrTicks")
    journal = data["journal"]
    require((journal["tick"], journal["sequence"], journal["command"]) == (10, 1, 9001) and
            [(item["party"], item["firstSeat"], item["seats"]) for item in journal["assignments"]] ==
            [(10, 1, 1), (20, 2, 1), (30, 3, 1)] and
            all(HEX.fullmatch(data[key]) for key in ("journalPayloadSha256", "finalStateSha256")),
            "wrongCheckpointContinuation")
    return data


def portable_state(receipt):
    return {key: value for key, value in receipt.items() if key != "checkpointSha256"}


def checkpoint(run, *, local):
    label = "local" if local else "portable"
    save = run.out / f"{label}.alpine"
    receipt = run.out / f"{label}-continuation.json"
    if local:
        test = dotnet_tests(run, "generate-local-save", (SAVE,), additions={"ALPINE_A08_FIXTURE_OUTPUT": str(save)})
        executed_tests(test, {SAVE: 2})
    else:
        source = run.args.checkpoint or run.root / CHECKPOINT
        shutil.copyfile(source, save)
        if not run.args.checkpoint:
            require(sha(save) == CHECKPOINT_DIGEST, "wrongTrackedCheckpointDigest")
    trx = dotnet_tests(run, f"reload-{label}", (PORTABLE,), additions={
        "ALPINE_A08_FIXTURE_INPUT": str(save), "ALPINE_A08_RECEIPT_OUTPUT": str(receipt)})
    counts, _ = executed_tests(trx, {PORTABLE: 1})
    data = portable_receipt(receipt, save)
    if local:
        require(portable_state(data) == portable_state(read(run.out / "portable-continuation.json")),
                "localAndPortableContinuationDiffer")
    return {"inputKind": "localSave" if local else "supplied" if run.args.checkpoint else "tracked",
            "expected": {"loadedTick": 11, "completedTick": 20, "dispatch": 9001, "waitingParty": 40,
                         "destinationKiB": 64, "reverseAllocation": True},
            "actual": data, "testCounts": counts, "files": run.files(save, receipt, trx)}


def vector_error(first, second, axes):
    require(all(math.isfinite(point[axis]) for point in (first, second) for axis in axes),
            "invalidTransform")
    return math.dist([first[axis] for axis in axes], [second[axis] for axis in axes])


def carrier_comparison(legacy, baseline, continued, label):
    # Reuse E3-11's exact committed journal, marker, layout and ownership comparisons.
    try:
        oracle_errors = legacy.compare(baseline, continued, label)
    except ValueError as error:
        raise Failure("carrierMarkerLayoutOrLeaseMismatch") from error
    maximum = 0.0
    for first, second in zip(baseline["markers"], continued["markers"], strict=True):
        previous = {"after-reload": None, "third-dispatch": 18}.get(first["marker"], first["previousViewTick"])
        require((second["previousViewTick"], second["alpha"]) == (previous, first["alpha"]),
                "carrierViewSamplingDiffers")
        require(len(first["poses"]) == len(second["poses"]) == 3, "missingCarrierPoses")
        for a, b in zip(first["poses"], second["poses"], strict=True):
            require((a["carrier"], a["rider"]) == (b["carrier"], b["rider"]), "carrierPoseIdentityDiffers")
            for key, exists in (("body", True), ("socket", a["rider"] is not None)):
                require((a[key] is not None) == (b[key] is not None) == exists, "missingCarrierTransform")
                if exists:
                    maximum = max(maximum, vector_error(a[key], b[key], "xyz"))
    require(maximum <= 0.00001, "carrierTransformsExceedTolerance")
    return {"poseToleranceMeters": 0.00001, "maximumCrossRunErrorMeters": maximum,
            "maximumOracleErrorsMeters": oracle_errors,
            "committedSha256": json_sha([marker["committed"] for marker in continued["markers"]]),
            "initialLayout": continued["initialLayout"], "reloadedLayout": continued["reloadedLayout"]}


def carrier_cpu(run):
    headless = run.assembly("Alpine.Headless")
    save = run.out / "carrier-mid-ride.alpine"
    paths = []
    for label, args in (("carrier-reference", []), ("carrier-continued", ["--checkpoint", save])):
        logs = run.command(label, [headless, "--carriers", *args], 45)
        path = run.out / f"{label}.json"
        shutil.copyfile(logs / "stdout.log", path)
        paths.append(path)
    legacy = load_tool(run.root, "Alpine.Carriers", "carrier_verifier")
    result = carrier_comparison(legacy, *(read(path) for path in paths), "Headless")
    return result | {"fixtureVersion": 1, "seed": 41011, "markers": legacy.MARKERS,
                     "files": run.files(*paths, save)}


def diagnostic(path, name):
    lines = path.read_text(encoding="utf-8").splitlines()
    events = [json.loads(line) for line in lines if line.startswith("{")]
    found = [row for row in events if row.get("event") == name]
    require(len(found) == 1, "missingOrDuplicateDesktopEvent")
    return found[0]


def verify_carrier_capture_files(folder, names):
    # This validates completeness and the PNG envelope, including the terminal IEND chunk.
    check_captures(folder, names)
    return [folder / name for name in names]


def rgba_digest(path):
    import struct
    import zlib

    data = path.read_bytes()
    chunks, offset, complete = [], 8, False
    while offset + 12 <= len(data):
        size, kind = struct.unpack_from(">I4s", data, offset)
        end = offset + size + 8
        require(end + 4 <= len(data) and zlib.crc32(data[offset + 4:end]) ==
                struct.unpack_from(">I", data, end)[0], "invalidCarrierPng")
        payload = data[offset + 8:end]
        if kind == b"IHDR":
            require(offset == 8 and payload == struct.pack(">IIBBBBB", 960, 544, 8, 6, 0, 0, 0),
                    "wrongCarrierCaptureFormat")
        if kind == b"IDAT":
            chunks.append(payload)
        if kind == b"IEND":
            complete = end + 4 == len(data)
            break
        offset = end + 4
    require(complete and chunks, "incompleteCarrierPng")
    stride = 960 * 4 + 1
    stream = zlib.decompressobj()
    try:
        decoded = stream.decompress(b"".join(chunks), stride * 544 + 1)
    except zlib.error as error:
        raise Failure("invalidCarrierRgba") from error
    require(stream.eof and len(decoded) == stride * 544 and not any(decoded[::stride]), "invalidCarrierRgba")
    digest = hashlib.sha256()
    for start in range(0, len(decoded), stride):
        digest.update(decoded[start + 1:start + stride])
    return digest.hexdigest()


def native(run):
    require(run.target and run.arch, "nativeTargetRequired")
    baseline = read(run.out / "carrier-reference.json")
    legacy = load_tool(run.root, "Alpine.Carriers", "carrier_verifier")
    desktop = run.assembly("Alpine.Desktop")
    driver = {"osx-arm64": "metal", "win-x64": "direct3d12"}[run.target]
    shaders = (run.args.shader_dir or run.root / "artifacts/shaders" / run.target).resolve()
    chair = (run.args.chair_bundle or run.root /
             "artifacts/rigid/461daa4a-9c38-4490-90a0-169a5e282520.rigid").resolve()
    pointer = read(shaders / "current.json")
    key = pointer["key"]
    require(HEX.fullmatch(key) and pointer["target"] == run.target and
            pointer["manifest"] == f"sets/{key}/manifest.json", "wrongNativeShaderTarget")
    shader = shaders / pointer["manifest"]
    shader_manifest = read(shader)
    require(shader_manifest["inputs"] and all(
        sha(run.root / "shaders" / item["path"], normalize=True) == item["sha256"]
        for item in shader_manifest["inputs"]), "staleNativeShaderInputs")
    shader_sha, chair_sha = sha(shader), sha(chair)
    fixture = run.root / "content/fixtures/chair"
    with ZipFile(chair) as bundle:
        manifest = json.loads(bundle.read("manifest.json"))
    require((manifest["sourceSha256"], manifest["sidecarSha256"]) ==
            (sha(fixture / "chair.glb"), sha(fixture / "chair.asset.json")), "staleNativeChairInputs")

    logs = run.command("desktop-architecture", [desktop, "--diagnostics"], 30, cwd=run.out)
    diagnostics = diagnostic(logs / "stderr.log", "sdlNativeProbe")
    require((diagnostics["target"], diagnostics["processArchitecture"], diagnostics["osArchitecture"]) ==
            (run.target, run.arch, run.arch) and diagnostics["nativeVersion"] == diagnostics["expectedNativeVersion"],
            "wrongNativeDesktopArchitectureOrSDL")
    logs = run.command("desktop-carriers", [desktop, "--carriers-probe", "--shader-dir", shaders,
                                            "--chair-bundle", chair], 90, cwd=run.out, environment=run.gui)
    stderr = logs / "stderr.log"
    summary = diagnostic(stderr, "carrierSummary")
    report = summary["report"]
    cycle = diagnostic(stderr, "windowCycleEnded")
    render = diagnostic(stderr, "renderSummary")
    require(report["passed"] and report["target"] == run.target and report["device"]["driver"] == driver and
            render["requestedDriver"] == render["actualDriver"] == driver and
            render["swapchainFormat"] != "unavailable" and
            report["operationId"] == cycle["operationId"] == render["operationId"] and
            cycle["build"] == diagnostics["build"] and (cycle["opened"], cycle["closed"]) == (1, 1) and
            all(value == 0 for value in cycle["outstandingOwnedHandles"].values()), "nativeOperationOrBackendMismatch")
    require((report["shaderKey"], report["shaderManifestSha256"], report["chairBundleSha256"],
             report["hillsideSeed"]) == (key, shader_sha, chair_sha, 10583568), "staleNativeFixture")
    folder = run.out / "artifacts/e3-11/carriers" / UUID(report["evidenceId"]).hex
    summary_path = folder / "summary.json"
    require(read(summary_path) == report, "staleNativeReport")
    files = [summary_path, folder / "mid-ride.alpine"]
    comparison = carrier_comparison(legacy, baseline, report["simulation"], "Desktop")
    names = [f"{marker}.png" for marker in legacy.MARKERS]
    captures = report["captures"]
    require([(frame["marker"], frame["tick"], frame["image"]) for frame in captures] ==
            [(name, tick, f"{name}.png") for name, tick in legacy.MARKERS.items()], "incompleteNativeMarkers")
    files += verify_carrier_capture_files(folder, names)
    require(report["resizeEvents"] > 0 and report["resizedDrawable"]["hasArea"] and
            report["simulation"]["forcedStallMilliseconds"] >= 100 and not report["outstandingOwnedResources"] and
            any(owner["kind"] == "readback" and owner["outstanding"] > 0 for owner in report["gpuOwnersAtClose"]) and
            report["resources"] and all(resource["outstanding"] == 0 and resource["created"] == resource["retired"]
                                        for resource in report["resources"]), "missingNativeResizeStallOrOwnership")
    hashes = {}
    max_grip, max_fabric = 0, 0
    for frame, marker in zip(captures, report["simulation"]["markers"], strict=True):
        assignments = marker["committed"]["assignments"]
        occupied = [(row["carrier"], row["rider"]) for row in assignments if row["rider"] is not None]
        work = frame["work"]
        require((work["draws"], work["instancedDraws"], work["pipelineBinds"], work["uploadBytes"],
                 work["triangles"], frame["expectedTriangles"]) ==
                (4, 3, 3, 32 * (3 + len(occupied)), 3300 + 2 * len(occupied), 3300 + 2 * len(occupied)),
                "wrongCarrierWorkload")
        require([(row["carrier"], row["rider"]) for row in frame["sockets"]] == occupied and
                [row["name"] for row in frame["fabric"]] == [row["carrier"] for row in assignments],
                "missingNativeImageWitness")
        for sample in frame["sockets"]:
            error = vector_error(sample["expected"], sample["observed"], "xy")
            require(sample["passed"] and sample["pixels"] > 0 and error <= 0.85 and
                    math.isclose(error, sample["errorPixels"], abs_tol=0.00001), "socketOutsidePixelTolerance")
            max_grip = max(max_grip, error)
        for sample in frame["fabric"]:
            error = max(abs(a - b) for a, b in zip(sample["actual"], sample["expected"], strict=True))
            require(error == sample["maxError"] <= sample["tolerance"] == 4, "fabricOutsideColorTolerance")
            max_fabric = max(max_fabric, error)
        actual = rgba_digest(folder / frame["image"])
        require(actual == frame["rgbaSha256"], "staleOrChangedCarrierPng")
        hashes[frame["marker"]] = actual
    require(hashes["midpoint"] == hashes["stop-start"] == hashes["stop-hold"] != hashes["resumed"],
            "carrierStopOrResumePixelsDiffer")
    return comparison | {"markers": legacy.MARKERS, "driver": driver, "device": report["device"],
                         "operationId": report["operationId"], "architecture": diagnostics["processArchitecture"],
                         "osArchitecture": diagnostics["osArchitecture"], "sdlVersion": diagnostics["nativeVersion"],
                         "shaderToolVersions": {
                             name: {key: info[key] for key in ("version", "release", "revision") if key in info}
                             for name, info in shader_manifest["tools"].items()},
                         "shaderSha256": shader_sha, "chairSha256": chair_sha, "socketTolerancePixels": 0.85,
                         "fabricToleranceCodes": 4, "maxSocketErrorPixels": max_grip,
                         "maxFabricErrorCodes": max_fabric, "rgbaSha256": hashes, "files": run.files(*files)}


def trial(run):
    tool = load_tool(run.root, "Alpine.EcsTrial", "storage_trial")
    out = run.out / "trial"
    out.mkdir()
    args = run.args
    env = run.env | {"DOTNET_gcServer": "0", "DOTNET_TieredCompilation": "0"}
    candidates = tool.CANDIDATES[:-1] if args.owned_only else tool.CANDIDATES
    dll = run.assembly("Alpine.EcsTrial")
    logs = run.command("trial-candidates", [dll, "--candidates"], 30, environment=env)
    require(tuple((logs / "stdout.log").read_text(encoding="utf-8").split()) == candidates,
            "missingTrialCandidate")
    dataset = read(run.root / tool.DATASET)
    require(sha(run.root / tool.CHECKPOINT) == dataset["checkpointDigest"], "wrongTrialPortableCheckpoint")
    if args.conditions:
        require(args.conditions.is_file() and args.conditions.stat().st_size > 0, "missingHostConditions")
        notes = run.out / "conditions.private.txt"
        shutil.copyfile(args.conditions, notes)
        note = run.files(notes)
    else:
        note = None
    target = run.target, run.arch
    tool.preflight(run.dotnet, out, env, candidates, dataset, dll=dll, target=target)
    groups = tool.run_matrix(run.dotnet, out, env, candidates, args.matrix, dataset, dll=dll, target=target)
    tool.verify_inventory(out, candidates, args.matrix)
    expected = {"preflight": len(candidates) * (1 + len(tool.MICRO)),
                "rejections": len(candidates) * len(tool.CONTROLS),
                "samples": len(tool.matrix_cells(args.matrix)) * len(candidates) * (5 if args.matrix == "decision" else 1)}
    receipts = sorted(out.rglob("*.json"))
    runtimes = sorted({sample["sample"]["runtime"] for path in receipts if (sample := read(path))["sample"]})
    actual = {"preflight": len(list((out / "preflight").glob("*.json"))) - expected["rejections"],
              "rejections": expected["rejections"], "samples": len(list((out / "samples").rglob("*.json")))}
    layouts = {}
    for candidate in candidates:
        sample = read(out / "samples/1000-movement" / f"1-{candidate}.json")["sample"]
        layouts[candidate] = sample["evidence"]["layouts"]
    owned_layouts = {json_sha(layouts[name]) for name in candidates if name.startswith("owned")}
    require(len(owned_layouts) == 3 and expected == actual, "missingTrialCasesOrDistinctLayouts")
    return {"matrix": args.matrix, "decisionEligible": args.matrix == "decision", "privateConditions": note,
            "candidates": candidates, "target": run.target, "processArchitecture": run.arch, "runtimes": runtimes,
            "skippedCandidates": sorted(set(tool.CANDIDATES) - set(candidates)), "observedMovementLayouts": layouts,
            "seed": dataset["seed"], "datasetVersion": dataset["version"], "expectedCases": expected, "actualCases": actual,
            "tieredCompilation": False, "serverGc": False, "groups": groups, "files": run.files(*receipts)}


def controls(run):
    result = {}
    no_tests = dotnet_tests(run, "zero-tests", ("E3VerifierIntentionallyMissingTest",), expected=1)
    if no_tests.exists():
        rejected(lambda: executed_tests(no_tests, {}), "noTestsRan")
    zero_logs = run.out / "commands/zero-tests"
    console = (zero_logs / "stdout.log").read_text(encoding="utf-8")
    require("E3VerifierIntentionallyMissingTest" in console or no_tests.is_file(), "wrongZeroTestFailure")
    result["zeroTests"] = {"expectedExitCode": 1, "actualExitCode": 1, "testCounts": {"executed": 0}}

    reference, report = day_report(run, "full", "wrong-winner-reference", 1)
    require(reference.is_file(), "missingWinnerControlReference")
    report["outcome"]["trace"][1]["events"][0]["event"]["assignments"][1]["party"] = 30
    wrong = run.json("wrong-winner.json", report)
    logs = day_report(run, "full", "wrong-winner", 3, True, True, wrong, expected=4)
    require("tick 1, resource station/1, event 100011" in (error := (logs / "stderr.log").read_text(encoding="utf-8")) and
            "Expected party 30 at seat 3" in error and "actual party 20 at seat 3" in error and
            not (logs / "stdout.log").stat().st_size, "wrongWinnerControlFailure")
    result["wrongSeatWinner"] = {"expectedExitCode": 4, "actualExitCode": 4, "tick": 1,
                                 "dispatch": 100011, "seat": 3, "files": run.files(wrong)}

    unchanged = dotnet_tests(run, "unchanged-layout", (SCENE,), expected=1,
                             additions={"ALPINE_A08_UNCHANGED_LAYOUT_CONTROL": "1"})
    _, rows, _ = trx_rows(unchanged)
    require(len(rows) == 2 and all(row.attrib["outcome"] == "Failed" and
            "A08 measured chunk capacity did not change." in row.find(".//{*}Message").text
            for row in rows), "wrongUnchangedLayoutControlFailure")
    result["unchangedLayout"] = {"expectedExitCode": 1, "actualExitCode": 1, "failedLayoutCases": 2,
                                 "files": run.files(unchanged)}

    tool = load_tool(run.root, "Alpine.EcsTrial", "storage_trial")
    scratch = run.out / "Disposable Trial Receipts"
    candidates = ("owned16",)
    filenames = [f"preflight/owned16-{name}.json" for name in ("verify", *tool.MICRO, *tool.CONTROLS)]
    filenames += [f"samples/{size}-{name}/1-owned16.json" for size, name in tool.matrix_cells("smoke")]
    for name in filenames:
        path = scratch / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("{}\n", encoding="utf-8")
    tool.verify_inventory(scratch, candidates, "smoke")
    (scratch / "samples/1000-movement/1-owned16.json").unlink()

    capture = run.out / "Disposable Native Captures"
    capture.mkdir()
    scripts = {
        "missingTrialCase": ("load_tool(Path(sys.argv[2]), 'Alpine.EcsTrial', 'storage_trial')"
                             ".verify_inventory(Path(sys.argv[3]), ('owned16',), 'smoke')",
                             scratch, "missingOrUnexpectedTrialReceipt"),
        "missingCapture": ("verify_carrier_capture_files(Path(sys.argv[3]), ['departure.png'])",
                           capture, "missingOrUnexpectedCapture"),
    }
    for name, (action, folder, reason) in scripts.items():
        script = ("import sys\nfrom pathlib import Path\nsys.path[:0] = "
                  "[sys.argv[1], *(str(Path(sys.argv[2]) / 'tools' / name) for name in "
                  "('Alpine.E2Verify', 'Alpine.Package'))]\n"
                  "from checks import load_tool, verify_carrier_capture_files\nfrom process import Failure\n"
                  f"try:\n    {action}\nexcept Failure as error:\n"
                  "    print(error, file=sys.stderr)\n    sys.exit(error.exit_code)\n")
        logs = run.command(name, ["-c", script, Path(__file__).parent, run.root, folder], 20,
                           expected=1, executable=sys.executable)
        require((logs / "stderr.log").read_text(encoding="utf-8").strip() == reason, "wrongEvidenceControlFailure")
        result[name] = {"expectedExitCode": 1, "actualExitCode": 1, "reason": reason}
    result["timeout"] = timeout_control(run.out)
    return result


def verified_file(summary_path, files, name):
    require(name in files, "missingPairArtifactReference")
    folder = summary_path.parent.resolve()
    path = folder / name
    require(path.resolve().is_relative_to(folder) and record_file(path) == files[name], "stalePairArtifact")
    return path


def pair_receipt(summary_path, target):
    summary = read(summary_path)
    require(summary["schema"] == 1 and summary["suite"] in ("fast", "production") and
            summary["target"] == target and summary["exitCode"] == 0, "wrongPairSummary")
    source = verified_file(summary_path, summary["sourceManifest"], "sources.json")
    step = summary["checks"]["portableCheckpoint"]
    require(step["status"] == "pass", "missingPairPortableCheck")
    files = step["evidence"]["files"]
    save = verified_file(summary_path, files, "portable.alpine")
    receipt = verified_file(summary_path, files, "portable-continuation.json")
    trx = verified_file(summary_path, files, "tests/reload-portable/results.trx")
    executed_tests(trx, {PORTABLE: 1})
    data = portable_receipt(receipt, save)
    require(data == step["evidence"]["actual"], "stalePairContinuation")
    day = summary["checks"]["shortDay"]["evidence"]
    arch = "Arm64" if target == "osx-arm64" else "X64"
    require(len(day["samples"]) == 2, "missingPairDayArtifact")
    for sample, workers in zip(day["samples"], (1, 3), strict=True):
        require(len(sample["files"]) == 1, "missingPairDayArtifact")
        name, = sample["files"]
        observed = read(verified_file(summary_path, sample["files"], name))
        require((observed["execution"]["platform"], observed["execution"]["architecture"],
                 observed["execution"]["osArchitecture"]) == (target, arch, arch) and
                observed["execution"]["observedThreads"] == workers and
                json_sha(observed["outcome"]) == day["actualOutcomeSha256"] == DAY_EXPECTED["fast"][1],
                "stalePairDayResult")
    return {"suite": summary["suite"], "revision": summary["revision"], "sourceSha256": sha(source),
            "sdk": summary["tools"]["dotnetSdk"], "portable": data, "shortDaySha256": day["actualOutcomeSha256"]}


def pair(run):
    mac = pair_receipt(run.args.mac, "osx-arm64")
    windows = pair_receipt(run.args.windows, "win-x64")
    require(mac == windows, "crossHostInputsOrContinuationDiffer")
    return {"matched": mac, "macSummarySha256": sha(run.args.mac), "windowsSummarySha256": sha(run.args.windows)}
