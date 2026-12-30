# E2 · Graphics handoff record

Read the [execution guide](README.md) and [E1 handoff](../e1/STATUS.md) before starting. This file tracks actual work. Opening the deck and regenerating the documents leave these rows unchanged.

| Task | State | Evidence or blocker |
|---|---|---|
| E2-01 | Passed | 61 tests passed. Native Apple M3 Metal device and window claim passed with a 1920 × 1080 `B8G8R8A8Unorm` swapchain and zero outstanding owned resources. Native Direct3D 12 remains pending. |
| E2-02 | Pending | Presentation, resize and frame fences |
| E2-03 | Pending | Offline shader builds and reflection |
| E2-04 | Pending | Triangle and fenced readback |
| E2-05 | Pending | A04 live pipeline replacement |
| E2-06 | Pending | Indexed cube, depth and projection |
| E2-07 | Pending | Material sphere and texture checks |
| E2-08 | Pending | Rigid GLB cook and validation |
| E2-09 | Pending | A03 rotating chair, mirror and anchors |
| E2-10 | Pending | Lit hillside and moving instances |
| E2-11 | Pending | A05 close, loss and recreation |
| E2-12 | Pending | Self-contained desktop and headless packages |
| E2-13 | Pending | Automated and interactive verification |
| E2-14-Mac | Pending | Native osx-arm64 · Metal |
| E2-14-Win | Pending | Native win-x64 · Direct3D 12 |
| E2-15 | Pending | Graphics acceptance and binding decision |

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
