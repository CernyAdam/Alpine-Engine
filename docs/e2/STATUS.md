# E2 · Graphics handoff record

Read the [execution guide](README.md) and [E1 handoff](../e1/STATUS.md) before starting. This file tracks actual work. Opening the deck and regenerating the documents leave these rows unchanged.

| Task | State | Evidence or blocker |
|---|---|---|
| E2-01 | Passed | 61 tests passed. Native Apple M3 Metal device and window claim passed with a 1920 × 1080 `B8G8R8A8Unorm` swapchain and zero outstanding owned resources. Native Direct3D 12 remains pending. |
| E2-02 | Passed | 73 tests passed. Native Metal presented 120 clear frames and resumed presentation after resize and minimize in a second run. Both runs ended with zero outstanding owned resources. Native Direct3D 12 remains pending. |
| E2-03 | Passed | Two clean cooks matched for DXIL and MSL. Reflection and failure checks passed on both targets. Native shader and pipeline checks follow in E2-04. [Cook guide](shader-cook.md) |
| E2-04 | Passed | Apple M3 Metal presented 120 frames. Five fenced RGBA samples matched exactly and closing with a queued readback retired every owner. 87 tests passed. Native Direct3D 12 remains pending. [Run guide](triangle-readback.md) |
| E2-05 | Passed | A04 passed on Apple M3 Metal in the checkout and in a published app. A rejected slot change preserved identical pixels, and a compatible change drew new pixels and retired the prior pipeline. 89 tests passed. Native Direct3D 12 remains pending. [Run guide](shader-reload.md) |
| E2-06 | Passed | Apple M3 Metal passed eight fixed-pose captures, both depth orders, mirrored winding and resize recovery. 100 tests passed. Native Direct3D 12 remains pending. [Run guide](cube-projection.md) |
| E2-07 | Passed | Apple M3 Metal passed 31 fenced material swatches, rejected flipped and wrong-gamma controls, and retired a queued upload on close. The cube regression and 108 tests passed. Native Direct3D 12 remains pending. [Run guide](material-readback.md) |
| E2-08 | Passed | Khronos reported zero errors and warnings. Two clean cooks matched byte for byte. CPU mesh, material, socket and failed-publication checks passed, as did 108 managed tests. [Cook and E2-09 handoff](rigid-cook.md) |
| E2-09 | Passed | Apple M3 Metal passed the native A03 cube, material sphere and chair suite. Six chair captures and the wrong-anchor control passed their expected outcomes. 111 managed tests passed. Native Direct3D 12 remains pending. [Run guide](chair-a03.md) |
| E2-10 | Passed | Two Apple M3 Metal runs matched all eight captures, sampled regions and workload counters. The separate 10,000-transform grid used 80 indexed draws. 122 managed tests passed. Native Direct3D 12 remains pending. [Run guide](hillside.md) |
| E2-11 | Passed | Apple M3 Metal observed close and simulated loss with an unsignaled upload fence. One recreation matched all 16 sampled regions and the original frame byte for byte. Zero invalid submissions or outstanding owners. 125 managed tests passed. Native Direct3D 12 remains pending. |
| E2-12 | Passed | Self-contained Desktop and Headless packages built for both RIDs. Native offline Apple M3 rehearsal passed 22 checks, including E1 replay, A03–A05, hillside and dependency controls. 125 managed tests passed. Native Windows and real clean-host launches remain pending. [Package guide](package.md) |
| E2-13 | Passed | 125 managed tests, both target packages and 22 automated Metal checks passed. Physical Windows, clean-host launches and hands-on observations remain for E2-14. [Verification guide](VERIFY.md) |
| E2-14-Mac | Blocked | Native Apple M3 Metal passed 22 automated checks and 22 offline rehearsal checks. Packaged presentation, resize, minimize, restore, close and reopen observed. Separate clean offline Mac launch pending. [macOS evidence](evidence/osx-arm64.md) |
| E2-14-Win | Pending | Native win-x64 · Direct3D 12 |
| E2-15 | Blocked | Native Metal passed 22 checks. Offline rehearsal exposed intermittent A05 upload overlap. Separate clean offline Mac launch, physical E1-09-Win, E2-14-Win and native pair remain open. [Acceptance audit](ACCEPTANCE.md) |

## Recording a run

Use Pending, In progress, Blocked or Passed. Check the actual implementation before resuming. Record which E1 checks remain open and how they affect this step. Keep missing platform observations explicit even when the local implementation passes. A skipped check supplies no evidence.

For E2-01 through E2-13, run the relevant focused tests and this baseline from the Git root. Use the existing [verifier](../e1/VERIFY.md) for the full foundation check. When changing a dependency, review and refresh its lock before the locked restore.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
git diff --check
```

Record date, task, revision and local changes, OS and architecture, SDK, changed interfaces, commands, exit codes, test counts, expected and observed results, deferred checks and next action. For native runs include the actual GPU driver, format, validation mode and artifact identifiers. Keep raw logs, caches, captures and packages in ignored storage. Omit usernames, hostnames, absolute local paths and secrets from shared reports.

E2-14 writes one report per target in `docs/e2/evidence/`. Retain the matching captures and summaries for review alongside the reports. Reconcile both rows in the audit checkout. If implementation inputs change, identify the earliest affected task and repeat dependent checks on both platforms. E2-15 records the verdict in `docs/e2/ACCEPTANCE.md`.

## Session log

Append a dated entry for each run below.

### E2-01 · 2026-12-30

- Tested uncommitted E2-01 changes over `35b43f900d902320f844e8f64aa8f9425bbd5fb6` on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The working tree was clean at the start. The E1 audit remains blocked on physical Windows x64 automation and A01/A02 observations. The local E1 prerequisites passed, including normal native shutdown and the display-free replay. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added the one-shot `Alpine.Desktop --gpu-probe` mode in `src/Alpine.Desktop/Program.cs`, `DesktopGpuProbe.cs` and `DesktopWindowHost.cs`. It reuses the E1 window on its owner thread and returns after inspecting the claimed swapchain. `RuntimeHost` unwinds the claim, device, window and video reference in that order. Added the managed `IDesktopGpuPlatform` contract and `SdlDesktopWindow.Gpu.cs` adapter in `src/Alpine.Platform.Sdl/` and extended `SdlDesktopWindow.cs`. Updated `tests/Alpine.Tests/Alpine.Tests.csproj` and `DesktopWindowHostTests.cs` for SDL-free fakes.
- Matched the pinned SDL3-CS `net10.0` assembly signatures against the SDL 3.4.20 headers and inspected both packaged native export tables with `nm -gU` and `objdump -p`. The 12 used entry points were present in each target binary. A temporary reflection check passed and confirmed Cdecl and one-byte Boolean marshaling. Its local log is `artifacts/e2-01/abi-net10.0.log`. SDL claims and releases the window's swapchain on the window thread. The adapter checks 2D color-target support for the selected format. The pinned properties API supplies an optional adapter name. Numeric device limits and active backend validation layers are unavailable through the pinned API. [SDL 3.4.20 GPU header](https://github.com/edwardgushchin/SDL/blob/f00dc919ca35b9756316e86c4777392de442f9b2/include/SDL3/SDL_gpu.h) · [Window claim](https://wiki.libsdl.org/SDL3/SDL_ClaimWindowForGPUDevice) · [Format support](https://wiki.libsdl.org/SDL3/SDL_GPUTextureSupportsFormat)
- The E1 verifier exited 0 before and after the change, with all eight automated checks passing and 51 then 61 tests passed. The verifier's three interactive modes reported `manualOptInRequired`. Separately, `--smoke-ms 50 --cycles 2` exited 0 before the change with two Cocoa opens and closes and zero owned handles each cycle. With the SDL video override set to an unavailable driver, `--smoke-ms 25 --cycles 2` exited 1 at video initialization with zero acquired handles. Display-free `--diagnostics` exited 0 and reported SDL 3.4.20 even with video overrides set to unavailable. `--diagnostics --simulate-sdl-load-failure` exited 1 with `nativeLoadFailed`. Verifier summaries are `artifacts/e1-verify/4f014ad2ede84c5f94017d8e57e2c390.json` and `artifacts/e1-verify/56990bca09644103b01e2a618934062e.json`. The initial sandboxed verifier exited 1 at the VSTest listener. The baseline restore also stalled in the sandbox and was cancelled with exit 130. The same documented commands passed with normal process and localhost access.

  ```sh
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~GpuProbe' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  ```

- Every command in the baseline exited 0. Release build reported zero warnings and errors. The focused run passed 10 tests and the full run passed 61, each with zero failures and skips. The focused cases cover both target requests, device creation failure, a wrong backend, claim failure, unusable format, cancellation at four points and repeated cleanup. The replay matched the reference bytes with display variables unset and SDL drivers set to unavailable. The copied apphost also exited 0 under the E1 Mach lookup and IOKit denial profile. The dyld scan found no SDL, display, graphics or audio initializers. Replay SHA-256 was `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` and the final state fingerprint was `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. [E1 verification procedure](../e1/VERIFY.md)
- Ran the following commands on the native arm64 desktop under a 30-second process watchdog.

  ```sh
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --gpu-probe
  env -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER SDL_GPU_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --gpu-probe
  ```

- The first run exited 0 with empty stdout and a `gpuProbe` record with `probeCompleted`. Requested and actual driver were both `metal` on Apple M3. Requested and supported shader formats were MSL and MetalLib. SDL debug mode was enabled and native validation and numeric limits were reported unavailable. The Cocoa window was claimed, the drawable measured 1920 × 1080 and `B8G8R8A8Unorm` supported 2D color-target use. Outstanding GPU devices, window claims, windows and video references were all zero. The second run exited 1 at `SDL_CreateGPUDevice`, identified the unavailable driver override, advised clearing it and reported the same zero ownership counts. The ignored artifacts are `artifacts/e2-01/osx-arm64-native-4295eec4-7029-4607-8573-656e548cf951.log` and `artifacts/e2-01/osx-arm64-unavailable-driver-41fa57b4-188e-4da8-a250-11225b7c1155.log`.
- Pending native check on physical Windows x64. With SDL GPU and video overrides cleared and the native .NET SDK on `PATH`, run `dotnet build Alpine.slnx --configuration Release` and `dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --gpu-probe` from the reviewed checkout. Require actual `direct3d12`, DXIL support, a usable swapchain format and zero ownership counts on exit. The Windows export check and fake target test supply static and managed coverage. Physical E1-09-Win remains open in the E1 handoff. [Windows E1 evidence](../e1/evidence/win-x64.md)
- Next action is [E2-02 · Present a clear frame and retire it safely](prompts/02-present.md).

### E2-02 · 2026-12-30

- Tested uncommitted E2-02 changes over `59e3882d0f9397431859424295d028763f52998b`. The working tree started clean. The host was macOS 27.3.1 (26C91), with arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. Physical Windows x64 automation and A01/A02 observations remain open in E1-09-Win and block the E1 audit. The local E1 prerequisites passed. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added `--render`, with optional `--frames <1-60000>`, in `src/Alpine.Desktop/Program.cs`. The bound counts frame attempts, including skips. Reused the E2-01 device and the existing window pump in `DesktopWindowHost.cs`. Render mode polls events while the surface is active, waits briefly to retry a missing drawable, and uses the existing idle event wait while minimized, suspended or zero-size. The pump still advances the E1 fixed clock and processes focus, sleep and input.
- Added `DesktopClearRenderer.cs` and `FrameResources.cs` in `src/Alpine.Desktop/`. The clear pass uses RGBA `(0.06, 0.48, 0.36, 1)`. The renderer records actual acquired pixel dimensions, refreshes the window pixel size and swapchain format after surface changes, and drains three reusable frame contexts in submission order. Frame-owned transient allocations and pending readbacks tracked by a context retire after its fence signals. The clear pass uses neither transient allocations nor readbacks. Ownership labels carry kind, generation and owner. The summary reports created, retired, peak and outstanding counts per kind, plus labels for any outstanding resources.
- Added `IDesktopFramePlatform.cs` and `SdlDesktopWindow.Frame.cs`, and updated `IDesktopWindowPlatform.cs` and `SdlDesktopWindow.cs` in `src/Alpine.Platform.Sdl/`. Matched the pinned binding against SDL 3.4.20 and confirmed all 12 new entry points in both packaged target binaries with `nm -gU` and `objdump -p`. The adapter keeps the swapchain texture local to acquisition and recording. A failed acquisition cancels the command buffer. A successful acquisition without a texture cancels an empty buffer or submits recorded work with a fence. Acquiring a texture requires submission. Both finishing paths consume the command buffer. Wait metrics measure explicit fence and device-idle waits on the CPU. [Pinned GPU header](https://github.com/edwardgushchin/SDL/blob/f00dc919ca35b9756316e86c4777392de442f9b2/include/SDL3/SDL_gpu.h) · [Swapchain acquisition](https://wiki.libsdl.org/SDL3/SDL_AcquireGPUSwapchainTexture) · [Command cancellation](https://wiki.libsdl.org/SDL3/SDL_CancelGPUCommandBuffer) · [Fenced submission](https://wiki.libsdl.org/SDL3/SDL_SubmitGPUCommandBufferAndAcquireFence)
- Added SDL-free cases in `tests/Alpine.Tests/DesktopClearRendererTests.cs` and extended the shared fake in `DesktopWindowHostTests.cs` and linked sources in `Alpine.Tests.csproj`. The focused run passed 22 cases, including 10 E2-01 cases. Across eight delayed fake submissions the renderer made five reuse waits and three drain waits, totaling 32 ms on the fake clock. Created and retired counts matched, with a peak of three each for fences, transients and readbacks. The remaining cases cover successful null acquisition with and without recorded work, rejection of a zero-presentation bounded run, coalesced resize with a format change, zero-size and minimized waits, command acquisition and recording errors, submission failure, fence wait failure, close and cancellation.
- Ran the baseline and full E1 verifier from the engine root. All commands below exited 0. The Release build had zero warnings and errors. The full suite passed 73 tests with zero failures and skips. The replay matched the reference bytes with display variables unset and SDL video and audio drivers set to unavailable. The verifier passed all eight automated checks and reported its three manual modes as `manualOptInRequired`. Its summary is `artifacts/e1-verify/533e989f9d2147e8b837d3fbcec9d694.json`. Initial sandboxed restore and build attempts timed out with exit 124, and the sandboxed Cocoa probe exited 1 because SDL saw no displays. The completed checks used normal process, localhost and graphical-session access.

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~DesktopWindowHostTests.Render|FullyQualifiedName~GpuProbe' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  ```

- Ran these commands in the native macOS graphical session under 30-second watchdogs. Each exited 0. SDL selected Cocoa and the requested Metal driver on Apple M3. The swapchain format was `B8G8R8A8Unorm`. SDL debug mode was enabled and native validation was reported unavailable. The E1 smoke opened and closed two windows with zero outstanding handles. E2-01 reclaimed all owned handles after probing the 1920 × 1080 swapchain. The bounded clear presented 120 of 120 attempts at 1920 × 1080, with zero skipped frames, zero explicit waits and zero outstanding resources. It created and retired 120 command buffers and 120 fences. Logs are `artifacts/e2-02/e1-window-smoke.log`, `artifacts/e2-02/e2-01-probe.log` (operation `d76a4200-a8c2-4bf2-9366-643c3303dd6c`) and `artifacts/e2-02/osx-arm64-native-clear.log` (operation `e22ce853-4773-4d96-8cfc-7248add79af4`).

  ```sh
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 50 --cycles 2
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --gpu-probe
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --render --frames 120
  ```

- A local exercise in ignored `artifacts/e2-02/native-resize/NativeResize.csproj` ran the same host and renderer, resizing the SDL window to 740 × 410 and then 800 × 450 logical points, minimizing it and restoring it after two skipped attempts. `dotnet build artifacts/e2-02/native-resize/NativeResize.csproj --configuration Release --no-restore` and `dotnet run --project artifacts/e2-02/native-resize/NativeResize.csproj --configuration Release --no-build` exited 0 with the GPU and video overrides cleared for the run. The summary recorded 88 presents, two minimized skips, four resize notifications, one minimize, one restore and a first presentation after restore at 1600 × 900. Three surface refreshes and zero explicit waits were recorded. It created and retired 88 fences, with a peak of three live fences and zero outstanding resources. The log is `artifacts/e2-02/osx-arm64-native-resize.log` (operation `7913308d-08cf-4e79-895d-30d8cb511e5a`).
- Native Windows x64 remains pending. On a physical Windows desktop with GPU and video overrides cleared, run the Release `--gpu-probe` and `--render --frames 120` commands. Require the actual `direct3d12` driver, nonzero presentations and zero outstanding resources. Run `--render` interactively and exercise resize, minimize, restore and close to record Windows drawable dimensions and retirement. The local fake and Windows export checks cover the relevant contracts in the meantime.
- Next action is [E2-03 · Cook and reflect HLSL for both targets](prompts/03-shaders.md).

### E2-03 · 2026-12-30

- Tested E2-03 over `a43a2d3a9d162d7f901c4dbf40e8253ccd80b8d0` from a clean checkout on macOS 27.3.1 (26C91), native arm64 OS and process, .NET SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. Offline tools used Python 3.13.7, DXC `v1.9.2602` (`21d28f72`), SPIRV-Cross `vulkan-sdk-1.4.350.0` (`1a6169566c73d3da552748fc372fe2bbb856e46e`), CMake 4.3.2 and Apple Clang 21.0.0. Both output targets were cooked on this Mac. The Microsoft Windows DXC archive matched the pinned digest and contained the documented `bin/x64` executables and DLLs. Physical Windows x64 automation and A01/A02 remain open under E1-09-Win and block the E1 audit. The offline cook and local E2-02 checks ran successfully. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added `shaders/triangle.hlsl`, `shaders/triangle_io.hlsli`, `shaders/sample_probe.hlsl` and `shaders/layout.json`. The triangle uses `TriangleVS` and `TrianglePS` and one 32-byte fragment uniform with `Tint` at byte 0 and `Bias` at byte 16. The sample fixture uses two texture/sampler pairs. Added `tools/Alpine.ShaderCook/cook.py`, `reflect.py`, `verify.py` and `toolchain.lock.json`, and documented setup, profiles, SDL bindings, manifest use and the separate native Metal library procedure in `docs/e2/shader-cook.md`. The cooker publishes schema 1 manifests and immutable target payloads through `current.json`. The offline tool sits outside the solution and player. [Cook guide](shader-cook.md)
- Both `cook.py` commands and both `verify.py` commands below exited 0. For each target, two fresh cooks matched byte for byte for the canonical manifests and all payloads. Bad HLSL, moving `SecondImage` from slot 1 to 3, moving `Bias` from byte 16 to 32, swapping sampler pairs, a missing binding, an extra binding, and a missing tool each exited 1 with the expected diagnostic. Each failure preserved the last published pointer and payload bytes. Changing `triangle_io.hlsli` changed the key, and restoring it republished the original set. Two simultaneous cooks per target also exited 0 and installed one complete set each. The independent DXIL validator (`dxv`) accepted all three `.dxil` files. Cook logs are in `artifacts/e2-03/verification/` under `cook-win-x64-2bwjqbgv` and `cook-osx-arm64-18x6d49g`.

  ```sh
  dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
  spirv_cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
  python3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  dxv=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxv
  (for shader in artifacts/shaders/win-x64/sets/44f13b661036df4bd7b59534221c56823ffd02af1b4d07fbef76aa62192618ab/*.dxil; do "$dxv" "$shader" || exit $?; done)
  ```

  | Target and set key | Published shader files |
  |---|---|
  | `win-x64` · `44f13b661036df4bd7b59534221c56823ffd02af1b4d07fbef76aa62192618ab` | `triangle.vert.dxil` (3,564 bytes), `triangle.frag.dxil` (3,636 bytes), `sample-probe.frag.dxil` (3,976 bytes) |
  | `osx-arm64` · `15b940f6d10d2267c4c9c4d64e34562b807eb684d7ef7d8caab6310d8790dc6d` | `triangle.vert.msl` (1,629 bytes), `triangle.frag.msl` (611 bytes), `sample-probe.frag.msl` (672 bytes) |

  Both sets and their manifests are under `artifacts/shaders/<target>/sets/<key>/`. The DXIL manifest SHA-256 is `f0611b7770f4e9a33369ba74a38171f91359952a71a5876bd7bccb9261156bf7`. The MSL manifest SHA-256 is `89635b73613bb56204765c6d191f26f4029de2a38727375c5c1c59cd4febfa03`.

- Ran the baseline and full E1 verifier with graphical-session and VSTest listener access. All commands below exited 0. Release build had zero warnings and errors. The focused run passed 22 tests and the full suite passed 73, with zero failures and skips. The isolated headless replay matched the reference with SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` and final state fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The verifier passed eight automated checks and reported its three interactive modes as `manualOptInRequired`. Summary is `artifacts/e1-verify/3589cda9edce477d8003d95dc3d672a9.json`.

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~DesktopWindowHostTests.Render|FullyQualifiedName~GpuProbe' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  ```

- Verified E2-02 in this checkout. Apple M3 selected `metal` with `B8G8R8A8Unorm`, SDL debug mode enabled and native validation reported unavailable. The clear run presented 120 of 120 attempts at 1920 × 1080 with zero outstanding resources. The existing ignored resize harness presented 88 frames, skipped two minimized attempts and resumed at 1600 × 900 with zero outstanding resources. Each command exited 0. Logs are `artifacts/e2-03/verification/native-clear.log` (operation `44dd0347-a563-4788-92da-66478b918a9c`) and `native-resize.log` (operation `1270a187-b433-47d6-80d8-86cd9ec8209f`) in the same directory.

  ```sh
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --render --frames 120
  dotnet build artifacts/e2-02/native-resize/NativeResize.csproj --configuration Release --no-restore
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project artifacts/e2-02/native-resize/NativeResize.csproj --configuration Release --no-build
  ```

- Native Windows E2-01/E2-02 coverage remains pending. Native shader loading, graphics pipeline creation and fenced triangle readback on both backends belong to E2-04. Xcode 27.3 (27C47) reported the optional Metal Toolchain missing when queried with `xcrun metal --version` (exit 1). The published Metal payload is MSL source.
- Next action is [E2-04 · Draw a triangle and verify GPU readback](prompts/04-triangle.md).

### E2-04 · 2026-12-30

- Tested uncommitted E2-04 changes over `7a28ec26b0acc8bea3c01f0a6c0c50b7c394453f` from a clean working tree on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. Physical Windows x64 automation and A01/A02 remain open under E1-09-Win and block the E1 audit. The local E1 prerequisites passed. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added the bounded Desktop `--triangle` mode in `src/Alpine.Desktop/Program.cs`, the runtime shader set loader in `TriangleShaderSet.cs`, and the session and capture in `DesktopTriangleProbe.cs` and `TrianglePixels.cs`. Updated the owner-thread host, three-frame renderer and ownership ledger in `DesktopWindowHost.cs`, `DesktopClearRenderer.cs` and `FrameResources.cs`. Added `IDesktopTrianglePlatform.cs` and `SdlDesktopWindow.Triangle.cs` in the SDL project, and reused swapchain acquisition and clear-pass recording in `SdlDesktopWindow.Frame.cs`. Added `DesktopTriangleProbeTests.cs`, extended the shared frame fake in `DesktopClearRendererTests.cs` and linked the managed sources in `Alpine.Tests.csproj`. Added the [native run guide](triangle-readback.md).
- Verified E2-03 in the checkout with the pinned tools. Both verifier commands exited 0. For each target the two clean cooks matched and invalid shaders, layouts and missing-tool cases exited 1 while preserving the previous set. The packaged macOS arm64 and Windows x64 SDL binaries both exposed the 27 inspected triangle and frame entry points. The runtime verifies schema, target, key, backend format, shader stages, SDL resource counts, the fragment uniform binding and byte layout, and payload sizes and SHA-256 digests before creating either shader. [Shader cook guide](shader-cook.md)

  ```sh
  shader_tools=artifacts/e2-03/toolchain
  dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
  spirv_cross="$shader_tools/spirv-cross-build/spirv-cross"
  python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  ```

- An initial sandboxed build stalled and exited 1 after cancellation. The baseline and full E1 verifier exited 0 with normal process and VSTest listener access. The final Release build had zero warnings and errors. The focused run passed 14 tests covering padded BGRA rows, uniform member offsets, stale identities, invalid target and stage metadata, a corrupted payload, delayed fences, close during readback, both pixel failures, timeout, empty capture and failed submission. The full suite passed 87 with zero failures and skips. The isolated replay matched the reference, with SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` and final state fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The E1 verifier passed its eight automated checks and reported its three interactive modes as `manualOptInRequired`. Its summary is `artifacts/e1-verify/7a3ee484697442b594a884452c823c90.json`.

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~Triangle' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  ```

- Ran the following on the native graphical desktop under 30-second per-command watchdogs with `SDL_GPU_DRIVER`, `SDL_VIDEO_DRIVER` and `SDL_VIDEODRIVER` unset. SDL selected Cocoa and the requested `metal` driver on Apple M3, with SDL debug mode enabled and native validation reported unavailable. The clear regression and triangle modes presented 120 frames each at 1920 × 1080 with a `B8G8R8A8Unorm` swapchain, and both exited 0. The triangle used the MSL key `15b940f6d10d2267c4c9c4d64e34562b807eb684d7ef7d8caab6310d8790dc6d` and manifest SHA-256 `89635b73613bb56204765c6d191f26f4029de2a38727375c5c1c59cd4febfa03`. The DXIL key for the pending Windows run is `44f13b661036df4bd7b59534221c56823ffd02af1b4d07fbef76aa62192618ab` with manifest SHA-256 `f0611b7770f4e9a33369ba74a38171f91359952a71a5876bd7bccb9261156bf7`.

  ```text
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --render --frames 120
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise close-after-queue
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise wrong-uniform
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise wrong-expectation
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --shader-dir artifacts/shaders/win-x64
  ```

- Frame 1 on device generation 1 produced a 300 × 180 offscreen `B8G8R8A8Unorm` capture with top-left rows and 1,280-byte download pitch. All five independently calculated linear RGBA samples matched exactly, with maximum error 0 against the limit of 2 byte values per channel. The queued-close run exited 0 with `windowClosed`, one presented frame, a pending readback at loop exit and the same PNG bytes. Both runs retired all owners. The wrong-uniform, wrong-expectation and wrong-target runs each exited 1 and retired all owners. The swapped uniform produced a maximum error of 161. The changed expectation produced a maximum error of 219. The wrong target reported the expected `osx-arm64` and observed `win-x64` before allocating shaders or a pipeline. The positive summaries and PNGs are under `artifacts/e2-04/b6fc49c27c4a4f69af60002f78569d84/` and `artifacts/e2-04/7dbe6e8e73b44550acf2da8357044eb9/`. An independent PNG check verified dimensions, chunk CRCs, gamma metadata and the sample bytes against both summaries. The positive PNG SHA-256 is `70882184cfe12e8c97eceb30dfbe33c68ed39fe3a02f96206d383cda56325e2e`. Raw logs and the independent capture check are under `artifacts/e2-04/`.
- **Next action** is to run the [same triangle and queued-close commands](triangle-readback.md) on a physical Windows x64 Direct3D 12 desktop, capture the driver and pixel evidence, and compare the results with Metal before [E2-05](prompts/05-reload.md). Native Direct3D 12 and cross-driver comparison remain pending.

### E2-05 · 2026-12-30

- Tested uncommitted E2-05 changes over `0f7b463a4662a8f2f422b8505514e4ac5ef6eafc` on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The working tree started clean. Physical Windows x64 automation and A01/A02 remain open under E1-09-Win and block the E1 audit. The automated foundation, E2-04 triangle and queued-close prerequisites passed locally. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added `--triangle-reload <fixture-directory>` in `src/Alpine.Desktop/Program.cs` and updated `DesktopClearRenderer.cs`, `DesktopTriangleProbe.cs`, `FrameResources.cs`, `TrianglePixels.cs` and `TriangleShaderSet.cs`. Added `TrianglePipelineCache.cs` and `TriangleReloadFixture.cs`. The cache owns one device session's pipelines and shader handles. Keys include both shader content IDs, variant bits, vertex layout, depth, blend, cull mode, sample count and color and depth formats. A staged replacement validates the material layout and constructs a complete native pipeline before updating the active selection at a frame boundary. Frame contexts retain each recorded pipeline through their fences. Changed the pipeline descriptor interface in `src/Alpine.Platform.Sdl/IDesktopTrianglePlatform.cs` and `SdlDesktopWindow.Triangle.cs`. SDL currently creates the procedural triangle configuration.
- Added `tools/Alpine.ShaderCook/prepare_reload.py` and updated `cook.py` and `reflect.py` to preserve structured stage and reflected-slot diagnostics. Preparation changes a staged copy of `triangle.hlsl`. The baseline pointer and installed payload digests survived the production cooker's refusal. SPIR-V reflection for Metal and DXIL reflection for Direct3D 12 both found `TriangleColor` at slot 1, expected slot 0, in fragment entry `TrianglePS` at `triangle.hlsl:3:34`. The rejected attempt published no set. The compatible variant exchanges red and blue in the fragment output using the original uniform contract. The two prepares for each target exited 0 and matched recursively byte for byte. Both existing offline verifiers exited 0 and confirmed reproducible clean cooks and preservation of the live set on invalid input. [Fixture guide](shader-reload.md)

  ```sh
  shader_tools=artifacts/e2-03/toolchain
  dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
  spirv_cross="$shader_tools/spirv-cross-build/spirv-cross"
  python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/prepare_reload.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/prepare_reload.py --target win-x64 --dxc "$dxc"
  ```

- Updated `tests/Alpine.Tests/Alpine.Tests.csproj` and `DesktopTriangleProbeTests.cs` and added `TrianglePipelineCacheTests.cs`. The focused run passed 16 tests. It verified a same-content cache hit across two cook identities, distinct entries for changes to each key field, generation isolation, rejection of a staged mismatched binding before allocating any candidate GPU resources, cleanup after injected pipeline creation failure, a successful retry and preservation of the old pipeline through two referencing fences. The full suite passed 89 tests with zero failures and skips. All baseline commands exited 0. Release build reported zero warnings and errors. The isolated replay matched the reference bytes with SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. The E1 verifier passed its eight automated checks and reported its three interactive modes as `manualOptInRequired`. Summary is `artifacts/e1-verify/d75692f807194de89a0990c42c865b21.json`. The first sandboxed E2-04 build attempt hit the watchdog and exited 124. Completed .NET checks used normal process and localhost access. Offline verification used Python 3.13.7 after the system Python 3.9 failed to import `hashlib.file_digest`.

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~Triangle' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  ```

- Ran the following commands with `SDL_GPU_DRIVER`, `SDL_VIDEO_DRIVER` and `SDL_VIDEODRIVER` unset in the native graphical session. Both E2-04 commands exited 0 before and after the implementation. The triangle presented 120 frames with five exact samples. The queued-close run presented one frame, drained the queued readback and retired all owners. The after-change operation IDs are `56523b71410a48c0b980c77e320b8bfc` and `490b797e838442849c3ce616816fbfce`. The A04 checkout and package runs each exited 0 and presented 120 frames. The package was framework-dependent and ran from an isolated temporary directory with only the published player and the copied fixture as inputs. The prepared Metal fixture is `artifacts/e2-05/fixtures/osx-arm64-ca9c6826113a4fb595c7a9c19fdc8b62`. The DXIL fixture for Windows is `artifacts/e2-05/fixtures/win-x64-22a71007043e4dfc89048e98c7b83de7`.

  ```text
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise close-after-queue
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle-reload <prepared-fixture>
  dotnet publish src/Alpine.Desktop --configuration Release --no-restore --self-contained false --output <temporary-directory>/player
  ./player/Alpine.Desktop --triangle-reload fixture
  ```

- Both A04 runs used the actual `metal` driver on Apple M3 with Cocoa, SDL debug enabled and native validation unavailable. The drawable was 1920 × 1080. The swapchain and 300 × 180 offscreen target used `B8G8R8A8Unorm` with top-left rows and a 1,280-byte download pitch. The Metal before and accepted cook keys were `b4872a090e75b641495670b0a8759a8f53c4e365841ba3c31655efb23f24fa97` and `135b3a35eb795ba8687a5cdd294a2f87e0287f34fb2a93ae875d5cfac38df05d`. The packaged run produced byte-identical PNGs to the checkout run at all phases. The summaries and PNGs are under `artifacts/e2-05/f5c6cff502e54479a24b8a447462149f/` and `artifacts/e2-05/package-evidence/c583c699bffc447fb39ce0553de39960/`.

  | Phase | Fenced frame | Device generation / pipeline serial | Upper RGBA | Lower-left RGBA | Lower-right RGBA |
  |---|---:|---|---|---|---|
  | Before | 1 | `1 / 7` | `(36, 135, 54, 223)` | `(155, 55, 53, 223)` | `(31, 57, 94, 223)` |
  | Rejected | 2 | `1 / 7` | `(36, 135, 54, 223)` | `(155, 55, 53, 223)` | `(31, 57, 94, 223)` |
  | Accepted | 3 | `1 / 25` | `(54, 135, 36, 223)` | `(53, 55, 155, 223)` | `(94, 57, 31, 223)` |

- Both background samples were `(8, 16, 24, 255)` in all captures. Every sampled channel matched exactly against the tolerance of 2. The before and rejected PNG SHA-256 was `70882184cfe12e8c97eceb30dfbe33c68ed39fe3a02f96206d383cda56325e2e`. The accepted PNG SHA-256 was `03fb7ef13c841be4b584a3190635c819989a67aa2dcc173acd54d7ef70db44fd`. Live pipeline count stayed at one after rejection. At the accepted boundary the checkout run held both pipelines while the old fence was pending. In the packaged run the old fence had already completed at that boundary. The last referencing frame for pipeline `1 / 7` was 2 in both runs. Each run recorded two successful pipeline creations, zero cache hits and two retirements. Two owners of each shader stage and three readbacks and download buffers were created and retired. All 120 pipeline references and fences retired, with zero outstanding ownership across all resource kinds.
- **Next action** is to run the [E2-04 triangle and queued-close checks](triangle-readback.md) and the [A04 fixture](shader-reload.md) on a physical Windows x64 Direct3D 12 desktop and compare the samples and retirements with Metal. Native Windows and cross-driver parity remain pending. The next implementation step is [E2-06](prompts/06-cube.md).

### E2-06 · 2026-12-30

- Tested uncommitted changes over `38cd5de4864a98dd86788fbc02607079bdb8368c` from a clean checkout on macOS 27.3.1 (26C91), native arm64 OS and process, .NET SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. Physical Windows x64 automation and A01/A02 observations remain open in E1-09-Win and block E1 acceptance. The local E1 prerequisites passed. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added row-vector transform composition in `src/Alpine.Core/WorldTransforms.cs`. Added the orbit, viewport and picking contract in `src/Alpine.Desktop/CubeProjection.cs`, the geometry and matrix upload in `CubeFixture.cs`, the probe and fence ownership in `DesktopCubeProbe.cs`, and the independent reference in `CubeEvidence.cs`. Updated `Program.cs`, `DesktopWindowHost.cs`, `DesktopClearRenderer.cs`, `FrameResources.cs` and `TriangleShaderSet.cs` for `--cube` and `--cube-probe`.
- Added `src/Alpine.Platform.Sdl/IDesktopCubePlatform.cs` and `SdlDesktopWindow.Cube.cs`. Reused the triangle shader and transfer ownership methods, padded BGRA download, PNG writer and blit recording in `SdlDesktopWindow.Triangle.cs` and the existing desktop path. The acquired drawable drives the main color and depth size. A second 320 × 240 target is composed in a known drawable rectangle. Resized attachments are retained by their referencing frame contexts. Added `shaders/cube.hlsl` and its vertex uniform layout in `shaders/layout.json`. Both packaged native export tables contained all eight newly used indexed draw entry points. Added `CubeProjectionTests.cs` and `DesktopCubeProbeTests.cs` and updated `DesktopTriangleProbeTests.cs` and `Alpine.Tests.csproj` for SDL-free tests. [Coordinate contract and reproduction](cube-projection.md)
- Verified E2-05 in the checkout with the existing Metal reload fixture before the cube build and again after it. Both commands exited 0 with A04 preserving the rejected capture, accepting the compatible change, and retiring the old pipeline. Relevant summaries are `artifacts/e2-05/7becd5ff3c804a138b466ad23f533aa1/summary.json` and `artifacts/e2-05/e2854929af114bdc89fa20d0fc4465f9/summary.json`. The two-cycle Cocoa smoke exited 0 and closed both windows with zero outstanding handles. The initial sandboxed prerequisite build exited 1 after compiling Core. The completed .NET checks used normal process and localhost access, and the native checks used the graphical session.
- The following focused and baseline checks exited 0. Release build had zero warnings and errors. The focused run passed 39 tests and the full run passed 100, both with zero failures and skips. The SDL-free cube tests cover transform composition, outward and mirrored winding, projection and inverse at four logical/drawable/target combinations, pixel centers, clipped and behind-camera points, stale revisions, minimized and restored surfaces, orbit limits and cancellation, attachment replacement with a fence still pending, and startup and partial-allocation failure. The display-free replay matched the reference bytes with SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. The E1 verifier passed its eight automated checks and reported its three interactive modes as `manualOptInRequired`. Its summary is `artifacts/e1-verify/019c5e53e6de48b9b2d888f1e9fa6e8c.json`.

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~Cube|FullyQualifiedName~Triangle|FullyQualifiedName~WindowPointerTransform' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  ```

- Cook and verification exited 0 for MSL and DXIL with Python 3.13.7, DXC `v1.9.2602` and pinned SPIRV-Cross `vulkan-sdk-1.4.350.0`. Both targets produced identical outputs across fresh cooks and kept their published sets after intentional failures. The Metal shader key was `acd8e49cf426608b599428619e1893784cd8b90d34f394d3e209a1d279f859ea`, with manifest SHA-256 `731b0acec420f05e34127596668c6ca3c50122e83308d7561add5802222ac641`. The DXIL key was `3e48c941553f7b51299de91293f1849a1ebf356cc53d5cb204304555e11192d8`. Logs are `artifacts/e2-06/{cook,verify}-{metal,dxil}.log`.

  ```sh
  shader_tools=artifacts/e2-03/toolchain
  dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
  spirv_cross="$shader_tools/spirv-cross-build/spirv-cross"
  python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
  ```

- The following commands exited 0 in the macOS session. SDL used Cocoa and the requested `metal` driver on Apple M3. The swapchain and color targets were `B8G8R8A8Unorm` with `D32Float` depth. SDL debug mode was enabled and native validation was unavailable. The fixed run presented 120 of 120 attempts with eight fenced captures and zero outstanding owners. It used a 1920 × 1080 main view and a 320 × 240 inset source displayed at `(1520,16,384,288)` on a 960 × 540 logical window. The summary and PNGs are under `artifacts/e2-06/806ddd1a4c134fa0b8bab06cd3ba86dd/`. All three stale picks per capture were rejected. The following errors were identical across all four cases.

  | Point | Main CPU error (px) | Main GPU error (px) | Main ray error (µm) | Inset CPU error (px) | Inset GPU error (px) | Inset ray error (µm) |
  |---|---:|---:|---:|---:|---:|---:|
  | P1 `(-1.9,1.3,1.1)` | 0.000014768 | 0.401191 | 6.354 | 0.000004836 | 0.315104 | 33.591 |
  | P2 `(1.6,1.5,0.9)` | 0.000036926 | 0.207403 | 8.118 | 0.000008761 | 0.294535 | 9.788 |
  | P3 `(0.4,-1.7,1.1)` | 0.000052981 | 0.567963 | 6.555 | 0.000011796 | 0.132404 | 24.887 |

- Both draw orders sampled the near cube’s +Z surface at the overlap, RGBA `(223,32,64,255)`, and showed +X green, +Y blue and +Z red on both targets. The isolated −Z witness left clear RGBA `(8,16,24,255)`. The mirror showed −X purple on the world +X side and kept +Y blue and +Z red with the witness culled. The control produced far +Z dark red `(112,16,32,255)` and the orange −Z witness `(255,128,32,255)`. Each swatch matched exactly.
- The ignored native resize exercise below used the same cube renderer. It resized through 740 × 410 and 800 × 450 logical points, minimized for two skipped attempts and resumed at 1600 × 900. The run presented 88 frames, observed one restored presentation, created and retired three color and three depth attachments, and ended with zero outstanding owners. Its log is `artifacts/e2-06/native-metal-resize.log` (operation `8b78b9e9-2843-43cf-9b16-4010b93a86c0`).

  ```sh
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 50 --cycles 2
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle-reload artifacts/e2-05/fixtures/osx-arm64-ca9c6826113a4fb595c7a9c19fdc8b62
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --cube-probe
  dotnet restore artifacts/e2-06/native-resize/NativeResize.csproj --locked-mode
  dotnet build artifacts/e2-06/native-resize/NativeResize.csproj --configuration Release --no-restore
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project artifacts/e2-06/native-resize/NativeResize.csproj --configuration Release --no-build
  ```

- Native Windows x64 Direct3D 12 remains pending. Run the fixed-pose capture and interactive resize, minimize and restore on that target with the cooked DXIL, and compare the results with the Metal captures. The A03 material sphere and chair remain open.
- Next action is [E2-07 · Check texture orientation and light a material sphere](prompts/07-materials.md).

### E2-07 · 2026-12-30

- Started from a clean working tree at `e69c281f85c6e58d57b94d2facbfca3cc8f12023` and tested the uncommitted E2-07 changes on macOS 27.3.1 (26C91), native arm64 OS and process, .NET SDK 10.0.405, .NET runtime 10.0.16 and packaged SDL 3.4.20. Before editing, the existing focused E2-06 check passed 39 tests and the cube probe exited 0 with eight passing captures and zero outstanding owners. The prerequisite capture is `artifacts/e2-06/27fb78afdd3c42269841af82c8443f5e/`. The initial restricted run could not access a Cocoa display. The successful native runs used graphical-session access, and .NET tests used the local test listener. Physical Windows x64 automation and A01/A02 remain open under E1-09-Win and block the E1 audit. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added `shaders/material.hlsl` and extended `shaders/layout.json` with vertex and fragment resources, five sampler pairs and three uniform blocks. Added `IDesktopMaterialPlatform.cs` and `SdlDesktopWindow.Material.cs` for validated upload footprints, fixed material vertex layout, sampler and pipeline creation, and the forward render pass. Extended `IDesktopTrianglePlatform.cs`, `SdlDesktopWindow.Triangle.cs` and `TriangleShaderSet.cs` to validate and create sampled shader stages. In Desktop, added `MaterialFixture.cs`, `MaterialTextures.cs`, `MaterialEvidence.cs` and `DesktopMaterialProbe.cs`. Updated `DesktopClearRenderer.cs`, `FrameResources.cs`, `DesktopWindowHost.cs`, `Program.cs` and `TrianglePixels.cs` for fence-gated publication, lifetime accounting, the probe and sRGB PNG output. Added `MaterialTests.cs`, linked the SDL-free sources in `Alpine.Tests.csproj` and recorded the contract and swatches in `docs/e2/material-readback.md`. [Material run guide](material-readback.md)
- All baseline and focused commands below exited 0. Release build had zero warnings and errors. The focused run passed 47 tests, and the full suite passed 108, with zero skipped or failed tests. The eight new tests cover sphere topology and tangent frames, padded-row repacking, invalid dimensions, pitches, mip indices and byte counts, missing optional maps, unsupported inputs, delayed publication and retirement, failed replacement, and close or cancellation. The baseline and display-free replays matched the reference bytes with SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. The two Cocoa smoke cycles opened and closed two windows with zero outstanding handles. The E1 verifier passed its eight automated checks and marked the three manual modes `manualOptInRequired`. Its summary is `artifacts/e1-verify/5675082cedbe41a2a16d294779592929.json`. Baseline and smoke logs are in `artifacts/e2-07/`.

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~Material|FullyQualifiedName~Cube|FullyQualifiedName~Triangle|FullyQualifiedName~WindowPointerTransform' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 50 --cycles 2
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  ```

- Cook and verification exited 0 for MSL and DXIL with Python 3.13.7, DXC `v1.9.2602` and pinned SPIRV-Cross `vulkan-sdk-1.4.350.0`. Both targets reproduced their clean outputs and preserved their published sets after intentional failures. MSL key `0a651e76009ddaa66efc69cac4612385b295e61980eab5f1a06b96a2417d0db5`, manifest SHA-256 `d68363824816a88a7bc271ccd13ae77fb7773b4308224dddee987fe25c3fd330`. DXIL key `69fab21449c18751fe57ed9d6da3cf382c62bc0db9a83488a4204f5911563583`, manifest SHA-256 `fcded6a0d5b548bb166f53868c26136a8e156f59e0b5cc6babc1f12868c75891`. Logs are `artifacts/e2-07/{cook,verify}-{metal,dxil}.log`.

  ```sh
  shader_tools=artifacts/e2-03/toolchain
  dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
  spirv_cross="$shader_tools/spirv-cross-build/spirv-cross"
  python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
  ```

- Native SDL used Cocoa and actual `metal` on Apple M3. The swapchain and 512 × 352 color capture used `B8G8R8A8Unorm` with `D32Float` depth. SDL debug mode was enabled and native validation was unavailable. The normal material run presented 120 frames with one shader variant, two pipelines and nine indexed draws per material frame. It staged 20,516 texture bytes, retired all 11 transfer buffers including geometry, and kept chart revision 1 live after rejecting its incompatible replacement. All 31 samples passed, including 15 exact unlit swatches, and the maximum error in the lit views was one RGBA8 code. [Exact capture commands, coordinates, tolerances and observed colors](material-readback.md)

  | Native command mode | Exit | Evidence directory and result |
  |---|---|---|
  | `--cube-probe` | 0 | `artifacts/e2-06/c10bb4cee81a4f07a92a1b37da394c08/` · 120 presentations, eight passing captures |
  | `--material-probe` | 0 | `artifacts/e2-07/0b146c33309040ec8a28194b70f2329a/` · 31 passing swatches |
  | `--material-probe --exercise flipped-texture` | 1 | `artifacts/e2-07/6f2f2a0fd20a40fcb2c70179276030a0/` · 12 swatch failures, maximum error 186 |
  | `--material-probe --exercise wrong-gamma` | 1 | `artifacts/e2-07/2bd2b63fd25247289554d08cdc86bf81/` · one swatch failure, maximum error 73 |
  | `--material-probe --exercise close-during-upload` | 0 | `artifacts/e2-07/82761ade7b09458bac6f1b3bff290562/` · one presented upload frame, pending candidates at close, zero published textures and captures |

- All five final native modes reported zero outstanding owners. Native Windows x64 Direct3D 12 still needs the material passes, negative controls and close exercise with the cooked DXIL, alongside the retained cube checks. A03 still needs the rigid GLB chair, mirrored shading and anchor observations. GPU device loss and recreation remain deferred to A05.
- Next action is [E2-08 · Cook a validated rigid GLB chair fixture](prompts/08-glb.md).

### E2-08 · 2026-12-30

- Tested the E2-08 working tree over `c5facf81994d09923bd53c8fcb270886cf106c02` from a clean Git root on macOS 27.3.1 (26C91), arm64, .NET SDK 10.0.405, CPython 3.13.7, zlib 1.2.12 and Node 24.24.0. Verified the retained E2-07 Metal report `0b146c33309040ec8a28194b70f2329a` against the checkout's selected MSL shader key and manifest digest. The focused material tests passed 4/4.
- Added the original `content/fixtures/chair/{generate.py,chair.glb,chair.asset.json}`, the offline `tools/Alpine.RigidCook/{cook.py,importer.py,rigid_profile.py,validate.cjs,verify.py}`, and the [rigid cook guide](rigid-cook.md). The new player-facing interface is a schema 1 CPU bundle of indexed geometry, material slots, RGBA8 image payloads and row-vector node/socket transforms. Stable UUIDs come from the tracked sidecar. The guide records the input limits, accepted fields, bundle layout, fixture coordinates, archive digest and reproduction commands.
- The pinned Khronos validator exited 0 with **0 errors, 0 warnings, 1 info, 0 hints**. Its sole message identified the intentional empty Grip node. Raw report in `artifacts/e2-08/validator.json`. Both empty-cache runs, including an accented path with spaces, produced identical manifests, payloads and complete archives. Bundle SHA-256 was `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`.
- The six display-free cook checks passed. The CPU reader observed 120 vertices, 180 indices, 60 outward-facing triangles, two expected slot UUIDs and the four authored color quadrants. Rest-world bounds were `(-1,0.375,-0.375)` to `(0.5,2.25,0.5)`. Grip was at `(-0.375,2.25,0.4375)` with its local Y axis pointing along world −Z. A rotated, mirrored and nonuniformly scaled parent placed Grip at `(-0.4375,2.25,0.75)`. All 25 malformed inputs failed with the expected diagnostics. An injected disk-full replacement error and a timed-out worker also preserved the previous readable bundle. A subsequent valid revision published successfully.
- Ran the following commands from the Git root. Each final command exited 0. The Release build had zero warnings and errors, the full managed suite passed 108/108 with zero skips, and the headless replay matched the reference bytes (SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`). The full E1 verifier passed its eight automated checks and reported its three manual modes as `manualOptInRequired`. Its summary is `artifacts/e1-verify/4b099e00b95b4b26a152217eb37acefd.json`. The initial sandboxed restore and build stalled and were stopped after both commands succeeded with normal MSBuild process access.

  ```sh
  node tools/Alpine.RigidCook/validate.cjs artifacts/e2-08/package content/fixtures/chair/chair.glb > artifacts/e2-08/validator.json
  python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable python3 tools/Alpine.RigidCook/verify.py
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~MaterialTests' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  git diff --check
  ```

- E2-08 required a CPU cook. Native chair rendering and mirrored shading remain pending on Metal and Direct3D 12. Physical Windows x64 E1 automation and A01/A02 observations remain open under E1-09-Win, and the E2-07 Direct3D 12 material run remains pending.
- Next action is [E2-09 · Rotate a textured chair and verify its mirror](prompts/09-chair.md).
### E2-09 · 2026-12-30

- Tested the E2-09 working tree over `491fba6a34400798bc7325fa486df2a69a0ea398` from a clean Git root on macOS 27.3.1 (26C91), native arm64, .NET SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The E1 audit remains blocked on physical Windows x64 automation and A01/A02 observations. The local E1 prerequisites passed, including display-free diagnostics and replay and a two-cycle Cocoa smoke with zero outstanding handles. [E1 acceptance](../e1/ACCEPTANCE.md)
- Rechecked the actual E2-08 inputs. The pinned validator reported 0 errors, 0 warnings, 1 intentional empty Grip node and 0 hints. The six CPU cook checks passed, including byte-for-byte clean cooks. The published bundle SHA-256 was `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`. Both cooks and the validator exited 0. [E2-08 verification and bundle contract](rigid-cook.md)
- Added `ChairAsset.cs`, `ChairPose.cs`, `ChairProbe.cs` and `ChairEvidence.cs` in `src/Alpine.Desktop/`. The desktop interfaces are `--chair` and `--chair-probe`, with optional `--chair-bundle` and `--shader-dir`. The loader pins the E2-08 manifest, verifies every dependency and resolves the material slot and Grip socket IDs. The probe combines reflection and nonuniform scale on the second instance. `.gitattributes` fixes the GLB and sidecar bytes across checkouts.
- Extracted shared GPU fixture handling into `src/Alpine.Desktop/MaterialSession.cs` and reused it in `DesktopMaterialProbe.cs`. Updated `DesktopClearRenderer.cs`, `DesktopWindowHost.cs` and `Program.cs` for the preview and fixed ticks. `MaterialFixture.cs` accepts a caller's camera and `MaterialEvidence.cs` shares the scalar lighting reference. `DesktopCubeProbe.cs` and `DesktopMaterialProbe.cs` report geometry digests. Added `ChairTests.cs` and linked the managed sources in `Alpine.Tests.csproj`. Added `tools/Alpine.A03/run.py` and the [A03 capture contract](chair-a03.md).
- Ran the following commands. The locked restore, Release build, focused test run, full test run, replay and diff check exited 0. The final build had zero warnings and errors. The focused run passed 7 tests, including managed transform, missing-content, schema and slot checks. The full suite passed 111/111 with zero skips. The isolated headless replay matched reference SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. The E1 verifier exited 0 after all eight automated checks and reported the three opt-in manual modes as skipped. Its summary is `artifacts/e1-verify/6bfe544bba00479999b24bd2ac1ed737.json`.

  ```sh
  node tools/Alpine.RigidCook/validate.cjs artifacts/e2-08/package content/fixtures/chair/chair.glb > artifacts/e2-09/validator.json
  python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
  python3 tools/Alpine.RigidCook/verify.py
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~ChairTests|FullyQualifiedName~MaterialTests' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  python3 tools/Alpine.A03/run.py
  git diff --check
  ```

- The A03 runner exited 0 on Apple M3 with actual `metal`, MSL/MetalLib support, a `B8G8R8A8Unorm` swapchain, SDL GPU debug mode enabled and native validation availability unreported by SDL. Retain the report index and all lossless captures under `artifacts/e2-09/a03/osx-arm64/d2505eabe9514f32933cf00f8f1641c1/` for E2-14. The cube, sphere and chair each exited 0 and left zero outstanding owners. The cube passed 8 captures and 34 exact swatches including both depth orders and the isolated culling witness. The sphere and material chart passed 31 swatches within one RGBA8 code including UV orientation and alpha cutoff. The chair used one vertex buffer, one index buffer and seven texture uploads, including both authored textures and five shared neutral resources.
- The chair passed 24 anchor comparisons and 60 lighting, UV, alloy and occlusion samples across six lossless captures. Its maximum errors were `1.222e-7 m` for CPU world position, `5.855e-5 px` for CPU projection, `0.6474 px` for the GPU glyph centroid and one code per RGBA8 channel. The wrong-anchor control exited 1, failed all 12 Grip checks, passed all 12 Body checks and had byte-identical PNGs to the normal run. Maximum Grip errors reached `0.09775 m` and `14.6539 px` at the GPU glyph. Visual inspection of ticks 24 and 336 showed opposite fabric quadrant order on the two copies and a change in which front surfaces received stronger sun. The magenta Grip and cyan Body glyphs were visible and the green witness stayed hidden.
- Native `--chair-probe --chair-bundle <file>` exited 1 before presenting for both an absent bundle and a bundle with a modified upholstery texel. The latter identified the `image-0.rgba8` hash failure. Native `--material-probe --exercise close-during-upload` exited 0 with a queued upload discarded and zero outstanding owners. Two native `--chair` smokes closed cleanly on SIGINT after 269 and 3,756 frames. Both windows stayed unfocused and recorded zero simulation ticks. The managed transform test and fixed GPU captures exercised the shared pose code at multiple ticks. These supporting logs are under `artifacts/e2-09/`.
- Native Windows x64 Direct3D 12 A03 remains pending. Run the same evidence collector there with the matching cooked DXIL shaders and retain that platform's report alongside Metal for E2-14. Next action is [E2-10 · Light a hillside and batch moving instances](prompts/10-hillside.md).

### E2-10 · 2026-12-30

- Tested uncommitted E2-10 changes over `5d2fe12072da8c9d204b771d5b498d3e9bc2d8ae` on macOS 27.3.1 (26C91), native arm64 OS and process, .NET SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The working tree started clean. Physical Windows x64 automation and A01/A02 remain open under E1-09-Win and block the E1 audit. The Mac foundation verifier passed all eight automated checks and reported its three interactive modes as `manualOptInRequired`. Its summary is `artifacts/e1-verify/c7e5acfd6d834941b81efbecadb98cbe.json`. [E1 acceptance](../e1/ACCEPTANCE.md)
- Added the desktop modes `--hillside`, `--hillside-probe` and `--hillside-stress` in `src/Alpine.Desktop/Program.cs`, `HillsideScene.cs`, `HillsideProbe.cs` and `HillsideEvidence.cs`. The material session, desktop host and renderer reuse the cooked chair, sun, depth, resource ledger and fenced readback. The instance stream adds a vertex input and native draw counters to `src/Alpine.Platform.Sdl/IDesktopMaterialPlatform.cs` and `SdlDesktopWindow.Material.cs`. `shaders/material.hlsl`, `shaders/layout.json` and `TriangleShaderSet.cs` add the reflected instance entry. `ChairProbe.cs`, `ChairEvidence.cs` and `DesktopMaterialProbe.cs` reuse the common fixture and material path. `FrameResources.cs` names the frame-owned instance buffers. Added `HillsideTests.cs`, linked the fixture in `Alpine.Tests.csproj`, and updated the material platform fake. Added the two-run collector in `tools/Alpine.Hillside/run.py` and the run guide. [Scene and run contract](hillside.md)
- Recooked the chair and verified native E2-09 before the renderer changes. The A03 evidence is `artifacts/e2-09/a03/osx-arm64/3b6af398c629492aa6078f7288c92e24/a03.json`. Repeated A03 after the shared shader and material changes. The cube, material sphere and chair passed, and the wrong-anchor control failed the expected Grip checks with identical chair images. The regression index is `artifacts/e2-09/a03/osx-arm64/ebff22930c7749b593f288ca29c55147/a03.json`. The offline shader cooks and deterministic verification exited 0 for MSL and DXIL. The cooked keys were `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277` for Metal and `2e4c1e0ff663fe51f5dad7ae4a2b10d1ca0d30c34cb3fcfa05ff374c6200e01f` for Direct3D 12. The verification runs matched clean outputs and rejected bad layouts with the previous set intact. Cook logs are under `artifacts/e2-10/cook/`.
- Locked restore, Release build, focused tests, full tests, normal and isolated replay, the E1 verifier and the diff check exited 0. Release build reported zero warnings and errors. The focused run passed 18 tests and the full run passed 122, with zero failures and skips. The hillside cases cover deterministic seeded geometry, winding, normals, UVs, bounds, stream reordering, offsets, fully culled and empty groups, and counts around the 256-instance limit through 10,000. The headless replay matched reference SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. Baseline logs are under `artifacts/e2-10/baseline/`.

  ```sh
  python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
  dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
  spirv_cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
  python3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.ShaderCook/verify.py --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.ShaderCook/verify.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~HillsideTests|FullyQualifiedName~ChairTests|FullyQualifiedName~MaterialTests' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  python3 tools/Alpine.A03/run.py
  python3 tools/Alpine.Hillside/run.py
  python3 tools/Alpine.Hillside/run.py --stress
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  git diff --check
  ```

- The small native collector exited 0 on Apple M3 with actual `metal`, MSL/MetalLib support, a `B8G8R8A8Unorm` swapchain, SDL GPU debug mode enabled and validation availability unreported by SDL. Both runs matched all eight PNGs byte for byte and all 128 fenced 3 × 3 regions per run. Maximum error was two RGBA8 codes. Reordering preserved pixels at tick 0. On the same camera at tick 16 all nine colored cap regions moved by 7.21–17.69 px and matched their expected colors. At (396, 489), the amber foreground produced RGBA8 (219, 142, 69, 255) with the cyan witness behind it. The control produced (48, 224, 229, 255) at the same pixel with the witness in front. Both matched exactly. Visual inspection of the west view showed the saddle, the two fabric bands on the turning chair, and the foreground cube below the moving group.
- Each small marker recorded 10 candidates, 9 visible props, 11 indexed draw calls including 6 instanced calls, 3,312 triangles, 3 pipeline binds and 2 pipeline changes, and 320 streamed upload bytes. Startup copied 104,784 mesh bytes and 280 texture staging bytes. Both runs reported peaks of 3 fences, 2 instance buffers, 2 readbacks, 2 download buffers and 8 upload buffers, with zero outstanding owners. The index is `artifacts/e2-10/verification/small/osx-arm64/e49f32217c7d484f806e18f38140c102/verification.json`. It links the reports and captures for native operations `3c2bcaa3c25f472792f64414302b736a` and `26d7fe356f304fb79b730ba19f4abc5f`. An additional native `--hillside` preview smoke presented 95 frames and exited 0 on SIGINT with zero outstanding owners. Its log is `artifacts/e2-10/baseline/preview.log`.
- After the small Metal comparison, the separate stress collector exited 0. It verified 10,000 visible transforms, 80 actual managed indexed draws, 120,000 triangles, one pipeline bind and 320,032 streamed bytes. Each submesh used 39 batches of 256 and a final 16-instance batch at byte offset 319,520. All 11 representative indices matched exactly, including both sides of batch boundaries and the last record. There were zero outstanding owners. Evidence is `artifacts/e2-10/verification/stress/osx-arm64/303b6653e46b4f8a8de6011fb61a84f1/verification.json` and native operation `1d117015d8d34d1cb8e88b45c817e3db`.
- CPU timing varied independently of the matched evidence. The first fixed capture recorded in 37.08 ms and 39.54 ms across the two processes. Subsequent captures recorded in 0.69–1.83 ms. CPU elapsed time from end of recording until readback was 8.70–43.78 ms across both runs. The separate stress capture recorded in 48.12 ms and reached readback in another 20.17 ms on the CPU. All three native evidence runs measured 0 ms of explicit fence or idle waits. GPU duration is unavailable via the pinned SDL GPU binding and is recorded as null.
- Native Windows x64 Direct3D 12 A03, the two small hillside runs and the separate stress capture remain pending. Run the Windows commands in the guide and retain the results alongside Metal at E2-14. Next action is [E2-11 · Close during upload and recreate the device](prompts/11-recovery.md). [Windows and macOS commands](hillside.md)

### E2-11 · 2026-12-30

- Tested uncommitted changes over `431f62a3b270839ecd6fcee64036c6c32cc83571` from a clean starting tree on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and packaged SDL 3.4.20. The E1 audit remains blocked on physical Windows x64 automation and A01/A02. The local E1 prerequisites, including native shutdown, SDL diagnostics and the display-free replay, passed. [E1 acceptance](../e1/ACCEPTANCE.md)
- Verified E2-10 in the starting checkout with the small and stress collectors. Both exited 0 with matching small-scene captures and 80 draws across 10,000 visible transforms in the stress case. The sandboxed attempt saw no display and supplied no native evidence. The graphical-session reports are `artifacts/e2-10/verification/small/osx-arm64/a71f6449577e4948aefc115656e58989/verification.json` and `artifacts/e2-10/verification/stress/osx-arm64/33b3efdc995b4db1b8c38bcf3887a310/verification.json`. Both collectors also exited 0 on the final implementation. The regression report IDs are `3b868b4ae8ae4ff5a798bdcbfffa7812` and `eb9ab330e21644eb88c52c9983ccb344`.
- Added opt-in `--exercise` values to `--hillside-probe` in `src/Alpine.Desktop/Program.cs`, `HillsideProbe.cs` and `UploadRecovery.cs`. The probe waits for the original `orbit-west` readback, queues a replacement from the retained cooked image, and submits a dedicated copy-only command buffer. The owner thread queries its fence at the boundary before polling events or recording more work. This records the actual command, fence, slot, device generation, staging bytes and queued CPU versus submitted GPU counts. A signaled fence at this boundary is reported as unobserved overlap and fails the exercise.
- Updated `DesktopWindowHost.cs`, `DesktopClearRenderer.cs`, `FrameResources.cs`, `MaterialSession.cs` and `MaterialTextures.cs` under `src/Alpine.Desktop/`. The close exercise queues the normal SDL window-close event and settles the copy fence. The lost-generation path discards pending readbacks and upload publication without polling or waiting on old fences. It hands native resources back to SDL before destruction. The ledger records invalidation independently from retirement. Deferred owners remain outstanding until SDL device destruction returns. Generation 0 in the per-device totals represents the host window and video reference. The replacement uses the same window, retained camera and CPU content, rechecks backend and formats, reinstates the cooked shaders and resources, and uploads them again. A late submission and completion from generation 1 reach the guards after generation 2 has reused their frame slot.
- Added the copy-only recording entry point in `src/Alpine.Platform.Sdl/IDesktopMaterialPlatform.cs` and `SdlDesktopWindow.Material.cs`. The replay of the old command and completion uses test inputs. SDL and the GPU perform the real copy submissions and fenced readbacks. No OS driver reset was requested. SDL 3.4.20 device destruction can drain work internally. The lost-generation path issues no application fence or idle wait, and the 30-second process watchdog bounded each native exercise. Hard driver hangs and actual device removal remain unobserved. [SDL transfer-buffer release](https://wiki.libsdl.org/SDL3/SDL_ReleaseGPUTransferBuffer) · [SDL fence release](https://wiki.libsdl.org/SDL3/SDL_ReleaseGPUFence) · [SDL 3.4.20 Metal backend](https://raw.githubusercontent.com/libsdl-org/SDL/release-3.4.20/src/gpu/metal/SDL_gpu_metal.m)
- Added three SDL-free cases in `tests/Alpine.Tests/RecoveryTests.cs` and updated its shared fakes in `DesktopTriangleProbeTests.cs`, `DesktopWindowHostTests.cs`, `MaterialTests.cs` and `Alpine.Tests.csproj`. The fake delays the copy fence on close, keeps it unsignaled on loss, rejects stale work after slot reuse, fails the second device creation, and repeats shutdown without additional native calls. The first full run exposed a change to the existing host ownership labels. The corrected ledger preserves those labels and records their host totals independently. All commands below exited 0 on the final implementation. The focused run passed 27 tests and the full run passed 125 with zero failures and skips. Release build reported zero warnings and errors. The isolated Headless replay matched reference SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. The E1 verifier passed all eight automated checks and reported its three interactive modes as `manualOptInRequired`. Its summary is `artifacts/e1-verify/c7dc70367196462f95e1a9cd9f361392.json`. Logs are under `artifacts/e2-11/baseline/final/`. [E1 verifier](../e1/VERIFY.md)

  ```sh
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~Recovery|FullyQualifiedName~Material|FullyQualifiedName~Hillside|FullyQualifiedName~RenderFinishesCommand' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  git diff --check
  ```

- With SDL GPU and video overrides cleared, ran the commands below against the existing E2-10 shader and chair cooks. The three exercise exits were 0, 0 and 1 in order. The actual driver was `metal` on Apple M3, with MSL/MetalLib and a `B8G8R8A8Unorm` swapchain. SDL GPU debug mode was enabled and native validation availability was unreported. The target shader key was `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277` and the chair bundle SHA-256 was `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`. [Cook and native hillside commands](hillside.md)

  ```sh
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics
  python3 tools/Alpine.Hillside/run.py
  python3 tools/Alpine.Hillside/run.py --stress
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --hillside-probe --exercise close-during-upload
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --hillside-probe --exercise recover-during-upload
  dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --hillside-probe --exercise fail-recreation
  ```

- All three exercises observed one submitted copy with an unsignaled fence at injection, a 4-byte staging allocation for `image-1.rgba8`, and zero queued CPU uploads at injection. Each opened and closed one window with zero invalid submissions and zero outstanding owners. The close settled the fence and completed shutdown in 55.47 ms with no recreation. Recovery invalidated generation 1 without querying the old fence again, rejected one stale submission and one stale completion, and captured a new frame on generation 2. Old-device teardown took 24.67 ms and final shutdown took 47.20 ms. Reports account separately for the old window claim, fence, color target, depth target, transfer buffer and candidate sampled texture at device teardown. The individual old copy's completion after simulated loss was unobserved.
- The original and recreated `orbit-west` captures in the recovery run matched the E2-10 reference in all 16 sample regions and the full RGBA image. Maximum error against the authored sample colors was one RGBA8 code. The RGBA SHA-256 was `23cc7090289ff4cedd1bc0e1198813269b81df3326af4476f20f98df369c5218`. The negative control failed after creating the replacement device, emitted `restartRequired` with “Restart Alpine Desktop”, cleaned up both device generations and exited 1 after its only recreation attempt. Its old-device teardown and shutdown took 28.44 ms and 35.09 ms. Headless also passed the isolated replay.
- The ignored capture and summary directories under `artifacts/e2-11/osx-arm64/` are `db1158fcf64a41fc91af01792f9399f7` for close, `64c72aa7e1904c55ae5433bd96c2bcc6` for recovery and `b59bcd78a75849e39fd75a8b6b80a578` for failed recreation. Logs are under `artifacts/e2-11/native/final/`.
- Native Windows x64 Direct3D 12 remains pending. On a physical Windows desktop, use the Windows cooks in the hillside guide and run the same three bounded exercises, in that order. Require `direct3d12` and DXIL in both checked generations, the unsignaled injection fence, the expected exit codes, matching original and recovered samples and zero invalid submissions or outstanding owners. Retain the report for E2-14. Next action is [E2-12 · Package both hosts and rehearse a clean launch](prompts/12-package.md).

### E2-12 · 2026-12-30

- Started from a clean checkout at `ba72f03444577398a069aa040ecfb44661a872fb` and tested the uncommitted changes listed below on macOS 27.3.1 (26C91), native arm64 OS and process, Apple M3, .NET SDK 10.0.405, .NET runtime 10.0.16 and SDL 3.4.20. The E1 audit still requires physical Windows x64 automation and A01/A02. E2-12 macOS packaging and local validation could run independently. [E1 acceptance](../e1/ACCEPTANCE.md)
- Verified E2-11 before packaging. The three managed recovery cases passed. The native checkout collector ran close, simulated loss with recovery, and failed recreation with exits 0, 0 and 1. It checked the unsignaled upload fence, original and recreated readbacks against the E2-10 reference, and balanced ownership. The operation IDs were `ff730f84715d42aa81d3aa6e07e42eb0`, `baa98a139c1d4896a42835e9757ae273` and `705128191e7842eb9df8caf0ac3fdadc`.
- Added `tools/Alpine.Package/build.py`, `package.lock.json` and `rehearse.py` for fresh per-RID Release packaging and bounded native launch. Added `src/Alpine.Desktop/DesktopPaths.cs` and updated its project, `Program.cs`, `HillsideProbe.cs` and `ChairAsset.cs` so verification packages resolve shaders, the chair and the A04 fixture relative to the apphost, with capture output under `ALPINE_EVIDENCE_ROOT`. Updated the app-local SDL failure remediation in `src/Alpine.Platform.Sdl/SdlPlatform.cs`. Documented layouts, Windows prerequisites, limits and commands in [the package guide](package.md).
- Ran the baseline below from the Git root. Each command exited 0. Release build reported zero warnings and errors. The test run passed 125 with zero failures and skips. The replay matched the E1 reference. The separate E1 verifier passed its eight automated checks, including the isolated Alpine.Core consumer, and reported its three interactive modes as `manualOptInRequired`. Evidence is `artifacts/e2-12/final-baseline.log` and `artifacts/e1-verify/b8db1e6f9bdf4bf292fd5018c620bbf4.json`.

  ```sh
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~RecoverySettlesCloseAndDiscardsLossWithOneRecreation' -- RunConfiguration.TreatNoTestsAsError=true
  python3 artifacts/e2-11/verify-native-local.py
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
  python3 -m py_compile tools/Alpine.Package/{build,rehearse}.py
  ```

- Ran the following builds from the offline local archive feed. The fresh staged RID locks use the exact entries from the portable NuGet locks, and the .NET runtime, apphost and SDL archives have separate SHA-512 pins. The initial RID restore rejected the portable-only lock graph (`NU1004`). Staging the RID graph and using locked restore resolved it. A static PE check initially read an export label as an import. Restricting the reader to import-table entries resolved it. A first rehearsal counted the sphere's source calibration PNG as a fourth capture. The collector now verifies the three referenced readbacks and the calibration image.

  ```sh
  dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
  spirv_cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
  python3 tools/Alpine.Package/build.py --target osx-arm64 --feed artifacts/e2-12/feed --dxc "$dxc" --spirv-cross "$spirv_cross"
  python3 tools/Alpine.Package/build.py --target win-x64 --feed artifacts/e2-12/feed --dxc "$dxc" --spirv-cross "$spirv_cross"
  ```

- Both builds exited 0 from new staging directories. They used DXC v1.9.2602 at revision `21d28f72`, and the Metal cook used SPIRV-Cross `vulkan-sdk-1.4.350.0`. The two inventories have identical normalized source input records and the same `alpine.rigid/1` chair SHA-256 `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`. Baseline shader keys are `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277` (MSL) and `2e4c1e0ff663fe51f5dad7ae4a2b10d1ca0d30c34cb3fcfa05ff374c6200e01f` (DXIL). The inventories cover 434 files per target, list the shader tool and replacement keys, and classify native imports. The staged SDL libraries matched the pinned archives byte for byte. Windows PE imports include `VCRUNTIME140.dll` for SDL. Windows and macOS package layouts and the Windows redistributable prerequisite are in the [package guide](package.md).

  | Target and scope | Package run | Build setup | Desktop footprint | Headless footprint |
  |---|---|---:|---:|---:|
  | `osx-arm64` native publish and Mach-O inspection | `4f4352e40e9246c6881d5374e3febe15` | 48.270 s | 94,752,084 bytes | 86,995,922 bytes |
  | `win-x64` cross-publish and PE inspection on macOS | `68f4fd6727554c369522d89e40839141` | 48.376 s | 85,575,457 bytes | 80,811,816 bytes |

  Inventories are `artifacts/e2-12/packages/<rid>/<run>/inventory.json`. Their SHA-256 values are `73ab230e5eec38d2acd980a4e3e5857cd52a40703b0aef8e8d286cfe7c647008` for macOS and `2d96f2250830defe0766645bd8982a58fffe1b96d7ac191c78a425111660d84a` for Windows.

- Ran the following on the native arm64 graphical workstation. The script runs the installed apphosts directly in `Alpine répétition …/Installation été` outside the checkout, with independent working and output directories. It denies network, writes to the copy and reads from the checkout, detected .NET SDK and specified Xcode developer directory. Headless also runs with display services denied and an initializer scan. The package source and good copy were checked against their inventory after the controls.

  ```sh
  mac_package=artifacts/e2-12/packages/osx-arm64/4f4352e40e9246c6881d5374e3febe15
  win_package=artifacts/e2-12/packages/win-x64/68f4fd6727554c369522d89e40839141
  python3 tools/Alpine.Package/rehearse.py "$mac_package" --other-target "$win_package" --deny-read "$(xcode-select -p)"
  ```

- The macOS rehearsal exited 0 with all 22 checks passing. Package copy and inventory verification took 1.335 s. Process-cold and immediately repeated wall times were 1,526 ms and 471 ms for Headless replay, and 1,787 ms and 973 ms for the GPU probe. The files had already been copied and hashed. The replay matched reference SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` in stdout and in the written report. No SDL, display, graphics or audio initializers appeared. Runtime diagnostics matched `.NET 10.0.16` and SDL `3.4.20`. Both probe runs selected actual `metal` on Apple M3 with MSL/MetalLib and `B8G8R8A8Unorm`. SDL GPU debug mode was enabled and native validation availability was unreported. The probe operation IDs were `3e55c653-62f6-495d-83e8-ea83ae296fb5` and `3f6fe6e1-f7d7-4ff8-8ebd-d180164d5938`.
- Packaged triangle, A03 cube, sphere and chair, and A04 shader rejection and replacement passed. The A03 wrong-anchor control failed only the Grip witnesses and returned 1 as expected. Both hillside runs matched all eight captures and sampled regions. The stress case produced 80 draws across 10,000 visible transforms. A05 observed the unsignaled upload on close and simulated loss, and the recovered generation matched all original samples and full RGBA SHA-256 `23cc7090289ff4cedd1bc0e1198813269b81df3326af4476f20f98df369c5218`. Recovery rejected one stale submission and one stale completion, with zero invalid submissions or outstanding owners. Failed recreation returned 1 and reported restart required. The four disposable dependency controls returned 1 and identified missing cooked shaders, the wrong target in `current.json`, a chair image digest mismatch and `nativeLoadFailed` for missing SDL. The exact apphost arguments, timings, exit codes, captures, operation IDs and summaries are in `artifacts/e2-12/rehearsals/25b631372f704cf29d77a18e38ae8dce/`.
- This run supplies macOS development-machine offline isolation and Windows cross-publish evidence. Physical Windows x64 apphost loading, redistributable resolution, Direct3D 12 and packaged A03–A05 and hillside remain pending. Offline launch on a separate clean native host remains pending for both RIDs. E2-14 also needs hands-on resize, minimize, restore, close and reopen evidence. Next action is [E2-13 · Automate graphics verification and evidence collection](prompts/13-automation.md).

### E2-13 · 2026-12-30

- Started from a clean working tree at `15b8159cb5db2444ef80506897075ae9a32d606a` in a checkout with spaces. Verified the E2-12 package builder, native inventory and rehearsal entry points. Ran with Python 3.13.7, macOS 27.3.1 (26C91), native Arm64 OS and process, .NET SDK 10.0.405, .NET runtime 10.0.16 and SDL 3.4.20. The E1 audit still needs the physical Windows x64 automation and A01/A02 evidence.
- Added `tools/Alpine.E2Verify/{run,evidence,process,controls}.py` and [the verification guide](VERIFY.md). The display-free command reuses E1 restore, build, discovery, dependency checks, isolated package consumption and replay. Updated `tools/Alpine.Verify/Program.cs` to report executed passes by test class from the existing TRX and accept the target together with the offline cache option. Updated `tools/Alpine.Package/build.py` to reuse its input digests for freshness checks and normalize validator source across checkouts. Added `src/Alpine.Desktop/DesktopResizeProbe.cs` and extended `src/Alpine.Desktop/Program.cs`, `src/Alpine.Desktop/DesktopWindowHost.cs` and `src/Alpine.Platform.Sdl/SdlDesktopWindow.cs` with the opt-in native resize, minimize and restore probe. E1 entry points and the hosted Windows workflow remain available.
- Ran every [baseline command](#recording-a-run) with exit 0. Release build had zero warnings and errors. VSTest discovered and passed 125 tests with zero failures and skips. The replay matched reference SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` and final state fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The private baseline log is `artifacts/e2-verify/e2-13-baseline-final.log`. The first dev builds caught a drawable size type mismatch, an overly broad offline feed override in the clean suite and a bundle digest requirement on the procedural stress fixture. The corrected runs are recorded below.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  dotnet restore Alpine.slnx --locked-mode
  dotnet build Alpine.slnx --configuration Release --no-restore
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
  git diff --check
  python3 tools/Alpine.E2Verify/run.py
  python3 tools/Alpine.E2Verify/run.py default --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  python3 tools/Alpine.E2Verify/run.py clean --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  python3 tools/Alpine.E2Verify/run.py controls
  dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName=Alpine.Tests.E2DisposableNoSuchTest' --logger trx --results-directory artifacts/e2-verify/e2-13-zero-tests -- RunConfiguration.TreatNoTestsAsError=true
  ```

- The negative VSTest command returned 1 with zero discovered tests. The six disposable controls observed child exit 19, exits 1 for zero test counts, missing capture, wrong backend and out-of-tolerance sample, and timeout exit 124 with the owned descendant terminated and an unrelated process alive. The controls suite exited 0.
- Ran the following targeted cooks, publishes, native graphics verification and E2-12 rehearsal from the checkout. The package paths are repository-relative. Both packages used the same 90 normalized source records and the same chair bundle SHA-256 `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`, with target-specific MSL and DXIL shader keys.

  ```sh
  dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
  cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
  python3 tools/Alpine.E2Verify/run.py shader --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross"
  python3 tools/Alpine.E2Verify/run.py shader --target win-x64 --dxc "$dxc"
  python3 tools/Alpine.E2Verify/run.py rigid --validator artifacts/e2-08/package
  python3 tools/Alpine.E2Verify/run.py package --target osx-arm64 --feed artifacts/e2-12/feed --dxc "$dxc" --spirv-cross "$cross"
  python3 tools/Alpine.E2Verify/run.py package --target win-x64 --feed artifacts/e2-12/feed --dxc "$dxc"
  mac_package=artifacts/e2-12/packages/osx-arm64/39d491db9feb4777aa8718f86d3b9fcf
  win_package=artifacts/e2-12/packages/win-x64/200683004eb8446f865231897ec07732
  python3 tools/Alpine.E2Verify/run.py native --target osx-arm64 --package "$mac_package"
  python3 tools/Alpine.Package/rehearse.py "$mac_package" --other-target "$win_package" --deny-read "$(xcode-select -p)"
  ```

| Suite | Exit | Passed | Failed | Skipped | Run under `artifacts/e2-verify/` |
|---|---:|---:|---:|---:|---|
| Default, configured feeds | 0 | 11 | 0 | 31 | `355608c430d047688e480978c9007f78` |
| Default, arm64 and offline | 0 | 11 | 0 | 31 | `8a5cc4f296874f44a98ef8f177fd06aa` |
| Clean, arm64 and fresh offline cache | 0 | 12 | 0 | 30 | `4b1a00e6ac474f4587819a244aa99135` |
| Disposable controls | 0 | 2 | 0 | 40 | `756792fac8a741df860a8d97839053b9` |
| Shader, osx-arm64 | 0 | 2 | 0 | 40 | `ff3153ba3712448d92ed9dfef6a432b3` |
| Shader, win-x64 | 0 | 2 | 0 | 40 | `b4d259f5b0314bbdb0acde6e7a58a183` |
| GLB cook and Khronos validator | 0 | 3 | 0 | 39 | `bed4b283f52d4780bdf32ea1b6f11fac` |
| Package, osx-arm64 | 0 | 2 | 0 | 40 | `b8ba7422c1ac47da8586570afecc1c05` |
| Package, win-x64 cross-publish | 0 | 2 | 0 | 40 | `8d76ad3a9320446184915ba7fa8c8075` |
| Native, osx-arm64 | 0 | 22 | 0 | 20 | `feb5cfcc5a0f4e8eb1ece1a06eda1c0e` |

- Counts include the source check. The individual summaries name each skipped out-of-scope suite and E1 interactive mode. The Apple M3 native run used requested and actual `metal`, `B8G8R8A8Unorm`, SDL debug mode enabled and native validation availability unreported. Both standalone replays matched the reference. The 800 × 450 logical resize reached a 1600 × 900 drawable. The probe presented 88 of 90 attempts with two minimized skips, four resize events, one restore and a post-restore presentation. The triangle and all A03–A05 cases passed, including the expected exits of 1 for wrong anchor and failed recreation. A05 overlapped an unsignaled upload, recreated once and reproduced the original image, with zero invalid submissions or outstanding owners. Both hillside runs matched all eight captures and the stress case drew 10,000 visible transforms in 80 draws. The per-run redacted summary and its referenced captures enumerate operation IDs, expected and actual samples, counters, ownership, timing scope and relative file digests.
- The E2-12 offline development-machine rehearsal exited 0 with 22 checks passed, including Arm64 diagnostics for both apphosts, the packaged replay, A03–A05, hillside and the four dependency controls. Its evidence is `artifacts/e2-12/rehearsals/27dda559839f4d8d87af35e58f7c24c1/`. Native Windows execution, both clean-host launches and both sets of hands-on observations remain open. Cross-target package inputs match. The native `pair` check awaits the physical Windows run.

  ```powershell
  py -3 tools/Alpine.E2Verify/run.py clean --target win-x64
  $dxc = 'artifacts/e2-03/toolchain/dxc-windows/bin/x64/dxc.exe'
  py -3 tools/Alpine.E2Verify/run.py package --target win-x64 --dxc $dxc --feed artifacts/e2-12/feed
  $winPackage = 'artifacts/e2-12/packages/win-x64/<run>'
  py -3 tools/Alpine.E2Verify/run.py native --target win-x64 --package $winPackage
  ```

- Next action is [E2-14 · Capture native graphics evidence](prompts/14-platform.md) on both reviewed physical hosts. Use the [hands-on and two-host checklist](VERIFY.md#hands-on-checks), retain both evidence directories for the audit, and run `pair` once they are available.

### E2-14-Mac · 2026-12-31

- Verified clean revision `a54a14366cc476cd5c64566886632e3b0751d873` on 2026-12-30 through 2026-12-31 local. Physical Apple M3, macOS 27.3.1 (26C91), native Arm64 OS and apphosts, .NET SDK 10.0.405, .NET runtime 10.0.16 and SDL 3.4.20. The 125 normalized source records hashed to `9fa23a033b6f9e8a3062b642f1f5fb0216e2831ef4e75c1c55b37693ba6845bc`. The two fresh package inventories agreed on all 90 package source records. [Commands, locks and fixture hashes](evidence/osx-arm64.md#reviewed-inputs-and-host)
- The default and empty-cache verification each passed 125 managed tests. The standalone Headless replay and both packaged repeats matched the reference bytes. The deterministic shader and chair cooks, Mac package, six disposable controls and 100-cycle Cocoa lifecycle test passed. The Windows cross-publish supplied the wrong-target shader for the Mac rehearsal. [Build and launch results](evidence/osx-arm64.md#commands-and-outcomes)
- The full native run in `artifacts/e2-verify/c0e4c0a2e1734b64b25fce32c68f5793/` passed 22 checks. Requested and actual `metal` agreed on Apple M3 with a usable `B8G8R8A8Unorm` swapchain, SDL GPU debug enabled and native validation availability unreported. The packaged preview visibly drew the clear and moving hillside and exercised native resize, minimize, restore, close and reopen at 2×. Triangle and A03 readbacks passed. A04 retained the live pipeline on the slot error and drew with the valid replacement. A05 reproduced the original image on generation 2 with zero invalid submissions or outstanding owners. Both hillside sequences matched at all eight poses and the stress fixture drew 10,000 visible transforms in 80 draws. [Native evidence and artifact inventory](evidence/osx-arm64.md#native-readbacks)
- **Blocked** on the separate clean offline Mac launch. The development-machine rehearsal passed all 22 checks with the documented isolation. The earliest unclosed Mac check is E2-12 clean-host launch. Complete it on a separate clean physical Mac and retain the operator record. Physical Windows Direct3D 12 and E1-09-Win A01/A02 remain pending. Pair the native summaries after the Windows run. [Handoff and gaps](evidence/osx-arm64.md#artifact-handoff-and-remaining-check)

### E2-15 · 2026-12-31

- Audited clean revision `f90ca82fc6f71a78831fbae58e98498ab01b52fb` on macOS 27.3.1 (26C91), native Arm64 Apple M3, SDK 10.0.405, runtime 10.0.16 and SDL 3.4.20. No implementation inputs or interfaces changed. The previous Mac report's revision differs only by its handoff documents. All 125 normalized implementation inputs matched, including tools, locks, shaders, content and camera settings. The fresh target inventories shared 90 package source records. [Identity and receipts](ACCEPTANCE.md#identity-and-artifacts)
- Default and clean verification each passed 125 managed tests, the independent Alpine.Core consumer, Headless dependency checks and repeatable replay. The standalone apphost and both comparisons exited 0. Both shader cooks, GLB cook and Khronos validation, six disposable controls and both self-contained package builds exited 0. Windows package and DXIL checks ran as cross-builds on the Mac. The E1 native window lifecycle rerun passed 100 Cocoa cycles. [Commands and run IDs](ACCEPTANCE.md#verification-commands-and-receipts)
- The full Metal run exited 0 with 22 checks, requested and actual `metal`, `B8G8R8A8Unorm`, SDL debug enabled and native validation unavailable. Run `17be365bef4f4fd7a83e686cdeea87c7` contains 49 PNGs, 12 case summaries and two replays. The audit rechecked 536 sample points or regions and per-kind ownership. The fresh images matched the previous Metal run. The two fixed hillside sequences agreed on markers and workload. [Readbacks and ownership](ACCEPTANCE.md#readbacks-and-workload)
- The offline development-Mac rehearsal exited 1 in `165b2c521fe9453d81b9de158f6adda0`. The A05 close upload fence was signaled at injection, so the required overlap was unobserved. It retired all 106 owners with zero invalid submissions. An identical rehearsal exited 0 with 22 checks in `07fb41486f354be2965d4eee5dac0325` and observed overlap. Keep both receipts. Provisionally retain the current SDL binding and drivers. E2-11 owns the first implementation repair at the upload injection boundary. [Failure and focused handoff](ACCEPTANCE.md#ownership-a05-failure-and-binding-decision)
- E2-14-Mac remains blocked on a separate clean offline Mac launch and its remaining operator observations. E2-14-Win remains pending with no physical Direct3D 12 report, clean launch or native artifacts available for pairing. E1-09-Win physical automation and A01/A02 still block E1-10. Close those handoffs, rerun affected checks against the repaired inputs and repeat E2-15 with both native reports. [Repair order](ACCEPTANCE.md#handoff)
