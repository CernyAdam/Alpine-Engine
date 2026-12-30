# E1 foundation acceptance audit

**Milestone verdict: Blocked.** The remaining gate is E1-09-Win on a physical Windows x64 desktop. It needs a target-specific automation run, visible launch and reopen, 100 clean window cycles, and operator observations for scaling, input cancellation and ordinary sleep and wake.

Audit date 2026-12-30. Reviewed checkout `8706053b640c80bd8704153d6228ad4977506fe6`, with empty porcelain status at the start. The local machine ran macOS 27.3.1 (26C91), native Arm64 OS and .NET process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The acceptance scope is the Foundation gate and A01–A02. [Charter](../engine/00-charter.md) · [SDK](../engine/01-sdk.md) · [Host](../engine/02-host.md) · [Quality](../engine/14-quality.md) · [Roadmap](../engine/15-roadmap.md)

## Requirements and results

| Requirement | Status | Evidence |
|---|---|---|
| E1-01 · Pinned SDK, locked dependencies and Release build | Passed | `global.json` pins stable 10.0.405 with patch roll-forward. Both local verifier runs selected 10.0.405, passed locked restore for the solution and package tool, and built in Release. The hosted Windows report records the same SDK patch and passing restore and build. |
| E1-01 · Engine-only dependency graph and build | Passed | Reviewed the solution, project files and lock files. Core has no project or package dependencies. Runtime references Core, Headless references Runtime, and Desktop references Runtime and Platform.Sdl. The SDL packages are declared in Platform.Sdl. Build inputs contain no game checkout references. Both dependency tests passed, including in an archived source-only copy with no adjacent game project. [Project files](../../src/) · [Dependency tests](../../tests/Alpine.Tests/DependencyTests.cs) |
| E1-02 · Machine-independent SDK lock | Passed | Schema 1 records the package ID, exact version and SHA-256 of the entire archive. The lock contains no feed path, RID or local state. The reader verifies both archive bytes and the manifest identity. The checked-in example also verified against the retained historical archive locally. Use the generated lock from a fresh build with its corresponding archive. [Example lock](examples/engine.lock.json) · [Lock reader](../../tools/Alpine.PackageSmoke/EngineLock.cs) |
| E1-02 · Fresh external consumer | Passed | Both local runs packed fresh `Alpine.Core` `0.1.0-dev.1` into temporary staging and restored, built and ran a separate `net10.0` consumer. It uses an exact NuGet range, a private feed and a fresh cache. The smoke tool checks the reported version from `BuildIdentity`. The hosted Windows report records the same success. [Smoke tool](../../tools/Alpine.PackageSmoke/Program.cs) · [Package guide](package-smoke.md) |
| E1-02 · Version and integrity failure behavior | Passed | Both smoke runs rejected schema 2, a missing version, unavailable exact version `0.0.0-missing` and an altered archive copy. The tool verified the original package digest again after the rejections. [Smoke tool](../../tools/Alpine.PackageSmoke/Program.cs) |
| E1-03 · Runtime lifecycle and startup unwind | Passed | Both hosts use the managed lifecycle. The host starts services in registration order and unwinds successful stages in reverse. Tests cover failure at successive service stages and clock startup, cleanup after an exception, cancellation, repeat disposal and independent sessions. The live unavailable-video-driver probe exited 1, preserved the SDL initialization error and reported zero owned windows and video references. [Runtime host](../../src/Alpine.Runtime/RuntimeHost.cs) · [Lifecycle tests](../../tests/Alpine.Tests/RuntimeHostTests.cs) |
| E1-04 and A01 · Headless isolation | Passed | Dependency tests examine the transitive manifests, output files, managed references and native load calls. Three replay processes ran with display variables unset and SDL drivers unavailable in each verifier run. A separate copy of the Headless Release output ran with Mach lookup and IOKit open denied, with no SDL, display, graphics or audio initializers observed in its dyld trace. Its output matched the fixture byte for byte. [Dependency tests](../../tests/Alpine.Tests/DependencyTests.cs) · [Replay guide](headless-replay.md) |
| E1-04 · Deterministic replay and assertion failure | Passed | All three process outputs and the saved report matched the reference bytes in each run, across the three cultures and frame partitions. Both machine reports record the same normalized reference hash and final state fingerprint. Moving command 102 to tick 7 exited 4, named `input` and `finalStateFingerprint`, left stdout empty and preserved the existing report. [Reference](examples/gate-reference.json) · [Replay tests](../../tests/Alpine.Tests/HeadlessReplayTests.cs) |
| E1-05 · Packaged SDL and load failure | Passed | Native macOS Arm64 and hosted Windows X64 probes loaded packaged SDL 3.4.20. The local injected resolver failure exited 1 with `nativeLoadFailed`, target, library and remediation. The probe checks the library and architecture without initializing video. [SDL loader](../../src/Alpine.Platform.Sdl/SdlPlatform.cs) · [Binding guide](sdl-binding.md) |
| E1-06 · Ownership, close order and failure cleanup | Passed | Desktop takes the video reference before creating the window. Ordered unwind destroys the window before releasing video, on the event-loop owner thread. Fake-platform tests cover partial acquisition, single release, normal close and quit, cancellation, cleanup errors and bounded cycling. The physical macOS report confirms the ownership counts. [Desktop host](../../src/Alpine.Desktop/DesktopWindowHost.cs) · [Window tests](../../tests/Alpine.Tests/DesktopWindowHostTests.cs) |
| E1-07 · DPI conversion and surface changes | Passed | Synthetic coverage includes 1×, 1.25×, 1.5×, 2× and asymmetric ratios, half-open bounds, viewport offsets, resize and invalid/minimized surfaces. The code maps each axis with drawable/logical sizes and keeps UI scale separate. Native measurements appear in the A02 rows below. [Transform](../../src/Alpine.Desktop/WindowPointerTransform.cs) · [Transform tests](../../tests/Alpine.Tests/WindowPointerTransformTests.cs) |
| E1-07 · Focus reset and input routing | Passed | Fake-platform tests verify clearing a held shortcut and cancelling capture and composition, ignoring an unmatched release, one action per fresh click, and forwarding text without a shortcut. [Input state](../../src/Alpine.Desktop/DesktopInputState.cs) · [Window tests](../../tests/Alpine.Tests/DesktopWindowHostTests.cs) |
| E1-07 · Suspension and clock behavior | Passed | Synthetic checks cover explicit suspension, overlapping pause leases, an injected sleep gap, capture cancellation and retained debt on an ordinary awake stall. The SDL platform supplies native awake-time and sleep-bias clocks. Native sleep observations appear in the A02 rows below. [Clock tests](../../tests/Alpine.Tests/FixedStepClockTests.cs) · [Desktop sleep clock](../../src/Alpine.Platform.Sdl/DesktopSleepClock.cs) |
| E1-08 · Repeatable automation and CI | Passed | The documented verifier passed in the checkout and in a new source-only directory with spaces. Each run executed 51 of 51 tests with zero failures and skips. The first sandboxed run returned 1 on VSTest listener denial and reported downstream checks as `notReached`. The runner checks TRX counts, bounds child runs, and records opt-in desktop skips. The active Windows job uses the same verifier with the exact SDK pin, target assertion and redacted artifact. The inactive two-platform candidate remains a draft. [Verifier](../../tools/Alpine.Verify/Program.cs) · [Active workflow](../../.github/workflows/e1-windows-x64.yml) · [Verification guide](VERIFY.md) |
| E1-09-Mac · Physical A01 launch, reopen and cycles | Passed | Matching implementation on Apple Silicon. Two operator Cocoa launches both closed normally, one with minimize/restore and the other with resize. All 100 stress cycles opened and closed with zero owned windows and video references after each cycle. No matching process remained. An earlier operator-unavailable launch timed out and the two later regular runs completed. [macOS report](evidence/osx-arm64.md#a01-native-window-lifecycle) |
| E1-09-Mac · Physical A02 | Passed | At the available 2× scale, the operator checked corners, center, resize, minimize and restore. Held Space and drags cancelled, and the first fresh click after restore counted once. Text, scroll and trackpad pinch were observed. Clamshell sleep and wake were corroborated by the OS log. Across the sleep gap, completed ticks stayed at 1293 and outstanding ticks stayed at five. The five earned ticks cleared when focus returned. [macOS report](evidence/osx-arm64.md#a02-native-input-and-suspend) |
| E1-09-Win · Hosted Windows x64 automation | Passed | The recorded `windows-2025` job completed successfully with 51 tests, the isolated package, matching replay and SDL 3.4.20. Its three desktop checks are recorded as `manualOptInRequired`. [Windows report](evidence/win-x64.md#e1-08-automated-verification) |
| E1-09-Win · Physical Windows x64 automation | Pending | Run the target-specific verifier on the physical machine used for A01 and A02, with the same reviewed inputs and SDK patch. The local macOS check for `--require-target win-x64` returned 1 with `runnerArchitectureMismatch`. |
| E1-09-Win · Physical A01 launch, reopen and cycles | Pending | Obtain two visible `windows`-driver launches with normal close, then 100 timed create, pump and destroy cycles with zero owned resources each cycle and no process left running. [Windows handoff](evidence/win-x64.md#handoff) |
| E1-09-Win · Physical A02 | Pending | Record actual display scaling and per-axis coordinates through resize, minimize and restore. Observe held-key and drag cancellation, the first fresh click, text, physical scrolling and ordinary system sleep and wake with no elapsed-time burst. [A02 procedure](desktop-window.md#e1-09-manual-a02-checks) |

## Source identity and replay parity

The [macOS report](evidence/osx-arm64.md) uses clean commit `08c87571984007d409bb1e4d1e0bb27629f7f611`. The [Windows report](evidence/win-x64.md) records GitHub Actions run `52597721464`, job `162755295394`, PR head `892e5448b8f16d1b951d8f1dc0d1bf66205c4cea`, base `6095578593a1e8ac2e35a3e35477eba799b2e489` and synthetic checkout `1fbb85b693d6e0674596a16993c61f6d6d7ed410`. The synthetic commit object is absent locally and the job did not capture porcelain status. The base is an ancestor of the PR head, and the recorded merge into `main` (`a9573b5`) has exactly the PR head's tree. The PR adds the active workflow and updates the verification guide. The reviewed checkout matches both reports' locally inspectable implementation inputs byte for byte and includes the same active workflow as the tested PR. The macOS desktop report remains applicable to the reviewed inputs.

Run these comparisons from the Git root in a POSIX shell. All four commands after the variable assignment exited 0 and all three diffs produced empty output. The last diff also checks the active workflow.

```sh
reviewed=8706053b640c80bd8704153d6228ad4977506fe6
git merge-base --is-ancestor 6095578 892e544
git diff --exit-code 892e544 a9573b5
git diff --exit-code 08c8757 "$reviewed" -- Alpine.slnx global.json Directory.Build.props Directory.Packages.props .gitattributes src tests tools docs/e1/examples
git diff --exit-code 892e544 "$reviewed" -- Alpine.slnx global.json Directory.Build.props Directory.Packages.props .gitattributes src tests tools docs/e1/examples .github/workflows/e1-windows-x64.yml
```

The three matching runs of the `gate` scenario in each verifier invocation use schema 1, seed 41, 12 ticks, commands `(tick 2, ID 101)` twice and `(tick 4, ID 102)` once. The result is 12 completed ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Token conservation and FIFO both hold.

| Identity | Local audit, macOS report and hosted Windows report |
|---|---|
| Normalized reference SHA-256 | `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` |
| Final state fingerprint | `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d` |

## Reproduce the local audit

Run from the Git root with the native SDK on `PATH` and with localhost available to VSTest. The audit used configured NuGet sources.

```sh
git rev-parse HEAD
git status --porcelain=v1
dotnet --version
dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
```

`dotnet --version` printed `10.0.405`. The verifier exited 0, with eight automated checks passing, all three desktop modes marked `manualOptInRequired`, and successful scratch cleanup. The local redacted summary is `artifacts/e1-verify/942221e7f0ca48f0bbfa30cec6731fe0.json` in the ignored artifacts directory. Before localhost access was granted, the same verifier exited 1 at `tests` with `testCommandFailedWithoutResults`. The diagnostic command below reproduced `SocketException (13): Permission denied` on the local listener. The successful rerun needed no source changes.

```sh
dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --logger trx --results-directory artifacts/e1-test-diagnostics -- RunConfiguration.TreatNoTestsAsError=true
```

Run this in a subshell from the Git root to reproduce the source-only result. The audit's copy passed the same eight automated checks and 51 tests with exit 0.

```sh
(
  set -e -o pipefail
  audit_copy=$(mktemp -d '/tmp/Alpine E1-10 clean.XXXXXX')
  trap 'rm -rf -- "$audit_copy"' EXIT
  git archive 8706053b640c80bd8704153d6228ad4977506fe6 | tar -xf - -C "$audit_copy"
  cd "$audit_copy"
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
)
```

Run these additional probes after the Release build. Expected exits are 1 for the injected loader failure, 1 for the unavailable video driver, and 1 for the unsupported requested target on this Mac.

```sh
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics --simulate-sdl-load-failure
env SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 25 --cycles 2
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --require-target win-x64
```

On macOS, launch the copied apphost with its own sandbox profile from a shell that can install one. Set `DOTNET_ROOT` to the native runtime installation before running the probe. `sandbox-exec` and `cmp` both exited 0. The initializer scan found no matches.

```sh
(
  set -e
  audit_run=$(mktemp -d '/tmp/Alpine E1-10 headless.XXXXXX')
  trap 'rm -rf -- "$audit_run"' EXIT
  cp -R src/Alpine.Headless/bin/Release/net10.0/. "$audit_run/"
  cp docs/e1/examples/gate-reference.json "$audit_run/"
  cd "$audit_run"
  profile='(version 1) (allow default) (deny mach-lookup) (deny iokit-open)'
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable DYLD_PRINT_INITIALIZERS=1 /usr/bin/sandbox-exec -p "$profile" ./Alpine.Headless --replay gate-reference.json --expect gate-reference.json > result.json 2> runtime.log
  cmp result.json gate-reference.json
  shasum -a 256 result.json
  if rg -i 'SDL|AppKit|Cocoa|CoreGraphics|Metal|OpenGL|CoreAudio|AudioToolbox|AVFoundation' runtime.log; then exit 1; fi
)
```

Repeat the altered replay check after the Release build. The prior report must compare byte for byte and stdout must stay empty. The verifier covers the package checks automatically. The package guide also provides standalone reproduction commands. [Package smoke guide](package-smoke.md)

```sh
(
  set -e
  audit_run=$(mktemp -d '/tmp/Alpine E1-10 replay.XXXXXX')
  trap 'rm -rf -- "$audit_run"' EXIT
  reference=docs/e1/examples/gate-reference.json
  cp "$reference" "$audit_run/report.json"
  sed 's/"tick":4/"tick":7/' "$reference" > "$audit_run/changed.json"
  code=0
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$audit_run/changed.json" --expect "$reference" --report "$audit_run/report.json" > "$audit_run/stdout" || code=$?
  test "$code" = 4
  test ! -s "$audit_run/stdout"
  cmp "$reference" "$audit_run/report.json"
)
```

## Remaining evidence and handoff

1. **E1-09-Win.** On physical Windows x64, use a clean checkout of the reviewed revision and the native .NET SDK 10.0.405. Open a logged-in desktop with the SDL video driver overrides unset. Run the commands below in order. Check that the normal launches use `windows`, close normally, and can reopen. Confirm all 100 cycles have zero remaining owned windows and video references and that there is no lingering process. During the input run record the A02 observations in the guide, including actual scaling and ordinary sleep and wake. Compare the replay hashes and record results in the Windows evidence file and matching status row. [E1-09 prompt](prompts/09-platform.md) · [A02 procedure](desktop-window.md#e1-09-manual-a02-checks)
2. **E1-10.** Repeat the identity and replay comparison and refresh this matrix after the physical Windows report is available. If Windows exposes a shared implementation defect, repair it at the earliest affected task and repeat the dependent automated and native checks on both platforms against the revised inputs. [E1-10 prompt](prompts/10-audit.md)

```powershell
git rev-parse HEAD
git status --porcelain=v1
dotnet --version
dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target win-x64
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop window
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop window
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop cycles
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop input
```

The tested macOS hardware supplied one 2× display scale and no confirmed IME composition path. Its OS, display, and gestures limit the scope of the macOS evidence. The hosted Windows result covers the native library probe and managed checks in a VM. Windows DPI behavior, event translation and system suspend on the physical desktop remain open.

SkiGame owns adoption of the tested package archive and its exact lock, its feed and restore configuration, and validation of its own modules, content, replays and platform builds. E1's external consumer exercises the package contract with an independent project. The audited candidate is `Alpine.Core` `0.1.0-dev.1`. [SDK boundary](../engine/01-sdk.md)
