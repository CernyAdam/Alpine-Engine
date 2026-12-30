"""Validate E2 apphost records and retain portable graphics evidence."""
from pathlib import Path
import re
from uuid import UUID

from build import file_record, json_bytes, read_json
from rehearse import DRIVERS, HILLSIDE_MARKERS, event, verify_case

from process import require


PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
GPU_FIELDS = ("requestedDriver", "actualDriver", "adapter", "nativeValidation",
              "sdlDebugMode", "swapchainFormat")
WORK = ("draws", "instancedDraws", "triangles", "pipelineBinds", "uploadBytes")


def check_driver(row, target):
    require(row["target"] == target and row["requestedDriver"] == row["actualDriver"] == DRIVERS[target],
            "wrongNativeBackend")
    require(row["swapchainFormat"] != "unavailable", "missingSwapchainFormat")


def balanced(resources):
    require(resources and all(item["created"] == item["retired"] and item["outstanding"] == 0
                              for item in resources), "unbalancedResourceCounts")


def check_samples(samples, count, maximum_tolerance, default=0, *, region=False):
    require(len(samples) == count and len({sample["name"] for sample in samples}) == count,
            "incompleteSampleSet")
    for sample in samples:
        expected, actual = sample["expected"], sample["actual"]
        require(len(expected) == len(actual) == 4 and
                all(type(channel) is int and 0 <= channel <= 255 for channel in expected + actual),
                "invalidRgbaSample")
        error = max(abs(a - b) for a, b in zip(expected, actual, strict=True))
        bound = sample.get("tolerance", default)
        worst = sample.get("maxError", error)
        require(type(bound) is int and type(worst) is int and 0 <= error <= worst <= bound <= maximum_tolerance and
                (region or worst == error) and sample.get("passed", True),
                "sampleOutsideTolerance")


def check_captures(folder, names):
    require(len(names) == len(set(names)) and all(Path(name).name == name for name in names),
            "invalidCaptureReferences")
    require(set(names) == {path.name for path in folder.glob("*.png")}, "missingOrUnexpectedCapture")
    for name in names:
        with (folder / name).open("rb") as stream:
            require(stream.read(8) == PNG_SIGNATURE and stream.seek(-12, 2) > 8 and
                    stream.read() == bytes.fromhex("0000000049454e44ae426082"), "incompleteCapture")


def hillside_facts(capture):
    return {key: capture[key] for key in ("marker", "tick", "camera", "reversed", "depthControl",
                                           "candidates", "visible", "batches", "expected")} | {
        "actual": {key: capture["actual"][key] for key in WORK},
        "samples": [{key: sample[key] for key in ("name", "x", "y", "expected", "tolerance")}
                    for sample in capture["samples"]],
    }


def check_graphics(name, report, folder):
    if name in ("triangle", "a04-reload"):
        require(report["tolerance"] == 2, "unexpectedTriangleTolerance")
        check_samples(report["samples"], 5, 2, 2)
        require(report["maximumError"] == max(s["maxError"] for s in report["samples"]),
                "triangleErrorMismatch")
        if name == "triangle":
            check_captures(folder, ["triangle.png"])
            require(report["capture"] == "triangle.png", "missingTriangleCapture")
            return
        reload = report["reload"]
        require([c["phase"] for c in reload["captures"]] == ["before", "rejected", "accepted"],
                "incompleteReloadPhases")
        before, rejected, accepted = reload["captures"]
        for capture in reload["captures"]:
            check_samples(capture["samples"], 5, 2, 2)
        check_captures(folder, [before["file"], rejected["file"], accepted["file"]])
        rejection = reload["buildRejection"]
        require((rejection["binding"], rejection["expectedSlot"], rejection["observedSlot"],
                 rejection["candidatePublished"]) == ("TriangleColor", 0, 1, False) and
                rejected["replacement"]["accepted"] is False and
                accepted["replacement"]["accepted"] is True and
                before["pipeline"] == rejected["pipeline"] != accepted["pipeline"] and
                before["samples"] == rejected["samples"] != accepted["samples"] and
                (folder / before["file"]).read_bytes() == (folder / rejected["file"]).read_bytes() and
                reload["cache"]["live"] == 0 and reload["cache"]["retirements"] == 2,
                "reloadDidNotPreserveAndReplacePipeline")
    elif name == "a03-cube":
        require([c["phase"] for c in report["captures"]] == ["nearFirst", "farFirst", "mirrored", "control"],
                "incompleteCubePhases")
        names = []
        for capture in report["captures"]:
            require([p["name"] for p in capture["passes"]] == ["main", "inset"], "incompleteCubePasses")
            for view in capture["passes"]:
                evidence = view["evidence"]
                check_samples(evidence["swatches"], 2 if capture["phase"] == "control" else 5, 0)
                require(len(evidence["points"]) == 3 and
                        all(point["passed"] and point["staleRejected"] for point in evidence["points"]),
                        "failedCubePoint")
                names.append(view["image"])
        check_captures(folder, names)
    elif name == "a03-sphere":
        require([c["view"] for c in report["captures"]] == ["unlit", "sunRight", "sunLeft"],
                "incompleteSphereViews")
        for capture, count, tolerance in zip(report["captures"], (15, 8, 8), (2, 4, 4), strict=True):
            check_samples(capture["samples"], count, tolerance)
        check_captures(folder, ["calibration-source.png", *(c["image"] for c in report["captures"])])
    elif name.startswith("a03-chair") or name == "a03-wrong-anchor":
        captures = report["captures"]
        require([(c["tick"], c["width"], c["height"]) for c in captures] ==
                [(tick, w, h) for tick in (0, 24, 336) for w, h in ((768, 432), (544, 320))],
                "incompleteChairPoses")
        for capture in captures:
            check_samples(capture["swatches"], 10, 4)
            require({(a["instance"], a["name"]) for a in capture["anchors"]} ==
                    {(instance, anchor) for instance in ("chair", "mirror") for anchor in ("Body", "Grip")} and
                    all(a["passed"] == (name == "a03-chair" or a["name"] == "Body")
                        for a in capture["anchors"]), "unexpectedChairAnchorResult")
        check_captures(folder, [c["image"] for c in captures])
    else:
        captures = report["captures"]
        if name in ("hillside", "hillside-repeat"):
            require(tuple(c["marker"] for c in captures) == HILLSIDE_MARKERS and
                    [c["tick"] for c in captures] == [0, 0, 16, 0, 0, 16, 32, 48] and
                    report["seed"] == 10583568, "incompleteHillsideSequence")
        elif name == "hillside-stress":
            require([(c["marker"], c["tick"], c["visible"], c["actual"]["draws"]) for c in captures] ==
                    [("stress-grid", 0, 10000, 80)], "wrongStressWorkload")
        else:
            require([(c["marker"], c["tick"], c["image"], c["frame"]["deviceGeneration"]) for c in captures] ==
                    ([("orbit-west", 48, "original.png", 1), ("orbit-west", 48, "recreated.png", 2)]
                     if name == "a05-recover" else [("orbit-west", 48, "original.png", 1)]),
                    "incompleteRecoveryCaptures")
            require([entry["generation"] for entry in report["devices"]] == ([1, 2] if name == "a05-recover" else [1]),
                    "wrongRecoveryGenerations")
            if name == "a05-recover":
                original, recreated = captures
                require(all(original[key] == recreated[key] for key in ("samples", "rgbaSha256")) and
                        hillside_facts(original) == hillside_facts(recreated), "recreatedReadbackMismatch")
        for capture in captures:
            check_samples(capture["samples"], 11 if name == "hillside-stress" else 16, 6, region=True)
            require(capture["passed"] and re.fullmatch(r"[a-f0-9]{64}", capture["rgbaSha256"]) and
                    all(capture["expected"][key] == capture["actual"][key] for key in WORK),
                    "hillsideCountersMismatch")
        check_captures(folder, [c["image"] for c in captures])


def native_record(name, event_name, output, rows, expected, target, inventory):
    cycle = event(rows, "windowCycleEnded")
    op = UUID(cycle["operationId"])
    require(cycle["build"] == inventory["buildIdentity"] and
            cycle["opened"] == cycle["closed"] == 1 and
            cycle["outstandingOwnedHandles"] == {"windows": 0, "videoSubsystemReferences": 0},
            "nativeBuildOrWindowOwnershipMismatch")
    row = event(rows, "gpuProbe" if event_name == "gpuProbe" else "renderSummary")
    require(UUID(row["operationId"]) == op, "operationIdMismatch")
    check_driver(row, target)
    data = {"operationId": str(op), "device": {key: row[key] for key in GPU_FIELDS},
            "windowOwnership": cycle["outstandingOwnedHandles"]}
    if name == "resize":
        require(row["reason"] == "frameLimitReached" and row["presented"] > 0 and
                all(row[key] > 0 for key in ("resizeEvents", "minimizeEvents", "restoreEvents",
                                             "restoredPresentations", "surfaceRefreshes")) and
                row["skippedMinimized"] >= 2 and not row["outstandingOwnedResources"],
                "incompleteResizeRestore")
        balanced(row["resourceCounts"])
        data["render"] = {key: row[key] for key in ("attempts", "presented", "resizeEvents", "minimizeEvents",
                                                  "restoreEvents", "restoredPresentations", "surfaceRefreshes",
                                                  "skippedMinimized", "presentedSize", "resourceCounts",
                                                  "waitMilliseconds")}
        return data
    legacy = {}
    report = verify_case(name, event_name, output, rows, expected, target, legacy)
    if report is None:
        data["swapchain"] = {key: row[key] for key in ("drawable", "supportedShaderFormats",
                                                       "requestedShaderFormats", "outstandingOwnedHandles")
                             if key in row}
        return data
    source = output / legacy["summary"]
    require(UUID(report["operationId"]) == op and source.parent.name == op.hex, "staleCaptureReport")
    require(report["shaderKey"] == inventory["shader"]["key"], "unexpectedShaderFixture")
    if name in ("a03-chair", "a03-wrong-anchor", "hillside", "hillside-repeat") or name.startswith("a05-"):
        require(report["bundleSha256"] == inventory["content"]["sha256"], "unexpectedChairFixture")
    if "devices" in report:
        require(report["resources"] and all(item["outstanding"] == 0 and
                item["acquired"] == item["retired"] + item["retiredByDeviceTeardown"] and
                0 <= item["retiredByDeviceTeardown"] <= item["invalidated"] <= item["acquired"]
                for item in report["resources"]), "unbalancedRecoveryOwnership")
    else:
        balanced(report["resources"])
    if name == "a04-reload":
        require(report["reload"]["acceptedShaderKey"] == inventory["shader"]["reloadKey"],
                "unexpectedReplacementShader")
    check_graphics(name, report, source.parent)
    for key in ("summaryPath",):
        if key in report:
            require(Path(report[key]).resolve() == source.resolve(), "staleSummaryPath")
            del report[key]
    source.write_bytes(json_bytes(report))
    data["captureSummary"] = source.relative_to(output).as_posix()
    data["files"] = {p.relative_to(output).as_posix(): file_record(p)
                     for p in sorted(source.parent.iterdir()) if p.is_file()}
    return data
