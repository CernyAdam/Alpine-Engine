# E2 graphics acceptance audit

**Verdict: Blocked.** E1 still needs physical Windows x64 automation and A01/A02. E2 needs the Windows Direct3D 12 report, separate clean offline launch evidence on both targets, and a repeatable A05 upload overlap. The full Metal suite passed. A separate offline rehearsal on the same Mac and package missed the close-during-upload overlap and returned 1.

Audit date 2026-12-31. Reviewed commit `f90ca82fc6f71a78831fbae58e98498ab01b52fb` with an empty porcelain status at verification start. The audit ran on native Arm64 macOS 27.3.1 (26C91), Apple M3, .NET SDK 10.0.405, runtime 10.0.16 and SDL 3.4.20. The retained operator session records 16 GiB unified memory, a single 1710 × 1112-point display with 2× backing scale at 60 Hz, AC power and Low Power Mode off, and Apple AGXG15G 363.5.5 with IOGPUFamily 163.1.4. [SDK](../engine/01-sdk.md) · [Host](../engine/02-host.md) · [Content](../engine/05-content.md) · [Rendering](../engine/06-render.md) · [Quality](../engine/14-quality.md) · [Roadmap](../engine/15-roadmap.md) · [Mac operator report](evidence/osx-arm64.md)

## Per-host requirements

| Requirement | osx-arm64 · Metal | win-x64 · Direct3D 12 |
|---|---|---|
| E1-09/10 · Native automation, A01 and A02 | Passed. Current automation repeated at 125 tests. The 100 Cocoa cycles passed again. Retained physical A01 and A02 passed, including visible reopen, input cancellation and sleep/wake at 2×. | Pending. Historical hosted automation passed. Physical current automation, two visible launches, 100 cycles, DPI, input and sleep/wake remain open. |
| E1-01–05 · SDK lock, package boundary, SDL isolation and deterministic replay | Passed. Locked restore and Release build in both source layouts. Independent `Alpine.Core` `0.1.0-dev.1` consumer passed. No Alpine SDL, video or audio dependency in Headless. Three verifier replays per build, the standalone check and both self-contained apphost replays matched the reference bytes. Offline isolation also matched and found zero forbidden initializers. | Pending. Current packages passed static inventory and dependency checks. Physical independent consumer, standalone and both packaged replay launches await the Windows host. |
| E2-03/08/12 · Deterministic cooks, source and package inventory | Passed. MSL recooked deterministically. Khronos reported zero errors and warnings. Both apphosts published self-contained and validated their inventories before and after the native run. | Passed for static evidence. DXIL recooked deterministically on the Mac and both Windows x64 apphosts published and passed inventory verification. Native compiler provenance and package/checkout identity remain pending below. |
| E2-14 · Native identity, driver, drawable and format | Passed. Matching Arm64 OS and apphosts. Requested and actual `metal`, MSL and MetalLib capability, and a usable `B8G8R8A8Unorm` color target. SDL debug enabled, native validation reported unavailable. | Pending. Record native X64 OS and apphosts, exact SDK and tools, GPU/driver, requested and actual `direct3d12`, DXIL, usable swapchain format, validation, scale, display and power. |
| E2-12/14 · Clean offline launch and first/repeated replay and GPU probe | Pending. Self-contained apphosts launched first and repeatedly from unrelated directories, including in the isolated developer-machine rehearsal. Separate clean offline Apple Silicon host attestation remains open. | Pending. Physical clean offline launch, packaged replay and GPU probe first/repeated, including the Visual C++ v14 x64 Redistributable and UCRT prerequisites. |
| E2-02/14 · Presentation, resize, minimize, restore, normal close and reopen | Passed. Native probe presented 88/90 with two minimized skips, four resize notifications, one restore and presentation at 800 × 450 logical / 1600 × 900 drawable. Retained operator session confirmed title-bar resize, minimize, restore, close and reopen with visible clear and moving hillside. | Pending. Automated resize and hands-on presentation, close and reopen await physical Windows. |
| E2-14 · Remaining operator observations | Pending. Triangle and A03 orientation inspected in lossless captures. Separate live triangle, cube and sphere observations and a fresh physical input/sleep sequence remain open. Monitor transfer awaits a second display where available. | Pending. Capture the hands-on preview, input, display and sleep observations on physical Windows. |
| E2-04 · Triangle | Passed. 120 presents. All five fenced samples matched exactly within the two-code tolerance. | Pending. No native capture or numeric readback. |
| A03 · Cube winding, depth and picking | Passed. Eight views, 34 exact swatches and 24 valid points with stale-pick rejection. Mirrored and control cases distinguished the expected faces and depth order. | Pending. No native cube captures or point and depth results. |
| A03 · Sphere material, UVs and swatches | Passed. Unlit and two opposing sun views with expected UV orientation, alpha and lighting. All 31 samples passed, with maximum error 1. | Pending. No native sphere captures or swatches. |
| A03 · Rotating textured chair and mirror | Passed. Six fixed captures, 60 swatches and 24 valid Body/Grip witnesses. The wrong-anchor control exited 1 and failed exactly the 12 Grip witnesses. | Pending. No native chair and mirror readbacks or wrong-anchor control. |
| A04 · Precise slot rejection and surviving live pipeline | Passed. Fragment `TriangleColor` named at expected slot 0, observed 1. The live pipeline and pixels survived. A valid replacement changed pixels and both pipelines retired. | Pending. Obtain equivalent DXIL rejection, unchanged live pipeline/readback and accepted replacement. |
| A05 · Repeatable close during submitted upload | Failed. The full native run observed unsignaled overlap and retired all owners. The offline rehearsal observed a signaled fence at injection and the required overlap was unobserved in that run. Six submissions, zero invalid and zero outstanding owners in the failing case. | Pending. Require observed overlap, normal close and zero invalid submissions or remaining owners. |
| A05 · Simulated loss, ordered recreation and restart control | Passed. Genuine unsignaled fence at simulated loss, one recreation, generation 2 redraw, stale submission and completion rejected, and a failed recreation requiring restart. Zero invalid submissions and balanced owners on both paths in the full native suite. | Pending. No native recovery, failed recreation or per-generation report. |
| E2-10 · Lit hillside, moving instances and workload | Passed. Two sequences agree at eight fixed markers by samples, workload and decoded RGBA. The 10,000-transform test also passed as a separate exercise. | Pending. No physical Windows marker, workload or timing evidence. |
| E2-15 · Two matching native reports and pair comparison | Pending. Current Mac side retained with both passing native and failing rehearsal receipts. | Pending. No E2-14 Windows report or complete native run directory was present. |

The E1 audit remains blocked on E1-09-Win. The hosted Windows report and this audit’s Windows cross-publish establish automation and build coverage at their respective revisions. Native Windows startup, user input, sleep and GPU evidence require the physical host. [E1 handoff](../e1/STATUS.md) · [E1 audit](../e1/ACCEPTANCE.md) · [E1 Windows evidence](../e1/evidence/win-x64.md)

## Identity and artifacts

- The retained E2-14 Mac report names `a54a14366cc476cd5c64566886632e3b0751d873`. Git shows only its report and E2 status changed between that revision and this audit. All 125 normalized implementation records match, with SHA-256 `9fa23a033b6f9e8a3062b642f1f5fb0216e2831ef4e75c1c55b37693ba6845bc`. The current Mac rerun carries the audit revision required by `pair`. The earlier E2-13 suite predates the verifier changes and serves as historical evidence. [Mac input hashes](evidence/osx-arm64.md#reviewed-inputs-and-host) · [Pair requirements](VERIFY.md#two-host-audit-checklist)
- The current inventories share 90 package source records, including the SDK and NuGet locks, cook tool locks, HLSL/layout, GLB and sidecar, replay reference, and the fixture code for cameras and settings. The shader manifest and inventories identify DXC v1.9.2602 on macOS and the pinned SPIRV-Cross commit `1a6169566c73d3da552748fc372fe2bbb856e46e` for Metal. The Windows cross-publish used that macOS DXC for DXIL. Record the pinned native Windows DXC separately when collecting Windows evidence. The target keys are MSL `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277` and cross-cooked DXIL `2e4c1e0ff663fe51f5dad7ae4a2b10d1ca0d30c34cb3fcfa05ff374c6200e01f`. Allow target-specific tool binaries, shader keys and capture digests with matching source, declared tolerances and workload. The shared 9,877-byte chair bundle hashes to `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`. [Shader contract](shader-cook.md) · [Package inventory contract](package.md)
- Both package inventories carry SDK 10.0.405, runtime 10.0.16 and SDL 3.4.20. Mac Desktop and Headless occupy 94,753,108 and 86,995,922 bytes, with setup 25.402 s. Windows Desktop and Headless occupy 85,576,481 and 80,811,816 bytes, with cross-publish setup 25.378 s. Inventory SHA-256 is `dbe7918a6d644568c5c4b11428d2d2f2044e142ccf623f052cfe75235163136f` for Mac and `580b8f616561d0975bef5bc25afb3301cca59124cb7966e488a41aa36a9027b7` for Windows.
- The 80 records in the retained Mac operator artifact index verified byte for byte. The fresh native run under `artifacts/e2-verify/17be365bef4f4fd7a83e686cdeea87c7/` contains 49 PNGs, 12 case summaries and two replays. Its redacted `summary.json` SHA-256 is `ddb5834b261f57ccd0d02b6e60bc816581bf666b14525bbaa6c11a69144c74d3`. Preserve the full relative directory layout and the matching package inventory for pairing. The audit checked 536 sample points or regions against decoded pixels and fixture expectations. SHA-256 of decoded RGBA pixels matches the preceding Mac run for all 48 scored images. The calibration source is also present and inventory-verified. Keep private rehearsal receipts and raw logs in ignored storage. [Original artifact index and hands-on evidence](evidence/osx-arm64.md#artifact-handoff-and-remaining-check)

## Readbacks and workload

The fixed views show the expected RGB triangle, cube face changes and depth control, sphere texture quadrants and opposing illumination, and chair fabric and anchors through all three ticks in both resolutions. The mirror reverses the chair orientation and retains its two witnesses. Hillside views show lit terrain, the rotating chair and moving colored instances. The cyan depth witness appears in front only at the depth-control marker. The captured images and numeric references establish Metal results. Windows fixed views and cross-host parity remain pending.

| Case | Independent expectation and audited Metal result |
|---|---|
| Triangle | Barycentric uniform interpolation and clear background. Upper, lower-left and lower-right RGBA were `(36,135,54,223)`, `(155,55,53,223)` and `(31,57,94,223)`. Both background samples were `(8,16,24,255)`. Maximum error 0 of 2. |
| Cube | Scalar projection and inverse pick reference, literal face colors, and expected depth behavior across near-first, far-first, mirrored and control passes. Maximum CPU projection, GPU centroid and ray errors were 0.000053 px, 0.568 px and 0.0000336 m against 0.001 px, 0.72 px and 0.00005 m. All 34 swatches matched exactly. |
| Sphere | Literal unlit colors and analytic sphere lighting in linear RGB, encoded to sRGB. Maximum error 1 across 31 samples with 2-code unlit and 4-code lit bounds. |
| Chair and mirror | Independent scalar rotation and projection at ticks 0, 24 and 336, at 768 × 432 and 544 × 320. Maxima were about 0.000000123 m, 0.0000586 px and 0.648 px against 0.00001 m, 0.001 px and 0.72 px. All 60 swatches were within 1 code against the 4-code limit. Wrong-anchor failure isolated Grip. |
| A04 | Rejected `TrianglePS` at `triangle.hlsl:3:34`. Before and rejected PNGs and samples agreed and used generation 1 serial 7. Valid replacement used serial 25 and changed the upper sample to the expected `(54,135,36,223)`. Two pipelines created, two retired, zero live. |
| Hillside | Seed `10583568`, 960 × 544, eight markers `fixed-front`, `fixed-reordered`, `fixed-moving`, `fixed-high`, `fixed-depth-control`, `orbit-east`, `orbit-center`, `orbit-west` at ticks 0, 0, 16, 0, 0, 16, 32, 48. Each had nine visible instances, 11 draws, six instanced draws, 3,312 triangles, three pipeline binds, two changes and 320 per-frame uploaded bytes. CPU-derived 3 × 3 regions had max error 2 against bounds of 0 for sky, 6 for snow and 4 for the chair, instances and occlusion. Reordered and front pixels agree. |
| Separate E2-10 stress exercise | 1024 × 1024, 10,000 visible transforms, 80 indexed instanced draws, 120,000 triangles, one pipeline bind, zero changes and 320,032 uploaded bytes. All 11 sampled regions matched exactly. This measures batching independently of the required small-scene comparison. Later scale and frame-budget experiments remain outside E2. |

The two fresh fixed sequences recorded 0.715–35.833 ms CPU recording, 7.027–44.438 ms record-to-readback and 0 ms explicit fence wait. The separate stress capture recorded 39.640 ms, 22.171 ms and 0.840 ms in those scopes. Mac first/repeated apphost wall times after installation copying and hashing were 779.101/730.661 ms for Headless replay and 2189.792/2039.520 ms for Desktop GPU probe. Windows timing and workload comparisons await the physical run. GPU timestamps and numeric device limits are unavailable through the pinned interface, and the reported CPU scopes do not measure GPU duration. The cube engine’s swatch bound is two codes and the native verifier currently requires exact swatches. Metal satisfies both. If Windows differs by one or two codes, inspect decoded readbacks against the documented fixture before diagnosing the renderer. The automatic pair checks omit pipeline-change counts, so the final audit must compare that field and the per-host readbacks explicitly. [Cube reference](cube-projection.md) · [Hillside protocol](hillside.md) · [Verifier](../../tools/Alpine.E2Verify/evidence.py)

## Ownership, A05 failure and binding decision

Normal shutdown drains frame contexts on the owner thread, retires fenced readbacks, pipelines and attachments, releases the window claim and destroys the device before the SDL window and video reference. Resize exercised three surface refreshes and retired 88 command buffers and 88 fences, the three reusable contexts, and one each of the claim, device, window and video reference. The cube advanced through two attachment generations without outstanding owners. Frame captures and the resize receipt include per-kind counts. [Host shutdown](../../src/Alpine.Desktop/DesktopWindowHost.cs) · [Frame ledger](../../src/Alpine.Desktop/FrameResources.cs)

The full Metal suite used genuine fences with a simulated device loss. Generation 0 held the window and video reference in all three paths, with 2 acquired and 2 retired. The remaining counts below are acquired / directly retired / retired by device teardown. Every row had zero outstanding owners and zero invalid submissions.

| Full native A05 path | Generation 1 | Generation 2 | Observed outcome |
|---|---:|---:|---|
| Close | 100 / 100 / 0 | — | Exit 0, four submissions. Unsignaled at injection and signaled at retirement. No recreation. |
| Recover | 100 / 94 / 6 | 94 / 94 / 0 | Exit 0, six submissions. One recreation, one stale submission and one stale completion rejected. All 16 regions and decoded RGBA matched the original and the standalone `orbit-west` capture. |
| Failed recreation control | 104 / 98 / 6 | 1 / 1 / 0 | Expected exit 1, six submissions. The replacement device retired after the injected creation-stage failure. Restart required. |

The two loss paths each invalidated 26 generation-1 owners. Each retired one claim, fence, color target, depth target, upload buffer and sampled texture by device teardown. Other kinds, including commands, readbacks, contexts, pipelines, geometry buffers, samplers and shader owners, retired through their regular paths. The recreated frame RGBA SHA-256 was `23cc7090289ff4cedd1bc0e1198813269b81df3326af4476f20f98df369c5218`. [Recovery implementation](../../src/Alpine.Desktop/UploadRecovery.cs) · [E2-11 contract](prompts/11-recovery.md)

The smallest failing case is packaged `--hillside-probe --exercise close-during-upload` under the development-Mac offline rehearsal. In operation `88a0bb9a-498f-4ec6-99f3-2ef3e3184c86`, generation 1 submitted a four-byte replacement upload. Its fence was already signaled at the first injection poll. The app returned 1 with `The submitted upload did not have an observed unsignaled fence at injection.` It closed and retired all 106 owners with zero invalid submissions. The rehearsal's hillside comparison lacked that accepted case as a consequence. The injected close path can therefore miss the required boundary on fast completion. The same polling logic serves the two loss exercises. [Injection point](../../src/Alpine.Desktop/UploadRecovery.cs) · [Case acceptance](../../src/Alpine.Desktop/HillsideProbe.cs)

**Binding decision.** Provisionally retain SDL3-CS / SDL 3.4.20 and the explicit Metal and Direct3D 12 driver selections. Metal proves the binding’s native probe, shader, readback, resize and retirement paths in this configuration. The observed failure isolates the A05 fixture’s fence timing. Final two-driver acceptance awaits the Direct3D 12 results. If a native failure later isolates a missing or incorrect SDL entry point, repair that narrow platform interop seam first. [SDL project and package references](../../src/Alpine.Platform.Sdl/Alpine.Platform.Sdl.csproj) · [Roadmap decision](../engine/15-roadmap.md#decisions-that-must-be-earned)

## Verification commands and receipts

Run from the Git root. The offline NuGet feed exercises pinned locks and local archive integrity. It leaves the remote NuGet vulnerability feed outside the run. The wrapper's skipped checks correspond to unselected suites and separate interactive modes. Both managed runs discovered and executed 125 tests, with zero failed or skipped. The standalone apphost and both comparisons exited 0, with byte-identical replay and final state fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 was `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.

| Run | Exit | Passed / failed / skipped | Receipt under `artifacts/e2-verify/` |
|---|---:|---:|---|
| Default arm64 | 0 | 11 / 0 / 31 | `acb00cba0f404243b135b6a2825fc36f` |
| Clean arm64 | 0 | 12 / 0 / 30 | `16b54abffc5846e68afc4cd593e5d65b` |
| Metal shader | 0 | 2 / 0 / 40 | `8a1c4c53ba084113ae2ab8a7b17113c4` |
| DXIL shader cross-cook | 0 | 2 / 0 / 40 | `765146f30e0d45319ffa46da0d007ce3` |
| Rigid cook and Khronos validator | 0 | 3 / 0 / 39 | `2ef6ab7fa14f4cf2bbf5afce5cbef26a` |
| Six disposable controls | 0 | 2 / 0 / 40 | `1b7a7dd0f4254b0f80037e1b24ce50e2` |
| Mac package | 0 | 2 / 0 / 40 | `e99f5debe935483c9fc169c006303d7a` |
| Windows cross-publish | 0 | 2 / 0 / 40 | `8ee6fa1d081b442b98a3e0c1a16edc73` |
| Full native Metal | 0 | 22 / 0 / 20 | `17be365bef4f4fd7a83e686cdeea87c7` |
| Native pair | — | Pending | Needs complete physical Windows run and matching Mac revision |

- The first offline development-Mac rehearsal exited 1. Its receipt is `artifacts/e2-12/rehearsals/165b2c521fe9453d81b9de158f6adda0/rehearsal.json`. Both apphosts launched and the replay and dependency controls passed. A05 close returned 1 and the dependent hillside comparison lacked that accepted input.
- The identical-command repeat exited 0 with 22 checks. Its receipt is `artifacts/e2-12/rehearsals/07fb41486f354be2965d4eee5dac0325/rehearsal.json`. A05 close operation `d2c0b328-5946-4ed8-8b4c-2cd52f799758` observed the unsignaled fence and retired all 108 owners with zero invalid submissions. The repeat's Headless replay first/repeated wall times were 1414.488/379.347 ms and the GPU probe times were 1786.331/1008.947 ms after 1.413 s of installation copy and inventory verification. Both receipts have `operatorCleanHost: false`.
- The E1 Cocoa cycles verifier exited 0 and completed 100 of 100 cycles with zero outstanding SDL window or video owners. Receipt `artifacts/e1-verify/a5adbe2e25b04370a1b65c66defdd1df.json`.

```sh
git rev-parse HEAD
git status --porcelain=v1 --untracked-files=all
git diff --name-status a54a143 HEAD
export PATH="$HOME/.dotnet:$PATH"
dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
python3 tools/Alpine.E2Verify/run.py default --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
python3 tools/Alpine.E2Verify/run.py clean --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
python3 tools/Alpine.E2Verify/run.py controls
python3 tools/Alpine.E2Verify/run.py shader --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross"
python3 tools/Alpine.E2Verify/run.py shader --target win-x64 --dxc "$dxc"
python3 tools/Alpine.E2Verify/run.py rigid --validator artifacts/e2-08/package
python3 tools/Alpine.E2Verify/run.py package --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross" --feed artifacts/e2-12/feed
python3 tools/Alpine.E2Verify/run.py package --target win-x64 --dxc "$dxc" --feed artifacts/e2-12/feed

mac_package=artifacts/e2-12/packages/osx-arm64/682a71b6501440f79e525c9c1569f37a
win_package=artifacts/e2-12/packages/win-x64/f0f71be5a4a24ddd83bcdd98a64ab0ff
python3 tools/Alpine.E2Verify/run.py native --target osx-arm64 --package "$mac_package"
python3 tools/Alpine.Package/rehearse.py "$mac_package" --other-target "$win_package" --deny-read "$(xcode-select -p)"

clean='artifacts/e2-verify/16b54abffc5846e68afc4cd593e5d65b/Clean source checkout'
reference="$clean/docs/e1/examples/gate-reference.json"
out=artifacts/e2-15
env -u DISPLAY -u WAYLAND_DISPLAY DOTNET_ROOT="$HOME/.dotnet" SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
  "$clean/src/Alpine.Headless/bin/Release/net10.0/Alpine.Headless" --replay "$reference" --expect "$reference" --report "$out/standalone-replay.json" \
  > "$out/standalone-replay.stdout.log" 2> "$out/standalone-replay.stderr.log"
cmp "$reference" "$out/standalone-replay.json"
cmp "$reference" "$out/standalone-replay.stdout.log"
python3 "$out/inspect-captures.py" 17be365bef4f4fd7a83e686cdeea87c7
env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER \
  dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop cycles
git diff --check
```

## Handoff

1. **E2-11, first implementation repair.** Reproduce the smallest packaged close case on the same Mac, using the offline rehearsal receipt above. Make the opt-in upload boundary repeatably observable with a bounded controlled barrier or a bounded exercise that can obtain a genuinely outstanding submitted native upload. Preserve honest native fence reporting and the existing zero-owner, zero-invalid-submission and readback checks. Add SDL-free coverage for a fence that completes before the injection poll. Rerun close, simulated loss and failed recreation repeatedly on Metal and Direct3D 12, including the standalone hillside reference and ownership comparison. Keep the failing receipt. [E2-11 prompt](prompts/11-recovery.md)
2. **E1-09-Win → E1-10, in parallel.** Use a physical Windows x64 desktop for the E1 target verifier, A01 launch/reopen and 100 cycles, and A02 input, scaling and sleep/wake. Record actual observations and matching replay on the agreed reviewed inputs, then refresh E1 acceptance. Hosted evidence remains available for context. [Windows E1 procedure](../e1/ACCEPTANCE.md#remaining-evidence-and-handoff)
3. **E2-12/13 → E2-14-Mac and E2-14-Win.** Build fresh packages from the repaired revision and repeat clean automation, the full native sequences and the offline rehearsal on both hosts. Obtain the clean Mac attestation on a separate offline Apple Silicon host and complete the remaining operator observations. On physical Windows, build with pinned Windows tools, record Direct3D 12 and DXIL plus all A03–A05 and hillside results, and attest the clean offline launch with the required host runtime prerequisites. Record process-cold and repeated launches, instrumentation availability, actual display and power settings, captures and ownership. [Clean-host recipe](package.md#rehearse-on-the-matching-host) · [E2-14 prompt](prompts/14-platform.md)
4. **E2-15.** Bring both complete native run directories and operator reports to the reviewed checkout. Compare inputs, replay, cameras, numeric expectations, per-host samples and counters. Run the command below with the two current run IDs and retain its summary. Apply the same-revision requirement to the eventual repaired checkout and native reports. Refresh the acceptance matrix after E1 and both native requirements are complete. [Two-host checklist](VERIFY.md#two-host-audit-checklist)

```sh
python3 tools/Alpine.E2Verify/run.py pair --mac 'artifacts/e2-verify/<mac-run>/summary.json' --windows 'artifacts/e2-verify/<windows-run>/summary.json'
```
