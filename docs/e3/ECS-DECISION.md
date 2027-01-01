# E3-15 · ECS storage decision

**Blocked · 2027-01-01.** Native macOS arm64 evidence is complete. Native Windows x64 requires the matching [E3-14 measurement](prompts/14-measure.md), report at `evidence/trial-win-x64.md` and raw receipts. All three owned budgets meet the time and memory limits at every Mac population. Owned 32 KiB leads on the Mac-only ranking. The two-host rule leaves the production choice open.

## Reviewed inputs

The initial checkout was clean at `cad3ceeaec6062fc61a92243a89af07c536808f9`. Its Git diff from the measured revision, `2954e269bf0d9d1273b578b09f6141e1bdc13697`, contains the Mac report and E3 status update. The 215 normalized input hashes were checked against that trial revision and the retained Git archive. The only local change within the trial manifest is to the verification package builder, which now snapshots the already tracked `samples/Carriers` sources required by both hosts. The benchmark executable, workload source, schemas, fixtures and locks retain the measured inputs. Reproduce the Windows trial at the measured revision to match the full source manifest.

| Input | Exact version or identity |
|---|---|
| Owned storage | Alpine at the measured Git revision above. The three configurations use 16, 32 or 64 KiB aligned native chunks and four-byte slot columns. |
| Arch storage | Arch 2.1.0, source commit `04d52e7268eb6f376ca4841a0c204334120c5e9d`, net8.0 package asset on net10.0. Default Arch allocation policy with 16 KiB base budget and 12-byte Arch entity column. |
| Arch lock | Arch.LowLevel 1.1.5, Collections.Pooled 2.0.0-preview.27, CommunityToolkit.HighPerformance 8.2.2, Microsoft.Extensions.ObjectPool 7.0.0 and ZeroAllocJobScheduler 1.1.2. Exact pins, content hashes and licenses are in the [trial lock](../../tools/Alpine.EcsTrial/packages.lock.json) and [trial guide](TRIAL.md). |
| Baseline dataset | [Trial v1](examples/trial/v1.json), SHA-256 `ed070a63f485b78748f21932116fa5e65c82b93ddd3d6dce969d6ffc6777ef2f`. Storage seed 41012. [E3-07 day](day.md) world seed 41007 and arrival seed 7007. |
| Shared checkpoint | [E3-10 tick 11, v1](examples/checkpoints/a08-conformance-v1.alpine), SHA-256 `29d96fcdd51cf90694a518932158bbd830660c3a3cbe961d53a264b5a9685bca`. |
| Mac runtime | Apple M3, 16 GiB, macOS 27.3.1 (26C91), native arm64, SDK 10.0.405, .NET 10.0.16, Python 3.13.7. See the [host report](evidence/trial-osx-arm64.md) for power, thermal and load observations. |

All timed runs used optimized Release code, one fresh process per sample, a 1,000-row workload warm-up, workstation GC, and tiered compilation disabled. Microbenchmarks used one worker with 1,000, 40,000 or 200,000 live rows. Full days used three observed decision workers and the same 288-tick scheduler, with a serial motion pass per tick on the permanent `N−582` synthetic rows. N is peak and final population in the day. The workload table reports work per sample. Each configuration has five accepted samples in each of the 21 population and workload groups.

## Correctness and rejections

The audit verified 2,785 original artifact hashes, checked the exact receipt inventory and reconciled all 420 Mac samples by population and workload. Within each group, all 20 samples matched work counts, canonical state, ordered queue hashes where applicable, and editor field metadata digest `79f21406c39cf573a96537e81025ede5e59f5fd4b00d496f40d124b5d88755f7`. The real layouts differed as intended. For example, the motion row capacities were 1,024, 2,048, 4,096 and 682 in the table's candidate order.

Every timed day completed 288 ticks and 864 decision jobs. Motion visits at 1,000, 40,000 and 200,000 entities were 120,384, 11,352,384 and 57,432,384. Every run conserved 582 parties and 1,431 people, with 653 boarded and 778 waiting, 252 dispatches, 36 blocked dispatches, 360 committed events and 936 accepted commands. Issued credits of 37,655 matched 30,842 party credits plus 6,813 station credits. The ordered day outcome SHA-256 was `708c5c6d87c078de606f33cb06a8b3696caf22bcb4825df5a2579a036360d748`.

The 28 passing untimed cases used the independently pinned four-row expectations, A06 stale-handle and slot-reuse checks, and save/readback checks. Each candidate loaded the shared tick-11 checkpoint through tick 20 and resumed the full-day fixture from tick 144 with 468 pending commands in reverse allocation order. Remaining states, events and the decoded midpoint section matched, including section SHA-256 `2299436a9baf9b1f2ea50dedb72802ddb6477b04e3e44af40398e60b302eb2ce`. Each candidate rejected the omitted movement pass, substituted seat winner and missing metadata with exit 4 before returning timing evidence. No candidate was rejected on Mac correctness or build. Windows correctness and native build eligibility are pending for all four candidates.

## macOS arm64 full day

Each time is a five-sample median with minimum and maximum in brackets, in milliseconds. RSS is the median across runs of each run's five post-collection resident working-set readings. Live managed heap and timed managed allocation are independent medians. Chunks are from the median-time sample.

| Entities | Candidate | Median ms [min–max] | To fastest | RSS MiB | Δ RSS vs Arch MiB | Live heap MiB | Allocated MiB | Chunks |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 1,000 | Owned 16 KiB | 76.731 [72.306–80.879] | 1.0531 | 78.55 | −1.70 | 4.19 | 79.26 | 3 |
| 1,000 | Owned 32 KiB | 72.862 [72.146–77.274] | 1.0000 | 78.80 | −1.45 | 4.14 | 79.26 | 2 |
| 1,000 | Owned 64 KiB | 74.941 [73.652–76.596] | 1.0285 | 78.77 | −1.48 | 4.14 | 79.26 | 2 |
| 1,000 | Arch | 73.528 [73.351–75.595] | 1.0091 | 80.25 | 0.00 | 4.29 | 79.39 | 4 |
| 40,000 | Owned 16 KiB | 338.191 [330.416–351.421] | 1.0009 | 86.70 | −7.08 | 8.76 | 79.03 | 41 |
| 40,000 | Owned 32 KiB | 337.880 [327.768–345.411] | 1.0000 | 86.69 | −7.09 | 8.71 | 79.03 | 21 |
| 40,000 | Owned 64 KiB | 339.570 [334.498–361.083] | 1.0050 | 93.70 | −0.08 | 8.70 | 79.03 | 11 |
| 40,000 | Arch | 347.458 [345.595–369.781] | 1.0283 | 93.78 | 0.00 | 11.66 | 80.02 | 61 |
| 200,000 | Owned 16 KiB | 1459.796 [1432.825–1522.910] | 1.0077 | 128.30 | −11.61 | 25.23 | 79.03 | 197 |
| 200,000 | Owned 32 KiB | 1490.977 [1467.626–1581.233] | 1.0293 | 128.17 | −11.73 | 25.21 | 79.03 | 99 |
| 200,000 | Owned 64 KiB | 1495.403 [1453.215–1551.173] | 1.0323 | 127.47 | −12.44 | 25.21 | 79.03 | 50 |
| 200,000 | Arch | 1448.582 [1433.294–1575.420] | 1.0000 | 139.91 | 0.00 | 38.59 | 83.65 | 296 |

The [comparison rule](TRIAL.md#timing-protocol-for-e3-14) divides each owned median by the fastest valid median at the same host and population. For example, owned 32 KiB at 200,000 gives `1490.977 / 1448.582 = 1.0293`, below the `1.15` limit, and its median RSS is 11.73 MiB lower than Arch's. The worst Mac ratios by budget are 1.0531, 1.0293 and 1.0323. The 32 KiB budget has the lowest worst ratio on this host. The final ranking needs the Windows ratios and RSS deltas at all three populations. The RSS check compares to Arch at each host and population. Use the lowest worst ratio among qualifying owned budgets, breaking ties by sustained memory.

At 40,000 entities, the 64 KiB median RSS margin over Arch is 0.08 MiB, with ranges of 92.31–94.39 MiB and 93.56–93.92 MiB. Its live managed heap is 8.70 MiB versus Arch's 11.66 MiB. Those measurements establish the Mac median comparison and also show uncertainty at the process-residency margin. Background macOS storage activity remained during the run, and the 16 and 32 KiB cases at 40,000 and Arch at 200,000 showed two RSS clusters with stable layouts. Keep every accepted sample. If a repeat on a quiet host is warranted by the two-host review, start with the 40,000-entity full day and inspect RSS, retained managed heap and resident mappings by candidate under the same protocol. The smallest missing timing cells are on Windows.

## macOS arm64 microbenchmarks

Median [min–max] in milliseconds. Work counts are applied commands for churn and component sets, visits for movement, sparse queries and queues, and encoded rows for save extraction. Queue samples admitted 512 seats and the three save sizes round-tripped 62,716, 2,506,274 and 12,531,274 bytes per extraction.

| Entities | Workload | Passes | Work count | Owned 16 KiB | Owned 32 KiB | Owned 64 KiB | Arch |
|---:|---|---:|---:|---:|---:|---:|---:|
| 1,000 | Churn | 8 | 1,488 | 0.362 [0.353–0.366] | 0.357 [0.342–0.438] | 0.402 [0.378–0.423] | 0.364 [0.360–0.394] |
| 1,000 | Movement | 32 | 32,000 | 0.421 [0.390–0.429] | 0.410 [0.391–0.420] | 0.404 [0.397–0.464] | 0.991 [0.947–1.027] |
| 1,000 | Sparse query | 64 | 1,984 | 0.168 [0.158–0.173] | 0.162 [0.158–0.183] | 0.158 [0.151–0.181] | 0.184 [0.175–0.250] |
| 1,000 | Component sets | 8 | 496 | 0.236 [0.230–0.241] | 0.248 [0.245–0.262] | 0.237 [0.225–0.281] | 0.258 [0.252–0.282] |
| 1,000 | Queue allocation | 4 | 4,000 | 0.386 [0.344–0.402] | 0.353 [0.340–0.357] | 0.350 [0.335–0.411] | 0.406 [0.380–0.532] |
| 1,000 | Save extraction | 3 | 3,000 | 0.894 [0.868–0.935] | 0.894 [0.873–0.942] | 0.925 [0.913–0.990] | 1.045 [1.014–1.133] |
| 40,000 | Churn | 8 | 60,000 | 8.913 [8.653–9.585] | 9.113 [8.724–9.152] | 9.300 [9.038–9.758] | 8.675 [8.551–9.768] |
| 40,000 | Movement | 32 | 1,280,000 | 10.690 [10.355–10.990] | 10.589 [10.236–11.170] | 10.632 [10.516–11.183] | 30.696 [28.532–32.143] |
| 40,000 | Sparse query | 64 | 80,000 | 0.703 [0.685–0.714] | 0.670 [0.654–0.759] | 0.686 [0.662–0.732] | 1.341 [1.275–1.481] |
| 40,000 | Component sets | 8 | 20,000 | 2.974 [2.894–3.173] | 3.038 [2.920–3.632] | 2.986 [2.819–3.161] | 3.962 [3.946–4.161] |
| 40,000 | Queue allocation | 4 | 160,000 | 12.931 [12.480–13.114] | 13.035 [12.793–13.077] | 12.758 [12.569–13.227] | 14.197 [14.143–14.424] |
| 40,000 | Save extraction | 3 | 120,000 | 41.849 [40.734–42.338] | 41.403 [40.909–41.929] | 41.290 [40.719–44.114] | 43.624 [43.098–43.787] |
| 200,000 | Churn | 8 | 300,000 | 64.807 [61.397–66.819] | 64.953 [61.143–86.874] | 65.467 [64.347–69.076] | 60.953 [59.659–67.480] |
| 200,000 | Movement | 32 | 6,400,000 | 51.542 [50.207–52.048] | 52.441 [50.499–54.158] | 51.244 [50.970–53.756] | 155.964 [143.863–164.885] |
| 200,000 | Sparse query | 64 | 400,000 | 2.727 [2.656–2.774] | 2.712 [2.698–2.814] | 2.808 [2.654–2.842] | 6.278 [6.038–6.662] |
| 200,000 | Component sets | 8 | 100,000 | 23.160 [22.287–23.511] | 22.901 [22.523–23.513] | 23.255 [22.956–23.708] | 34.129 [24.322–35.215] |
| 200,000 | Queue allocation | 4 | 800,000 | 68.603 [67.698–69.125] | 67.893 [67.436–69.482] | 68.849 [68.432–69.565] | 76.803 [74.215–164.302] |
| 200,000 | Save extraction | 3 | 600,000 | 181.402 [181.002–183.136] | 182.108 [180.882–184.452] | 183.080 [181.520–188.539] | 209.692 [208.318–211.865] |

Arch posted the fastest churn medians at 40,000 and 200,000 and the fastest 200,000 full-day median. Owned 32 KiB movement took 52.441 ms versus Arch's 155.964 ms at 200,000. The full-day rule weighs each day independently of these microbenchmark results. The isolated Arch queue spike and churn outlier preserved work and canonical state. The [Mac report](evidence/trial-osx-arm64.md#timing-spread-and-residency) records timing ranges, GC counts and the investigation.

## Maintenance and integration

The owned path lets Alpine control alignment, row placement, query caches and chunk lifetime without another package. Alpine would own correctness and upkeep of its native allocator, swap removal and location table, query behavior, and borrow and teardown rules across runtimes. The measured Arch adapter could delegate archetype storage and structural operations to the upstream package. It still needs dense slot-to-entity mappings in both directions, sorted schema caches, stable query match publication and per-visited-chunk wrappers. Alpine would own those adapters and review version, license and allocation changes across six packages. Both alternatives keep identity, schema and editor metadata, job scheduling, structural playback and checkpoint codecs in Alpine. The trial measured throughput, memory and fixture correctness. Future maintenance cost remains an estimate.

The existing production entry points still use the owned implementation with 32 KiB as the default. The alternative route remains available only through the trial-facing internal API. The packaging fix stages the four carrier sample sources required for the existing linked compile items. Both self-contained package targets now build and neither Desktop nor Headless carries a trial-only package or assembly. The packaging change affects snapshot hashes and package build identity. It leaves the store implementation, world and save contracts, and NuGet locks intact. The [run record](STATUS.md#e3-15--2027-01-01) gives the checks and digests for the current checkout.

After selection, record the exact default and production source delta, retire the unused storage path and preserve the trial from the archived revision. Keep generation and world identity semantics, public APIs and existing save bytes compatible. Repeat fast, full-day, A06–A08, the pre-decision save, dependency and package checks against the final implementation. Measure final performance again if integrating the winner changes the timed path, chunk policy or workloads. Preserve the existing two-layout A08 test, or provide physically different measured layouts if Arch is selected.

## Reproduction and missing runs

Use the original Git revision `2954e269bf0d9d1273b578b09f6141e1bdc13697` in a separate reviewed checkout on the target. Match the 215-file normalized manifest (SHA-256 `f042f008bf7795b8fe71a07a7a4948c4a820edc37b5c6b6341da5b7ff64c55ee`). The existing [trial project](../../tools/Alpine.EcsTrial/Alpine.EcsTrial.csproj) remains outside the production solution. The Mac run also retains a Git archive at `artifacts/e3-14/osx-arm64/run.lvV2q2sE/baseline.tar.gz` (SHA-256 `adc80875a3ea194c63f26ab79a85b4e78858da9f3eefd1202749f8cda6f4c25a`). The Mac decision summary is `artifacts/e3-verify/trial-5a28d51289204386b60dcbdde40d43b7/summary.json` (SHA-256 `9870c9290b33be0dfa334ac1b33bf1a5df2e07d319e17f37361da0aedbdd839f`). Run `shasum -c artifacts/e3-14/osx-arm64/run.lvV2q2sE/SHA256SUMS` from the Mac evidence checkout to check the retained inventory. The recalculation for this review is in `artifacts/e3-15/mac-audit.log`.

On native Windows x64 with the pinned SDK and pinned package graph, record plugged-in power, hardware, thermal and background conditions in the ignored conditions file. Run the preflight and matched Release matrix from the reviewed checkout. Native Mac reproduction uses the same suite names with `python3` and `--target osx-arm64`.

```powershell
py -3 tools/Alpine.E3Verify/run.py fast --target win-x64
py -3 tools/Alpine.E3Verify/run.py day --target win-x64
py -3 tools/Alpine.E3Verify/run.py controls --target win-x64
py -3 tools/Alpine.E3Verify/run.py trial --matrix smoke --target win-x64
py -3 tools/Alpine.E3Verify/run.py trial --matrix decision --target win-x64 --conditions 'artifacts/win trial conditions.txt'
```

The missing Windows matrix comprises 60 full-day samples and 360 microbenchmark samples across all four candidates, three populations and five repetitions. Windows also needs the four-row expected checks, shared and mid-day checkpoint continuations, metadata and the negative controls. Return the native report and verify its raw receipts and inputs before applying all six host/population comparisons. Cross-publishing `win-x64` verifies package creation and inventories. The decision still requires a native Windows build and trial run. If that comparison cannot qualify either store, profile the lowest-population failing full-day case to identify the next storage or adapter experiment.
