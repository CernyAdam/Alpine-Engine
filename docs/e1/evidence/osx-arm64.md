# E1-09 macOS arm64 evidence

Run date: 2026-12-29. Host status: **Passed**.

## Source and environment

| Item | Observed |
|---|---|
| Source | `08c87571984007d409bb1e4d1e0bb27629f7f611` (`Checks automation`). `git status --porcelain=v1` was empty at the start. All implementation inputs came from this clean revision, so no additional dirty-source fingerprint was needed. |
| OS and architecture | macOS 27.3.1 (26C91), physical Apple M3, arm64 shell and Mach-O binaries. The verifier reported Arm64 OS and process architectures and matched `osx-arm64`. |
| Toolchain | .NET SDK 10.0.405, .NET runtime 10.0.16, packaged SDL 3.4.20. |
| Hardware | MacBook Air, 16 GB unified memory, Apple M3 GPU with eight cores. |
| Display | One built-in Liquid Retina display. System Profiler reported 2560×1664 Retina. AppKit reported a 1710×1112-point desktop at 2× and Core Graphics reported a 3420×2224 backing mode. SDL reported 2× pixel density and 2× display scale. Evidence covers this one display scale. |
| Power | AC power, Low Power Mode off. |

Source and environment commands included `git rev-parse HEAD`, `git status --porcelain=v1`, `sw_vers`, `uname -m`, `arch`, `file` on the SDK host and Desktop apphost, `dotnet --version`, `dotnet --info`, `system_profiler SPHardwareDataType SPDisplaysDataType`, an AppKit and Core Graphics display query, `pmset -g ps` and `pmset -g custom`.

## E1-08 automated verification

With the native SDK on `PATH`, ran from the engine Git root:

```sh
dotnet --version
dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
```

The first run passed the SDK check, locked restore and Release build, then exited 1 at VSTest without results. The following diagnostic command reproduced `SocketException (13): Permission denied` on VSTest's local listener in the restricted runner:

```sh
dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --logger trx --results-directory artifacts/e1-test-diagnostics -- RunConfiguration.TreatNoTestsAsError=true
```

The same target-specific verifier command exited 0 with localhost access and the configured NuGet sources. No implementation repair was required for the listener failure.

| Check | Expected | Observed |
|---|---|---|
| Locked restore, Release build and test discovery | Solution and smoke tool build from locked dependencies, 51 passing tests | Both restores and builds passed. 51 of 51 tests executed and passed, 0 failed, 0 skipped. |
| Headless dependency boundary | Both dependency tests pass | Both passed. |
| Independent package consumption | Fresh archive installs in an external project using a private feed and fresh cache. Four invalid lock or archive cases are rejected. | Verifier passed the `Alpine.Core` 0.1.0-dev.1 smoke check, including external consumer restore, build and execution and the four rejection cases. |
| Headless replay | Three display-free processes and the saved report match the reference bytes | All matched at seed 41 and 12 completed ticks, with two committed events and one duplicate. |
| Native SDL diagnostic | Arm64 process loads packaged SDL 3.4.20 for `osx-arm64` | Passed. |
| Opt-in desktop checks | The automated run skips all three desktop modes | Window, cycles and input each reported `manualOptInRequired`. Desktop results follow below. |

- Final state fingerprint: `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`
- Normalized reference SHA-256: `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`

## A01 native window lifecycle

Ran against the logged-in Cocoa desktop with the SDL video driver overrides unset:

```sh
env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop cycles
env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 750 --cycles 3
env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop window
```

| Check | Expected | Observed |
|---|---|---|
| Stress test | 100 Cocoa create/pump/destroy cycles at 250 ms each, exit 0 within the watchdog, zero outstanding ownership after every cycle | Exit 0. The verifier confirmed all 100 opens and closes, `timedOut` for each cycle, and zero owned windows and video subsystem references after each cycle. |
| Timed smoke | Three Cocoa opens and closes at 750 ms each, exit 0 and zero outstanding ownership | Exit 0 with `timedOut`, three opens and closes in 2547.38 ms and zero owned windows and video subsystem references. Focus was gained and the last window measured 960×540 logical and 1920×1080 drawable. |
| Regular close and reopen | Two separate native launches, each with a normal close, exit 0 and zero outstanding ownership | Both operator runs exited 0 with `windowClosed`, one open, one close, zero owned windows and zero video subsystem references per run. Cocoa recorded minimize and restore on the first run. On the second run it recorded resize from 960×540 logical and 1920×1080 drawable to 1710×1074 logical and 3420×2148 drawable, then back. |

The first regular launch opened on Cocoa and gained focus. It reached the two-minute watchdog before the operator was available to close it. The verifier reported `timeout` and exit 124. Both subsequent operator runs passed.

A process check with `pgrep` after the final desktop command found zero matching Alpine Desktop or Alpine Verify processes.

## A02 native input and suspend

The [manual A02 checks](../desktop-window.md#e1-09-manual-a02-checks) define the operator sequence at the tested 2× scale.

```sh
env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop input
```

The three initial input runs exited 0 with `inputSummary`, a normal close and zero outstanding ownership. They recorded 64, 207 and 204 valid pointer samples with exact 2× mapping on both axes at 960×540 logical and 1920×1080 drawable. In the first run, the focus-loss and focus-gain transition held the completed tick count at 817 with no outstanding ticks. The second run logged one unmatched pointer release on focus loss with the click count unchanged. F2 toggled text focus in the second run. The operator reported stopping at F2 in that run, and the summary recorded zero text commits. The third run confirmed text delivery and the post-restore click.

In the guided follow-up on the same day and revision, the working tree contained the prior E1-09 report and status edits. The implementation inputs matched the clean revision above. The guided coordinates and resize, drag and gesture, and sleep and wake runs used the same `--desktop input` command. All three exited 0 with a normal close and zero outstanding ownership. A final `pgrep` check found zero matching Alpine Desktop or Alpine Verify processes.

| Operator check | Expected | Observed |
|---|---|---|
| Coordinates, resize, minimize and restore | Check all four corners and the center. Pixel coordinates follow each drawable/logical ratio, are null when minimized, and use the updated dimensions on restore. | Guided follow-up captured all four corners and the center and checked 181 valid pointer samples. All matched the per-axis ratios exactly. Cocoa reported resizes from 960×540 to 835×724, 426×406, then 840×673 logical, each with a 2× drawable. Valid samples at the initial size and two resized sizes matched the updated dimensions. The initial input run with minimize and restore returned null pixel coordinates in all 26 minimized snapshots and resumed 2× mapping after restore. The built-in display supplied the available 2× scale. |
| Focus loss and drag cancellation | Switching apps clears held Space and pointer capture. A fresh press fires one shortcut and releasing a cancelled drag does not click. Repeat across minimize and restore. | The initial held-Space test cleared `heldShortcuts` from 1 to 0 on focus loss. `shortcuts` stayed at 1 on focus loss and increased to 2 on a fresh press after return. In the guided drag run, switching apps during capture cleared `hasCapture` and raised `captureCancellations` from 0 to 1 before pointer release. Minimizing during a second held drag cleared capture and raised the count to 2 before release. Both stale releases were ignored with `clicks` still 0. |
| Single click after restore | The first deliberate click raises `clicks` by exactly one. | After the guided minimize-and-drag test, the first fresh down/up pair after restore raised `clicks` from 0 to 1. |
| Text focus and physical scrolling | F2 enables text entry, Space contributes to text commits without a shortcut, composition is handled where an IME is available, and scrolling increments `scrolls`. Trackpad pinch increments `pinchUpdates` when the driver delivers it. | The initial text run recorded nine commits while text focus was on, with no shortcut increment during typing. The guided drag and gesture run recorded 44 scroll events and 390 pinch updates on the built-in trackpad. The operator could not confirm a configured composition input source, so the optional IME path was untested. |
| Ordinary sleep and wake | `detectedSleeps` increases and the completed and outstanding ticks exclude elapsed sleep. Independent focus and minimize pauses survive until cleared. | The operator closed and reopened the lid during an untimed diagnostic run. `pmset -g log` corroborated clamshell sleep and wake. Across a 20.118 s gap between application samples, `detectedSleeps` rose from 0 to 1. Both samples held at 1293 completed and five outstanding ticks, with the focus pause active. The first focused sample after wake showed 1298 completed and zero outstanding ticks, consuming the five pre-existing ticks without a sleep-time burst. In the initial minimize test, all 26 minimized snapshots held at 1135 completed and 39 outstanding ticks. Focus returned ahead of restore and the minimize pause remained active until restore. |

## Handoff

macOS **Passed** E1-09 on the recorded revision with passing automation and native A01 and A02 evidence. The available hardware supplied one 2× display scale and a built-in trackpad. The optional IME composition path was untested on this host.

Run the separate Windows x64 verification on physical hardware with the same reviewed revision and the same SDK patch. Compare the replay fingerprint and normalized reference SHA-256 with this report.
