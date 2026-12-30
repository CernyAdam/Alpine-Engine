# E2 verification packages

Build one RID at a time from the Alpine Engine Git root. Each run publishes separate self-contained, multi-file Desktop and Headless hosts in `artifacts/e2-12/packages/<rid>/<run>/`. The package is for local graphics acceptance. Signing, notarization, installer design and distribution publishing are outside E2-12. The E1 [Alpine.Core package consumer](../e1/package-smoke.md) remains a separate check.

## Build

Use Python 3.11 or newer, Git, the SDK selected by `global.json`, LLVM objdump with Mach-O and PE support, and the [pinned shader tools](shader-cook.md). Apple `objdump` is the macOS default. On Windows, put LLVM's `llvm-objdump.exe` on `PATH` or pass its location with `--objdump`. DXC is required for both targets. SPIRV-Cross is required when the selected target is `osx-arm64`. A developer machine can cross-publish either package. Run its apphosts on the matching native OS and architecture. [.NET publishing modes](https://learn.microsoft.com/en-us/dotnet/core/deploying/)

The builder snapshots the working-tree inputs with normalized text line endings, including local edits, into a new ignored work directory. It stages the selected RID's entries from the checked-in NuGet locks and restores in locked mode against a fresh project-owned cache and feed. The verified feed contains the exact NuGet archives from [package.lock.json](../../tools/Alpine.Package/package.lock.json). The builder fetches these archives from NuGet by default. Supply `--feed <directory>` with the original `<lowercase-id>.<version>.nupkg` filenames to build offline. The script checks the archive digests in both modes. Keep the shader toolchain binaries enabled by the existing cook guide available separately.

On macOS, with the setup paths from the shader guide:

```sh
shader_tools=artifacts/e2-03/toolchain
dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
spirv_cross="$shader_tools/spirv-cross-build/spirv-cross"
python3 tools/Alpine.Package/build.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
python3 tools/Alpine.Package/build.py --target win-x64 --dxc "$dxc"
```

On Windows PowerShell, with the setup paths from the shader guide:

```powershell
$dxc = 'artifacts/e2-03/toolchain/dxc-windows/bin/x64/dxc.exe'
py -3 tools/Alpine.Package/build.py --target win-x64 --dxc $dxc
```

For offline reruns, append `--feed artifacts/e2-12/feed` to each command if that directory holds the pinned archives. Successful builds print their package path. All attempts retain their logs and build staging under `artifacts/e2-12/work/<rid>/<run>/`. Each good package gets a new directory after its checks complete.

## Layout and prerequisites

| RID | Desktop entry point | Headless entry point |
|---|---|---|
| `osx-arm64` | `Desktop/Alpine Desktop.app/Contents/MacOS/Alpine.Desktop` | `Headless/Alpine.Headless` |
| `win-x64` | `Desktop/Alpine.Desktop.exe` | `Headless/Alpine.Headless.exe` |

On macOS the bundle uses `Contents/Info.plist` and places .NET and SDL beside the apphost in `Contents/MacOS/` for native loading. Shaders, the A04 fixture, the cooked chair and notices live in `Contents/Resources/`. Launch the apphost directly for command-line verification. The inventory records the Mach-O binaries' declared minimum OS. Verify supported macOS versions separately when establishing a distribution baseline. [Apple bundle layout](https://developer.apple.com/library/archive/documentation/CoreFoundation/Conceptual/CFBundles/BundleTypes/BundleTypes.html)

On Windows the Desktop apphost and SDL DLL share the same directory. Desktop assets live under `Desktop/Resources/`. Use supported x64 Windows for .NET 10 and a Direct3D 12-capable GPU and driver. SDL imports `VCRUNTIME140.dll`. Install Microsoft's Visual C++ v14 x64 Redistributable on the host if needed, and keep the Windows Universal CRT serviced. These are host prerequisites. The builder includes .NET and SDL license and notice files alongside the relevant outputs. [Microsoft Visual C++ Redistributable](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist)

The hosts include the required .NET runtime. Desktop resolves assets and SDL relative to the installed application. Set `ALPINE_EVIDENCE_ROOT` to a new writable directory for each run. Its default is an Alpine Verification folder in the OS temporary directory, with captures keyed by operation ID. Headless reads the E1 reference in `Headless/Replays/` and can write to a supplied `--report` path. Its assembly graph and package contain no Alpine graphics or SDL dependencies. The Windows base runtime may import standard Windows system DLLs, including `USER32.dll`. Native Headless replay evidence establishes display independence.

`inventory.json` includes the Git revision and dirty state, normalized input hashes, build identity, SDK, runtime and archive digests, native architectures and imports, shader keys and tools, importer profile, fixture hashes and sizes, notices, prerequisites and per-host footprint. Native static inspection classifies imports against installed package files and expected system libraries. A target run exercises actual OS resolution, including dynamically loaded drivers.

## Rehearse on the matching host

Provide both package directories to the rehearsal script. It copies the matching package to a new path with spaces and accents outside the checkout, launches from unrelated working directories, and writes captures to separate writable directories. It checks the E1 replay against the reference bytes, the GPU probe, A03 including the wrong-anchor control, A04, hillside and stress, and A05 including failed recreation. Disposable copies test missing shaders, wrong-target shaders, damaged chair content and missing SDL. Inventory hashes are checked before and after the exercise. Output and command lines with local paths stay in ignored evidence storage.

On macOS with a logged-in GUI session:

```sh
mac_package='artifacts/e2-12/packages/osx-arm64/<run>'
win_package='artifacts/e2-12/packages/win-x64/<run>'
python3 tools/Alpine.Package/rehearse.py "$mac_package" --other-target "$win_package" \
  --deny-read "$(xcode-select -p)"
```

The macOS rehearsal uses `sandbox-exec` to deny network, checkout and declared tool paths, and to prevent writes into the installed copy. Add `--deny-read <path>` for SDK or compiler locations outside the checkout. The Headless run also denies Mach lookup and IOKit access and scans initializer traces for SDL, display, graphics and audio frameworks.

On native Windows x64, disconnect networking for the rehearsal and use a graphical session:

```powershell
$winPackage = 'artifacts/e2-12/packages/win-x64/<run>'
$macPackage = 'artifacts/e2-12/packages/osx-arm64/<run>'
py -3 tools/Alpine.Package/rehearse.py $winPackage --other-target $macPackage
```

On a genuinely clean offline host, copy the two packages and the Python rehearsal scripts to a scratch location and use `--clean-host --evidence-dir <writable-directory>` to record the operator's attestation. Direct apphost launches can be performed without Python. With paths set to the copied package, navigate to an unrelated writable working directory and run these bounded commands:

```text
<Headless apphost> --replay "<package>/Headless/Replays/gate-reference.json" --expect "<package>/Headless/Replays/gate-reference.json" --report "<writable>/replay.json"
<Desktop apphost> --diagnostics
<Desktop apphost> --gpu-probe
<Desktop apphost> --triangle
<Desktop apphost> --cube-probe
<Desktop apphost> --material-probe
<Desktop apphost> --chair-probe
<Desktop apphost> --chair-probe --exercise wrong-anchor
<Desktop apphost> --triangle-reload
<Desktop apphost> --hillside-probe
<Desktop apphost> --hillside-stress
<Desktop apphost> --hillside-probe --exercise close-during-upload
<Desktop apphost> --hillside-probe --exercise recover-during-upload
<Desktop apphost> --hillside-probe --exercise fail-recreation
```

Expect exit 0 for successful fixtures, and exit 1 for the wrong-anchor and failed-recreation controls. Negative dependency controls must identify the corresponding load operation and exit 1. The rehearsal result is nonzero if any case fails, even when other cases complete. For an architecture or import failure, inspect the build log and inventory. If the copied Desktop cannot load SDL, confirm its app-local library and Windows prerequisites. For wrong-target or damaged assets, copy the intact matching build again.

Record package build time, copy-and-inventory verification time and first and immediately repeated apphost wall times. The probe timings include window, GPU setup, diagnostics and teardown. Replay timings include report writing. These process-cold and warm observations follow package copying and hashing, so they do not represent cold disk or GPU cache benchmarks. Distinguish cross-publish, offline isolation on a development machine, and offline launch on a clean native machine.

[E2-13](prompts/13-automation.md) integrates these commands into verification and adds unattended failure propagation and interactive handoff. [E2-14](prompts/14-platform.md) records physical Metal and Direct3D 12 sessions, including display scaling and resize/minimize/restore, and retains evidence for review.
