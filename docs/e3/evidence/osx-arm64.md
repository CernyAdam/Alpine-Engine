# E3-16-Mac · macOS arm64 with Metal

**Blocked · 2027-01-01.** The current owned store passed the CPU rehearsal and the native E3-11 carrier probe. E3-15 still needs the physical Windows x64 E3-14 report and 420 matched samples before it can select the production store. The first pending prerequisite is E3-14-Win. [Storage decision](../ECS-DECISION.md) · [Task status](../STATUS.md)

## Host and inputs

| Item | Observed value |
|---|---|
| Machine | Physical MacBook Air `Mac15,12`, Apple M3 with 8 CPU cores, 16 GB unified memory, hardware virtualization-present flag `0` |
| OS and processes | macOS 27.3.1 build 26C91. OS, .NET host, Headless and Desktop all reported native arm64. |
| Tools | .NET SDK 10.0.405, .NET 10.0.16, Python 3.13.7 and SDL 3.4.20. Shader cook used DXC v1.9.2602 build `1.9(5184-21d28f72)(1.9.0.5184)` and SPIRV-Cross `vulkan-sdk-1.4.350.0` at `1a6169566c73d3da552748fc372fe2bbb856e46e`. |
| Power | AC power, charging, Low Power Mode off |
| GPU and driver | Apple M3 integrated GPU, 8 cores, Metal 4 support. SDL requested and selected `metal` with the Apple M3 adapter and reported MSL and MetalLib. The macOS graphics stack is identified by OS build 26C91. The probe exposed no separate driver version and reported native validation unavailable. |
| Display | Built-in 2560 × 1664 Liquid Retina panel, primary, online, mirroring off, automatic brightness on. CoreGraphics reported 1710 × 1112 logical at 3420 × 2224 backing pixels, 2× and 60 Hz. The probe resized to an 800 × 450 logical window and 1600 × 900 drawable. The fixed captures are 960 × 544. |

Both runs started from clean Git revision `6b80dde04e5b0da0cee1a5ef7095f3a836e573a6`. The normalized manifest hashes matched across 204 files, including eight package locks, with SHA-256 `59718e72a29e47b69de7ac31eb93e895de827e1a32ee48346a741fd7257a8d37`. There were no local implementation or fixture changes. `World` uses the owned chunk store with a 32 KiB default. The fixtures explicitly exercise 16 and 64 KiB layouts, and A06 additionally uses 32 KiB. The shared input is the tracked A08 v1 tick-11 checkpoint. Its exact bytes are retained as `portable.alpine`. A matching Windows source, lock, scene and checkpoint run remains outstanding.

## Reproduction

Run from the Git root in the active graphical session. VSTest requires localhost. The offline feed keeps the locked package versions and integrity checks and disables remote NuGet audit. Each verifier command builds Release in a fresh ignored directory. The CPU command is named `production` and supplies a rehearsal while selection is open. The native command explicitly sets `preselection`. [Verification guide](../VERIFY.md)

```sh
export PATH="$HOME/.dotnet:$PATH"
run=artifacts/e3-16/osx-arm64/run.8a4P0muC
shader_tools=artifacts/e2-03/toolchain
mkdir -p "$run"

shasum -c artifacts/e3-11/SHA256SUMS
python3 tools/Alpine.E3Verify/run.py production --target osx-arm64 \
  --offline-cache "$HOME/.nuget/packages"
python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 \
  --dxc "$shader_tools/dxc-macos/MacOS/bin/dxc" \
  --spirv-cross "$shader_tools/spirv-cross-build/spirv-cross" --output "$run/shaders"
python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json --cache "$run/rigid"
python3 tools/Alpine.E3Verify/run.py native --target osx-arm64 --stage preselection \
  --offline-cache "$HOME/.nuget/packages" --shader-dir "$run/shaders/osx-arm64" \
  --chair-bundle "$run/rigid/461daa4a-9c38-4490-90a0-169a5e282520.rigid"
shasum -c "$run/SHA256SUMS"
git diff --check
```

Both suites, both cooks and both checksum commands exited 0. Both clean, locked Release builds had zero warnings and errors. The rehearsal reported 11 passing checks, zero failures and four suite exclusions. The native suite reported six passing checks, zero failures and nine suite exclusions. All children of both suites exited 0.

## CPU results

- **Release baseline and E1.** All 252 discovered managed tests passed, including both dependency tests and both carrier tests, with zero failures or skips. The built Desktop and Headless dependency manifests and DLL inventories passed the trial-dependency boundary. The fresh Headless Gate process had X11 and Wayland variables removed and both SDL video and audio driver spellings set to unavailable drivers. It reproduced the schema 1 reference byte for byte, with seed 41, tick 12 and SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.
- **A06.** At 16, 32 and 64 KiB, seed 41002 recycled slot 0 from generation 1 to 2. Stale persistent-ID and component reads, component writes and removal, cold-data reads and writes, and destruction all threw `ArgumentException`. The replacement's persistent ID, runtime reference, motion, marker, link and cold bytes matched before and after the rejected operations, as did the moved neighbor at slot 1 and the storage counters. Both live entities still resolved by persistent ID.
- **A07.** Five runs covered every tick through 288 with world seed 41007, arrival seed 7007 and the 32 KiB default. The two serial runs observed one decision thread, one peak concurrent job and 288 jobs each. The three parallel runs observed three threads, three peak concurrent jobs and 864 jobs each. Reversed staging and irregular frames matched the serial run and frozen result. Ordered party and seat allocations, dispatch IDs, event payloads, currency and checkpoints at ticks 0, 1, 4, 7, 10, 12, 72, 144, 216 and 288 matched exactly. The outcome SHA-256 was `708c5c6d87c078de606f33cb06a8b3696caf22bcb4825df5a2579a036360d748` with no divergence. Totals were 582 parties, 1,431 people, 653 boarded, 778 waiting, 252 dispatches, 36 blocked dispatches, 360 committed events and 936 accepted commands. The 37,655 credits issued equaled 30,842 party credits plus 6,813 station credits. At tick 1 party 10 took seats 1–2 and party 20 won the tie with party 30 for seat 3 of dispatch 100011. At tick 4 closure 200004 blocked station 1 dispatch 100041 and rerouted party 30 to seat 1 of station 2 dispatch 100042.
- **A08 measured layout.** The 16 → 64 KiB scene load changed capacity from 178 to 712 rows per chunk and occupied chunks from six to two. The first filler moved from `(chunk 0, row 12)` to `(chunk 1, row 199)`. The reverse load changed capacity from 712 to 178 and occupied chunks from two to six, with the first filler moving from `(0, 12)` to `(5, 21)`. Each direction moved 900 of 900 fillers. All 12 scene nodes resolved by persistent ID, and all six component links resolved to their original target IDs and slots. Field values, local and world transforms, parent IDs, flags, active state and cold bytes matched.
- **A08 tick-11 continuation.** The tracked input and newly written 16 KiB save both reopened at tick 11 with reverse allocation in a 64 KiB world and reached tick 20. Both restored dispatch 9001 at tick 10 as journal sequence 1, with riders 10, 20 and 30 in seats 1, 2 and 3 and party 40 waiting. The fresh save test rejected resubmission as a duplicate and kept one journal entry. The portable and local inputs agreed on journal payload SHA-256 `368b5b4a06efc1db42f06499e60c91193f03c9d86bd6b81a0897aca310ee8043` and final state SHA-256 `b8c50330a5d4105627144bd7529317c1249b82ad82f3f9162d5d60379e00956c`.
- **A08 full-day continuation.** A separate tick-144 save held 468 pending commands and a scheduled inspection. Reload reversed allocation, changed 16 to 64 KiB and continued on three observed workers. All 181 remaining entries and tick states matched the uninterrupted run through tick 288, including inspection 81001 at tick 145. The mid-ride continuation below also matched its uninterrupted reference.

## Native carrier results

The probe ran carrier fixture v1, seed 41011, with the lit hillside at seed `0xA17E10` and the cooked E2 rigid chair v1. Its shader cook key was `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277`. The original 36 E3-11 artifact hashes verified, and all 13 new PNGs matched the E3-11 PNG bytes. [Carrier fixture and capture guide](../carriers.md)

| Check | Expected and observed |
|---|---|
| Fixed markers | All 13 matched at ticks 1, 4, 5, 6, 9, 10, 11, 12, 13, 17, 22, 28 and 29. Desktop, uninterrupted Headless and reloaded Headless agreed exactly on committed assignments, dispatch sequence and events, applied commands and ledger. Committed SHA-256 `085877fa6fec6c98ec93f0355da91c0b3b7d0104bf5a4b94b382b71636eb4bc3`. |
| Body and Grip | Maximum Desktop-to-Headless pose error was 0 m. Against the independent world-space oracle, carrier origin and Body errors were 0 m and maximum Grip translation error was `6.7434956e-7` m within `1e-5` m. The 21 Grip image witnesses had a maximum error of 0.6013 px within 0.85 px. The 39 fabric samples differed by at most one code within four. |
| Stop, pause and visible movement | The 750 ms pause held tick 6. Midpoint, stop-start and stop-hold PNG bytes and normalized pixels matched. At tick 10 the image changed, and the captured Grip glyph moved with the occupied chair. Inspection of the departure, hold, resumed, reload and wraparound PNGs showed three visible chairs on the lit hillside, one Grip glyph through reload and three occupied Grip glyphs at wraparound. |
| Reload and future events | The tick-11 save kept rider 101 aboard. Reload changed 16 to 64 KiB, one worker to two, and slots `[0, 1, 2]` to `[2, 1, 0]`. The tick-12 high-camera frame retained the occupied Grip. Future departures at ticks 13, 21 and 29 matched uninterrupted Headless. At tick 29 carrier 1 alighted rider 101 and boarded rider 104. Totals were four departures, four boardings, one alighting, three occupied grips, zero waiting, 56 rider credits and 28 station credits. |
| Work and shutdown | Each capture used four indexed draws, three instanced draws, three pipeline binds, 3,302–3,306 triangles and 128–192 streamed bytes. The window presented 17 frames and registered four resize events. A 120.0601 ms forced stall and held view skipped three publications, while departure 3 still committed at tick 21. Publication resumed at tick 22. Three readbacks and 60 texture references were outstanding at close. All 402 tracked graphics acquisitions retired. The held session lease went from one to zero, and windows and video references ended at zero. |

## Retained evidence and handoff

Paths in the table are relative to the Git root. The two suite summaries contain each test, marker and child command result. The inventory includes per-file digests for all 13 lossless PNGs, CPU and native receipts, continuation outputs, cooked inputs and private logs. Keep the original run directories and share the summaries and checkpoint bytes with their digests.

| Artifact | Repository-relative path | SHA-256 |
|---|---|---|
| CPU rehearsal summary | `artifacts/e3-verify/production-777a1c20570b435784d1f823becc18e9/summary.json` | `2ef9b2647e4878a3b89ce6733bb61e0ebcb6bac65e0707620c4c7f6e5b348eb9` |
| Shared tick-11 save | `artifacts/e3-verify/production-777a1c20570b435784d1f823becc18e9/portable.alpine` | `29d96fcdd51cf90694a518932158bbd830660c3a3cbe961d53a264b5a9685bca` |
| Local tick-11 save | `artifacts/e3-verify/production-777a1c20570b435784d1f823becc18e9/local.alpine` | `a7783f67a84eb14c2ded5dccad5069d74f9b6e9b299fd524ff46be6ed2ac7fff` |
| Native preselection summary | `artifacts/e3-verify/native-4713eae2f3d747ed957f5add228ac059/summary.json` | `bba652cbf36a17b6bfd71480abf67e513ed679673b88882542a6359014baa062` |
| Desktop capture and shutdown report | `artifacts/e3-verify/native-4713eae2f3d747ed957f5add228ac059/artifacts/e3-11/carriers/bcb86bc2517e45bf806a8c26a4347086/summary.json` | `331b24bf5b82eeac189fc296a42c8becdce17aeb99c5e81a4067667b7b3321b0` |
| Desktop mid-ride save | `artifacts/e3-verify/native-4713eae2f3d747ed957f5add228ac059/artifacts/e3-11/carriers/bcb86bc2517e45bf806a8c26a4347086/mid-ride.alpine` | `4f4efe0b76bd386f1fc1031069c66cf3fbf382ca010cc62bd21012621bcb045a` |
| Verified inventory, 116 files | `artifacts/e3-16/osx-arm64/run.8a4P0muC/SHA256SUMS` | `8cfad445d8ec111c9d7378765ab09d8d09ce219c2d051d75199c29d9f2e734b9` |

The verifier lists out-of-suite checks as `suiteNotRequested`. Across these two suites, the storage matrix, negative controls and portable pair comparison were skipped. The E1 coverage here is the display-free Gate replay and dependency checks. Live operator observations of animation and focus, minimize, restore and ordinary close were outside the bounded Metal probe. Native production-stage markers, production-store CPU evidence and the Windows comparison remain open.

Run E3-14-Win on physical Windows x64 using the measured trial revision and matching inputs, then complete E3-15 using both native trial records. Once the production implementation is reviewed, rerun the `production` CPU suite and `native --stage production` on both hosts at the same revision, SDK and source snapshot. Carry one exact portable checkpoint to both runs, capture the outstanding operator observations, and compare the retained receipts. [Windows trial protocol](../prompts/14-measure.md) · [Production verification guide](../VERIFY.md#stage-2--production-store-and-native-markers)
