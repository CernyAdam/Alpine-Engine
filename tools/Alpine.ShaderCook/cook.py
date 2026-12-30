#!/usr/bin/env python3
"""Build a complete target shader set and atomically publish its manifest pointer."""

import argparse
from contextlib import contextmanager
from hashlib import file_digest, sha256
import json
from pathlib import Path, PurePosixPath
import os
import re
import shutil
import subprocess
import sys
import tempfile

from reflect import CookError, compare, reflect_dxil, reflect_msl, reflect_spirv, validate_layout

TOOL_DIR = Path(__file__).resolve().parent
ROOT = TOOL_DIR.parents[1]
TARGETS = {"win-x64": "dxil", "osx-arm64": "msl"}
SCHEMA = 1
MAX_INPUT_BYTES = 1024 * 1024
PATH_PATTERN = r"[a-z0-9_][a-z0-9_.-]*(?:/[a-z0-9_][a-z0-9_.-]*)*"
INCLUDE = re.compile(r'^\s*#\s*include\b(.*)$', re.MULTILINE)


class ShaderStageError(CookError):
    def __init__(self, source, entry, stage, target, cause):
        super().__init__(f"{source} entry {entry} stage {stage} target {target}: {cause}")
        self.source, self.entry, self.stage = source, entry, stage


def encoded(data):
    return (json.dumps(data, sort_keys=True, indent=2, ensure_ascii=True) + "\n").encode("utf-8")


def digest(data):
    return sha256(data).hexdigest()


def file_record(path):
    with path.open("rb") as stream:
        size = os.fstat(stream.fileno()).st_size
        return {"sha256": file_digest(stream, "sha256").hexdigest(), "size": size}


def read_input(root, name):
    if not re.fullmatch(PATH_PATTERN, name):
        raise CookError(f"invalid shader input path {name!r}; use lowercase ASCII relative paths")
    path = root / name
    if not path.resolve().is_relative_to(root):
        raise CookError(f"shader input escapes source tree: {name}")
    with path.open("rb") as stream:
        data = stream.read(MAX_INPUT_BYTES + 1)
    if len(data) > MAX_INPUT_BYTES:
        raise CookError(f"shader input exceeds {MAX_INPUT_BYTES} bytes: {name}")
    return data.replace(b"\r\n", b"\n")


def snapshot(root):
    layout = read_input(root, "layout.json")
    shaders = validate_layout(json.loads(layout))
    sources = {}
    dependencies = {}

    def visit(name, chain):
        if name in chain:
            raise CookError(f"include cycle: {' -> '.join((*chain, name))}")
        if name in sources:
            return
        data = read_input(root, name)
        sources[name] = data
        # Restrict includes to source-relative quoted paths and snapshot their full graph.
        text = re.sub(r"/\*.*?\*/|//[^\n]*", "", data.decode("utf-8"), flags=re.DOTALL)
        includes = []
        for include in INCLUDE.findall(text):
            match = re.fullmatch(r'\s*"(' + PATH_PATTERN + r'\.hlsli)"\s*', include)
            if not match:
                raise CookError(f"{name}: expected a quoted relative .hlsli include, found {include.strip()!r}")
            child = str(PurePosixPath(name).parent / match[1])
            visit(child, (*chain, name))
            includes.append(child)
        dependencies[name] = sorted(set(includes))

    for shader in shaders:
        if not shader["source"].endswith(".hlsl"):
            raise CookError(f"{shader['source']}: expected a .hlsl entry source")
        visit(shader["source"], ())
    return shaders, layout, sources, dependencies


def run(tool, args, cwd):
    result = subprocess.run([str(tool), *args], cwd=cwd, capture_output=True, timeout=60,
                            encoding="utf-8", errors="replace")
    if result.returncode:
        detail = (result.stderr + result.stdout).strip().replace(str(cwd) + os.sep, "")
        raise CookError(f"{tool.name} {args[0]} exited {result.returncode}\n{detail}")
    return result


def tool_path(value, option):
    location = shutil.which(value)
    if not location:
        raise CookError(f"missing tool {value!r} ({option}); see docs/e2/shader-cook.md for setup")
    return Path(location).resolve()


def find_tools(args, output_format, lock):
    dxc = tool_path(args.dxc, "--dxc")
    result = run(dxc, ["--version"], ROOT)
    revision = (result.stdout + result.stderr).strip()
    if lock["dxc"]["revision"] not in revision:
        raise CookError(f"DXC expected revision {lock['dxc']['revision']}, observed {revision!r}")
    libraries = [dxc.parent / "dxcompiler.dll", dxc.parent / "dxil.dll",
                 dxc.parent.parent / "lib" / "libdxcompiler.dylib", dxc.parent.parent / "lib" / "libdxil.dylib"]
    versions = {"dxc": {"release": lock["dxc"]["version"], "version": revision,
                        "license": lock["dxc"]["license"], **file_record(dxc),
                        "libraries": {path.name: file_record(path) for path in libraries if path.is_file()}}}
    cross = None
    if output_format == "msl":
        cross = tool_path(args.spirv_cross, "--spirv-cross")
        result = run(cross, ["--revision"], ROOT)
        revision = (result.stdout + result.stderr).strip()
        expected = lock["spirvCross"]["version"]
        if not re.fullmatch(r"Git commit: " + re.escape(expected) + r" Timestamp: [^\n]+", revision):
            raise CookError(f"SPIRV-Cross expected revision tag {expected}, observed {revision!r}")
        versions["spirvCross"] = {"release": expected, "revision": lock["spirvCross"]["revision"],
                                  "license": lock["spirvCross"]["license"], **file_record(cross)}
    return dxc, cross, versions


@contextmanager
def publish_lock(target_dir):
    # Readers open current.json once and then use the immutable referenced directory.
    # Writers take a process-owned lock so a stopped worker cannot strand the lock.
    with (target_dir / ".publish.lock").open("a+b") as stream:
        stream.seek(0)
        if os.name == "nt":
            import msvcrt
            msvcrt.locking(stream.fileno(), msvcrt.LK_LOCK, 1)
        else:
            import fcntl
            fcntl.flock(stream, fcntl.LOCK_EX)
        yield


def check_dependencies(report, artifact, source, graph):
    target, separator, reported = report.partition(": ")
    require = {source}
    pending = [source]
    while pending:
        children = {"sources/" + name for name in graph[pending.pop().removeprefix("sources/")]}
        pending.extend(children - require)
        require.update(children)
    observed = {path.replace("\\", "/") for path in reported.replace("\\\n", " ").split()}
    if not separator or target.replace("\\", "/") != artifact or source not in observed or observed - require:
        raise CookError(f"compiler dependencies for {source}: expected only {sorted(require)}, observed {sorted(observed)}")


def build_stage(shader, target, profiles, dxc, cross, work, candidate, dependencies):
    entry, stage = shader["entry"], shader["stage"]
    fmt = TARGETS[target]
    path = candidate / f"{shader['id']}.{fmt}"
    profile = profiles["dxc"][stage]
    compiler = ["-T", profile, "-E", entry, *profiles["dxcOptions"]]
    source = "sources/" + shader["source"]
    artifact = path.relative_to(work).as_posix() if fmt == "dxil" else "stage.spv"
    if fmt == "msl":
        compiler += profiles["spirvOptions"]
    compiler += ["-Fo", artifact, source]
    try:
        report = run(dxc, [*compiler, *profiles["dependencyOptions"]], work).stdout
        check_dependencies(report, artifact, source, dependencies)
        run(dxc, compiler, work)
        if fmt == "dxil":
            dump = run(dxc, ["-dumpbin", artifact], work).stdout
            bindings, pairs = reflect_dxil(dump, entry, stage)
        else:
            reflected = run(cross, [artifact, "--reflect"], work).stdout
            compare(shader, reflect_spirv(json.loads(reflected), entry, stage), layer="SPIR-V")
            run(cross, [artifact, *profiles["mslOptions"], "--entry", entry,
                        "--output", path.relative_to(work).as_posix()], work)
            msl = path.read_bytes().replace(b"\r\n", b"\n")
            path.write_bytes(msl)
            bindings, pairs = reflect_msl(msl.decode("utf-8"), entry, stage)
        compare(shader, bindings, pairs, layer=fmt.upper())
    except (CookError, OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        raise ShaderStageError(shader["source"], entry, stage, target, error) from error
    counts = {"numSamplers": len(pairs), "numStorageTextures": 0, "numStorageBuffers": 0,
              "numUniformBuffers": sum(row["kind"] == "uniformBuffer" for row in bindings)}
    return {"id": shader["id"], "source": shader["source"], "entry": entry, "stage": stage,
            "profile": profile, "artifact": path.name, **file_record(path), "sdlCounts": counts,
            "bindings": bindings, "samplerPairs": pairs}


def same_set(candidate, installed):
    names = {path.name for path in candidate.iterdir()}
    return names == {path.name for path in installed.iterdir()} and all(
        file_record(candidate / name) == file_record(installed / name) for name in names
    )


def cook(args):
    output = args.output.resolve()
    if not output.is_relative_to(ROOT / "artifacts"):
        raise CookError("--output must be inside the repository's ignored artifacts directory")
    target_dir = (output / args.target).resolve()
    if not target_dir.is_relative_to(output):
        raise CookError("target output escapes the selected artifact directory")

    lock_path = TOOL_DIR / "toolchain.lock.json"
    lock = json.loads(lock_path.read_bytes())
    fmt = TARGETS[args.target]
    dxc, cross, versions = find_tools(args, fmt, lock)
    profiles = lock["profiles"]
    source_root = args.source_dir.resolve()
    shaders, layout, sources, dependencies = snapshot(source_root)
    recipe = {"schema": SCHEMA, "target": args.target, "format": fmt, "sdl": lock["sdl"],
              "toolchainLock": digest(encoded(lock)), "tools": versions,
              "cooker": {name: digest((TOOL_DIR / name).read_bytes().replace(b"\r\n", b"\n"))
                         for name in ("cook.py", "reflect.py")}, "options": {
                  "profiles": profiles["dxc"], "dxc": profiles["dxcOptions"],
                  "dependencyOptions": profiles["dependencyOptions"],
                  **({"spirv": profiles["spirvOptions"], "msl": profiles["mslOptions"]} if cross else {}),
              }, "layoutSha256": digest(layout), "inputs": [
                  {"path": name, "sha256": digest(data), "includes": dependencies[name]}
                  for name, data in sorted(sources.items())
              ]}
    key = digest(encoded(recipe))
    sets = target_dir / "sets"
    sets.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".cook-", dir=target_dir) as temporary:
        work = Path(temporary)
        candidate = work / "set"
        candidate.mkdir()
        for name, data in sources.items():
            copy = work / "sources" / name
            copy.parent.mkdir(parents=True, exist_ok=True)
            copy.write_bytes(data)
        entries = [build_stage(shader, args.target, profiles, dxc, cross, work, candidate, dependencies)
                   for shader in shaders]
        (candidate / "manifest.json").write_bytes(encoded({"key": key, **recipe, "shaders": entries}))
        pointer = work / "current.json"
        pointer.write_bytes(encoded({"schema": SCHEMA, "target": args.target, "key": key,
                                     "manifest": f"sets/{key}/manifest.json"}))
        with publish_lock(target_dir):
            if snapshot(source_root) != (shaders, layout, sources, dependencies):
                raise CookError("shader inputs changed during cooking; rerun to publish the newer input")
            installed = sets / key
            if installed.exists():
                if not same_set(candidate, installed):
                    raise CookError(f"set {key} already exists with different bytes; current set preserved")
            else:
                candidate.rename(installed)
            pointer.replace(target_dir / "current.json")
    return target_dir.relative_to(ROOT).as_posix() + f"/sets/{key}/manifest.json"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target", required=True, choices=TARGETS)
    parser.add_argument("--source-dir", type=Path, default=ROOT / "shaders")
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts" / "shaders")
    parser.add_argument("--dxc", default="dxc")
    parser.add_argument("--spirv-cross", default="spirv-cross")
    try:
        print(cook(parser.parse_args()))
        return 0
    except (CookError, OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        print(f"shader cook failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
