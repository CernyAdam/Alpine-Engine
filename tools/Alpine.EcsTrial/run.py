"""Run one E3 storage matrix and retain per-process evidence in an ignored directory."""

import argparse
import hashlib
import json
import os
import platform
import shutil
import statistics
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PROJECT = Path("tools/Alpine.EcsTrial")
DLL = PROJECT / "bin/Release/net10.0/Alpine.EcsTrial.dll"
DATASET = Path("docs/e3/examples/trial/v1.json")
CHECKPOINT = DATASET.parent.parent / "checkpoints/a08-conformance-v1.alpine"
CANDIDATES = ("owned16", "owned32", "owned64", "arch")
REPEATS = {"churn": 8, "movement": 32, "sparse": 64, "sets": 8, "queue": 4, "save": 3, "day": 1}
CONTROLS = {
    "omitted-work": ("movement", "Work count"),
    "changed-winner": ("day", "Winner differs at tick 1, station 1, dispatch 100011, seat 3"),
    "missing-metadata": ("movement", "Missing or changed metadata for trial.motion"),
}


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def evidence(sample):
    return {key: value for key, value in sample["evidence"].items() if key != "layouts"}


def require_equal(reference, actual, label):
    if reference != actual:
        fields = [key for key, value in reference.items() if actual.get(key) != value]
        raise RuntimeError(f"{label} differs in {', '.join(fields)}")


def record_child(dotnet, out, env, candidate, workload, population, repeats, workers, mode, control="none"):
    args = [dotnet, str(DLL), str(DATASET), candidate, workload, str(population), str(repeats),
            str(workers), control, mode]
    result = subprocess.run(args, cwd=ROOT, env=env, text=True, capture_output=True, check=False)
    record = {
        "command": ["dotnet", *args[1:]], "exitCode": result.returncode, "stderr": result.stderr,
        "sample": json.loads(result.stdout) if result.returncode == 0 else None,
    }
    if result.returncode != 0:
        record["stdout"] = result.stdout
    write_json(out, record)
    return record


def check_inputs(receipt, candidate, workload, population, repeats, workers, mode, dataset):
    if receipt["exitCode"] != 0:
        raise RuntimeError(f"{candidate} {workload} {population} exited {receipt['exitCode']}\n{receipt['stderr']}")
    sample = receipt["sample"]
    expected = {
        "schema": 1, "candidate": candidate, "workload": workload, "population": population,
        "repeats": repeats, "workers": workers, "mode": mode, "dataset": dataset["version"],
        "seed": dataset["seed"], "serverGc": False,
    }
    require_equal(expected, {key: sample.get(key) for key in expected}, "Sample inputs")
    if mode != "check" and not sample["timing"]:
        raise RuntimeError("Missing timing evidence")
    if workload != "verify" and not sample["evidence"]["metadataDigest"]:
        raise RuntimeError("Missing component metadata evidence")
    return sample


def preflight(dotnet, out, env, candidates, dataset):
    preflight_dir = out / "preflight"
    preflight_dir.mkdir()
    expected = {}
    for candidate in candidates:
        for workload in ("verify", *dataset["knownMicroCases"]):
            workers = 2 if workload == "verify" else 1
            receipt = record_child(dotnet, preflight_dir / f"{candidate}-{workload}.json", env,
                                   candidate, workload, 4, 1, workers, "check")
            sample = check_inputs(receipt, candidate, workload, 4, 1, workers, "check", dataset)
            result = evidence(sample)
            require_equal(expected.setdefault(workload, result), result, f"{candidate} preflight {workload}")
            known_result = result["work"] | {"stateDigest": result["stateDigest"], "queueDigest": result["queueDigest"]}
            for key, known in dataset["knownMicroCases"].get(workload, {}).items():
                if known_result.get(key) != known:
                    raise RuntimeError(f"{candidate} {workload} differs from known {key} {known}")
        for control, (workload, diagnosis) in CONTROLS.items():
            receipt = record_child(dotnet, preflight_dir / f"{candidate}-{control}.json", env, candidate,
                                   workload, 1000, 1, 3 if workload == "day" else 1, "check", control)
            if receipt["exitCode"] != 4 or receipt["stdout"] or diagnosis not in receipt["stderr"]:
                raise RuntimeError(f"{candidate} {control} did not reject as expected\n{receipt['stderr']}")
        print(f"{candidate} passed portable state, known results and three rejection controls", flush=True)


def summarize(samples):
    times = [sample["timing"]["milliseconds"] for sample in samples]
    return {
        "samples": len(samples), "medianMilliseconds": statistics.median(times),
        "minimumMilliseconds": min(times), "maximumMilliseconds": max(times),
        "medianAllocatedBytes": statistics.median(sample["timing"]["allocatedBytes"] for sample in samples),
        "medianRetainedHeapBytes": statistics.median(sample["timing"]["retainedHeapBytes"] for sample in samples),
        "medianWorkingSetBytes": statistics.median(sample["timing"]["medianWorkingSetBytes"] for sample in samples),
    }


def run_matrix(dotnet, out, env, candidates, matrix, dataset):
    raw = out / "samples"
    raw.mkdir()
    cells = [(size, workload) for size in (1000, 40000, 200000) for workload in REPEATS]
    if matrix == "smoke":
        cells = [(size, workload) for size, workload in cells
                 if size == 1000 or (size, workload) in ((40000, "day"), (200000, "save"))]
    groups = []
    for group_index, (size, workload) in enumerate(cells):
        group = raw / f"{size}-{workload}"
        group.mkdir()
        repeats = REPEATS[workload] if matrix == "decision" else 1
        workers = 3 if workload == "day" else 1
        samples = {candidate: [] for candidate in candidates}
        reference = None
        for run in range(5 if matrix == "decision" else 1):
            start = (group_index + run) % len(candidates)
            order = candidates[start:] + candidates[:start]
            if run % 2:
                order = (order[0], *reversed(order[1:]))
            for candidate in order:
                receipt = record_child(dotnet, group / f"{run + 1}-{candidate}.json", env,
                                       candidate, workload, size, repeats, workers, matrix)
                sample = check_inputs(receipt, candidate, workload, size, repeats, workers, matrix, dataset)
                actual = evidence(sample)
                if reference is None:
                    reference = actual
                require_equal(reference, actual, f"{candidate} {workload} {size} round {run + 1}")
                samples[candidate].append(sample)
        summaries = {candidate: summarize(runs) for candidate, runs in samples.items()}
        if workload == "day":
            fastest = min(item["medianMilliseconds"] for item in summaries.values())
            for item in summaries.values():
                item["timeRatioToFastest"] = item["medianMilliseconds"] / fastest
                if "arch" in summaries:
                    item["workingSetDifferenceFromArchBytes"] = (item["medianWorkingSetBytes"]
                                                                   - summaries["arch"]["medianWorkingSetBytes"])
        groups.append({"population": size, "workload": workload, "workers": workers,
                       "repeats": repeats, "evidence": reference, "candidates": summaries})
        print(f"{size} {workload}: {sum(map(len, samples.values()))} matching samples", flush=True)
    return groups


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--matrix", choices=("smoke", "decision"), required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--owned-only", action="store_true")
    parser.add_argument("--conditions", help="Native host hardware, power, thermal and other load observations")
    args = parser.parse_args()
    if args.matrix == "decision" and (args.owned_only or not args.conditions):
        parser.error("Decision runs require all candidates and recorded host conditions.")

    out = args.output.resolve()
    out.mkdir(parents=True, exist_ok=False)
    dotnet = shutil.which("dotnet")
    if dotnet is None:
        raise RuntimeError("dotnet must be on PATH.")
    env = dict(os.environ, DOTNET_gcServer="0", DOTNET_TieredCompilation="0")
    candidates = CANDIDATES[:-1] if args.owned_only else CANDIDATES
    found = tuple(subprocess.check_output([dotnet, str(DLL), "--candidates"], cwd=ROOT, env=env, text=True).split())
    if found != candidates:
        raise RuntimeError(f"Expected candidates {candidates}, built candidates {found}.")
    dataset = read_json(ROOT / DATASET)
    sources = subprocess.check_output(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard",
        "--", "src", PROJECT.as_posix(), "samples/Carriers", "Directory.Build.props", "Directory.Packages.props"],
        cwd=ROOT, text=True).split("\0")
    # Normalize line endings for source comparisons across checkouts.
    source_manifest = {path: hashlib.sha256((ROOT / path).read_bytes().replace(b"\r\n", b"\n")).hexdigest()
                       for path in sorted(set(sources)) if path and (ROOT / path).is_file()}
    write_json(out / "sources.json", source_manifest)
    inputs = [DATASET, CHECKPOINT, Path("global.json"), PROJECT / "Directory.Packages.props",
              PROJECT / ("packages.owned.lock.json" if args.owned_only else "packages.lock.json")]
    provenance = {
        "matrix": args.matrix, "system": platform.system(), "release": platform.release(),
        "machine": platform.machine(), "conditions": args.conditions, "candidates": candidates,
        "sdk": subprocess.check_output([dotnet, "--version"], cwd=ROOT, env=env, text=True).strip(),
        "revision": subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip(),
        "changes": subprocess.check_output(["git", "status", "--short", "--untracked-files=all"],
                                           cwd=ROOT, text=True).splitlines(),
        "inputDigests": {path.as_posix(): hashlib.sha256((ROOT / path).read_bytes().replace(b"\r\n", b"\n")).hexdigest()
                         if path.suffix != ".alpine" else digest(ROOT / path) for path in inputs},
        "sourceManifestDigest": digest(out / "sources.json"),
        "binaryDigests": {path.name: digest(path) for path in sorted((ROOT / DLL).parent.glob("*.dll"))},
        "tieredCompilation": False, "serverGc": False,
    }
    write_json(out / "inputs.json", provenance)
    preflight(dotnet, out, env, candidates, dataset)
    groups = run_matrix(dotnet, out, env, candidates, args.matrix, dataset)
    write_json(out / "summary.json", {
        "schema": 1, "decisionEligible": args.matrix == "decision", "groups": groups,
    })


if __name__ == "__main__":
    main()
