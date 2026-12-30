#!/usr/bin/env python3
"""Prepare the offline E2-05 shader replacement fixture for one target."""

import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
from uuid import uuid4

from cook import CookError, ROOT, ShaderStageError, TARGETS, cook, encoded, file_record
from reflect import BindingSlotMismatch


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise CookError(f"triangle fixture expected one occurrence of {old!r}")
    return source.replace(old, new, 1)


def installed_sets(directory):
    pointer = directory.joinpath("current.json").read_bytes()
    sets = {entry.name: {path.name: file_record(path) for path in entry.iterdir()}
            for entry in directory.joinpath("sets").iterdir()}
    return pointer, sets


def prepare(args):
    output = args.output.resolve()
    if not output.is_relative_to(ROOT / "artifacts"):
        raise CookError("--output must be inside the repository's ignored artifacts directory")
    output.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".reload-", dir=output) as temporary:
        work = Path(temporary)
        bundle = work / "bundle"
        source = work / "sources"
        shutil.copytree(ROOT / "shaders", source)
        path = source / "triangle.hlsl"
        original = path.read_text(encoding="utf-8")
        cook_args = argparse.Namespace(target=args.target, source_dir=source, output=bundle / "before",
                                       dxc=args.dxc, spirv_cross=args.spirv_cross)
        cook(cook_args)
        live = cook_args.output / args.target
        before_pointer, before_sets = installed_sets(live)

        declaration = "register(b0, space3)"
        incompatible = replace_once(original, declaration, "register(b1, space3)")
        path.write_text(incompatible, encoding="utf-8")
        position = original.index(declaration) + len("register(")
        try:
            cook(cook_args)
        except ShaderStageError as error:
            cause = error.__cause__
            if not isinstance(cause, BindingSlotMismatch) or (cause.name, cause.expected, cause.observed) != ("TriangleColor", 0, 1):
                raise
            diagnostic = {
                "schema": 1, "target": args.target, "baselineKey": json.loads(before_pointer)["key"],
                "candidatePublished": False, "source": error.source, "stage": error.stage,
                "entry": error.entry, "line": original.count("\n", 0, position) + 1,
                "column": position - original.rfind("\n", 0, position), "layer": cause.layer,
                "binding": cause.name, "expectedSlot": cause.expected, "observedSlot": cause.observed,
                "diagnostic": f"shader cook failed: {error}",
            }
        else:
            raise CookError("the incompatible slot was accepted by the offline cooker")
        if installed_sets(live) != (before_pointer, before_sets):
            raise CookError("the rejected cook changed the current pointer or published a shader set")
        bundle.joinpath("rejected.json").write_bytes(encoded(diagnostic))
        print(diagnostic["diagnostic"])

        compatible = replace_once(original, "float4(input.color * Tint.rgb + Bias.rgb, Tint.a + Bias.a);",
                                  "float4(input.color * Tint.rgb + Bias.rgb, Tint.a + Bias.a).bgra;")
        path.write_text(compatible, encoding="utf-8")
        cook_args.output = bundle / "accepted"
        cook(cook_args)
        prepared = output / f"{args.target}-{uuid4().hex}"
        bundle.rename(prepared)
    print(prepared.relative_to(ROOT).as_posix())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target", required=True, choices=TARGETS)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts" / "e2-05" / "fixtures")
    parser.add_argument("--dxc", default="dxc")
    parser.add_argument("--spirv-cross", default="spirv-cross")
    try:
        prepare(parser.parse_args())
        return 0
    except (CookError, OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        print(f"shader reload fixture failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
