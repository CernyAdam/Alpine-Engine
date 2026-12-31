# E3-12 · Owned storage and Arch comparison

Protocol v1 compares Alpine's 16, 32 and 64 KiB owned layouts with Arch 2.1.0 through the same Alpine world façade. The trial is a separate .NET 10 executable outside `Alpine.slnx` and the SDK package graph. The friend-only adapter supplies storage and query chunks. Alpine still owns persistent IDs, generations, borrows, component schemas and editor field metadata, command playback, scheduling, and the E3-10 codecs. Arch uses its real archetypes and managed component arrays under this façade. Its adapter maintains two dense ID mapping lists, caches sorted schema signatures, and wraps each visited nonempty Arch chunk once per traversal. The owned path retains its existing chunk and location table. Both use the same typed API, including its bounds and lifetime checks. Arch's default allocation policy is a fourth configuration. Changing its chunk parameters, bypassing either façade, or changing the dataset starts a new trial version.

[The trial CPM file](../../tools/Alpine.EcsTrial/Directory.Packages.props) pins Arch exactly. [The lock](../../tools/Alpine.EcsTrial/packages.lock.json) records the package hashes, resolved graph, and framework selection. The Arch 2.1.0 package identifies source commit `04d52e7268eb6f376ca4841a0c204334120c5e9d` and resolves its net8.0 asset under net10.0. Its nuspec declares Apache-2.0. The dependencies resolved from NuGet are Arch.LowLevel 1.1.5 and ZeroAllocJobScheduler 1.1.2 under Apache-2.0, and Collections.Pooled 2.0.0-preview.27, CommunityToolkit.HighPerformance 8.2.2 and Microsoft.Extensions.ObjectPool 7.0.0 under MIT. The Collections.Pooled package includes its MIT license file. The nuspec also lists System.Runtime.CompilerServices.Unsafe 6.0.0. On net10.0 the framework provides Unsafe, so the trial lock has no separate Unsafe package. These are trial dependencies only. The benchmarks use Alpine's scheduler. [Arch package metadata](https://www.nuget.org/packages/Arch/2.1.0)

## Versioned workloads

[Dataset v1](examples/trial/v1.json) pins the integer storage seed, four-row expected results, the canonical E3-07 conformance and full-day outcome digests, the first seat winner, and the E3-10 portable checkpoint digest. The day digests come from the compact `outcome` object in the prior E3-07 serial reports. The day fixture, routing and arrivals are the existing [E3-07 inputs](day.md), and save extraction uses the [E3-10 entity section](checkpoint.md). Synthetic rows have stable IDs, 12-byte motion, and optional 4-byte sparse and blocked markers. Every 16th row starting at index zero gets a sparse marker and every 32nd gets a blocked marker. Motion values and command starting slots come from the integer generator in [TrialData.cs](../../tools/Alpine.EcsTrial/TrialData.cs) and [StorageWorkloads.cs](../../tools/Alpine.EcsTrial/StorageWorkloads.cs). Population refers to entities and is independent of visitor count.

| Workload | Fixed operation | Work and outcome checks |
|---|---|---|
| Churn | Each pass replaces `max(1, floor(N/16))` lifetimes through deterministic buffered destroy, create and set commands | Three applied commands per replacement, fresh handle, unchanged motion and canonical final rows |
| Stable movement | Add integer velocity to position in an exclusive typed query | Exactly N visits per pass and independently calculated final value for each ordinal |
| Sparse query | Read motion where the sparse component is present and the blocked component is absent | `floor((N+15)/32)` visits per pass and summed positions |
| Component set changes | Toggle sparse membership on the seeded command targets through the same playback | One applied command per target, unchanged motion and canonical final rows |
| Queue allocation | Gather motion into eight queues keyed by position modulo eight. Sort by queue and ordinal. Admit groups of 1–4 against 16 seats per queue per pass | N visits per pass, admitted seat count and ordered-assignment digest. The full day independently exercises E3-07's route, boarding and settlement systems |
| Save extraction | Capture the E3-10 entity section in memory at the stable owner boundary | N encoded rows per pass, byte count and canonical digest. Restore in reverse ID allocation order and re-extract after timing |
| Full day | Play the original 288-tick E3-07 day with three decision workers and a serial movement system in Settlement | Original journal, checkpoints and per-tick digests, 864 decision jobs, one motion update per synthetic row per tick, unchanged party and currency conservation |

Use N = 1,000, 40,000 and 200,000. For the six micro workloads, N is the stable live entity count. For the full day, N is the peak and final population, with N−582 permanent motion rows and DayParty rows growing from 6 to 582. The day has 1,431 people, 653 boarded, 252 dispatches, 36 blocked dispatches, 360 committed events, 936 accepted commands and 6,813 credits. Original world seed 41007 and arrival seed 7007 are unchanged. The same six scheduler phases, command ingress, worker probe and dependency declarations execute on both stores. Motion rows are excluded from party queries.

The untimed verification case wraps A06 and A08 plus the known E3-07 case. It destroys and reuses a slot, rejects stale reads, writes and structural commands, checks a live neighbor and replacement, and passes cold bytes and a persistent link through the E3-10 entity codec. The original tick-11 binary reopens in each candidate and reaches tick 20 with three known riders, one waiting, and a single dispatch 9001. For the full fixture, extract at tick 144 and restore with 468 pending commands, changed allocation order and three workers. Compare all remaining state digests, checkpoints and the ordered journal. The four validated midpoint sections also have a common canonical digest. The container publication GUID is generated anew on each save. The existing E3-10 tests separately cover the pending ledger inspection event.

Every sample must pass its local counters and invariants. Compare full evidence across candidates and repetitions at the same population and workload, excluding candidate layout information. A mismatch in work count, canonical bytes, committed outcomes, metadata, or timing evidence invalidates the comparison group. Time the matrix only after untimed verification and the controls pass. The three controls skip a real movement pass, substitute party 30 for party 20 at seat 3 of dispatch 100011, and register motion without its declared fields. Each must exit 4 with the matching diagnostic and no timing receipt.

## Timing protocol for E3-14

- Run clean Release builds with the checked-in SDK range and package lock, using a native process on each named host. Record revision and local inputs, source and binary digests, OS, CPU, memory, SDK, runtime, power mode and thermal conditions. Use the same plugged-in, stable-power state and avoid unrelated load. Run the four candidates in sequential fresh processes, with no overlapping samples and with workstation GC and tiered compilation disabled. Use one worker for micro workloads and three for the day. Keep correctness receipts separate from timing samples.
- For each decision sample, perform one complete untimed repetition at 1,000 entities in the same child process first, without a timed memory hold. Allow finalizers to retire and perform a blocking compacting collection before measurement. Start the new world from the original dataset. Take five samples per cell. For each size and workload, rotate the initial candidate by group and repetition index and reverse the remaining order on alternate repetitions. Keep every accepted sample. A startup, crash, work or parity failure needs a separate receipt and a clean rerun of the affected group.
- Each micro sample includes 8 churn batches, 32 movement passes, 64 sparse passes, 8 structural batches, 4 queue allocations, or 3 save extractions. Trial input creation, population, verification, teardown and output are outside the timed interval. Timed structural work includes command creation, playback and churn handle resolution. Save counts capture including encoding and buffer allocation, with filesystem I/O and restore outside timing. The day starts immediately before world-session startup after population and registration, and stops after the tick-288 publication and boundary checks. It includes all completed ticks, normal command ingress, scheduler phases and movement. Canonical verification after the last boundary is outside timing.
- Record wall-clock milliseconds, process-wide GC allocated bytes and collections by generation within the timed window. Retain the workload state through two blocking compacting collections with finalizers drained between them. Record live managed heap (heap size less fragmentation) and five process working-set samples at 100 ms intervals. Use the median of those five as sustained working set for each run. This captures resident managed and native pages, including runtime and adapter overhead. Use the working-set samples alongside the actual chunk counts. Arch retains managed arrays, while Alpine reserves aligned native chunks.
- Retain all five per-case samples, median, minimum and maximum. Record the workload's allocation and working-set statistics alongside timing. A candidate must pass correctness on both hosts. Within each host and at each of the three sizes, compare each owned budget's median full-day wall time with the fastest valid full-day median for that host and size. An owned budget qualifies under the 15% rule if its time ratio is at most 1.15 and its median sustained working set is at most Arch's at all six host/size points. Consider both memory measures when investigating an anomaly. Never pool timings across hosts or let fast micro results offset a failed full-day point. If several owned budgets qualify, the lowest worst full-day ratio is the performance preference, with lower sustained memory as the tie-break. E3-15 applies the decision and records ties or rejection. Smoke supplies no decision samples.

## Reproduce

From the repository Git root, use a .NET 10 SDK matching `global.json` and Python 3. Keep data local to the host under a fresh ignored directory each run. `run.py` drives fresh children, records each receipt and admits samples only after parity. Use the smoke command in E3-12 and reserve `--matrix decision` for E3-14 on each native host.

```text
dotnet restore tools/Alpine.EcsTrial/Alpine.EcsTrial.csproj --locked-mode
dotnet build tools/Alpine.EcsTrial/Alpine.EcsTrial.csproj -c Release --no-restore
python3 tools/Alpine.EcsTrial/run.py --matrix smoke --output artifacts/e3-12/osx-arm64/smoke
python3 tools/Alpine.EcsTrial/run.py --matrix decision --output artifacts/e3-14/osx-arm64/decision --conditions "Record this host’s CPU, memory, power, thermals and background load here"
```

For a Windows run, use `py -3` and `artifacts/e3-14/win-x64/decision`. Replace the sample conditions text with the observations for that run.

If Arch cannot be restored, preserve the original NuGet diagnostic. Restore using `--locked-mode -p:TrialArch=false`, then build with `--no-restore -p:TrialArch=false` and add `--owned-only` to the smoke command. That build selects the separate [owned-only lock](../../tools/Alpine.EcsTrial/packages.owned.lock.json). It exercises only owned candidates and leaves Arch pending. After an owned-only run, restore and rebuild the default configuration before running with Arch.

The smoke matrix executes all seven workloads at 1,000, plus a 40,000-entity day and a 200,000-entity extraction. Each timed cell has one repetition per operation and one fresh child per configuration. Smoke also runs the known four-row microcases, portable verification and all three controls.

## E3-12 smoke record

Ran on native macOS arm64 with SDK 10.0.405 and .NET 10.0.16. All four configurations passed the four-row expected state and work checks, A06, and A07/A08, including the 144-tick resume and byte agreement across all four decoded midpoint sections. Each configuration rejected all three controls with exit 4 before emitting a timing receipt. The negative winner identified tick 1, station 1, dispatch 100011 and seat 3.

Actual capacities below are rows per chunk from the live archetype catalog. The aligned owned allocation includes a four-byte Alpine slot column. Arch's measured entity column is 12 bytes and its base budget is 16 KiB, with managed arrays, unused capacity and their headers contributing to resident memory. At the end of the 200,000-row save case, the owned layouts retained 202, 101 and 51 chunks, respectively. Arch retained 300, including one empty-signature chunk. The trial reports Arch's chunk counts and capacities directly and uses the process-level memory samples for comparison.

| Signature | Owned 16 KiB | Owned 32 KiB | Owned 64 KiB | Arch 2.1.0 |
|---|---:|---:|---:|---:|
| Empty | 4,096 | 8,192 | 16,384 | 1,365 |
| Motion | 1,024 | 2,048 | 4,096 | 682 |
| Motion + Sparse | 819 | 1,638 | 3,276 | 585 |
| Blocked + Motion + Sparse | 682 | 1,365 | 2,730 | 512 |
| DayParty | 372 | 744 | 1,489 | 315 |

Each row below represents four isolated children with matching work and canonical outcomes. Times are milliseconds from one cold smoke sample per configuration and include first-use cost inside the measured interval.

| Population | Workload | Visits or applied commands | Owned 16 KiB | Owned 32 KiB | Owned 64 KiB | Arch |
|---:|---|---:|---:|---:|---:|---:|
| 1,000 | Churn | 186 | 12.946 | 12.592 | 13.257 | 13.477 |
| 1,000 | Movement | 1,000 | 2.650 | 2.871 | 2.771 | 5.830 |
| 1,000 | Sparse | 31 | 2.554 | 2.856 | 2.444 | 5.270 |
| 1,000 | Component sets | 62 | 11.446 | 11.073 | 11.054 | 12.702 |
| 1,000 | Queue allocation | 1,000 | 5.019 | 5.895 | 5.364 | 8.257 |
| 1,000 | Save extraction | 1,000 | 6.435 | 6.530 | 6.572 | 8.618 |
| 1,000 | Full day | 120,384 | 236.728 | 230.897 | 235.867 | 243.185 |
| 40,000 | Full day | 11,352,384 | 487.524 | 490.703 | 499.153 | 535.469 |
| 200,000 | Save extraction | 200,000 | 70.601 | 68.990 | 70.403 | 83.912 |

The queue allocated all 128 seats in the 1,000-row sample. The 200,000-row extraction round-tripped 12,531,274 bytes. Both full days reached 288 ticks and the original E3-07 totals for every configuration. At 1,000 entities the full-day sustained working sets were 79.00, 78.99, 78.92 and 80.74 MB in table order. At 40,000 they were 92.47, 92.39, 92.31 and 96.76 MB. The raw sample files also record per-process allocation and GC counts.

Smoke omitted the six micro workloads at 40,000, and churn, movement, sparse, component sets, queue and the full day at 200,000. The five-repeat optimized decision matrix remains pending on both native hosts under E3-14. The storage choice remains with E3-15.

Raw sample and preflight receipts are under `artifacts/e3-12/osx-arm64/smoke-v1/`. The `summary.json` SHA-256 is `09914103181c663b210e370d2c83092ebbe8cab8050dbfea935a3920f4691e69`. The inputs record is `inputs.json`, SHA-256 `44769c9a8ac570451b73e4e808da95ff55150ec1c499ad4649af320f4c05554c`. See the [handoff](STATUS.md) for the full inventory and baseline verification.
