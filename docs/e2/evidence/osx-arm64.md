# E2-14 macOS arm64 evidence

Run dates 2026-12-30 through 2026-12-31 local. **Blocked.** The physical Apple Silicon development Mac passed all 22 native Metal verifier checks and all 22 offline rehearsal checks. This session did not have a separate clean native Mac for the offline launch attestation.

## Reviewed inputs and host

| Item | Observed |
|---|---|
| Revision | `a54a14366cc476cd5c64566886632e3b0751d873` (Verification automation). `git status --porcelain=v1 --untracked-files=all` was empty before the run and after verification, before writing this handoff. |
| Source manifest | 125 inputs, SHA-256 `9fa23a033b6f9e8a3062b642f1f5fb0216e2831ef4e75c1c55b37693ba6845bc`. The verifier fingerprints working-tree files, including uncommitted inputs if present, with CRLF normalized to LF for text and binary bytes preserved. It excludes evidence and outputs. The clean, cook, package and native summaries agreed. The two fresh package inventories contain the same 90 source records. Physical Windows source comparison awaits its native summary. |
| OS and hardware | macOS 27.3.1 (26C91), physical MacBook Air with an Apple M3, eight GPU cores and 16 GiB unified memory. The shell, .NET host and packaged Mach-O apphosts were arm64. Packaged diagnostics independently reported Arm64 OS and Arm64 process for both hosts. |
| Display and power | One built-in display, 1710 × 1112 points at 60 Hz with a 3420 × 2224 backing mode at 2×. SDL reported pixel density and display scale of 2. Initial content size was 960 × 540 points and 1920 × 1080 drawable pixels. AC power, Low Power Mode off. |
| Driver and validation | Cocoa, requested and actual SDL GPU driver `metal` on Apple M3. Loaded driver `com.apple.AGXG15G` 363.5.5 and IOGPUFamily 163.1.4. SDL 3.4.20 reported MSL and MetalLib support and a usable `B8G8R8A8Unorm` swapchain. SDL GPU debug mode enabled. The binding reported native validation availability as `unavailable`. |
| Build tools | .NET SDK 10.0.405, packaged .NET 10.0.16, Xcode 27.3 (27C47), macOS SDK 27.3 (26C57), Python 3.13.7, Node 24.24.0 and Apple objdump. DXC v1.9.2602 reported `1.9(5184-21d28f72)(1.9.0.5184)`. SPIRV-Cross tag `vulkan-sdk-1.4.350.0` resolved to `1a6169566c73d3da552748fc372fe2bbb856e46e`. Khronos glTF Validator 2.0.0-dev.3.10. SDL created the Metal pipelines from packaged MSL source. |

| Lock or fixture | SHA-256 |
|---|---|
| `global.json` | `9f81305921c21f5a52d6e8fde0c85351658b46af6ce047eacfe8305f37561492` |
| `Directory.Packages.props` | `043ec4b5f7cbef2b46cdfad92416553ad97e33f407064e3774bab8034be4dad3` |
| `tools/Alpine.Package/package.lock.json` | `423ea4e90754246c824fd7fc22c8b01ae5654ddd8ffc44f6486725c93af11df4` |
| `tools/Alpine.ShaderCook/toolchain.lock.json` | `2c3e16a7e7456e3c19e7370cab9a6af9063302b06dd9fb1d3e75b865cd66fef2` |
| Mac DXC archive | `8f07135f0858cd7c5b2e346ee64b6e7a72128fbf38b06685ec9ac1b465d24399` |
| Khronos validator archive | `4e03dbdc3bc0d1342afd5d2d7ae341a7e3474502ccb872b02dbbaddaee0fdec6` |
| Chair source GLB | `30d9c8dcbf6178d2fc4e1a8219fb2b2288d74fd8e50dd936f5523306b8562cbc` |
| Chair source sidecar | `0c5cdc82f44af86e375a4ba3e1034f54640747746551a38df815dcbededc8f0e` |
| Cooked 9,877-byte chair bundle | `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c` |
| E1 replay reference | `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` |
| Packaged Metal shader key | `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277` |

The verifier's source manifest records the individual NuGet locks, all shader source and layout files, the cook/verification scripts and fixture inputs. The package inventory also records the resolved NuGet archive and native file digests. Host measurements used `sw_vers`, `uname -m`, `arch`, `sysctl -n hw.memsize hw.optional.arm64`, `system_profiler SPHardwareDataType SPDisplaysDataType -json`, AppKit/Core Graphics display mode queries, `pmset -g batt`, `pmset -g custom`, `kmutil showloaded`, `file`, `dotnet --info`, `xcodebuild -version`, and `xcrun --sdk macosx --show-sdk-version` and `--show-sdk-build-version`.

## Commands and outcomes

Run from the Git root. The offline feed supplied pinned archives. The clean suite built from a new copy with fresh NuGet package and HTTP cache directories. The package builder used new staging and a locked, digest-checked feed. The E1 verifier checked locked restore, Release build, test discovery, Headless dependency boundaries, external package consumption and repeatable replay. The offline restore exercised the lock and did not query a remote NuGet vulnerability feed.

```sh
git rev-parse HEAD
git status --porcelain=v1 --untracked-files=all
export PATH="$HOME/.dotnet:$PATH"
dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross

python3 tools/Alpine.E2Verify/run.py default --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
python3 tools/Alpine.E2Verify/run.py clean --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
python3 tools/Alpine.E2Verify/run.py shader --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross"
python3 tools/Alpine.E2Verify/run.py rigid --validator artifacts/e2-08/package
python3 tools/Alpine.E2Verify/run.py controls
python3 tools/Alpine.E2Verify/run.py package --target osx-arm64 --dxc "$dxc" --spirv-cross "$cross" --feed artifacts/e2-12/feed
python3 tools/Alpine.E2Verify/run.py package --target win-x64 --dxc "$dxc" --feed artifacts/e2-12/feed

mac_package=artifacts/e2-12/packages/osx-arm64/1fb4b144301a4c1d9676cc9439591107
win_package=artifacts/e2-12/packages/win-x64/754f2ad84fc84e8686cf9da53b20e70d
python3 tools/Alpine.E2Verify/run.py native --target osx-arm64 --package "$mac_package"
python3 tools/Alpine.Package/rehearse.py "$mac_package" --other-target "$win_package" --deny-read "$(xcode-select -p)"

clean='artifacts/e2-verify/05f12cbb9da244258fb89ae6b087ba06/Clean source checkout'
reference="$clean/docs/e1/examples/gate-reference.json"
out=artifacts/e2-14/osx-arm64
env -u DISPLAY -u WAYLAND_DISPLAY DOTNET_ROOT="$HOME/.dotnet" SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
  "$clean/src/Alpine.Headless/bin/Release/net10.0/Alpine.Headless" --replay "$reference" --expect "$reference" --report "$out/standalone-replay.json" \
  > "$out/standalone-replay.stdout.log" 2> "$out/standalone-replay.stderr.log"
cmp "$reference" "$out/standalone-replay.json"
cmp "$reference" "$out/standalone-replay.stdout.log"
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop cycles
git diff --check
```

| Suite | Exit | Passed / failed / skipped | Run under `artifacts/e2-verify/` |
|---|---:|---|---|
| Default, offline | 0 | 11 / 0 / 31 | `e985f9d235304ec1acc673a46c04bfe5` |
| Clean, offline | 0 | 12 / 0 / 30 | `05f12cbb9da244258fb89ae6b087ba06` |
| Shader | 0 | 2 / 0 / 40 | `b0c3cf80881a46f59b281c629900a3fe` |
| Chair cook and validator | 0 | 3 / 0 / 39 | `8e8709e95a8f4c019a676f072e1590ca` |
| Disposable controls | 0 | 2 / 0 / 40 | `059a60476e1841db87a623e0b1804605` |
| Mac package | 0 | 2 / 0 / 40 | `6ad1cdb676324cd9bc80ec2ad2dfbec4` |
| Windows cross-publish for the Mac wrong-target shader control | 0 | 2 / 0 / 40 | `28078e2bd4de44209f8c5bb7978c71db` |
| Full native Metal | 0 | 22 / 0 / 20 | `c0e4c0a2e1734b64b25fce32c68f5793` |

Each build suite executed 125 managed tests with zero failures and skips. The shader suite passed both fresh cooks and rejected disposable invalid inputs. The rigid cook reproduced the same bundle and the Khronos report recorded zero errors and warnings. The first sandboxed controls run exited 1 with a permission error while inspecting owned processes, recorded at `artifacts/e2-verify/38938418efde4a09bf9aaabfff780623/`. The repeat with normal local process access observed all six expected outcomes and exited 0. Skips in the table are out-of-scope suites or separately invoked interactive modes. The standalone apphost and both comparisons exited 0 with byte-identical replay and final state fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The E1 cycle run passed all 100 native Cocoa cycles, with summary `artifacts/e1-verify/295faf3d20fa41f4bc45bb3b564180ef.json`.

## Packaging, launch and presentation

Mac package setup took 55.278 s. Desktop is 94,753,108 bytes and Headless is 86,995,922 bytes. The local requirements are Apple Silicon macOS with Metal and Cocoa for Desktop, and a writable evidence directory. The inventory records a 12.0 minimum OS declaration for the apphost, with this session testing macOS 27.3.1. Both apphosts carry the runtime. Desktop carries app-local SDL, cooked MSL, reload fixtures, chair content and notices. Headless carries the replay and its own runtime closure.

| Launch wall time in ms | Native suite first / repeated | Offline rehearsal first / repeated |
|---|---:|---:|
| Packaged Headless standalone replay | 1455.752 / 1503.944 | 1252.977 / 447.468 |
| Packaged Desktop `--gpu-probe` | 3027.797 / 2153.138 | 2033.754 / 1172.525 |

The apphosts launched from an unrelated directory after copying and inventory hashing. Times include process startup, diagnostics, work and cleanup and describe process-cold and repeated launches after setup. In the rehearsal, copy and inventory verification took 1.939 s. That run used a minimal environment, blank home and PATH, and a macOS sandbox denying network, checkout and detected .NET SDK and specified Xcode paths, plus writes to the installed package. The Headless sandbox also denied Mach lookup and IOKit and found zero display, graphics, SDL or audio initializers. The rehearsal exited 0 with 22 checks. Its four dependency controls produced the expected exit 1 for missing shaders, wrong-target shaders, damaged chair content and missing SDL. Both packaged replays matched the reference bytes. The Windows package supplied only the wrong-target shader control. The offline rehearsal exercised isolation on this development Mac with installed tools and used no clean-host attestation.

The automated Desktop resize probe expected one minimize and restore and a new presentation at the resized drawable. It logged 88 presentations in 90 attempts, two minimized skips, four resize notifications, one restore and a post-restore presentation at 800 × 450 logical and 1600 × 900 drawable. All resources retired.

The interactive preview used native Cocoa title-bar controls through desktop automation. The suite's apphost launches above used direct execution. LaunchServices registered the preview window so the title-bar controls could be exercised. The initial direct interactive render attempt reached its 180 s window-control watchdog and was terminated. The registered repeat and both reopens ended normally.

```sh
out="$PWD/artifacts/e2-14/osx-arm64"
bundle="$mac_package/Desktop/Alpine Desktop.app"
open -n -W --stdout "$out/live-render.stdout.log" --stderr "$out/live-render.stderr.log" "$bundle" --args --input-diagnostics --render
open -n -W --stdout "$out/live-hillside.stdout.log" --stderr "$out/live-hillside.stderr.log" --env "ALPINE_EVIDENCE_ROOT=$out/live-hillside-captures" "$bundle" --args --hillside
open -n -W --stdout "$out/reopen-render.stdout.log" --stderr "$out/reopen-render.stderr.log" "$bundle" --args --input-diagnostics --render
open -n -W --stdout "$out/reopen-hillside.stdout.log" --stderr "$out/reopen-hillside.stderr.log" --env "ALPINE_EVIDENCE_ROOT=$out/reopen-hillside-captures" "$bundle" --args --hillside
```

The teal clear was visible at launch and after zooming from 960 × 540 logical and 1920 × 1080 drawable to 1710 × 996 logical and 3420 × 1992 drawable. The minimize control produced a minimized skip. Restore returned to the original drawable, then presented again. The render preview closed via its title-bar control and reopened, with 1,913 and 387 presentations. The hillside reopen showed lit terrain, the rotating textured chair and moving colored instances at different live poses, with 2,058 and 819 presentations across the two launches. Both hillside windows closed on the normal quit path. All four launch commands exited 0, and their engine summaries reported one open and close and zero outstanding window and graphics owners. The triangle and A03 orientation were visually inspected in the retained lossless GPU captures. Live triangle, cube and sphere windows were not separately observed by an operator. This session did not repeat the physical keyboard, trackpad and sleep sequence from E1-09 or test moving the window to a different display.

## Native readbacks

The native suite ran the following packaged Desktop cases with a fresh evidence directory for each invocation. Expected exit was 0 except for the two controls marked below. Both controls exited 1 with their expected diagnostics. Each case agreed with its expected backend, swapchain, resource retirement and readback checks. The main native summary records each operation ID, expected and actual process exit, capture path, byte count and file digest.

| Packaged apphost arguments | Expected evidence and actual result |
|---|---|
| `--diagnostics`, `--gpu-probe` twice, `--resize-probe` | Arm64, expected SDL, supported Metal swapchain and resize recovery. All observed as listed above. |
| `--triangle` | 120 presentations at 1920 × 1080. All five fenced samples matched exactly against a two-code tolerance. At upper, lower left and lower right they were `(36,135,54,223)`, `(155,55,53,223)` and `(31,57,94,223)`. Both background samples were `(8,16,24,255)`. |
| `--cube-probe` | Eight readbacks covering near-first, far-first, mirrored and control phases in both passes. Winding, depth and stale pick checks passed. Maximum CPU projection error 0.000053 px, GPU centroid error 0.568 px and ray error 0.0000336 m. |
| `--material-probe` | Unlit, sun-right and sun-left sphere captures plus the calibration source. All 31 samples passed, with maximum error one code value. |
| `--chair-probe` | Six captures at ticks 0, 24 and 336, at 768 × 432 and 544 × 320. All 24 Body and Grip witnesses passed on normal and mirrored instances. Maximum world, CPU projection and GPU centroid errors were 0.000000123 m, 0.0000586 px and 0.648 px, within 0.00001 m, 0.001 px and 0.72 px respectively. |
| `--chair-probe --exercise wrong-anchor` | Expected exit 1. Only the 12 Grip witnesses failed. Their GPU centroid errors ranged from 8.178 to 14.654 px. |
| `--triangle-reload` | `TriangleColor` in fragment `TrianglePS` at `triangle.hlsl:3:34` expected slot 0 and observed slot 1. No candidate published. Before and rejected pixels matched, with pipeline generation 1 serial 7 retained. Valid replacement selected serial 25 and changed the upper sample to `(54,135,36,223)`, exactly as expected. Two pipelines created, two retired, zero live. |
| `--hillside-probe --exercise close-during-upload` | Closed during an unsignaled submitted upload in generation 1. Fence signaled before retirement. Seven submissions, zero invalid. All 108 acquired owners retired. |
| `--hillside-probe --exercise recover-during-upload` | Simulated loss during an unsignaled submitted upload in generation 1. One recreation, generation 2 drew a byte-identical frame matching the standalone `orbit-west` and all 16 sample regions. One stale submission and one stale completion were rejected. Seven submissions, zero invalid. Of 198 owners, 192 retired directly and six by device teardown. |
| `--hillside-probe --exercise fail-recreation` | Expected exit 1 with restart required after one failed recreation. Unsignaled generation-1 upload overlapped the simulated loss. Four submissions, zero invalid. Of 103 acquired owners, 97 retired directly and six by teardown. |
| `--hillside-probe` twice, `--hillside-stress` | Both fixed sequences matched all eight poses by sampled regions, full RGBA digest and workload counters. Stress drew 10,000 visible transforms in 80 indexed draws. |

On all A05 paths there were zero outstanding owners. The two simulated-loss paths each invalidated 26 generation-owned resources. The recovered `orbit-west` RGBA SHA-256 was `23cc7090289ff4cedd1bc0e1198813269b81df3326af4476f20f98df369c5218`.

### Hillside timing and counters

Seed `10583568`. Each 960 × 544 hillside pose had nine visible instances, 11 draws, six instanced draws, 3,312 triangles, three pipeline binds, two pipeline changes and 320 uploaded bytes. The stress grid at 1024 × 1024 had 120,000 triangles, one pipeline bind and 320,032 uploaded bytes. Capture targets, camera settings, expected and actual counters and all image/sample digests are in the capture summaries. Both fixed suites and the stress run recorded 0 ms explicit fence wait and 0 ms renderer wait. GPU timing was unavailable through the pinned SDL GPU binding. CPU record, explicit fence wait and record-to-readback are distinct reported scopes.

| Pose | Tick | First / repeat CPU record (ms) | First / repeat record-to-readback (ms) |
|---|---:|---:|---:|
| fixed-front | 0 | 49.149 / 41.696 | 19.234 / 17.932 |
| fixed-reordered | 0 | 2.027 / 1.472 | 32.703 / 30.608 |
| fixed-moving | 16 | 1.581 / 0.562 | 40.006 / 28.310 |
| fixed-high | 0 | 1.145 / 0.561 | 13.169 / 10.237 |
| fixed-depth-control | 0 | 1.079 / 0.697 | 14.466 / 24.335 |
| orbit-east | 16 | 1.134 / 0.638 | 13.281 / 14.608 |
| orbit-center | 32 | 1.139 / 1.192 | 27.703 / 48.269 |
| orbit-west | 48 | 1.284 / 1.126 | 17.071 / 20.558 |
| stress-grid | 0 | 93.151 | 44.572 |

## Artifact handoff and remaining check

- The inventory `artifacts/e2-14/osx-arm64/artifact-index.json` lists Git-root-relative paths, byte counts and SHA-256 digests for the native captures, replay reports, package inventories and run summaries. Its SHA-256 is `95942a2a61ec55d42878c4fd13c621ff8485e56498ded379e44b6a0d0447dd24`. Window operations and exact metrics are in the indexed `desktop-observations.json`.
- Retain the complete `artifacts/e2-verify/c0e4c0a2e1734b64b25fce32c68f5793/` directory, with 49 lossless PNGs, 12 case capture summaries and two packaged replay reports. The root `summary.json` has SHA-256 `8d070ebcb8954943d28606d8ee9acd5024f01e67ecac96d16cb0966decbcd643`. Its per-case paths are relative to that directory. The unmodified package is the `mac_package` path above, with `inventory.json` SHA-256 `0655bc3608a3f5f5c3bbb1c3913e377834b31d995b3c387011e96ec30fd2c0cf`.
- The clean suite's `foundation.json` and the privately retained offline rehearsal at `artifacts/e2-12/rehearsals/ccb09b9d17474fe39b259d85c5a9c0dc/` supply the build and isolation receipts. Keep raw logs private. Carry the redacted native summary, its referenced capture and replay files and the package inventory into the audit checkout.
- Earliest unclosed Mac check is the [E2-12 clean-host launch](../package.md#rehearse-on-the-matching-host) that E2-14 records. On a separate clean offline Apple Silicon Mac, run the reviewed Mac package in the logged-in graphical session, record operator-attested process-cold and repeated launches, and capture any outstanding visible and physical-input observations. A second display scale was unavailable here. No graphics implementation repair was identified.
- [E1-09-Win](../../e1/evidence/win-x64.md) still gates E1 on physical Windows automation and A01/A02. Independently, E2-14-Win needs a physical Windows x64 Direct3D 12 run on matching reviewed inputs. Run the [two-host comparison](../VERIFY.md#two-host-audit-checklist) after the complete Windows native summary is available.
