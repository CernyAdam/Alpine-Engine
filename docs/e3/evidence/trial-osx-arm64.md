# E3-14 · macOS arm64 storage trial

## Reviewed inputs

The run started on 2027-01-01 from clean revision `2954e269bf0d9d1273b578b09f6141e1bdc13697`. The 215-file normalized source manifest matches the E3-13 trial manifest byte for byte. The baseline Git archive and manifest are retained with the evidence. The Windows decision run is pending, so cross-host input matching remains open.

| Input | SHA-256 |
|---|---|
| Normalized source manifest | `f042f008bf7795b8fe71a07a7a4948c4a820edc37b5c6b6341da5b7ff64c55ee` |
| `docs/e3/examples/trial/v1.json` | `ed070a63f485b78748f21932116fa5e65c82b93ddd3d6dce969d6ffc6777ef2f` |
| `docs/e3/examples/checkpoints/a08-conformance-v1.alpine` | `29d96fcdd51cf90694a518932158bbd830660c3a3cbe961d53a264b5a9685bca` |
| `tools/Alpine.EcsTrial/Directory.Packages.props` | `91047ff25920b8a8c72b7a804458a3628a867e53c2e9968821f01d4a527fb0ac` |
| `tools/Alpine.EcsTrial/packages.lock.json` | `0132e9fa0e83a4783961feac217825f85bbc1715e5c76c0ae60b5e13d5bda1c3` |
| `tools/Alpine.EcsTrial/packages.owned.lock.json` | `f393ecb0fbc6c2b8d3794731d5c6b76f6d6d38eca782bd649f7146ad9f3799ed` |
| `global.json` | `9f81305921c21f5a52d6e8fde0c85351658b46af6ce047eacfe8305f37561492` |

The Arch-enabled lock selected Arch 2.1.0, Arch.LowLevel 1.1.5, Collections.Pooled 2.0.0-preview.27, CommunityToolkit.HighPerformance 8.2.2, Microsoft.Extensions.ObjectPool 7.0.0 and ZeroAllocJobScheduler 1.1.2. The lock and restore graph record the dependency integrity hashes and chosen assets. Storage seed was 41012. The E3-07 world and arrival seeds were 41007 and 7007.

## Verification

From the Git root, with the native .NET SDK on `PATH`:

```sh
shasum -c artifacts/e3-12/SHA256SUMS
for suite in fast day controls; do
  python3 tools/Alpine.E3Verify/run.py "$suite" --target osx-arm64 \
    --offline-cache "$HOME/.nuget/packages"
done
python3 tools/Alpine.E3Verify/run.py trial --matrix smoke --target osx-arm64 \
  --offline-cache "$HOME/.nuget/packages" --offline-cache artifacts/e3-12/packages
```

- All 109 original E3-12 artifact digests verified. The E3-13 fast, day and controls suites exited 0 with fresh locked Release builds. Fast passed 52 managed tests with zero failures or skips, passed the player dependency boundary and reproduced the E1 Gate bytes. Its A06 checks recycled slot 0 from generation 1 to 2 with the neighbor and replacement intact at all three owned budgets. A08 measured capacities of 178 → 712 and 712 → 178, moving all 900 fillers in both directions. The shared checkpoint reached tick 20 with journal sequence 1 and dispatch 9001.
- The day suite matched five independent 288-tick Headless runs, including reversed staging and irregular frames, against the frozen E3-07 digest. Party 20 won seat 3 of dispatch 100011. Tick 4 closed station 1 and rerouted party 30. The verifier controls caught zero tests, the wrong winner, an unchanged load layout, a missing trial receipt, a missing capture and a timed-out child with a descendant.
- The locked smoke trial exited 0 with 28 successful untimed checks, 12 expected exit-4 rejections and 36 matched smoke measurements across all four candidates. Each candidate covered A06 stale reads, writes and structural commands, editor field metadata and E3-10 entity extraction with reverse allocation. The portable case resumed at tick 11 with three riders and one waiting through tick 20. The full fixture resumed at tick 144 with 468 pending commands, changed allocation order and three workers. The remaining checkpoints and ordered journal matched, with common midpoint section digest `2299436a9baf9b1f2ea50dedb72802ddb6477b04e3e44af40398e60b302eb2ce`. All candidates rejected the omitted movement pass, substituted seat winner and missing metadata before producing timing evidence.

## Host and measurement

The host was a Mac15,12 with an Apple M3 (four performance cores and four efficiency cores), 16 GiB RAM and macOS 27.3.1 (26C91). The OS, .NET host and every trial child ran native arm64. The run used Python 3.13.7, .NET SDK 10.0.405, MSBuild 18.9.25 and .NET 10.0.16.

The host started the matrix after interactive load was closed, on an 86 W AC adapter with Low Power Mode off. AC held and macOS reported no thermal or performance warnings at startup, in 14 observations approximately 30 seconds apart, and at exit. The run kept the system awake with `caffeinate -i`. The one-minute load average ranged from 3.51 to 6.76 during the run. The macOS Storage Management service and extension resumed background activity after the start, frequently using a combined 0.9–1.6 cores in the snapshots. This is a timing limitation. The candidates shared the same host and retained the prespecified rotated order. The earlier battery and high interactive-load observations were collected during readiness checks before timing began.

The verifier used fresh per-run build directories, serial Release builds, locked restore, private NuGet caches from the existing offline feeds, remote audit disabled for those feeds, no node reuse and shared compilation disabled. Decision children ran one at a time with workstation GC in Interactive latency mode and tiered compilation disabled. Micro workloads used one worker. Full-day runs used three and the scheduler probe observed all three. Every child warmed its workload at 1,000 entities before creating a fresh measured world. The verifier rotated candidate order and reversed the remaining order on alternate rounds. Each sample retained five RSS readings after compacting collections with finalizers drained. Each reported sustained working set is the median of those five readings.

```sh
caffeinate -i python3 tools/Alpine.E3Verify/run.py trial --matrix decision --target osx-arm64 \
  --conditions artifacts/e3-14/osx-arm64/run.lvV2q2sE/conditions.private.txt \
  --offline-cache "$HOME/.nuget/packages" --offline-cache artifacts/e3-12/packages
```

The decision command exited 0. Its clean Release build had zero warnings and errors, and its trial DLL SHA-256 was `d26db44934b59e35100126284ab8d37186cad23eae2accd4b376c1c9341eebbd`. The verifier accepted 28 correctness receipts, 12 expected rejections and 420 decision samples across 21 population and workload groups, with five samples per candidate per group. All supported builds and correctness checks passed. There were no failed or interrupted timing attempts.

All 60 full-day samples completed 288 ticks and 864 decision jobs. At the three populations they matched 120,384, 11,352,384 and 57,432,384 synthetic motion visits per run. Each day conserved 582 parties and 1,431 people, with 653 boarded and 778 waiting, 252 dispatches and 36 blocked dispatches, 360 committed events and 936 accepted commands. The ledger conserved 37,655 issued credits as 30,842 party credits plus 6,813 station credits. The ordered outcome SHA-256 was `708c5c6d87c078de606f33cb06a8b3696caf22bcb4825df5a2579a036360d748` at each population. Each queue sample admitted 512 seats. The save samples round-tripped sections of 62,716, 2,506,274 and 12,531,274 bytes per extraction. The editor metadata digest was identical across all 21 groups.
## Full-day comparison

| Entities | Candidate | Median ms | To fastest | Working set MiB | Δ vs Arch MiB | Live heap MiB | Allocated MiB | Retained chunks |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1,000 | Owned 16 KiB | 76.731 | 1.0531 | 78.55 | -1.70 | 4.19 | 79.26 | 3 |
| 1,000 | Owned 32 KiB | 72.862 | 1.0000 | 78.80 | -1.45 | 4.14 | 79.26 | 2 |
| 1,000 | Owned 64 KiB | 74.941 | 1.0285 | 78.77 | -1.48 | 4.14 | 79.26 | 2 |
| 1,000 | Arch | 73.528 | 1.0091 | 80.25 | 0.00 | 4.29 | 79.39 | 4 |
| 40,000 | Owned 16 KiB | 338.191 | 1.0009 | 86.70 | -7.08 | 8.76 | 79.03 | 41 |
| 40,000 | Owned 32 KiB | 337.880 | 1.0000 | 86.69 | -7.09 | 8.71 | 79.03 | 21 |
| 40,000 | Owned 64 KiB | 339.570 | 1.0050 | 93.70 | -0.08 | 8.70 | 79.03 | 11 |
| 40,000 | Arch | 347.458 | 1.0283 | 93.78 | 0.00 | 11.66 | 80.02 | 61 |
| 200,000 | Owned 16 KiB | 1459.796 | 1.0077 | 128.30 | -11.61 | 25.23 | 79.03 | 197 |
| 200,000 | Owned 32 KiB | 1490.977 | 1.0293 | 128.17 | -11.73 | 25.21 | 79.03 | 99 |
| 200,000 | Owned 64 KiB | 1495.403 | 1.0323 | 127.47 | -12.44 | 25.21 | 79.03 | 50 |
| 200,000 | Arch | 1448.582 | 1.0000 | 139.91 | 0.00 | 38.59 | 83.65 | 296 |

## Timing matrix

Times are median [minimum–maximum] in milliseconds across five samples. Work counts are per sample and matched across all candidates and rounds. They count applied commands for churn and component sets, visits for movement, sparse queries and queues, encoded rows for save extraction, and motion visits for the full day.

| Entities | Workload | Passes | Work count | Owned 16 KiB | Owned 32 KiB | Owned 64 KiB | Arch |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1,000 | Churn | 8 | 1,488 | 0.362 [0.353–0.366] | 0.357 [0.342–0.438] | 0.402 [0.378–0.423] | 0.364 [0.360–0.394] |
| 1,000 | Movement | 32 | 32,000 | 0.421 [0.390–0.429] | 0.410 [0.391–0.420] | 0.404 [0.397–0.464] | 0.991 [0.947–1.027] |
| 1,000 | Sparse query | 64 | 1,984 | 0.168 [0.158–0.173] | 0.162 [0.158–0.183] | 0.158 [0.151–0.181] | 0.184 [0.175–0.250] |
| 1,000 | Component sets | 8 | 496 | 0.236 [0.230–0.241] | 0.248 [0.245–0.262] | 0.237 [0.225–0.281] | 0.258 [0.252–0.282] |
| 1,000 | Queue allocation | 4 | 4,000 | 0.386 [0.344–0.402] | 0.353 [0.340–0.357] | 0.350 [0.335–0.411] | 0.406 [0.380–0.532] |
| 1,000 | Save extraction | 3 | 3,000 | 0.894 [0.868–0.935] | 0.894 [0.873–0.942] | 0.925 [0.913–0.990] | 1.045 [1.014–1.133] |
| 1,000 | Full day | 1 | 120,384 | 76.731 [72.306–80.879] | 72.862 [72.146–77.274] | 74.941 [73.652–76.596] | 73.528 [73.351–75.595] |
| 40,000 | Churn | 8 | 60,000 | 8.913 [8.653–9.585] | 9.113 [8.724–9.152] | 9.300 [9.038–9.758] | 8.675 [8.551–9.768] |
| 40,000 | Movement | 32 | 1,280,000 | 10.690 [10.355–10.990] | 10.589 [10.236–11.170] | 10.632 [10.516–11.183] | 30.696 [28.532–32.143] |
| 40,000 | Sparse query | 64 | 80,000 | 0.703 [0.685–0.714] | 0.670 [0.654–0.759] | 0.686 [0.662–0.732] | 1.341 [1.275–1.481] |
| 40,000 | Component sets | 8 | 20,000 | 2.974 [2.894–3.173] | 3.038 [2.920–3.632] | 2.986 [2.819–3.161] | 3.962 [3.946–4.161] |
| 40,000 | Queue allocation | 4 | 160,000 | 12.931 [12.480–13.114] | 13.035 [12.793–13.077] | 12.758 [12.569–13.227] | 14.197 [14.143–14.424] |
| 40,000 | Save extraction | 3 | 120,000 | 41.849 [40.734–42.338] | 41.403 [40.909–41.929] | 41.290 [40.719–44.114] | 43.624 [43.098–43.787] |
| 40,000 | Full day | 1 | 11,352,384 | 338.191 [330.416–351.421] | 337.880 [327.768–345.411] | 339.570 [334.498–361.083] | 347.458 [345.595–369.781] |
| 200,000 | Churn | 8 | 300,000 | 64.807 [61.397–66.819] | 64.953 [61.143–86.874] | 65.467 [64.347–69.076] | 60.953 [59.659–67.480] |
| 200,000 | Movement | 32 | 6,400,000 | 51.542 [50.207–52.048] | 52.441 [50.499–54.158] | 51.244 [50.970–53.756] | 155.964 [143.863–164.885] |
| 200,000 | Sparse query | 64 | 400,000 | 2.727 [2.656–2.774] | 2.712 [2.698–2.814] | 2.808 [2.654–2.842] | 6.278 [6.038–6.662] |
| 200,000 | Component sets | 8 | 100,000 | 23.160 [22.287–23.511] | 22.901 [22.523–23.513] | 23.255 [22.956–23.708] | 34.129 [24.322–35.215] |
| 200,000 | Queue allocation | 4 | 800,000 | 68.603 [67.698–69.125] | 67.893 [67.436–69.482] | 68.849 [68.432–69.565] | 76.803 [74.215–164.302] |
| 200,000 | Save extraction | 3 | 600,000 | 181.402 [181.002–183.136] | 182.108 [180.882–184.452] | 183.080 [181.520–188.539] | 209.692 [208.318–211.865] |
| 200,000 | Full day | 1 | 57,432,384 | 1459.796 [1432.825–1522.910] | 1490.977 [1467.626–1581.233] | 1495.403 [1453.215–1551.173] | 1448.582 [1433.294–1575.420] |

The fastest measured full-day median was owned 32 KiB at 1,000 and 40,000 entities and Arch at 200,000. All three owned budgets landed within 5.31% of the fastest full-day median and had lower median sustained working set than Arch at each Mac population. The 64 KiB working-set margin at 40,000 was 0.08 MiB, and the per-process ranges overlap there. Working-set and live-heap columns use independent medians. Retained chunks come from the sample with the median wall time.

## Timing spread and residency

Seven of the 84 candidate cases had a maximum at least 1.25× their minimum. All were micro workloads. Four were sub-millisecond cases at 1,000 entities, with absolute spreads below 0.16 ms and zero timed GC collections. At 200,000 entities, owned 32 KiB churn round 4 took 86.874 ms versus 61.143–67.966 ms in the other rounds, with the same GC counts. Arch component-set samples clustered at 24.322–24.408 ms with collections `[2,1,0]` and 34.129–35.215 ms with `[4,3,2]`. Arch queue round 2 took 164.302 ms versus 74.215–77.167 ms in the other rounds. It allocated within 0.01 MiB of the other rounds and had the same `[1,1,1]` GC counts as two of the faster rounds. The host snapshots and counters cannot attribute either isolated slow sample to a specific cause. Work counts, canonical evidence and layout checks passed, and all samples were retained. The largest full-day max/min ratio was 1.119.

At 40,000 entities, owned 16 and 32 KiB full-day working sets clustered near 86–87 MiB and 93–94 MiB. Arch at 200,000 clustered near 140 and 164 MiB. Each reported cluster was stable over the five RSS readings inside a sample, while live managed heap, timed GC counts and the candidate's retained layouts were stable across its rounds. This is observed process-residency variation. The raw readings and medians remain available for the cross-host review.

## Retained evidence

| Artifact | Repository-relative path | SHA-256 |
|---|---|---|
| Reviewed baseline archive | `artifacts/e3-14/osx-arm64/run.lvV2q2sE/baseline.tar.gz` | `adc80875a3ea194c63f26ab79a85b4e78858da9f3eefd1202749f8cda6f4c25a` |
| Artifact inventory | `artifacts/e3-14/osx-arm64/run.lvV2q2sE/SHA256SUMS` | `e52facb4a4ee5776464ce45cbe5d9df0fbe7bfb431dd4d8307224f56a285a53c` |
| Fast verification | `artifacts/e3-verify/fast-f5b84297836644a4ba7d86a71e1259f1/summary.json` | `67da2fb04818e519f692048470a50f43cc7559a162406e8b4b71c7a0ef53cf72` |
| Full-day verification | `artifacts/e3-verify/day-d19b2647c3384e3987298ec66d3ffc13/summary.json` | `96386bd2239551ac487145b5379b2cee32c855a0c4971558a92b46d855a9bfd1` |
| Verifier negative controls | `artifacts/e3-verify/controls-2241c41bed8e4bf6865bfd64baab37c3/summary.json` | `578e7defcbc0250751c9590f6139707cf9319af70600b8482e6c2254ec5d935b` |
| Four-candidate smoke | `artifacts/e3-verify/trial-b4a2dc64f1fc4872a105f69899a266a3/summary.json` | `9ed4aaa07deac9145ac0e9ba7fa6bcc25491b373d8f2ab179e9c407da6c07ca9` |
| Decision matrix, per-case aggregates and receipt hashes | `artifacts/e3-verify/trial-5a28d51289204386b60dcbdde40d43b7/summary.json` | `9870c9290b33be0dfa334ac1b33bf1a5df2e07d319e17f37361da0aedbdd839f` |

The decision run retains the normalized source manifest, Release binaries, resolved assets and pinned package archives. Its `trial/preflight/` and `trial/samples/` hold all 460 decision receipts and the child logs. Each timed receipt includes native architecture, wall time, process-wide allocated bytes, collections by generation, live managed heap, all five resident working-set readings, work and correctness digests, and actual chunk layouts. The private host observations and prerequisite logs are in the E3-14 Mac run directory. The inventory covers 2,785 files and all digests verified from the Git root.

## Handoff

The macOS matrix is complete. Native Windows x64 remains pending. Run the same protocol from matching reviewed inputs on that host and bring both host reports and their digest-verified artifacts to [E3-15](../prompts/15-decision.md) for the storage decision.
