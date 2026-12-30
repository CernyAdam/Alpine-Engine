#!/usr/bin/env python3
"""Exercise the offline shader cooker with real compilers in fresh ignored directories."""

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

from cook import ROOT, TARGETS, TOOL_DIR


def published(output, target):
    directory = output / target
    pointer = (directory / "current.json").read_bytes()
    manifest_file = directory / json.loads(pointer)["manifest"]
    manifest = json.loads(manifest_file.read_bytes())
    expected = {"manifest.json", *(stage["artifact"] for stage in manifest["shaders"])}
    payload = {file.name: file.read_bytes() for file in manifest_file.parent.iterdir()}
    if payload.keys() != expected:
        raise RuntimeError(f"unexpected file inventory in {manifest_file.parent}")
    return pointer, payload


def verify(args, work):
    source = work / "source files"
    shutil.copytree(ROOT / "shaders", source)
    first, second = work / "clean-a", work / "clean-b"
    command = [sys.executable, str(TOOL_DIR / "cook.py"), "--target", args.target,
               "--source-dir", str(source), "--dxc", args.dxc, "--spirv-cross", args.spirv_cross]

    def run(label, output=first, error_parts=(), extra=()):
        result = subprocess.run([*command, "--output", str(output), *extra], cwd=ROOT, timeout=120,
                                capture_output=True, encoding="utf-8", errors="replace")
        (work / f"{label}.log").write_text(result.stdout + result.stderr, encoding="utf-8")
        expected = 1 if error_parts else 0
        if result.returncode != expected or any(part not in result.stderr for part in error_parts):
            raise RuntimeError(f"{label}: expected exit {expected} and {error_parts}, got exit {result.returncode}\n"
                               f"{result.stdout}{result.stderr}")
        print(f"{args.target} {label}: exit {result.returncode}", flush=True)

    run("clean-a")
    run("clean-b", second)
    original = published(first, args.target)
    if original != published(second, args.target):
        raise RuntimeError("canonical manifests or payload bytes differ between clean cooks")

    def mutation(label, file, old, new, diagnostics):
        path = source / file
        data = path.read_bytes()
        if data.count(old) != 1:
            raise RuntimeError(f"{label}: expected exactly one matching fixture line")
        path.write_bytes(data.replace(old, new))
        try:
            run(label, error_parts=diagnostics)
        finally:
            path.write_bytes(data)
        if published(first, args.target) != original:
            raise RuntimeError(f"{label}: the last published set changed after failure")

    triangle = f"triangle.hlsl entry TrianglePS stage fragment target {args.target}:"
    probe = f"sample_probe.hlsl entry SampleProbePS stage fragment target {args.target}:"
    mutation("bad-syntax", "sample_probe.hlsl", b"* 0.25;", b"* );", (probe, "error:"))
    mutation("changed-slot", "sample_probe.hlsl", b"t1, space2", b"t3, space2",
             (probe, "slot 1 (SecondImage) binding", "expected", "observed"))
    mutation("wrong-offset", "triangle.hlsl", b"packoffset(c1)", b"packoffset(c2)",
             (triangle, "slot 0 (TriangleColor) member Bias offset", "expected 16, observed 32"))
    mutation("wrong-pair", "sample_probe.hlsl", b"Sample(FirstSampler, uv) * 0.75 + SecondImage.Sample(SecondSampler, uv)",
             b"Sample(SecondSampler, uv) * 0.75 + SecondImage.Sample(FirstSampler, uv)",
             (probe, "slot 0 (FirstImage) sampler", "expected 'FirstSampler', observed 'SecondSampler'"))
    mutation("missing-binding", "sample_probe.hlsl", b"return FirstImage.Sample(FirstSampler, uv) * 0.75 +",
             b"return", (probe, "slot 0 (FirstImage)", "observed None"))
    # A live extra resource must reach reflection and be reported as extra, rather than optimized away.
    mutation("extra-binding", "sample_probe.hlsl", b"float4 SampleProbePS(float2 uv : TEXCOORD0) : SV_Target0\n{\n    return",
             b"cbuffer Unexpected : register(b0, space3) { float4 Extra; };\n\n"
             b"float4 SampleProbePS(float2 uv : TEXCOORD0) : SV_Target0\n{\n    return Extra +",
             (probe, "slot 0 (Unexpected)", "expected None, observed"))

    tool_option = "--dxc" if args.target == "win-x64" else "--spirv-cross"
    run("missing-tool", error_parts=("missing tool", tool_option),
        extra=(tool_option, str(work / "missing-tool")))
    if published(first, args.target) != original:
        raise RuntimeError("missing-tool: the last published set changed after failure")

    include = source / "triangle_io.hlsli"
    data = include.read_bytes()
    include.write_bytes(data + b"\n// Independent include change for cache verification.\n")
    try:
        run("changed-include")
        if published(first, args.target)[0] == original[0]:
            raise RuntimeError("the include change did not change the published key")
    finally:
        include.write_bytes(data)
    run("reuse")
    if published(first, args.target) != original:
        raise RuntimeError("the original key and byte-identical set were not restored")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target", required=True, choices=TARGETS)
    parser.add_argument("--dxc", default="dxc")
    parser.add_argument("--spirv-cross", default="spirv-cross")
    args = parser.parse_args()
    reports = ROOT / "artifacts" / "e2-03" / "verification"
    reports.mkdir(parents=True, exist_ok=True)
    work = Path(tempfile.mkdtemp(prefix=f"cook-{args.target}-", dir=reports))
    print(f"Evidence directory {work.relative_to(ROOT).as_posix()}", flush=True)
    try:
        verify(args, work)
    except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as error:
        print(f"shader verification failed: {error}", file=sys.stderr)
        return 1
    print(f"{args.target}: identical clean outputs; rejected cooks preserved the published set")
    return 0


if __name__ == "__main__":
    sys.exit(main())
