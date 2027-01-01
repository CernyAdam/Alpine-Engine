# E3 verification

Run from the Alpine Engine Git root in a checkout with spaces in its path. Put Git, Python 3.11 or later and the native .NET SDK selected by [global.json](../../global.json) on `PATH`. The current pin is 10.0.405 with stable patch roll-forward. VSTest and the timeout control need localhost loopback. The fast suite invokes the built Headless DLL in a separate process with X11 and Wayland variables removed and both spellings of the SDL video and audio driver variables set to unavailable drivers.

Each command creates a new `artifacts/e3-verify/<suite>-<id>/` directory. Release build products, private logs, test results and temporary files belong to that run. Summary paths use the run as their base. Keep the referenced files with the summary. Commands have watchdogs, and cleanup terminates only the process group or Windows job created for that command. The new verifier leaves the [E1 verifier](../e1/VERIFY.md), [E2 verifier](../e2/VERIFY.md) and direct E3 reproduction commands available.

## CPU verification

macOS:

```sh
python3 tools/Alpine.E3Verify/run.py fast --target osx-arm64
python3 tools/Alpine.E3Verify/run.py day --target osx-arm64
python3 tools/Alpine.E3Verify/run.py controls --target osx-arm64
python3 tools/Alpine.E3Verify/run.py production --target osx-arm64
```

Windows PowerShell:

```powershell
py -3 tools/Alpine.E3Verify/run.py fast --target win-x64
py -3 tools/Alpine.E3Verify/run.py day --target win-x64
py -3 tools/Alpine.E3Verify/run.py controls --target win-x64
py -3 tools/Alpine.E3Verify/run.py production --target win-x64
```

| Command | Required evidence |
|---|---|
| `fast` | Locked restore, clean Release build, discovered and executed dependency, A06, scheduling, scene and A08 tests, byte-identical E1 Gate replay, the 12-tick A07 fixture with one and three observed workers, changed A08 placements in both directions, and the portable save through tick 20. This is the ordinary [CI suite](../../.github/workflows/e3-fast.yml). It has no performance thresholds or native graphics calls. |
| `day` | Five independent 288-tick Headless runs covering one or three workers, reversed staging and irregular frames. Exact parity against the serial run and the frozen E3-07 outcome. All runs must record 582 parties, 1,431 people, 653 boarded, 252 dispatches, 36 blocked dispatches, 360 committed events, 936 accepted commands and 6,813 credits. Party 20 wins seat 3 of dispatch 100011. Tick 4 closes station 1 before dispatch 100041 and reroutes party 30. |
| `controls` | Six rejections using disposable inputs. A filter that discovers zero tests exits 1. Substituting party 30 at seat 3 exits 4 and diagnoses dispatch 100011. Loading into the source layout exits 1 at each measured-capacity assertion. An omitted trial receipt and a missing PNG each exit 1. A timed-out process returns 124, its descendant is terminated and an unrelated process stays alive. The controls suite returns 0 when all six match. Run it while the trial project is present. |
| `production` | Fast checks, all managed tests, the full day, a newly saved local A08 input, and the Headless carrier replay through the mid-ride reload and all 13 markers. The new save and the shared save must reach identical continuation facts. Use this suite after the storage decision for E3-16. Before selection, it is a rehearsal on the current store. |

The CPU suites work independently of the trial project. They check the built Desktop and Headless dependency manifests and DLL inventories for trial leakage. The dependency tests also enforce Headless's managed dependency graph. When starting from a populated offline NuGet feed, append `--offline-cache <directory>` once per feed. The run extracts packages into its own cache and disables only remote NuGet audit. Preserve the package lock and its integrity checks. An online run uses the configured sources and normal audit.

## Stage 1 · Storage candidates

E3-14 collects the storage decision inputs on physical macOS arm64 and Windows x64, before E3-15 selects the store. Run the E3-12 smoke matrix to validate tooling and the package graph. Record the decision samples separately following [TRIAL.md](TRIAL.md). Use a local observations file for CPU, memory, plugged-in power mode, thermal conditions and other load. The summary records its SHA-256. Keep the private original with the run and record the shareable hardware observations in the host evidence report.

macOS:

```sh
python3 tools/Alpine.E3Verify/run.py trial --matrix smoke --target osx-arm64
python3 tools/Alpine.E3Verify/run.py trial --matrix decision --target osx-arm64 --conditions 'artifacts/mac trial conditions.txt'
```

Windows PowerShell:

```powershell
py -3 tools/Alpine.E3Verify/run.py trial --matrix smoke --target win-x64
py -3 tools/Alpine.E3Verify/run.py trial --matrix decision --target win-x64 --conditions 'artifacts/win trial conditions.txt'
```

Tooling verifies the actual OS and .NET process architecture in each successful trial child. Smoke requires 28 successful correctness receipts, 12 expected rejections and 36 timing samples across Arch 2.1.0 and three owned chunk budgets. The decision matrix requires 420 timing receipts across 21 workload and population cells, with five sequential fresh processes per candidate per cell. It retains observed worker counts, row capacities, live populations, completed work and timing and memory samples. Exact work, canonical state and metadata must agree before the matrix can be used. The E3-15 arithmetic uses per-host medians. Smoke and preselection carrier captures supply rehearsal evidence.

If the Arch package is unavailable, an offline feed containing its pinned archives can be supplied alongside the regular feed. Append `--owned-only` to a smoke command for the separately locked three-budget fallback. Arch and the decision matrix remain pending after that fallback.

## Stage 2 · Production store and native markers

On each E3-16 desktop, run `production` and the matching `native --stage production` command from the reviewed checkout. Native collection after selection requires [the storage decision](ECS-DECISION.md). Use `--stage preselection` to exercise the E3-11 collector on the trial-era checkout and record that stage in the summary.

Run in a logged-in graphical session on physical Apple Silicon macOS with Metal or physical Windows x64 with Direct3D 12. On Windows install the Visual C++ v14 x64 Redistributable required by the existing SDL package. Cook the [target shaders](../e2/shader-cook.md) and the [chair bundle](../e2/rigid-cook.md) from the reviewed source. The defaults are `artifacts/shaders/<target>` and the fixture bundle in `artifacts/rigid/`. Use `--shader-dir <directory>` and `--chair-bundle <file>` for alternate locations with matching source digests.

macOS:

```sh
python3 tools/Alpine.E3Verify/run.py native --target osx-arm64 --stage preselection
python3 tools/Alpine.E3Verify/run.py production --target osx-arm64
python3 tools/Alpine.E3Verify/run.py native --target osx-arm64 --stage production
```

Windows PowerShell:

```powershell
py -3 tools/Alpine.E3Verify/run.py native --target win-x64 --stage preselection
py -3 tools/Alpine.E3Verify/run.py production --target win-x64
py -3 tools/Alpine.E3Verify/run.py native --target win-x64 --stage production
```

Expect 13 matching committed markers. After the tick-11 save, reload changes the 16 KiB layout to 64 KiB, reverses the slots, and keeps the rider and dispatch sequence. The captured stop and hold share identical normalized pixels on each host. The resumed image must change. The collector checks the actual driver, capture dimensions, RGBA digests, work counters, resize, forced stall and ownership retirement. It compares assignments, events, ledger and commands exactly. Body and Grip translations allow 0.00001 m Euclidean error. The captured Grip allows 0.85 px, and fabric allows four code values per channel. Record display scaling and visible observations separately as required by [E3-16](prompts/16-platform.md).

## Replay one portable checkpoint on both hosts

Use the same reviewed revision and source snapshot on both hosts, including any reviewed uncommitted changes. Match the SDK patch, production store, locks and the exact binary checkpoint. The default tracked `a08-conformance-v1.alpine` is the tick-11 input. To use a generated save, copy one host's `local.alpine` to both hosts and pass `--checkpoint <file>` to both `production` commands. Each run copies its input into `portable.alpine` and records its SHA-256 and the exact tick, seat, journal and final state evidence. Expect tick 20 and a single dispatch 9001 with agents 10, 20 and 30 aboard and agent 40 waiting.

Bring both complete run directories to the audit checkout and compare the receipts:

```sh
python3 tools/Alpine.E3Verify/run.py pair --mac 'artifacts/e3-verify/<mac-production-run>/summary.json' --windows 'artifacts/e3-verify/<win-production-run>/summary.json'
```

```powershell
py -3 tools/Alpine.E3Verify/run.py pair --mac 'artifacts/e3-verify/<mac-production-run>/summary.json' --windows 'artifacts/e3-verify/<win-production-run>/summary.json'
```

The pair check verifies the referenced artifact hashes, normalized source inputs, SDK, target architectures, shared save bytes, ordered continuation and A07 short outcome digest. Compare `fullDay.actualOutcomeSha256` in the two production receipts. In the two native receipts, compare `nativeMarkers.committedSha256` and the worker and layout facts, then check each host's pose errors against the declared tolerances. The native PNG digests identify each host's captures. New checkpoint publications have their own container GUID. Compare their decoded continuation facts and use the exact same input file for the cross-host replay.

## Failed and skipped checks

| Result | What to check |
|---|---|
| `0` | All checks required for the selected suite passed. The summary counts passed, failed and skipped checks separately. A `suiteNotRequested` row has no result. |
| `1` or another unexpected child exit | Find the failed check and its private logs. For restore, verify the pinned SDK, configured sources and archive availability. Review changes to lock files before refreshing them. For missing managed tests, verify loopback and the selected Release test DLL. |
| Wrong worker, seat winner or changed canonical result | Inspect the first Headless divergence, test results, seeds, checkout digest and frame inputs. For A08, inspect measured capacity, occupied chunks and entity placements before accepting evidence. A configured budget alone supplies no layout observation. |
| Missing trial or native artifacts | Run again in a fresh directory after fixing the reported prerequisite. Compare the observed architecture, backend, shader and chair digests, expected case inventory, and the process exit. For display initialization errors, use the local graphical session. |
| `124` or `130` | The watchdog expired or the run was cancelled. Use the private log for the affected command and rerun that suite. |
| `2` | Check the suite name and arguments. |

The exchangeable summary includes tool and package versions, revision, local change status, normalized input hashes, settings, counts, timings and digests for retained evidence. Keep raw logs and TRX local because their contents can identify the machine or checkout. Use the per-host report locations in [STATUS.md](STATUS.md) and carry only shareable observations and artifact digests into the handoff.
