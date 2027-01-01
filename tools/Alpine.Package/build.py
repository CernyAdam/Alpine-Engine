"""Build a local E2 verification package from pinned inputs."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import subprocess
import sys
import time
from urllib.request import urlopen
import uuid
from xml.etree import ElementTree
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[2]
ARTIFACTS = ROOT / "artifacts" / "e2-12"
TARGETS = ("osx-arm64", "win-x64")
REFERENCE = Path("docs/e1/examples/gate-reference.json")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def digest(path, algorithm="sha256"):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, algorithm).hexdigest()


def read_json(path):
    return json.loads(path.read_bytes())


def json_bytes(data):
    return (json.dumps(data, sort_keys=True, indent=2) + "\n").encode()


def file_record(path):
    return {"bytes": path.stat().st_size, "sha256": digest(path)}


def input_bytes(path):
    data = path.read_bytes()
    if path.suffix in {".cs", ".csproj", ".props", ".json", ".py", ".cjs", ".hlsl", ".hlsli"}:
        return data.replace(b"\r\n", b"\n")
    return data


def app_paths(package, target):
    if target == "osx-arm64":
        contents = package / "Desktop" / "Alpine Desktop.app" / "Contents"
        return contents / "MacOS", contents / "Resources", package / "Headless", ""
    return package / "Desktop", package / "Desktop" / "Resources", package / "Headless", ".exe"


def command(args, cwd=ROOT, env=None, log=None):
    if log is None:
        return subprocess.check_output(args, cwd=cwd, env=env, encoding="utf-8", timeout=60).strip()
    print(log.name, flush=True)
    with log.open("w", encoding="utf-8") as stream:
        print(json.dumps([os.fspath(arg) for arg in args]), file=stream, flush=True)
        subprocess.run(args, cwd=cwd, env=env, stdout=stream, stderr=subprocess.STDOUT, check=True, timeout=600)


def snapshot(destination=None):
    inputs = ["global.json", "Directory.Build.props", "Directory.Packages.props", "src", "shaders",
              "samples/Carriers", "content/fixtures/chair", "tools/Alpine.Package/build.py",
              "tools/Alpine.Package/package.lock.json",
              "tools/Alpine.ShaderCook",
              "tools/Alpine.RigidCook", REFERENCE.as_posix()]
    paths = command(["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", *inputs])
    files = {}
    for name in sorted(set(paths.rstrip("\0").split("\0"))):
        path = ROOT / name
        require(path.is_file() and not path.is_symlink() and path.resolve().is_relative_to(ROOT),
                f"expected regular package input: {name}")
        data = input_bytes(path)
        if destination is not None:
            copy = destination / name
            copy.parent.mkdir(parents=True, exist_ok=True)
            copy.write_bytes(data)
        files[name] = {"bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}
    return files


def prepare_feed(work, target, version, sdl, pins, source):
    feed = work / "feed"
    feed.mkdir()
    packages = {}
    for name, sha512 in pins.items():
        if name.startswith("microsoft.") and not name.endswith("." + target):
            continue
        selected = version if name.startswith("microsoft.") else sdl
        archive = f"{name}.{selected}.nupkg"
        path = feed / archive
        if source:
            shutil.copyfile(source / archive, path)
        else:
            url = f"https://api.nuget.org/v3-flatcontainer/{name}/{selected}/{archive}"
            with urlopen(url, timeout=90) as response, path.open("wb") as stream:
                shutil.copyfileobj(response, stream)
        require(digest(path, "sha512") == sha512, f"archive digest mismatch: {archive}")
        packages[name] = path
    return feed, packages


def stage_rid_locks(root, target):
    # NuGet repeats the RID-specific native package entries from the portable lock.
    # The framework packs are DownloadDependencies pinned separately by package.lock.json.
    for path in (root / "src").glob("*/packages.lock.json"):
        lock = read_json(path)
        graphs = lock["dependencies"]
        require(lock["version"] == 2 and list(graphs) == ["net10.0"], f"unexpected portable lock: {path.name}")
        graphs[f"net10.0/{target}"] = {name: entry for name, entry in graphs["net10.0"].items()
                                     if name in ("SDL3-CS.MacOS", "SDL3-CS.Windows")}
        path.write_bytes(json_bytes(lock))


def stage_assets(root, resources, target, logs, dxc, cross):
    shaders = root / "artifacts" / "shaders"
    reload_root = root / "artifacts" / "reload"
    rigid = root / "artifacts" / "rigid"
    cook_args = ["--target", target, "--dxc", dxc, "--spirv-cross", cross]
    command([sys.executable, root / "tools/Alpine.ShaderCook/cook.py", *cook_args, "--output", shaders],
            root, log=logs / "shader.log")
    command([sys.executable, root / "tools/Alpine.ShaderCook/prepare_reload.py", *cook_args, "--output", reload_root],
            root, log=logs / "reload.log")
    sidecar = root / "content/fixtures/chair/chair.asset.json"
    command([sys.executable, root / "tools/Alpine.RigidCook/cook.py", sidecar, "--cache", rigid],
            root, log=logs / "rigid.log")
    shader = shaders / target
    fixture, = reload_root.iterdir()
    pointer = read_json(shader / "current.json")
    require((fixture / "before" / target / "current.json").read_bytes() == (shader / "current.json").read_bytes(),
            "A04 baseline differs from staged shaders")
    before = resources / "reload" / "before" / target
    before.mkdir(parents=True)
    for path in (shader, fixture / "accepted" / target):
        location = resources / ("shaders" if path == shader else "reload/accepted") / target
        location.mkdir(parents=True)
        shutil.copy2(path / "current.json", location)
        shutil.copytree(path / "sets", location / "sets")
    # Keep one copy of the complete baseline for the existing external fixture layout.
    shutil.copy2(shader / "current.json", before)
    shutil.copytree(shader / "sets", before / "sets")
    shutil.copy2(fixture / "rejected.json", resources / "reload")
    manifest = read_json(shader / pointer["manifest"])
    side = read_json(sidecar)
    bundle = rigid / (side["assetId"] + ".rigid")
    content = resources / "content"
    content.mkdir()
    shutil.copy2(bundle, content)
    (resources / "Fixture-Notice.txt").write_text(side["rights"] + "\n", encoding="utf-8")
    return ({"key": pointer["key"], "format": manifest["format"], "tools": manifest["tools"],
             "cooker": manifest["cooker"], "toolchainLock": manifest["toolchainLock"],
             "reloadKey": read_json(fixture / "accepted" / target / "current.json")["key"]},
            {"assetId": side["assetId"], "importer": side["importer"], **file_record(bundle),
             "rights": side["rights"]})


def copy_notices(packages, target, desktop, headless, sdl_package):
    for host in (desktop, headless):
        notices = host / "Notices"
        notices.mkdir()
        for kind in ("runtime", "host"):
            package = packages[f"microsoft.netcore.app.{kind}.{target}"]
            with ZipFile(package) as archive:
                for name in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
                    (notices / f"dotnet-{kind}-{name.lower()}").write_bytes(archive.read(name))
    for package, source, name in [
        ("sdl3-cs", "LICENSE", "sdl3-cs-license.txt"),
        (sdl_package, "LICENSE", "sdl3-cs-native-package-license.txt"),
        (sdl_package, "licenses/SDL/LICENSE.txt", "sdl-license.txt"),
    ]:
        with ZipFile(packages[package]) as archive:
            (desktop / "Notices" / name).write_bytes(archive.read(source))


def inspect_native(folder, target, executable, names, objdump):
    local = {path.name.lower() for path in folder.iterdir()}
    native = {}
    for name in sorted(names | {executable}):
        path = folder / name
        require(path.is_file(), f"missing app-local binary {name}")
        if target == "osx-arm64":
            output = command([objdump, "--macho", "--private-headers", path])
            require(re.findall(r"^MH_MAGIC_64\s+(\S+)", output, re.M) == ["ARM64"],
                    f"{name}: expected arm64 Mach-O")
            dependencies = sorted(set(re.findall(
                r"cmd LC_(?:LOAD(?:_WEAK)?|REEXPORT|LAZY_LOAD|LOAD_UPWARD)_DYLIB\s+cmdsize \d+\s+name (\S+)", output)))
            rpaths = re.findall(r"cmd LC_RPATH\s+cmdsize \d+\s+path (\S+)", output)
            require(all(p in ("@loader_path", "@executable_path") for p in rpaths),
                    f"{name}: unexpected native search path {rpaths}")
            minimums = re.findall(r"cmd LC_(?:BUILD_VERSION|VERSION_MIN_MACOSX)\s+cmdsize \d+\s+"
                                  r"(?:platform \S+\s+)?(?:sdk \S+\s+)?(?:minos|version) (\d+(?:\.\d+)+)", output)
            native[name] = {"architecture": "arm64", "imports": dependencies, "rpaths": rpaths,
                            "minimumOS": minimums[0] if minimums else None}
            for dependency in dependencies:
                require(dependency.startswith(("/usr/lib/", "/System/Library/")) or
                        (dependency.startswith(("@loader_path/", "@executable_path/")) and
                         Path(dependency).name.lower() in local) or
                        (dependency.startswith("@rpath/") and Path(dependency).name.lower() in local and rpaths),
                        f"{name}: unresolved native dependency {dependency}")
        else:
            output = command([objdump, "--private-headers", path])
            require(re.search(r"file format (?:coff|pei)-x86-64\b", output), f"{name}: expected x64 PE")
            dependencies = sorted(set(re.findall(r"^\s*DLL Name:\s*(\S+)", output, re.M)))
            native[name] = {"architecture": "x64", "imports": dependencies}
            for dependency in dependencies:
                dll = dependency.lower()
                require(dll in local or dll in WINDOWS_SYSTEM_DLLS or dll.startswith(("api-ms-win-", "ext-ms-win-"))
                        or re.fullmatch(r"(?:vcruntime|msvcp|concrt)140(?:_\d+)?\.dll", dll),
                        f"{name}: unclassified native dependency {dependency}")
    return native


WINDOWS_SYSTEM_DLLS = set("""
advapi32.dll bcrypt.dll bcryptprimitives.dll cabinet.dll cfgmgr32.dll combase.dll
crypt32.dll cryptnet.dll dbghelp.dll dnsapi.dll gdi32.dll imm32.dll iphlpapi.dll
kernel32.dll kernelbase.dll mscoree.dll mswsock.dll ncrypt.dll ntdll.dll ole32.dll
oleaut32.dll powrprof.dll psapi.dll rpcrt4.dll secur32.dll setupapi.dll shell32.dll
shlwapi.dll sspicli.dll user32.dll userenv.dll ucrtbase.dll version.dll winhttp.dll winmm.dll
wintrust.dll ws2_32.dll wtsapi32.dll
""".split())


def build(args):
    started = time.monotonic()
    target = args.target
    revision = command(["git", "rev-parse", "HEAD"])
    dirty = bool(command(["git", "status", "--porcelain"]))
    run_id = uuid.uuid4().hex
    run = ARTIFACTS / "packages" / target / run_id
    work = ARTIFACTS / "work" / target / run_id
    root = work / "source"
    logs = work / "logs"
    logs.mkdir(parents=True)
    print(f"Build logs: {logs.relative_to(ROOT)}", flush=True)
    files = snapshot(root)
    require(revision == command(["git", "rev-parse", "HEAD"]), "checkout revision changed during snapshot")
    require(all(input_bytes(ROOT / name) == (root / name).read_bytes() for name in files),
            "inputs changed during snapshot")
    stage_rid_locks(root, target)
    version = read_json(root / "global.json")["sdk"]["version"]
    package_lock = read_json(root / "tools/Alpine.Package/package.lock.json")
    runtime = package_lock["runtime"]
    sdl = read_json(root / "tools/Alpine.ShaderCook/toolchain.lock.json")["sdl"]
    feed, archives = prepare_feed(work, target, runtime, sdl, package_lock["sha512"], args.feed)
    env = {key: value for key, value in os.environ.items() if not key.upper().startswith(("DOTNET_", "MSBUILD", "NUGET_"))}
    env.update(DOTNET_CLI_HOME=str(work / "dotnet-home"), DOTNET_NOLOGO="1",
               DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
               NUGET_PACKAGES=str(work / "packages"), NUGET_HTTP_CACHE_PATH=str(work / "http-cache"))
    require(command([args.dotnet, "--version"], root, env) == version, f"expected pinned SDK {version}")
    package = work / "package"
    desktop, resources, headless, suffix = app_paths(package, target)
    shader, content = stage_assets(root, resources, target, logs, args.dxc, args.spirv_cross)

    version_prefix = ElementTree.parse(root / "Directory.Build.props").findtext(".//VersionPrefix")
    input_hash = hashlib.sha256(json_bytes({"files": files, "shaders": shader, "content": content,
                                          "sdk": version, "target": target})).hexdigest()
    identity = f"{version_prefix}-e2.12+{revision}.{input_hash[:12]}"
    apphost = work / ("apphost" + suffix)
    with ZipFile(archives[f"microsoft.netcore.app.host.{target}"]) as archive:
        apphost.write_bytes(archive.read(f"runtimes/{target}/native/{apphost.name}"))
    apphost.chmod(0o755)
    common = [f"-p:RuntimeFrameworkVersion={runtime}", "-p:SelfContained=true",
              "-p:PublishSingleFile=false", "-p:PublishTrimmed=false", "-p:PublishReadyToRun=false",
              "-p:UseCurrentRuntimeIdentifier=false", "-p:DisableTransitiveFrameworkReferenceDownloads=true",
              "-m:1", "-nr:false"]
    sdk_runtime = archives[f"microsoft.netcore.app.runtime.{target}"]
    sdl_package = "sdl3-cs.windows" if suffix else "sdl3-cs.macos"
    with ZipFile(sdk_runtime) as archive:
        prefix = f"runtimes/{target}/native/"
        runtime_natives = {Path(name).name for name in archive.namelist() if name.startswith(prefix)
                           and Path(name).suffix in ("", ".exe", ".dll", ".dylib")}
    native_records = {}
    for name, destination in (("Desktop", desktop), ("Headless", headless)):
        host = f"Alpine.{name}"
        project = Path("src") / host / (host + ".csproj")
        command([args.dotnet, "restore", project, "--runtime", target, "--locked-mode",
                 "--source", feed, "-p:NuGetAudit=false", *common], root, env, logs / f"{name}-restore.log")
        command([args.dotnet, "publish", project, "--runtime", target, "--configuration", "Release", "--no-restore",
                 "--output", destination, "-p:AlpineVerificationPackage=true", f"-p:InformationalVersion={identity}",
                 "-p:IncludeSourceRevisionInInformationalVersion=false", "-p:UseSharedCompilation=false",
                 "-p:DebugType=None", "-p:DebugSymbols=false", f"-p:AppHostSourcePath={apphost}",
                 f"-p:PathMap={root}=/_/AlpineEngine", *common], root, env, logs / f"{name}-publish.log")
        deps = read_json(destination / (host + ".deps.json"))
        require(deps["runtimeTarget"]["name"].endswith("/" + target), f"{host}: wrong runtime target")
        runtime_options = read_json(destination / (host + ".runtimeconfig.json"))["runtimeOptions"]
        require({"name": "Microsoft.NETCore.App", "version": runtime} in runtime_options["includedFrameworks"],
                f"{host}: expected included runtime {runtime}")
        native_names = set(runtime_natives)
        if name == "Headless":
            require(all("sdl" not in key.lower() and "graphics" not in key.lower() for key in deps["libraries"]),
                    "graphics dependency in Headless")
        else:
            sdl_names = ("SDL3.dll",) if suffix else ("libSDL3.dylib", "libSDL3.0.dylib")
            with ZipFile(archives[sdl_package]) as archive:
                for library in sdl_names:
                    require((destination / library).read_bytes() == archive.read(f"runtimes/{target}/native/{library}"),
                            f"published {library} differs from the pinned SDL package")
            native_names.update(sdl_names)
        native_records[name] = inspect_native(destination, target, host + suffix, native_names, args.objdump)

    desktop_notices = desktop if suffix else resources
    copy_notices(archives, target, desktop_notices, headless, sdl_package)
    (headless / "Replays").mkdir()
    shutil.copy2(root / REFERENCE, headless / "Replays")
    if target == "osx-arm64":
        versions = [entry["minimumOS"] for images in native_records.values() for entry in images.values()
                    if entry["minimumOS"] is not None]
        require(versions, "no minimum macOS target found in the Mach-O headers")
        minimum = max(versions, key=lambda version: tuple(int(part) for part in version.split(".")))
        (desktop.parent / "Info.plist").write_bytes(plistlib.dumps({
            "CFBundlePackageType": "APPL", "CFBundleExecutable": "Alpine.Desktop",
            "CFBundleIdentifier": "local.alpine.engine.verification", "CFBundleName": "Alpine Desktop",
            "CFBundleVersion": "1", "CFBundleShortVersionString": version_prefix, "LSMinimumSystemVersion": minimum,
            "NSHighResolutionCapable": True,
        }))
        prerequisites = {"minimumDeclaredMacOS": minimum, "desktop": "Apple Silicon with Metal and Cocoa"}
    else:
        prerequisites = {"os": "Supported Windows x64 for .NET 10", "desktop": "Direct3D 12-capable GPU and driver",
                         "runtime": "Microsoft Visual C++ v14 x64 Redistributable and Windows Universal CRT",
                         "redistributable": "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"}
    packaged = {}
    for path in sorted(package.rglob("*")):
        require(not path.is_symlink(), f"unexpected package symlink {path.name}")
        if not path.is_file():
            continue
        name = path.relative_to(package).as_posix()
        require(path.suffix.lower() not in {".glb", ".gltf", ".hlsl", ".hlsli", ".py", ".cs", ".pdb", ".spv", ".nupkg"}
                and not any(part.lower().startswith(("skigame", "dxc", "spirv-cross", "alpine.package")) for part in Path(name).parts),
                f"unexpected development file {name}")
        if name.startswith("Headless/"):
            require(path.suffix.lower() not in {".rigid", ".msl", ".dxil"} and "sdl" not in path.name.lower(),
                    f"unexpected Headless payload {name}")
        if path.name.startswith("Alpine.") or path.suffix in {".json", ".msl", ".dxil", ".rigid"}:
            data = path.read_bytes()
            private_paths = {str(ROOT), ROOT.as_posix(), str(ROOT).replace("\\", "\\\\")}
            require(not any(value.encode(encoding) in data for value in private_paths
                            for encoding in ("utf-8", "utf-16le")), f"checkout path in package file {name}")
        packaged[name] = file_record(path)
    footprint = {name: sum(item["bytes"] for path, item in packaged.items() if path.startswith(name + "/"))
                 for name in ("Desktop", "Headless")}
    inventory = {"schema": 1, "target": target, "revision": revision, "workingTreeDirty": dirty,
                 "buildIdentity": identity, "inputSha256": input_hash, "inputs": files, "sdk": version,
                 "runtime": runtime, "sdl": sdl, "native": native_records, "prerequisites": prerequisites,
                 "archives": {archive.name: package_lock["sha512"][name] for name, archive in archives.items()},
                 "shader": shader, "content": content, "files": packaged, "hostBytes": footprint,
                 "setupSeconds": round(time.monotonic() - started, 3)}
    (package / "inventory.json").write_bytes(json_bytes(inventory))
    run.parent.mkdir(parents=True, exist_ok=True)
    package.rename(run)
    print(run.relative_to(ROOT))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--target", choices=TARGETS, required=True)
    parser.add_argument("--feed", type=Path, help="directory with the pinned .nupkg files for an offline build")
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--objdump", default="objdump" if sys.platform == "darwin" else "llvm-objdump")
    parser.add_argument("--dxc", default="dxc")
    parser.add_argument("--spirv-cross", default="spirv-cross")
    args = parser.parse_args()
    for name in ("dotnet", "objdump", "dxc", "spirv_cross"):
        value = getattr(args, name)
        tool = shutil.which(value)
        if name == "spirv_cross" and args.target == "win-x64" and not tool:
            continue
        if not tool:
            parser.error(f"tool {value!r} is unavailable for {name}")
        setattr(args, name, str(Path(tool).resolve()))
    try:
        build(args)
        return 0
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        print(f"E2 package failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
