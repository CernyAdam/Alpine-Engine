# E1 handoff record

This is the implementation record for Codex sessions. Keep results factual. The offline prompt deck only helps select and copy tasks. It does not update this file.

| Task | State | Evidence or blocker |
|---|---|---|
| E1-01 | Passed | macOS arm64, SDK 10.0.405, 2 tests passed and both bootstrap hosts exited 0 |
| E1-02 | Passed | macOS arm64, local Alpine.Core package and isolated net10.0 consumer passed twice, including lock rejection checks |
| E1-03 | Passed | macOS arm64, 16 tests passed, both hosts exited 0 with JSON Lines on stderr, fresh package smoke passed |
| E1-04 | Passed | macOS arm64, 21 tests passed, reference replay matched across three processes and under display isolation |
| E1-05 | Passed | macOS arm64 loaded packaged SDL 3.4.20, injected failure exited 1, 21 tests and the display-free replay passed. Native Windows x64 check pending. |
| E1-06 | Passed | 33 tests and display-free replay passed. macOS Cocoa smoke opened and closed 3 windows with zero owned handles outstanding. Manual window controls and native Windows remain pending. |
| E1-07 | Passed | 51 tests, byte-identical display-free replay, and macOS Cocoa diagnostics passed. Physical input, sleep and native Windows scaling remain pending for E1-09. |
| E1-08 | Passed | macOS arm64 end-to-end verification and zero-test rejection passed. Native GUI evidence is pending on both hosts. The CI candidate is unverified. |
| E1-09-Mac | Passed | 2026-12-29, `08c8757`. Native arm64 automation passed (51 tests). A01 passed normal close and reopen and 100 Cocoa cycles. A02 passed at 2×, including held-input cancellation and native sleep/wake without a tick burst. [macOS evidence](evidence/osx-arm64.md) |
| E1-09-Win | Blocked | 2026-12-29. Hosted Windows x64 automation passed (51 tests, matching macOS replay, SDL 3.4.20). A01 and A02 require a physical Windows x64 desktop. [Windows evidence](evidence/win-x64.md) |
| E1-10 | Blocked | 2026-12-30, `8706053`. Audit automation passed in the checkout and a source-only copy. Physical Windows x64 automation, A01 and A02 remain pending under E1-09-Win. [Acceptance audit](ACCEPTANCE.md) |

## Session log

For each run append task ID, date, revision and any uncommitted changes under test, platform, SDK, changed interfaces, commands, observed results, missing checks and next action. Use Pending, In progress, Blocked or Passed. An implementation step may pass its local tests with explicit deferred native checks. E1-09 and E1-10 require actual evidence for their stated scope.

For E1-09 store each machine report in its own file. Merge both reports on the reviewed code revision before the final audit. In the case of changes, indicate the earliest affected task and rerun its dependent checks. Do not copy hostnames, user names, full local paths, private environment values or secrets into the record.

### E1-01 · 2026-12-28

- Tested uncommitted E1-01 changes over `2375c32` on macOS 27.3.1 with a native arm64 shell and Apple Git 2.54.0. No SDK or ancestor SDK pin was present. Microsoft's `dotnet-install.sh` installed the arm64 SDK in `~/.dotnet`. `dotnet --info`, `dotnet --list-sdks` and `dotnet --version` confirmed SDK 10.0.405 and runtime 10.0.16. The SDK pin allows later stable 10.0.4xx patches.
- Added `Alpine.slnx`, four `net10.0` production projects, a MSTest project, shared build and package settings, and NuGet lock files. Both hosts report `Alpine.Core.BuildIdentity.InformationalVersion` through `Alpine.Runtime.RuntimeInfo`.
- `dotnet restore` and `dotnet restore --locked-mode` restored all five projects. `dotnet build --configuration Release --no-restore` succeeded with 0 warnings and 0 errors. `dotnet test --configuration Release --no-build` passed 2 of 2 tests with 0 skipped.
- `dotnet run --project src/Alpine.Headless --configuration Release --no-build` and `dotnet run --project src/Alpine.Desktop --configuration Release --no-build` each printed the bootstrap version and exited 0 with display environment variables unset. Both launches also passed in a temporary source copy with no game checkout. In that copy, adding a direct Headless-to-Core reference caused the dependency test to fail as expected.
- Windows x64 verification remains pending. Window startup is scheduled for E1-06. Next prompt is [E1-02 · Prove independent package consumption](prompts/02-package.md).

### E1-02 · 2026-12-28

- Tested uncommitted E1-02 changes over `e648c71` on macOS 27.3.1 arm64 with SDK 10.0.405 and runtime 10.0.16. Core packs as `Alpine.Core` version `0.1.0-dev.1` and exposes that version through `BuildIdentity.InformationalVersion`, followed by the source revision. Added the schema 1 [engine lock example](examples/engine.lock.json), the standalone `tools/Alpine.PackageSmoke/` reader and consumer checks, and the [local package guide](package-smoke.md).
- `dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false` restored all five projects from the existing package cache. `dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false` succeeded with 0 warnings and 0 errors. `dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false` passed 2 of 2 with 0 skipped after allowing the VSTest localhost listener. Both bootstrap hosts exited 0.
- Built the package tool in Release and ran the following sequence twice from the Git root.

  ```sh
  dotnet build src/Alpine.Core/Alpine.Core.csproj --configuration Release --no-restore -t:Rebuild -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet pack src/Alpine.Core/Alpine.Core.csproj --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet run --project tools/Alpine.PackageSmoke --configuration Release --no-build -- write-lock 0.1.0-dev.1
  dotnet run --project tools/Alpine.PackageSmoke --configuration Release --no-build -- smoke "artifacts/packages/0.1.0-dev.1/engine.lock.json"
  ```

- Both runs produced `artifacts/packages/0.1.0-dev.1/Alpine.Core.0.1.0-dev.1.nupkg`. Archive inspection showed `lib/net10.0/Alpine.Core.dll` and NuGet metadata only. Each external consumer restored from the local feed into a fresh cache, built with 0 warnings and 0 errors, and printed `0.1.0-dev.1+e648c71006c586ae79adac0c204f1e01c88e2d59`. Both runs rejected schema 2, an absent version field, the unavailable exact version `0.0.0-missing` and a modified archive copy.
- Original SHA-256 stayed `398371bcbdbcfdbf6284d486bb19df7c7ce3353f850163d7470370407f92daa1` throughout run 1 and `a4f75de70e0ebec3dec02b06ae4de5b36a2fe3011b8b01260f06065178dfac87` throughout run 2. The user NuGet configuration digest matched before and after the two runs. `dotnet run --project tools/Alpine.PackageSmoke --configuration Release --no-build -- verify-lock "docs/e1/examples/engine.lock.json"` verified the example against run 2's archive. The guide's macOS import also restored, built and ran in a separate temporary project.
- Native Windows x64 package and PowerShell checks remain pending. Next prompt is [E1-03 · Implement lifecycle, clocks and diagnostics](prompts/03-runtime.md).

### E1-03 · 2026-12-28

- Tested uncommitted E1-03 changes over `6c82b0e` on macOS 27.3.1 arm64 with SDK 10.0.405 and runtime 10.0.16. Both entry points now use `RuntimeHost` through `RuntimeBootstrap`. The host runs ordered service initialization, reverse cleanup and real-time or explicit ticks. The fixed-step clock accepts an injected monotonic `TimeProvider`, retains fractional time and outstanding ticks, and supports independent pause leases and deliberate rebasing. Diagnostics use operation-scoped bounded history and JSON Lines on stderr.
- Ran the following commands from the Git root with the installed SDK on `PATH`.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false
  env -u DISPLAY -u WAYLAND_DISPLAY dotnet run --project src/Alpine.Headless --configuration Release --no-build
  env -u DISPLAY -u WAYLAND_DISPLAY dotnet run --project src/Alpine.Desktop --configuration Release --no-build
  python3 docs/build_plan.py
  git diff --check
  ```

- Locked restore reported all projects up to date. Release build reported 0 warnings and 0 errors. VSTest initially reported `SocketException (13): Permission denied` on its local listener. The same test command with localhost access reported 16 passed, 0 failed and 0 skipped. The cases cover fractional accumulation, slow-frame debt, overlapping pauses, declared suspend, cancellation and repeated disposal, injected failures at each service and clock startup stage, and overlapping sessions. Both hosts exited 0 with empty stdout and four stderr JSON records in order, `initializing`, `running`, `stopping` and `disposed`. Both reported build `0.1.0-dev.1+6c82b0e7b91f9a0a4dcd2f8806e0dfc695b9bda0`. The plan generator reported 16 chapters and 31 tables. `git diff --check` exited 0.
- Packed and tested a fresh archive in an isolated temporary directory using the E1-02 tool.

  ```sh
  dotnet restore tools/Alpine.PackageSmoke/Alpine.PackageSmoke.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build tools/Alpine.PackageSmoke/Alpine.PackageSmoke.csproj --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  smoke_root="$(mktemp -d "${TMPDIR:-/tmp}/Alpine E1-03.XXXXXX")"
  trap 'rm -rf -- "$smoke_root"' EXIT
  cp Alpine.slnx global.json "$smoke_root/"
  dotnet pack src/Alpine.Core/Alpine.Core.csproj --configuration Release --no-build --no-restore -m:1 -nr:false -p:PackageOutputPath="$smoke_root/artifacts/packages/0.1.0-dev.1"
  smoke_tool="$PWD/tools/Alpine.PackageSmoke/bin/Release/net10.0/Alpine.PackageSmoke.dll"
  (
    cd "$smoke_root"
    dotnet "$smoke_tool" write-lock 0.1.0-dev.1
    dotnet "$smoke_tool" smoke "artifacts/packages/0.1.0-dev.1/engine.lock.json"
  )
  dotnet "$smoke_tool" verify-lock "docs/e1/examples/engine.lock.json"
  ```

- Package tool and external consumer builds reported 0 warnings and 0 errors. Pack created `Alpine.Core.0.1.0-dev.1.nupkg` and printed its existing missing-readme advisory. The isolated `net10.0` consumer restored, built and printed `0.1.0-dev.1+6c82b0e7b91f9a0a4dcd2f8806e0dfc695b9bda0`. The smoke tool rejected schema 2, a missing version field, an unavailable exact version and an altered archive. The fresh package digest remained `2a5631acec512ac745d1c2a1cf718ea199db1609cede07c703eb25aae9277ba1` through the rejection checks. The checked-in example still verified against the existing local archive.
- Native Windows x64 runtime and package checks remain pending. Native focus and sleep/resume checks on both desktop platforms follow SDL window integration. Next prompt is [E1-04 · Build the headless replay scaffold](prompts/04-headless.md).

### E1-04 · 2026-12-28

- Tested uncommitted E1-04 changes over `5070c2d` on macOS 27.3.1 arm64 with SDK 10.0.405 and runtime 10.0.16. `Alpine.Headless` now generates or replays the schema 1 gate fixture, verifies a baseline with `--expect`, and can publish a report with `--report` or print build and runtime details with `--diagnostics`. Both execution modes use the E1-03 runtime host. The [replay guide](headless-replay.md) documents the flags, bounds, report and exit codes.
- Locked restore succeeded, the Release build had 0 warnings and 0 errors, and all 21 tests passed with 0 skipped. The VSTest listener needed localhost access. With a temporary `libSDL3.dylib` marker in the Headless output, the filtered dependency test failed with `Unexpected native output`. The full suite passed after removing the marker.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter FullyQualifiedName~HeadlessOutputHasOnlyManagedEngineDependencies
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false
  git diff --check
  ```

- Ran these commands in fresh processes with `DISPLAY` and `WAYLAND_DISPLAY` unset and SDL video and audio drivers set to `alpine-unavailable`. All three exited 0 with byte-identical stdout and four lifecycle records on stderr. The [recorded report](examples/gate-reference.json) is also the E1-09 parity input. At 12 of 12 ticks it recorded two committed events, one duplicate, four admitted tokens, one waiting token and both invariants true. Its fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`.

  ```sh
  reference=docs/e1/examples/gate-reference.json
  run_root="$(mktemp -d "${TMPDIR:-/tmp}/Alpine E1-04.XXXXXX")"
  unset DISPLAY WAYLAND_DISPLAY
  export SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks 12 --culture en-US --expect "$reference" --report "$run_root/report.json"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$run_root/report.json" --culture fr-FR --frames-ms 25,115,40 --expect "$reference"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$run_root/report.json" --culture ar-SA --frames-ms 1290 --expect "$reference"
  sed 's/"tick":4/"tick":7/' "$run_root/report.json" > "$run_root/changed.json"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$run_root/changed.json" --expect "$reference" --report "$run_root/report.json"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks -1 --report "$run_root/report.json"
  cmp "$reference" "$run_root/report.json"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks 0
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --diagnostics
  ```

- Moving command 102 to tick 7 exited 4 with an assertion identifying `input` and `finalStateFingerprint`. A negative tick count exited 1. Both failures left stdout empty and the prior report unchanged. Zero ticks exited 0 with five waiting tokens and zero events and duplicates. Diagnostics exited 0 and reported macOS, Arm64 OS and process, .NET 10.0.16, and build `0.1.0-dev.1+5070c2da9a2ea48560e0eec428b52bb70c538044`.
- Copied the apphost, its managed output and the reference into a temporary directory. From that directory the following isolated run returned 0 and `cmp result.json gate-reference.json` returned 0. The dyld initializer trace contained no SDL, AppKit, Cocoa, CoreGraphics, Metal, OpenGL, CoreAudio, AudioToolbox or AVFoundation initializer.

  ```sh
  profile='(version 1) (allow default) (deny mach-lookup) (deny iokit-open)'
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable DYLD_PRINT_INITIALIZERS=1 DOTNET_ROOT="$HOME/.dotnet" /usr/bin/sandbox-exec -p "$profile" ./Alpine.Headless --replay gate-reference.json --expect gate-reference.json > result.json 2> runtime.log
  ```

- Windows x64 replay parity and the native A01 desktop window checks remain pending for E1-09. Next prompt is [E1-05 · Isolate SDL3 and verify native loading](prompts/05-binding.md).

### E1-05 · 2026-12-28

- Tested uncommitted E1-05 changes over `d56bdf9` on macOS 27.3.1 arm64 with SDK 10.0.405 and runtime 10.0.16. Added `Alpine.Platform.Sdl`, exact `3.4.20` SDL3-CS managed and native package locks, and Desktop's `--diagnostics` and `--simulate-sdl-load-failure` flags. The default tests no longer reference Desktop. The [SDL binding guide](sdl-binding.md) records package provenance, loader behavior, the ABI checks and redistribution terms. The current ppy package labels a bundled SDL `3.5.0` development build with a stable NuGet version, so Alpine uses the matching SDL3-CS `3.4.20` package set.
- Ran these commands from the Git root with the installed SDK on `PATH` and `verification_packages` set to the temporary NuGet cache. Locked restore used the configured feed and audit service. The build had 0 warnings and 0 errors. All 21 tests passed with 0 skipped after allowing VSTest's localhost listener. Both the Headless and test builds had SDL-free dependency manifests and output directories. Desktop's dependency manifest contained the SDL runtime assets, and its restore graph excluded the binding DLL from compile assets.

  ```sh
  dotnet restore Alpine.slnx --locked-mode --packages "$verification_packages" -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics --simulate-sdl-load-failure
  git diff --check
  ```

- Each probe wrote one stderr JSON record with empty stdout. Success exited 0 and reported macOS Arm64 OS and process, `osx-arm64`, and `libSDL3.dylib` version `3.4.20`. The injected failure exited 1 with `nativeLoadFailed`, the target, expected filename, and retry and restore instructions. `DYLD_PRINT_LIBRARIES=1` confirmed the packaged path on success and no SDL load in the bootstrap, injected failure or replay. A temporary copy made without the native assets also exited 1 with `nativeLoadFailed`.
- Inspected both NuGet natives with `file`, `nm` and `objdump`. Both contained all 29 checked exports. `clang -std=c11 -I headers -fsyntax-only abi/layout.c` passed the arm64 native layout assertions. An isolated .NET probe matched the checked struct sizes and offsets, including the 128-byte event union, round-tripped SDL user events using poll and timed wait, and listed `metal` and `vulkan` without creating a device. Windows header compilation still requires a Windows SDK or C headers. The Windows DLL imports `VCRUNTIME140.dll`, so the native Windows run must have the v14 x64 Redistributable available. No C++ toolchain was installed.
- In a temporary source copy, `dotnet publish src/Alpine.Desktop/Alpine.Desktop.csproj --configuration Release --runtime "$rid" --self-contained false --output "$publish_root/$rid" -p:RestorePackagesPath="$verification_packages" -m:1 -nr:false -p:UseSharedCompilation=false` succeeded for `osx-arm64` and `win-x64`. Each flattened library matched the respective NuGet asset byte for byte. The macOS published app passed `--diagnostics`. The Windows apphost and DLL were inspected as x86-64 PE files.
- With `DISPLAY` and `WAYLAND_DISPLAY` unset and SDL video and audio drivers set to `alpine-unavailable`, the following commands all returned 0 and matched the reference byte for byte. The isolated `sandbox-exec` replay from E1-04 also returned 0 with no SDL, display, graphics or audio initializers. The reference fingerprint remains `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`.

  ```sh
  reference=docs/e1/examples/gate-reference.json
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks 12 --culture en-US --report "$verification_dir/gate-report.json" --expect "$reference"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$verification_dir/gate-report.json" --culture fr-FR --frames-ms 25,115,40 --expect "$reference"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$verification_dir/gate-report.json" --culture ar-SA --frames-ms 1290 --expect "$reference"
  ```

- A native Windows x64 diagnostic and event ABI run remain pending. Next prompt is [E1-06 · Launch and retire a native window](prompts/06-window.md).

### E1-06 · 2026-12-28

- Tested uncommitted changes over `f7cef6b` on macOS 27.3.1 arm64 with SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The default Desktop entry point opens a 960×540 resizable high-density window and waits for events on the thread that owns SDL video. `--smoke-ms <milliseconds> [--cycles <count>]` adds timed lifetimes and a JSON report. Each cycle uses RuntimeHost stages for video and window acquisition and destroys the window before releasing video. See the [interactive and timed launch guide for macOS and Windows](desktop-window.md).
- Locked restore used the existing E1-05 package cache with audit disabled for the offline restore. The Release build had 0 warnings and 0 errors. VSTest passed 33 of 33 with localhost access. The 12 new fake-platform cases exercise failed initialization and creation, failure after acquisition, original SDL error retention through cleanup failure, idempotent shutdown, close and quit, resize and window-state changes, cancellation and repeated timed runs, including continuous events.

  ```sh
  dotnet restore Alpine.slnx --locked-mode --packages "$verification_packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  timeout -k 5s 45s dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics --simulate-sdl-load-failure
  SDL_VIDEO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 25 --cycles 2
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 0
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 25 --cycles 101
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --help
  ```

- The native probe reported `osx-arm64` and SDL `3.4.20` with exit 0. The injected loader failure exited 1 with `nativeLoadFailed`. The unavailable video driver exited 1 with the original SDL initialization error and zero open, closed and outstanding ownership counts. Invalid duration and cycle values exited 1 with usage, and help exited 0. The sandboxed Cocoa launch also exited cleanly with code 1 and reported that the driver found no displays.
- With desktop access the following Cocoa runs both exited 0 with three opens, three closes and zero owned windows and video references after each cycle. The first run reported 2,582.045 ms and the second 2,556.838 ms wall time. Both reported 960×540 logical and 1920×1080 drawable pixels, a focus-gained event and final flags `focused: true`, `minimized: false`. `/usr/bin/time -l` independently measured 131,579,904 bytes of peak process RSS for the second run. A separate bounded launch of the Release apphost with zero arguments stayed open until the test sent SIGINT, then exited 0 with `cancelled`, one open, one close and zero outstanding ownership.

  ```sh
  env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER timeout -k 3s 15s dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 750 --cycles 3
  /usr/bin/time -l src/Alpine.Desktop/bin/Release/net10.0/Alpine.Desktop --smoke-ms 750 --cycles 3
  src/Alpine.Desktop/bin/Release/net10.0/Alpine.Desktop
  ```

- With display variables unset and SDL drivers set to `alpine-unavailable`, all three replay processes exited 0 and matched the reference byte for byte. The isolated Headless apphost also exited 0 under the E1-04 `sandbox-exec` profile denying display access, with no SDL, display, graphics or audio initializers. The fingerprint remains `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`.

  ```sh
  reference=docs/e1/examples/gate-reference.json
  unset DISPLAY WAYLAND_DISPLAY
  export SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks 12 --culture en-US --report "$verification_dir/gate-report.json" --expect "$reference"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$verification_dir/gate-report.json" --culture fr-FR --frames-ms 25,115,40 --expect "$reference"
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$verification_dir/gate-report.json" --culture ar-SA --frames-ms 1290 --expect "$reference"
  ```

- Pending native checks include macOS title-bar resize, minimize, restore and close, and Command-Q. Desktop controls timed out before they could drive the test window. The watchdog cancelled the temporary test app and both owned counts returned to zero. The Windows x64 native probe, event ABI, build and test suite, replay, and interactive and timed window checks remain pending. Use the exact commands in the [launch guide](desktop-window.md). The 100-cycle run on each platform is reserved for E1-09. Next prompt is [E1-07 · Handle input, high DPI and suspension](prompts/07-input.md).

### E1-07 · 2026-12-28

- Tested uncommitted E1-07 changes over `30e00bb` on macOS 27.3.1 arm64 with SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The managed desktop event interface now carries monotonic timestamps, window and device IDs, and modifiers. It feeds physical shortcuts, primary clicks, scroll, pinch zoom and separate composition and commit actions. Window state reports logical size, drawable size, pixel density and UI display scale. The managed transform applies per-axis drawable ratios and framebuffer viewport offsets. The desktop loop cancels held input on focus or surface loss and pauses for independent lifecycle reasons. An awake-only clock and a paired OS clock check exclude sleep time while retaining earned tick debt.
- Ran the following commands with the installed SDK on `PATH`, `verification_packages` pointing to the existing SDL and test package cache, and `verification_dir` pointing to an isolated temporary directory.

  ```sh
  dotnet restore Alpine.slnx --locked-mode --packages "$verification_packages" --source "$verification_packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  timeout -k 5s 45s dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --help
  env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER timeout -k 3s 15s dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --input-diagnostics --smoke-ms 750 --cycles 3
  env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER timeout -k 3s 10s dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 250
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json > "$verification_dir/replay.json"
  cmp docs/e1/examples/gate-reference.json "$verification_dir/replay.json"
  git diff --check
  ```

- Locked restore and Release build passed with 0 build warnings and 0 errors. With localhost access for VSTest, all 51 tests passed with 0 skipped. The new cases cover 1×, 1.25×, 1.5×, 2× and asymmetric mapping, corners and viewport edges, rapid resizing and zero surfaces, held-key and drag cancellation, a single action per press and release, text focus, a ten-minute injected suspend and overlapping pauses. An awake stall retained tick debt. The native probe reported `osx-arm64` and SDL 3.4.20. Help and both timed Cocoa commands exited 0. The diagnostic run reported three opens and closes, zero owned handles, 960×540 logical and 1920×1080 drawable, density and display scale both 2, and 41, 45 and 45 ticks with zero outstanding ticks. The default timed run produced zero input records. Replay stdout matched the reference byte for byte with fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`.
- Built a temporary .NET probe and ran `env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER timeout -k 3s 15s dotnet "$probe_dll"` against native Cocoa SDL. It exited 0 after checking Retina window metrics, foreign-window filtering and translation of queued key, composition and commit, motion, button, wheel, pinch, suspend and resume events. The probe used `SDL_PushEvent` for input. Direct desktop event access was denied by macOS and the desktop control tool timed out before it could drive the window. Physical keyboard, pointer, application switching, trackpad and actual sleep/resume observations remain pending, along with Windows x64 and its display scales. The [desktop input guide](desktop-window.md#e1-09-manual-a02-checks) lists the manual checks for both hosts. Next prompt is [E1-08 · Automate the foundation checks](prompts/08-automation.md).

### E1-08 · 2026-12-28

- Tested the uncommitted E1-08 implementation over `073eb0c` in the engine checkout and a source-only temporary copy, both with spaces in their paths. The local host was macOS 27.3.1 with native Arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. Added the standalone verifier, opt-in desktop modes and [verification guide](VERIFY.md). The [GitHub Actions candidate](ci/github-actions.yml) is inactive and unverified.
- Ran `dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64` in the checkout and `dotnet run --project tools/Alpine.Verify --configuration Release` in the source-only copy. Both exited 0 with locked restore, Release build, 51 passed tests, zero failed or skipped tests, the headless dependency checks, isolated `Alpine.Core` 0.1.0-dev.1 package consumption and the native diagnostic probe passing. Each reported the three manual desktop checks as skipped. VSTest needed localhost access.
- All three replay processes matched the gate reference byte for byte at seed 41 and 12 completed ticks. The final state fingerprint was `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The normalized reference SHA-256 was `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.
- Repeated the default command after removing test discovery attributes in the temporary copy. It reported zero tests, propagated exit 1 and recorded pass, fail and skipped results. The sandboxed `--offline-cache` run also propagated VSTest's exit 1 when the listener was denied, after successful locked restore and build. A local `--require-target win-x64` run rejected the architecture mismatch with exit 1. Checked the JSON summaries for path leakage and confirmed Git ignores them.
- Next prompt is [E1-09 · Collect native evidence on this computer](prompts/09-platform.md), once on native Apple Silicon macOS and once on native Windows x64 with the same reviewed inputs. Desktop launch and reopen, 100 lifecycle cycles, and physical A02 observations remain pending on both hosts. Windows automated verification and execution of the CI candidate also remain pending.

### E1-10 · 2026-12-30

- Audited clean revision `8706053b640c80bd8704153d6228ad4977506fe6` on macOS 27.3.1 Arm64 using SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. This documentation-only audit updated the status and added [ACCEPTANCE.md](ACCEPTANCE.md).
- `dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64` exited 0 in the checkout and a fresh source-only copy with spaces in its path. Both runs passed locked restore, Release build, 51 tests with zero failures or skips, isolated `Alpine.Core` `0.1.0-dev.1` consumption and lock rejections, display-free replay and native SDL diagnostics. The first sandboxed attempt exited 1 when VSTest could not bind localhost. The successful runs used localhost access. The injected loader and video startup failures each exited 1 as expected, and the altered replay exited 4 while preserving the report. [Reproduction commands](ACCEPTANCE.md#reproduce-the-local-audit)
- Compared implementation inputs with macOS evidence at `08c8757` and the Windows CI PR head `892e544`. The inputs match. Both reports and both local reruns agree on the reference SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` and final state fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The matching macOS report supplies physical A01 and A02. Windows CI supplies automated Windows x64 results.
- Focused repair prompt for [E1-09-Win](prompts/09-platform.md)

  > On a physical Windows x64 desktop, verify the reviewed inputs at `8706053b640c80bd8704153d6228ad4977506fe6` using SDK 10.0.405. Run the target-specific verifier and compare both replay hashes. Complete A01 with two visible normal launches and 100 clean ownership cycles, then complete A02 with observed DPI mapping, resize/minimize/restore, focus and drag cancellation, a single fresh click, text, physical scrolling and ordinary sleep and wake. Update the Windows evidence and E1-09-Win row. Rerun E1-10 after both native reports cover the reviewed inputs.
