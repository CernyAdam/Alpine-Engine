# E2 graphics verification

Run from the Alpine Engine Git root in a checkout with spaces in its path. Use Python 3.11 or later, Git and the native .NET SDK selected by `global.json`. The current pin is stable 10.0.405 or a later stable 10.0.4xx patch. Put these tools on `PATH`.

## Display-free verification

On macOS:

```sh
dotnet --version
python3 tools/Alpine.E2Verify/run.py
python3 tools/Alpine.E2Verify/run.py clean --target osx-arm64
python3 tools/Alpine.E2Verify/run.py controls
```

On Windows PowerShell:

```powershell
dotnet --version
py -3 tools/Alpine.E2Verify/run.py
py -3 tools/Alpine.E2Verify/run.py clean --target win-x64
py -3 tools/Alpine.E2Verify/run.py controls
```

The default calls the [E1 verifier](../e1/VERIFY.md). It requires locked restore, Release build, discovered and executed tests, Headless dependency checks, isolated Alpine.Core package consumption and repeatable reference replay. The E2 check uses the same TRX results and requires executed passes in `DesktopWindowHostTests`, `CubeProjectionTests`, `MaterialTests`, `ChairTests` and `HillsideTests`, with zero failed or skipped managed tests. SDL diagnostics load the native library on supported architectures without initializing video. Append `default --target osx-arm64` or `default --target win-x64` to require the matching OS and .NET process architecture. The E1 commands and the hosted Windows workflow also remain available from the E1 guide.

`clean` copies the current implementation inputs into a new directory with spaces, builds from empty derived outputs and uses a fresh NuGet package directory. The regular and clean suites accept `--offline-cache <directory>` with a populated local NuGet cache. The regular suite can reuse that cache and the clean suite reads it as a feed for its new cache. Omit the option for the configured feeds and normal remote package audit. VSTest requires loopback access.

`controls` uses disposable inputs. Expect a failed child to return 19, zero test counts, a missing capture, a wrong backend and an out-of-tolerance sample to each fail verification with code 1, and an owned command and its descendant to time out with code 124 while an unrelated process stays alive. The controls suite exits 0 when it observes all six outcomes.

## Tools and packages

Install the tools in the [shader cook guide](shader-cook.md), the [rigid cook guide](rigid-cook.md) and the [E2-12 package guide](package.md). Use the pinned DXC, SPIRV-Cross where required, Node and the unpacked Khronos glTF Validator. Windows packaging also requires LLVM objdump. The package recipe uses its pinned NuGet archives from the configured download source unless supplied `--feed` with the original archives. The commands below use the offline feed and the tool locations in those guides.

On macOS:

```sh
dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
python3 tools/Alpine.E2Verify/run.py shader --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross"
python3 tools/Alpine.E2Verify/run.py shader --target win-x64 --dxc "$dxc"
python3 tools/Alpine.E2Verify/run.py rigid --validator artifacts/e2-08/package
python3 tools/Alpine.E2Verify/run.py package --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross" --feed artifacts/e2-12/feed
python3 tools/Alpine.E2Verify/run.py package --target win-x64 --dxc "$dxc" --feed artifacts/e2-12/feed
```

On Windows PowerShell:

```powershell
$dxc = 'artifacts/e2-03/toolchain/dxc-windows/bin/x64/dxc.exe'
py -3 tools/Alpine.E2Verify/run.py shader --target win-x64 --dxc $dxc
py -3 tools/Alpine.E2Verify/run.py rigid --validator artifacts/e2-08/package
py -3 tools/Alpine.E2Verify/run.py package --target win-x64 --dxc $dxc --feed artifacts/e2-12/feed
```

Expect two identical clean cooks per target and shader controls that preserve the published output after a rejected cook. The GLB cook exercises deterministic conversion, profile rejection and failed publication. Khronos validation requires zero errors and warnings. Packaging publishes self-contained Desktop and Headless hosts, checks the complete inventory and prints `Package artifacts/e2-12/packages/<target>/<run>`. Retain that path for the native run. A cross-publish supplies static build and inventory evidence. Native execution requires the matching physical host.

## Native desktop

Supply the fresh package directory printed by packaging. Run in a logged-in graphical session on physical Apple Silicon macOS or physical Windows x64. Keep the desktop active during these unattended cases. Each run verifies the original and copied package inventory, starts the apphosts from an unrelated directory and writes captures to a new directory per case.

On macOS:

```sh
mac_package='artifacts/e2-12/packages/osx-arm64/<run>'
python3 tools/Alpine.E2Verify/run.py native --target osx-arm64 --package "$mac_package"
```

On Windows PowerShell:

```powershell
$winPackage = 'artifacts/e2-12/packages/win-x64/<run>'
py -3 tools/Alpine.E2Verify/run.py native --target win-x64 --package $winPackage
```

Omit `--case` for the whole suite, including both same-host hillside runs and comparison against the A05 recovered frame. To repeat a group with new evidence, append the following options to the matching command.

| Option | Expected observations |
|---|---|
| `--case probe` | Packaged replay outputs match the reference bytes on first and repeated launches. Desktop diagnostics identify the OS and process as Arm64 or X64 as required. Both packaged probes exit 0 and report requested and actual `metal` on macOS or `direct3d12` on Windows, a supported swapchain color target and balanced ownership. |
| `--case resize` | The packaged app runs `--resize-probe`, changes its native window to 800 × 450 logical units, presents at the matching drawable size, minimizes, observes at least two minimized skips, restores and presents again. It exits 0 after the bounded 90 attempts with every owner retired. Drawable size varies with display scaling. |
| `--case triangle` | One PNG and five fenced RGBA samples within two code values. The recorded error must agree with the samples. |
| `--case a03` | Eight cube readbacks covering four phases and both passes. Three material sphere readbacks plus the calibration source with 31 sampled swatches. Six chair readbacks over three ticks and two resolutions. The disposable wrong-anchor exercise exits 1 and fails only the Grip witnesses. |
| `--case a04` | `before`, `rejected` and `accepted` captures. The rejected fragment shader reports `TriangleColor` at slot 1 where slot 0 was expected. Before and rejected pixels and the pipeline identity agree. The valid replacement changes the pixels and both pipelines retire. |
| `--case a05` | Close, simulated loss with recreation and failed recreation exit 0, 0 and 1. Observe the unsignaled upload fence, zero invalid submissions, expected generations and stale-work rejection, matching original and recreated samples and balanced ownership. |
| `--case hillside` | Two fixed sequences contain `fixed-front`, `fixed-reordered`, `fixed-moving`, `fixed-high`, `fixed-depth-control`, `orbit-east`, `orbit-center` and `orbit-west` in order. Compare same-host samples, counters and RGBA digests. The stress capture requires 10,000 visible transforms and 80 draws. |

For a separate offline or clean-host test, use the [E2-12 rehearsal](package.md#rehearse-on-the-matching-host) with both fresh packages. Record the isolation used and any developer tools available. Bring the package, its inventory and the matching verifier summaries to the audit. First and repeated launch timings include apphost startup, diagnostics, work and cleanup after copying and inventory hashing. Capture timings identify CPU record, explicit fence wait and record-to-readback scopes. Report GPU timing availability from the capture summary.

## Exit codes and troubleshooting

| Result | Meaning and remedy |
|---|---|
| `0` | Every required check in the selected suite passed. A check labeled `suiteNotRequested` or `manualOptInRequired` supplies no result for that case. |
| `1` | A verifier assertion or prerequisite failed, or a child returned 1. Read the failed check name in `summary.json` and its private logs. An expected exit 1 for a native control still requires its specific diagnostic and ownership checks. |
| Other positive child exit | The verifier propagates the first unexpected nonzero child exit. Inspect the corresponding log to diagnose the command. |
| `2` | Check the command syntax and working directory. |
| `124` or `130` | The watchdog expired or the run was cancelled. Retry the specific group after checking feed access, loopback and the graphical session as applicable. Each command runs in its own POSIX process group or Windows job. Its owned descendants are terminated during cleanup. |

- For `missingDotnetSdk`, use the pinned native SDK. When locked restore fails, inspect the lock, configured sources and local archive availability. Re-run the isolated restore and check the E1 failure steps before attempting a package.
- For `noTestsRan`, `missingManagedGraphicsTests` or incomplete E1 test evidence, check VSTest discovery and loopback. The [E1 troubleshooting commands](../e1/VERIFY.md#diagnose-a-failed-run) can produce an individual TRX.
- For missing cook or publish tools, install the pinned tool and supply its path. Keep compiler libraries alongside the compiler and use the exact archive filenames required by the offline package feed.
- For `stalePackageInputs`, build a fresh package from the reviewed checkout. A wrong architecture requires the matching native apphost and OS. Check graphical login, app-local SDL and the Windows Visual C++ v14 x64 Redistributable for launch failures.
- For wrong backend, missing captures, sample or counter failures, retain the failed run and inspect the private process logs. Check device support, fixture input hashes and the exact operation ID. Run the same case again into a fresh directory after fixing the cause.

## Hands-on checks

Run the [E1 desktop modes](../e1/VERIFY.md#interactive-native-desktop) separately. Open and close the packaged preview twice. Inspect the visible triangle and A03 orientation, then run the hillside preview to observe lighting, the rotating textured chair and moving instances. With the packaged apphost, run `--input-diagnostics --render` and resize, minimize, restore, move between monitors when possible and close with the window control. Record the logical and drawable sizes, scale, presentation after restore, shutdown result and any missing observation.

Exact preview commands for the package paths above:

```sh
player="$mac_package/Desktop/Alpine Desktop.app/Contents/MacOS/Alpine.Desktop"
"$player" --input-diagnostics --render
"$player" --hillside
```

```powershell
$player = Join-Path $winPackage 'Desktop/Alpine.Desktop.exe'
& $player --input-diagnostics --render
& $player --hillside
```

Repeat the preview commands for reopen. Record visible observations in the host evidence report. Leave manual input, sleep and display observations pending until an operator observes them.

## Two-host audit checklist

1. Use the same reviewed Git revision or the same reviewed source snapshot from that revision. Run `git rev-parse HEAD` and `git status --porcelain` on each host. The summaries include Git revision and dirty state, normalized implementation input hashes and fixture hashes. Text files use LF and binary inputs retain their original bytes. Evidence and build outputs are excluded. Compare the SDK version, lock files and fixture digests.
2. On each host run the clean suite, package and full native suite for its RID. Record OS, actual OS and process architecture, memory, GPU, actual driver, swapchain format, validation mode, display resolution and scale, and power mode. Keep clean-host isolation and hands-on observations in the host report.
3. Retain the matching `summary.json`, `foundation.json` where present, package inventory, replay reports, per-case capture summaries and PNGs from `artifacts/e2-verify/<run>/`. Preserve the directory structure because paths in the summary are relative to the run. The file records contain byte counts and SHA-256 digests. Store raw stdout and stderr privately. Keep the redacted summary and its referenced files together when copying to the audit checkout. Keep raw logs, packages and images out of Git.
4. Put both complete native run directories in the audit checkout. Compare them using the command below and retain its summary. The pair check compares reviewed source, package input and chair digests, replay files, hillside expectations and workload counters. Each platform's shader key and lossless capture digests identify its own artifacts. Same-host repeat and recovery checks compare readbacks exactly.
5. Write the matching host report in `docs/e2/evidence/` using the [E2-14 prompt](prompts/14-platform.md). Include the operations and artifact identifiers, timing scope, exact commands, remaining gaps and next action. Omit local account, machine and path identifiers.

```sh
python3 tools/Alpine.E2Verify/run.py pair --mac 'artifacts/e2-verify/<mac-run>/summary.json' --windows 'artifacts/e2-verify/<win-run>/summary.json'
```

```powershell
py -3 tools/Alpine.E2Verify/run.py pair --mac 'artifacts/e2-verify/<mac-run>/summary.json' --windows 'artifacts/e2-verify/<win-run>/summary.json'
```
