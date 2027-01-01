# E3 · ECS and scenes handoff record

Read the [execution guide](README.md), [E1 handoff](../e1/STATUS.md) and [E2 handoff](../e2/STATUS.md) before starting. This file records actual work. Regenerating the deck leaves the record intact.

| Task | State | Evidence or blocker |
|---|---|---|
| E3-01 | Passed | macOS arm64, 15 focused checks and 138 Release tests passed. E1 verifier passed and Headless replay matched the reference bytes. [Contracts](contracts.md) |
| E3-02 | Passed | macOS arm64, A06 passed in Debug and Release at 16, 32 and 64 KiB. 19 focused checks in each configuration and 157 Release tests passed. [Storage contract](storage.md) |
| E3-03 | Passed | macOS arm64, 26 focused checks in Debug and Release including A06 at 16, 32 and 64 KiB. Serial comparison and all 164 Release tests passed. [Query contract](queries.md) |
| E3-04 | Passed | macOS arm64, 35 focused checks in Debug and Release, 179 Release tests and all eight E1 verifier checks passed. The schema 1 replay matched the reference bytes. [Session contract](ticks.md) |
| E3-05 | Passed | macOS arm64, 33 focused checks per configuration, 190 Release tests and all eight automated E1 checks passed. Serial and parallel journals matched with up to three concurrent jobs. [Scheduler contract](scheduler.md) |
| E3-06 | Passed | macOS arm64, 42 focused checks per configuration, 199 Release tests and all eight automated E1 checks passed. The departure-tick closure blocked admission with both one and two active workers. [Graph contract and fixture](graph.md) |
| E3-07 | Passed | macOS arm64, all five full-day runs matched across 288 ticks and one or three active workers. The wrong-winner control exited 4 at the first event. 202 Release tests and all eight automated E1 checks passed. [A07 fixture and commands](day.md) |
| E3-08 | Passed | macOS arm64, 36 focused checks per configuration, 223 Release tests and all eight automated E1 checks passed. Scene bytes matched under en-US and fr-FR. [Scene format and fixture](scenes.md) |
| E3-09 | Passed | macOS arm64, 60 focused checks in Debug and Release, 234 Release tests and all eight automated E1 checks passed. The fixture retired 25 presentation revisions with zero outstanding ownership and preserved 26 independent simulation ticks. Scene GPU comparison remains open. [Activation contract and fixture](activation.md) |
| E3-10 | Passed | macOS arm64, A08 passed at 16 → 64 KiB and 64 → 16 KiB. All 16 focused checks passed in Debug and Release, 250 Release tests passed and the mid-day continuation matched all 181 remaining entries. [Checkpoint and portable fixture](checkpoint.md) |
| E3-11 | Passed | Headless and Apple M3 Metal agreed at all 13 markers. The save/reload preserved riders and dispatch, the stopped captures matched, and teardown retired all owners. Direct3D 12 remains open for E3-16-Win. [Run guide](carriers.md) |
| E3-12 | Passed | Arch 2.1.0 and three owned layouts matched in 36 macOS arm64 smoke samples. All four passed A06–A08 and rejected the three invalid-result controls. The 252-test Release baseline passed. Native decision runs remain for E3-14. [Trial and dataset](TRIAL.md) |
| E3-13 | Passed | macOS arm64 display-free fast and production rehearsal, five full-day runs, four-candidate smoke matrix, six negative controls and all 13 preselection Metal markers. The 252-test Release baseline passed. [Verification guide](VERIFY.md) |
| E3-14-Mac | Passed | Native Apple M3, all 420 decision samples matched across four candidates. Host timings, sustained memory and raw receipts retained. [macOS trial](evidence/trial-osx-arm64.md) |
| E3-14-Win | Pending | Storage trial on win-x64 |
| E3-15 | Blocked | macOS comparisons, baseline and package checks complete. Native Windows x64 E3-14 report and samples required for selection. [Decision record](ECS-DECISION.md) |
| E3-16-Mac | Blocked | macOS preselection A06–A08 and all 13 Metal markers passed. E3-15 selection still needs the native Windows E3-14 trial. [macOS evidence](evidence/osx-arm64.md) |
| E3-16-Win | Pending | Final A06–A08 and carrier scene on win-x64 · Direct3D 12 |
| E3-17 | Pending | Cross-host comparison and E3 acceptance |

## Recording a run

Use Pending, In progress, Blocked or Passed. Inspect the checkout before resuming. Record which prerequisites are missing and which checks can run independently. A skipped check supplies no evidence. Keep platform gaps explicit.

For E3-01 through E3-13 and E3-15, run focused checks and this baseline from the Git root. Review and refresh affected locks before the locked restore when changing dependencies. Keep the existing [foundation verifier](../e1/VERIFY.md) runnable.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
git diff --check
```

Record date, task, revision and local changes, OS and architecture, SDK, changed interfaces, commands, exit codes, test counts, expected and actual results, gaps and next action. For simulation runs include fixture version, seed, workers, storage layout, ticks, counts and any first divergence. For desktop runs include driver, capture markers, pose errors and ownership totals. Keep raw logs, traces, packages and captures in ignored storage. Omit usernames, hostnames, absolute local paths and secrets.

## Evidence for the audit

| Step | Record | What to keep with it |
|---|---|---|
| E3-12 and E3-13 | `TRIAL.md` and `VERIFY.md` | Fixed workload definitions, comparison method, baseline dataset and reproduction commands |
| E3-14 | `evidence/trial-osx-arm64.md` and `evidence/trial-win-x64.md` | Matching trial inputs, correctness checks and per-host performance and memory samples |
| E3-15 | `ECS-DECISION.md` | Selection arithmetic, rejected alternatives and changes made to integrate the chosen store |
| E3-16 | `evidence/osx-arm64.md` and `evidence/win-x64.md` | Matching production inputs, A06–A08 results, portable checkpoint, carrier captures and ownership reports |
| E3-17 | `ACCEPTANCE.md` | Requirement matrix, evidence references, verdict and next action |

Paths are relative to `docs/e3/`. Record a digest and relative location for each retained artifact. Exclude reports and generated outputs when comparing source inputs. Bring both hosts' reports and access to their artifacts to the decision and audit checkout. If implementation inputs change, identify the earliest affected task and repeat the dependent checks.

## Session log

Append a dated entry for each run below.

### E3-01 · 2026-12-31

- Started from a clean working tree at `fac00085788365062956fc408418e1803bd37f01` and tested the uncommitted changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added `Alpine.Ecs` to `Alpine.slnx` with `src/Alpine.Ecs/Alpine.Ecs.csproj`, `packages.lock.json`, `EntityIdentity.cs`, `ComponentSchema.cs`, `ComponentRegistry.cs` and `World.cs`. The public contracts distinguish world IDs, local slot and generation handles, world-qualified references and caller-supplied persistent IDs. Schemas expose a stable key and version, checked unmanaged layout, explicit payload codecs and field metadata. The synchronous world API hides its backing collections so E3-12 can compare implementations.
- Updated `tests/Alpine.Tests/Alpine.Tests.csproj`, `packages.lock.json` and `DependencyTests.cs`, and added `EcsContractTests.cs`. The sole added project edge is `Alpine.Tests` → `Alpine.Ecs`. Lock refresh removed an obsolete Desktop entry from the test lock and recorded the existing Core project version. NuGet package versions and hashes matched the prior lock. Added [contracts and reproduction command](contracts.md).
- Reviewed E1 and E2 status and acceptance, RuntimeHost and its lifecycle tests, the reference replay and dependency checks. E2-06 through E2-10 provide the source, cooked chair and Grip attachment, lit hillside, fixed cameras and instance batching for E3-11. The managed chair and hillside tests passed here, and the E2 handoff records native Metal evidence. Physical Windows A01/A02 (E1-09-Win) and native Direct3D 12 chair and hillside evidence (E2-14-Win) remain open. The separate clean offline Mac launch and native pair are also open. E2-15 records an intermittent A05 upload-fence observation failure, which is an implementation issue in the recovery exercise. The CPU foundation checks for E3-01 passed independently. [E1 audit](../e1/ACCEPTANCE.md) · [E2 audit](../e2/ACCEPTANCE.md)
- Ran the following commands from the Git root. The serial build and offline cache supplied the baseline in this environment. The initial configured-source restore and parallel build both exited 130 after being interrupted. The first sandboxed focused test exited 1 when VSTest could not bind localhost. The successful focused run, full suite and E1 verifier used localhost access.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore tests/Alpine.Tests/Alpine.Tests.csproj --force-evaluate --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter 'FullyQualifiedName~EcsContractTests|FullyQualifiedName~DependencyTests' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$reference" --expect "$reference" > artifacts/e3-01/replay.json
  cmp "$reference" artifacts/e3-01/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- Every command in the successful sequence exited 0. Release build had zero warnings and errors. The focused run passed 15 of 15, including 13 ECS cases and two dependency checks. The full Release suite and the E1 verifier each passed 138 of 138 with zero failures or skips. The E1 verifier passed all eight automated checks, including independent Core package consumption and three fresh-process replays. Three interactive desktop modes were outside this run and marked `manualOptInRequired`. The offline restore exercised the package locks with remote NuGet audit disabled.
- The version 1 contract fixture used seed 41, one caller thread, two independent worlds and zero ticks. The lifetime case created one entity in the first world and two in the second. Reversing registration preserved key order and payload bytes. The exact-version resolver rejected unknown required schemas, and the renamed CLR type decoded and rewrote the original bytes. The second world retained its values, resolved its persistent link and continued its FIFO events and random sequence after the first was disposed.
- The display-free schema 1 gate replay matched the expected result byte for byte with seed 41 and 12 completed ticks. It recorded two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO both held. There was no divergence. The fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. Retained receipts include `artifacts/e3-01/replay.json` and `artifacts/e1-verify/dd91fdcd9d794a1fac869373e8d241b0.json`. Their digests and the baseline log digests are in `artifacts/e3-01/SHA256SUMS`, SHA-256 `6fd9053112ae4584163b0814fb445cf40958e279ff56a6e0afa9b0e64058781b`.
- Next action is [E3-02 · Store entities in chunks and reject stale handles](prompts/02-storage.md). Verify slot reuse and generation handling in Release and Debug. Keep the production storage choice open for E3-15.

### E3-02 · 2026-12-31

- Started from a clean checkout at `a404bc9fb2ba3ebbc3d5ddf8195ec2ddd936135e`. Verified E3-01 there with all 15 focused contract and dependency tests passing. Tested the uncommitted E3-02 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Changed `src/Alpine.Ecs/World.cs` and `Alpine.Ecs.csproj`. Added `Archetype.cs`, `ChunkLayout.cs`, `Chunk.cs`, `WorldWriter.cs` and `WorldStorageStats.cs` in the same project. Added `tests/Alpine.Tests/EcsStorageTests.cs` and [the storage contract](storage.md). `World.Writer` controls synchronous entity mutation. `World` accepts a chunk budget and exposes storage counters and cold-data copy. The prototype uses 32 KiB by default and caps retained cold data at 64 KiB per entity and 16 MiB per world. The ECS project enables unsafe code for aligned chunk access and grants test access to verify layout and generation retirement. Dependency declarations and package locks had no changes.
- Ran the following commands from the Git root. The clean prerequisite run used the same locked restore and serial Release build, then the contract filter below. The first sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The successful prerequisite test, storage tests, Release suite and E1 verifier had localhost access. The locked restore used the offline package cache with remote NuGet audit disabled.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter 'FullyQualifiedName~EcsContractTests|FullyQualifiedName~DependencyTests' -- RunConfiguration.TreatNoTestsAsError=true
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~EcsStorageTests'
  dotnet test Alpine.slnx --configuration Debug --no-build -m:1 -nr:false --filter "$filter" \
    --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=debug-storage.trx' \
    --results-directory artifacts/e3-02 -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$filter" \
    --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=release-storage.trx' \
    --results-directory artifacts/e3-02 -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$reference" --expect "$reference" > artifacts/e3-02/replay.json
  cmp "$reference" artifacts/e3-02/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- The successful commands exited 0. Both builds had zero warnings and errors. The storage fixture passed 19 of 19 in each configuration. The full Release suite and E1 verifier each passed 157 of 157 with zero failures or skips. All eight automated E1 checks passed, including three fresh-process replays, isolated Core package consumption and SDL 3.4.20 diagnostics. The three interactive E1 desktop modes reported `manualOptInRequired`.
- Storage fixture version 1 used seed 41002, one caller per world and zero ticks. In Debug and Release at all three budgets, A06 destroyed index 0 at generation 1 and recreated that index at generation 2. Index 1 moved into the hole. The expired handle rejected component, identity and cold-data reads, writes, removal and destruction. The replacement and moved neighbor retained their complete hot fields, persistent and runtime references, cold bytes and persistent ID lookups. The boundary fixture held 4,096, 8,192 and 16,384 rows per empty-signature chunk, and 15, 31 and 63 rows per chunk with the 1 KiB component. Matching foreign handles, repeated destruction, terminal-generation retirement, impossible moves, cold limits and teardown passed.
- At each budget and in both configurations, the test-only map agreed after all 2,500 operations. Each run created 318 entities, destroyed 239, reused 238 slots, reached 80 live entities and ended with 79. There was no divergence.
- The display-free schema 1 Headless replay matched the reference bytes with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO held. The fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. Retained receipts include the focused TRX files under `artifacts/e3-02/`, `artifacts/e3-02/replay.json` and `artifacts/e1-verify/8f5499348f734315a56620fe2613dadb.json`. Their digests and baseline log digests are in `artifacts/e3-02/SHA256SUMS`, SHA-256 `9665940ec2130b79a0dc3f6205477354d02c7463e56eb07258446ea7ad46dd48`.
- This E3-02 run supplies macOS evidence. Native Windows x64 storage evidence, the cross-host trial and production selection remain open for their later E3 tasks. The E1 and E2 platform gaps recorded in E3-01 remain open. Next action is [E3-03 · Cache queries and defer structural changes](prompts/03-queries.md).

### E3-03 · 2026-12-31

- Started from clean revision `2cee00c7d7b3629bd1dce4c4f7c758080e1b1301`. The locked restore, Release build and all 19 E3-02 storage tests passed in the clean checkout. Tested the uncommitted E3-03 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added `src/Alpine.Ecs/World.Queries.cs`, `WorldQuery.cs`, `World.Structural.cs` and `StructuralCommandBuffer.cs`. Updated `World.cs`, `WorldWriter.cs`, `ComponentRegistry.cs`, `Archetype.cs` and `ChunkLayout.cs` in the same project. `World.Query` caches required, optional and excluded sets per world. Thread-affine read borrows can overlap, and write borrows are exclusive at world scope. Columns use checked by-value indexing in Debug and Release. `World.CreateCommandBuffer` and `World.Playback` use system and work keys, local sequence and per-command outcomes. `GetQueryStats` and `GetStructuralStats` expose refreshes and structural counters. Added `tests/Alpine.Tests/EcsQueryTests.cs` and the [query contract](queries.md). Project dependencies and package locks were unchanged.
- Ran the following commands from the Git root. The prerequisite run used the same locked restore and Release build with the `EcsStorageTests` filter only. The first sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The first Debug focused run exited 1 when the cross-thread fixture's task ran inline. The fixture now uses a dedicated thread. The successful tests and foundation verifier used localhost access. The locked restore used the offline package cache with remote NuGet audit disabled.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~EcsQueryTests|FullyQualifiedName~EcsStorageTests'
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-ecs
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false \
      --filter "$filter" --logger 'console;verbosity=detailed' --logger "trx;LogFileName=$receipt.trx" \
      --results-directory artifacts/e3-03 -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$reference" --expect "$reference" > artifacts/e3-03/replay.json
  cmp "$reference" artifacts/e3-03/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- Every command in the successful sequence exited 0. Both builds reported zero warnings and errors. The focused run passed 26 of 26 per configuration, including seven query cases and 19 E3-02 storage cases. A06 passed at all three budgets in both configurations. Slot 0 advanced from generation 1 to 2, the stale handle was rejected, and the replacement and moved neighbor retained their values and references. The full Release suite and the E1 verifier each passed 164 of 164 with zero failures or skips. All eight automated E1 checks passed, including three fresh-process replays, independent Core package consumption and SDL 3.4.20 diagnostics. The three interactive E1 modes reported `manualOptInRequired`.
- Query fixture version 1 used seed 41003, one `Settlement` barrier and zero simulation ticks per comparison. Each configuration compared 12 runs against the serial map across 16, 32 and 64 KiB budgets and four shuffled buffer arrival orders with worker limits 1 through 4. Each started with 96 rows and eight sparse matches, across eight, six and four live chunks respectively. Each ended with 96 rows and seven sparse matches. All 19 outcomes agreed in order, with 13 applied, one no-op and five rejections. Playback created two entities, destroyed two, added three components and removed two. Each run recorded three cache refreshes across two queries. There was no divergence in the sorted rows, diagnostics or structural counts. Other cases checked old and new topology across barriers, optional absence, movement to a new matching signature, release of its final chunk, reuse, value-only changes and insertion into known signatures, concurrent reads, exclusive writes, stale access, cancellation, cross-world tokens and disposal with pending commands.
- The display-free schema 1 Headless replay matched the reference bytes with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO held. The fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. Retained receipts include `artifacts/e3-03/prerequisite-storage.trx`, `artifacts/e3-03/debug-ecs.trx`, `artifacts/e3-03/release-ecs.trx`, `artifacts/e3-03/replay.json` and `artifacts/e1-verify/337f0a647b1546bc9ff9f07588d8fe0d.json`. Their digests and baseline log digests are in `artifacts/e3-03/SHA256SUMS`, SHA-256 `3a9ed41f482fb27e631fc6c4e767dac3bada9030c047071d48b38de4f65890e1`.
- This run supplies macOS evidence. Native Windows x64 evidence, the cross-host storage trial and the production storage decision remain open for later E3 tasks. The E1 and E2 platform gaps recorded above remain open. Next action is [E3-04 · Drive a world session from fixed ticks](prompts/04-ticks.md).

### E3-04 · 2026-12-31

- Started from a clean checkout at `1e689f2993339f7f028af5d16082702540663a22`. Verified E3-03 on the clean checkout with a locked restore, Release build and all 26 query and storage checks, including A06 at 16, 32 and 64 KiB. Tested the uncommitted E3-04 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added `src/Alpine.Runtime/WorldSession.cs` and `WorldSessionContracts.cs` for owner-thread world execution, bounded command and event ingress, committed receipts and portable session capture. Updated `FixedStepClock.cs`, `RuntimeHost.cs` and `RuntimeDiagnostics.cs` in the same project for frame rates and debt, acceleration throttling, a runaway stop diagnostic and per-step cancellation. Added `tests/Alpine.Tests/WorldSessionTests.cs`, updated `DependencyTests.cs` and documented the [session contract](ticks.md).
- Added the managed `Alpine.Runtime` → `Alpine.Ecs` reference in `Alpine.Runtime.csproj`. Reviewed the refreshed `packages.lock.json` files in `Alpine.Runtime`, `Alpine.Desktop`, `Alpine.Headless` and `Alpine.Tests` before the locked restore. The Headless lock also picked up the existing Core project version. NuGet package versions and hashes matched the prior locks.
- Ran the following commands from the Git root. The clean prerequisite used the locked restore and serial Release build before the query and storage filter. The initial sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The successful tests and the verifier used localhost access. An initial implementation build exited 1 on two test compile errors, which were corrected before both builds and the passing test runs. The offline locked restores used the existing package cache with remote NuGet audit disabled.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false \
    --filter 'FullyQualifiedName~EcsQueryTests|FullyQualifiedName~EcsStorageTests' \
    --logger 'trx;LogFileName=prerequisite-ecs.trx' --results-directory artifacts/e3-04 \
    -- RunConfiguration.TreatNoTestsAsError=true
  dotnet restore Alpine.slnx --force-evaluate --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  filter='FullyQualifiedName~WorldSessionTests|FullyQualifiedName~FixedStepClockTests|FullyQualifiedName~RuntimeHostTests|FullyQualifiedName~HeadlessReplayTests|FullyQualifiedName~DependencyTests'
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-ticks
    dotnet build Alpine.slnx --configuration "$configuration" --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false \
      --filter "$filter" --logger 'console;verbosity=detailed' --logger "trx;LogFileName=$receipt.trx" \
      --results-directory artifacts/e3-04 -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-04 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay "$reference" --expect "$reference" > artifacts/e3-04/replay.json
  cmp "$reference" artifacts/e3-04/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- Every command in the successful sequence exited 0. Both builds reported zero warnings and errors. The focused run passed 35 of 35 per configuration, including 15 E3-04 cases. The full Release suite and the E1 verifier each passed 179 of 179 with zero failures or skips. The E1 verifier passed its eight automated checks, including isolated Core package consumption, three fresh-process replays and SDL 3.4.20 diagnostics. Its three separately listed interactive checks reported `manualOptInRequired`.
- The version 1 session fixture used seed 41004, the default 32 KiB ECS layout, one owner, zero scheduled workers and a world resource for counters. The producer case used two submitting threads. At 1×, 3/2× and 4×, one injected wall second produced exactly 60, 90 and 240 committed ticks in both frame partitions. Direct stepping to the same ticks matched the commands, receipts, event order and counters. Each of the nine runs per configuration applied three commands totaling six units and committed two events. The departure at 1,000 ms was delivered in tick 2, and the 999 ms event was delivered in tick 1. There was no divergence.
- The motion case counted 120 synthetic steps in one domain second and 51 steps over 25 intervals of 17 ms. The overload case capped frames at four ticks, reduced 4× accrual to 1× with eight ticks of debt, drained 10 outstanding ticks and committed the queued command at tick 15. The runaway case halted at tick 0 with 84 ticks of debt and retained its command and event. Other checks covered queue saturation and retry, changed ID contents, invalid revisions and payloads, overlapping reasons, a declared sleep gap, cancellation during a tick and failed-tick receipt isolation. Captures reproduced a 3/4 tick fraction with two timestamp frequencies and retained sorted reason keys and command receipts.
- The display-free schema 1 replay matched reference bytes with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO held. The fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. Retained receipts include `artifacts/e3-04/prerequisite-ecs.trx`, `debug-ticks.trx`, `release-ticks.trx`, `release-all.trx` and `replay.json` in that directory, plus `artifacts/e1-verify/2763e9cd6db54a1694f19fda77a5344c.json`. Their digests and raw log digests are in `artifacts/e3-04/SHA256SUMS`, SHA-256 `c1e35d0f68b36968b807e4004f7406017d69933564207fb2b2e2cdbf1b26b6ca`.
- This run supplies macOS managed evidence, including simulated sleep. Physical Windows, native pair and clean offline desktop gaps from E1 and E2 remain open. E3-10 owns checkpoint encoding and reload. The next action is [E3-05 · Schedule six phases and publish immutable views](prompts/05-scheduler.md).

### E3-05 · 2026-12-31

- Started from clean revision `422feedb855f2f5993395c50e8a762645a4dcd84`. Verified E3-04 on that checkout with a locked restore, a Release build and all 35 focused session, clock, host, replay and dependency tests. Tested the uncommitted E3-05 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added `WorldScheduling.cs`, `WorldSchedulePlan.cs`, `WorldScheduler.cs`, `SystemWork.cs`, `SimulationRandom.cs` and `WorldViewRing.cs` in `src/Alpine.Runtime/`. Updated `WorldSession.cs`, `WorldSessionContracts.cs`, `RuntimeHost.cs` and `RuntimeDiagnostics.cs` in that project and `src/Alpine.Ecs/World.cs`. The new session APIs cover registration, the planned batches, completed phase traces, view leases, journal paging and captured random cursors. The scheduler uses the E3-03 query and structural barriers. The existing session owner applies ordered proposals and publishes completed state. Added `tests/Alpine.Tests/WorldSchedulerTests.cs` and the [scheduler contract](scheduler.md). Project dependencies and lock files had no changes.
- Ran the following commands at the Git root. The clean prerequisite used the locked restore and serial Release build before the prerequisite filter. The first sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The retry, focused and full tests and E1 verifier had localhost access. Locked restores used the existing package cache with remote NuGet audit disabled.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  prerequisite='FullyQualifiedName~WorldSessionTests|FullyQualifiedName~FixedStepClockTests|FullyQualifiedName~RuntimeHostTests|FullyQualifiedName~HeadlessReplayTests|FullyQualifiedName~DependencyTests'
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$prerequisite" \
    --logger 'trx;LogFileName=prerequisite-ticks.trx' --results-directory artifacts/e3-05 \
    -- RunConfiguration.TreatNoTestsAsError=true

  # Repeat the locked restore and Release build above after applying E3-05.
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~WorldSessionTests|FullyQualifiedName~EcsQueryTests'
  LC_ALL=en_US.UTF-8 dotnet test Alpine.slnx --configuration Debug --no-build -m:1 -nr:false --filter "$filter" \
    --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=debug-focused.trx' \
    --results-directory artifacts/e3-05 -- RunConfiguration.TreatNoTestsAsError=true
  LC_ALL=fr_FR.UTF-8 dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$filter" \
    --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=release-focused.trx' \
    --results-directory artifacts/e3-05 -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-05 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-05/replay.json
  cmp "$reference" artifacts/e3-05/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- The successful commands exited 0. Both builds reported zero warnings and errors. The focus runs each passed 33 of 33, including 11 scheduler, 15 session and seven query cases. The full Release suite and the E1 verifier each passed 190 of 190 with zero failures or skips. All eight automated E1 checks passed, including three fresh-process schema 1 replays, isolated Core package consumption and SDL 3.4.20 diagnostics. The three separately listed interactive E1 checks reported `manualOptInRequired`.
- Scheduler fixture version 1 used seed 41005 and 32 KiB chunks. Separate Debug and Release test processes, with US English and French locale settings respectively, matched the 12 expected stream draws and all four cursors at three draws per subject. Each run advanced three ticks with four created entities and 18 journal entries. The first of the six allocation requests won the sole seat. Limits of one, two and four workers ran one, two and three logical decision partitions respectively, with observed peaks of one, two and three concurrent jobs. Reversing registration and repartitioning the subjects produced the same event sequence and winner. There was no divergence.
- At tick 3 the trace was Ingress (1 batch, 4 jobs) → Availability (0, 0) → Decisions (1, 1–3) → Allocation (1, 2) → Settlement (0, 0) → Publication (1, 1). Each phase completed its named structural barrier. The independent job fixture observed two threads and a peak of two jobs. Its second callback completed its output before the first, and the owner committed events in plan order. A reader pinning samples 1 and 2 retained their original bytes while the session skipped two views, retained all six events and resumed publication at tick 6. Cancellation during work completed the current tick. The injected Decisions failure joined its sibling, discarded the pending structural command, reported system `b-fault` and kept tick 1 as the last published tick.
- The display-free Gate replay matched the reference byte for byte with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO held. The final state fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` for `artifacts/e3-05/replay.json` and `ef83f0534ea3840da7e48e4fe9f4e84ccff58610da457259613a5aa8d05e4093` for `artifacts/e1-verify/d2aa89a3c3d24b92ae4b799c01cf3778.json`. The retained log, test receipt and replay digests are in `artifacts/e3-05/SHA256SUMS`, SHA-256 `5d55736c606015b50eb0b763ded368609b372dd1c7607f44bc1ad2f55459765f`.
- Open checks are native Windows x64 and cross-host replay, the later full-day workload and portable checkpoint restart, and the E1 and E2 platform gaps recorded above. Next action is [E3-06 · Route requests on a revisioned synthetic graph](prompts/06-graph.md).

### E3-06 · 2026-12-31

- Started from clean revision `f68d8324cebbeb04a5c6572f52d33aaf70224008`. Verified E3-05 there with a locked restore, a Release build and all 33 scheduler, session and query tests. Tested the uncommitted E3-06 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added `src/Alpine.Runtime/RouteGraph.cs` and `RouteSearch.cs`. The new APIs publish validated immutable revisions, return bounded forward and reverse reachability and shortest paths, and recheck stamped proposals at admission. Search expands by accumulated cost and node ID, visits edges by edge ID, and retains the first equal-cost predecessor. Exact path sums use `UInt128` for nonnegative `long` edge costs. Added `tests/Alpine.Tests/RouteGraphTests.cs`, updated `Alpine.Tests.csproj` to copy the [version 1 fixture](examples/route-graph-v1.json), and documented the [contract, expected paths and timeline](graph.md). There were no dependency or package lock changes.
- Ran the following commands at the Git root. Locked restores used the existing package cache with remote NuGet audit disabled. The first sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The retry, focused and full tests and the verifier ran with localhost access.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  prerequisite='FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~WorldSessionTests|FullyQualifiedName~EcsQueryTests'
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$prerequisite" \
    --logger 'trx;LogFileName=prerequisite-e3-05.trx' --results-directory artifacts/e3-06 \
    -- RunConfiguration.TreatNoTestsAsError=true

  # Repeat the locked restore and Release build above with the E3-06 changes.
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter="FullyQualifiedName~RouteGraphTests|$prerequisite"
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$filter" \
    --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=release-focused.trx' \
    --results-directory artifacts/e3-06 -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Debug --no-build -m:1 -nr:false --filter "$filter" \
    --logger 'console;verbosity=detailed' --logger 'trx;LogFileName=debug-focused.trx' \
    --results-directory artifacts/e3-06 -- RunConfiguration.TreatNoTestsAsError=true
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-06 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-06/replay.json
  cmp "$reference" artifacts/e3-06/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  shasum -a 256 -c artifacts/e3-06/SHA256SUMS
  ```

- The successful commands exited 0. Both builds reported zero warnings and errors. The focus runs each passed 42 of 42, including all nine graph cases. The full Release suite and the E1 verifier each passed 199 of 199 with zero failures or skips. All eight automated E1 checks passed. The three interactive E1 checks reported `manualOptInRequired`.
- The version 1 graph fixture has six nodes, seven edges, seed 41006, and three one-second ticks. Each session used 32 KiB chunks and two callers. The open and reopened path was `[101, 103, 105]` at cost 5 with five expansions. Filtering edge 101 selected `[102, 104, 105]` at the same cost and expansion count. Closing 105 produced unreachable after four expansions. A budget of four on the open graph produced deferred with four expansions and no path. Normal, reversed and eight seeded shuffled insertion orders matched all seven expected cases. An independent Python enumeration of simple routes confirmed the route costs and absence of routes for the unreachable cases. The fixture digest is `e1dfdf1adfa8a941e6c66a042515ab09e542ca04bf639fd196dc92fc61aaef46`.
- Ticks 1, 2 and 3 published revisions 1, 2 and 3. At the tick 2 departure, the retained revision 1 proposal required retry and both fresh requests waited. At ticks 1 and 3 both fresh paths were admitted. A worker held a revision 1 search open while revision 2 published and still returned the exact revision 1 path. Duplicate IDs, missing endpoints and negative costs preserved the last good revision. Zero-cost loops, parallel edges, a path costing twice `long.MaxValue`, cancellation during an expansion, a superseded request and a reused entity slot all matched their expected outcomes.
- The one- and two-worker runs observed peaks of one and two jobs. The parallel Decisions jobs staged their outputs in reverse order, and the owner committed request 1 before request 2 in both runs. The phase trace (batches/jobs) was Ingress (0/0) → Availability (1/1) → Decisions (1/2) → Allocation (1/1) → Settlement (0/0) → Publication (0/0). Each journal had four scheduled events and six admission outcomes in matching order. There was no divergence.
- The display-free schema 1 Gate replay matched the reference bytes, with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO held. The final state fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` for `artifacts/e3-06/replay.json` and `6c971809166f570cd7f8cba718fc286355839f1d2e4c573b187e1572fb31d50c` for `artifacts/e1-verify/4017059c7ebf4ca68de249ccf03d56a4.json`. The retained log, test receipt and replay digests are in `artifacts/e3-06/SHA256SUMS`, SHA-256 `61d8361da8532f8e9eb119852f36ad5d3ea644657c4f0bb5a3b00dbad55f38f4`.
- Native Windows x64, cross-host comparison, the E1 and E2 desktop gaps above, the full-day A07 workload and portable checkpoint restart remain open. Next action is [E3-07 · Allocate the last seat and replay a full day](prompts/07-day.md), using the version 1 routing fixture.

### E3-07 · 2026-12-31

- Started from clean revision `c96fe23b94d392bb4f372ae8b910a99161f81be6`. Verified E3-06 in that checkout with a locked restore, a Release build and all 42 graph, scheduler, session and query checks. Tested the uncommitted E3-07 changes on macOS 27.3.1 (26C91), arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added `src/Alpine.Headless/Day/DayScenario.cs`, `DayFixture.cs`, `DayReplay.cs` and `DayReplayCli.cs`. Updated `src/Alpine.Headless/Program.cs` and the help in `ReplayCli.cs` for `--day conformance|fast|full` and schema 1 day reports. Added `tests/Alpine.Tests/HeadlessDayTests.cs` and reused the fresh-process launcher from `HeadlessReplayTests.cs`. Added the [fixture, compact expected cases and reproduction commands](day.md). Reused the public session, route, ECS and scheduler APIs. Package locks and project dependencies were unchanged.
- Ran the following commands at the Git root. The configured-source baseline restore was interrupted and returned 1. The successful locked restores used the existing package cache with remote NuGet audit disabled. The sandboxed prerequisite test returned 1 because VSTest could not bind localhost. The retry, focused and full tests and the verifier ran with localhost access.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  prerequisite='FullyQualifiedName~RouteGraphTests|FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~WorldSessionTests|FullyQualifiedName~EcsQueryTests'
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$prerequisite" \
    --logger 'trx;LogFileName=prerequisite-e3-06.trx' --results-directory artifacts/e3-07 \
    -- RunConfiguration.TreatNoTestsAsError=true

  # Repeat the locked restore and Release build above after applying E3-07.
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~HeadlessDayTests|FullyQualifiedName~HeadlessReplayTests|FullyQualifiedName~RouteGraphTests|FullyQualifiedName~DependencyTests'
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-focused
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false --filter "$filter" \
      --logger "trx;LogFileName=$receipt.trx" --results-directory artifacts/e3-07 \
      -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-07 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-07/gate.json
  cmp "$reference" artifacts/e3-07/gate.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  shasum -a 256 -c artifacts/e3-07/SHA256SUMS
  ```

- The successful commands exited 0. Both builds reported zero warnings and errors. The focus runs each passed 18 of 18, including three day, four Gate, nine graph and two dependency tests. The full Release suite and the E1 verifier each passed 202 of 202, with zero failures or skips. All eight automated foundation checks passed. The three interactive E1 checks reported `manualOptInRequired`. Gate replay matched the existing reference bytes and retained fingerprint `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.
- Ran the nine display-free commands in the [run guide](day.md#reproduce) in fresh Headless processes. Each successful comparison exited 0. Fixture version 1 used world seed 41007 and 32 KiB chunks throughout. Conformance used 20 one-second ticks. The serial and reversed cases observed one and two concurrent decision jobs, with reversed staging `[1, 0]` at tick 10. The case applied six unique envelopes, detected one duplicate and committed one departure event with ID 9001. At ticks 11 and 20 the public view and journal checks showed agents 10, 20 and 30 in seats 1, 2 and 3, with agent 40 waiting.
- The seeded cases used arrival seed 7007 and five-minute ticks. The 12-tick fast run matched with one and three workers. Dispatch 100011 seated party 10 in seats 1–2 and party 20 in seat 3. Tick 4 closed station 1 before dispatch and rerouted party 30 onto station 2 dispatch 100042. Fast totals were 30 parties, 68 people, 11 parties and 18 people boarded, 10 departures, two blocked departures, three rerouted parties, 15 committed events and 186 units transferred.
- The 288-tick day applied 936 commands. Across all runs, 289 of 582 parties and 653 of 1,431 people boarded. 293 parties and 778 people waited. There were 252 departures, 36 blocked departures, 28 rerouted parties, 72 availability changes, 289 balanced postings and 360 committed events. Equal debits and credits transferred 6,813 units. Party wallets retained 30,842 of the 37,655 issued units. Ordered seats and parties, dispatch IDs, events, resource digests and complete state at ticks 0, 1, 4, 7, 10, 12, 72, 144, 216 and 288 all agreed.

  | Full-day run | Observed threads / peak jobs | Tick 1 staging | Frames | Decision jobs | Elapsed ms |
  |---|---:|---|---:|---:|---:|
  | Serial step | 1 / 1 | 0 | 0 | 288 | 295.4 |
  | Parallel step | 3 / 3 | 2, 0, 1 | 0 | 864 | 264.0 |
  | Reversed parallel step | 3 / 3 | 2, 1, 0 | 0 | 864 | 270.4 |
  | Reversed parallel irregular | 3 / 3 | 2, 1, 0 | 89 | 864 | 270.8 |
  | Serial irregular | 1 / 1 | 0 | 89 | 288 | 255.3 |

- The deliberate expected-winner change kept every total identical and exited 4 with empty standard output. The first divergence was tick 1, resource `station/1`, dispatch 100011, journal sequence 1, seat 3. The expected party was 30 and the actual party was 20. The successful comparisons had no divergence.
- Retained reports, timings, the failure receipt and test logs are under `artifacts/e3-07/`. The digest manifest `artifacts/e3-07/SHA256SUMS` verified successfully and has SHA-256 `180ce6ca11d27b6ca41570768f59ea8604ea4db5cb660a2b2c7dc301862180f3`. It includes the serial full-day report, SHA-256 `a6c04be79eddeecb657edd174865599ba576f8e288ba47ae9eaf2c6e24f2da81`, and the verifier receipt `artifacts/e1-verify/8dd236d5bf2a464f8e1ed187ccb741be.json`, SHA-256 `36c6d3f08bace40722c00e32af52435bbb199c9aaef5e79ad2b8e074c2c36351`.
- Open checks are E3-10 reload into a different chunk layout, the editor-launched conformance leg, native Windows x64, cross-host comparison and the E1 and E2 desktop gaps above. Next action is [E3-08 · Round-trip scene IDs and component fields](prompts/08-scenes.md).

### E3-08 · 2026-12-31

- Started from clean revision `f86e65555b7fe23b4dfae34d81421d75d55846f8` and tested the local E3-08 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16.
- Added the standalone CPU-only `Alpine.Scenes` project, its package lock, and `SceneDocument.cs`, `SceneComponentSchema.cs`, `SceneCatalog.cs`, `SceneFormat.cs`, `SceneJson.cs` and `ScenePayload.cs`. The library defines source IDs, versioned schemas, a read-only opaque field payload, a source catalog, a validated cook plan, and copy, migration and save operations. Reviewed the E3-01 schema registrations and the E2 chair's 128-bit asset sidecar ID.
- Added `SceneDocumentTests.cs`, the four [scene fixtures](examples/scenes/) and the [schema, limits and reproduction guide](scenes.md). Updated `Alpine.slnx`, the test project, its lock and `DependencyTests.cs`. The sole added project edge is `Alpine.Tests` → `Alpine.Scenes`. The lock refresh added that project and preserved the package versions and hashes. The Headless dependency graph is unchanged.
- Verified E3-07 in the checkout. All three `HeadlessDayTests` passed. The five display-free full-day processes matched over 288 ticks using fixture version 1, world seed 41007, party seed 7007 and 32 KiB chunks. Actual peak worker counts were one and three. The runs matched 582 parties, 653 boarded people, 252 dispatches, 36 blocked dispatches, 360 committed events and 6,813 units each of debits and credits. Elapsed simulation time ranged from 244.7323 to 261.534 ms. The altered-winner control exited 4 at tick 1, station 1, event 100011, expected party 30 and actual party 20 at seat 3. No successful run diverged. The comparison and control commands are in the [A07 guide](day.md#reproduce).
- Ran the following commands at the Git root. The first sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The successful prerequisite, focused and full tests and verifier had localhost access. The locked restores used the offline package cache with remote NuGet audit disabled.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false \
    --filter FullyQualifiedName~HeadlessDayTests --logger 'trx;LogFileName=prerequisite-e3-07.trx' \
    --results-directory artifacts/e3-08 -- RunConfiguration.TreatNoTestsAsError=true

  dotnet restore tests/Alpine.Tests/Alpine.Tests.csproj --force-evaluate --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  # Repeat the locked solution restore and serial Release build above for E3-08.
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~SceneDocumentTests|FullyQualifiedName~EcsContractTests|FullyQualifiedName~DependencyTests'
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-focused
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false --filter "$filter" \
      --logger 'console;verbosity=detailed' --logger "trx;LogFileName=$receipt.trx" \
      --results-directory artifacts/e3-08 -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-08 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-08/replay.json
  cmp "$reference" artifacts/e3-08/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- Both builds reported zero warnings and errors. The focused run passed 36 of 36 in each configuration, including 21 scene cases, 13 E3-01 cases and two dependency cases. The full Release suite passed 223 of 223 with zero failures or skips. The schema 1 gallery source normalized to identical 2,488-byte output under `en-US` and `fr-FR` after reload and reorder. SHA-256 was `ba0b0d7eaf250b51dd71b6f47af7315aa82b40f60ae8284d82dc430e5f93a9c3`.
- After rename, reorder and relocation the scene still resolved the chosen 90-degree hinge slot among two hinge slots and two same-named children. Copy allocated fresh asset, object and slot IDs, remapped the parent and local links, and preserved the external stop's address. The 90-degree hinge migrated to π/2 radians and two renamed CLR bindings produced the same field bytes. The 450-degree control failed at v2 field 3 and preserved the original. Optional opaque payload bytes survived an unrelated edit, and a required unknown type and required link to an omitted slot blocked cooking. Duplicate assets and missing required references left the last saved file byte-identical.
- The display-free Gate replay matched the reference bytes with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Its fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.
- The successful verification commands exited 0. The E1 verifier passed all eight automated checks, including 223 tests, isolated package consumption, three fresh-process replays and SDL 3.4.20 diagnostics. Its three interactive desktop checks reported `manualOptInRequired`. Retained receipts include `artifacts/e3-08/release-all.trx`, `artifacts/e3-08/replay.json` and `artifacts/e1-verify/e38eed5917e04e948aede781b4882c93.json`. Their digests and the focused logs and A07 report digests are in `artifacts/e3-08/SHA256SUMS`, SHA-256 `3b183d44501a5d85bd577f91a387767d038814047703e1e079979440232c6732`.
- This run supplies macOS arm64 evidence. Native Windows scene and file-replacement checks and the existing E1 and E2 platform gaps remain open. Next action is [E3-09 · Activate a scene and preserve its hierarchy](prompts/09-activation.md). Use the source catalog for staged validation before allocating live handles.

### E3-09 · 2026-12-31

- Started from clean revision `7a46529191e099b7759921648bfae669b3656c6d` on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16. Verified E3-08 before editing with a locked restore, a clean Release build and all 36 scene document, ECS contract and dependency tests.
- Added `src/Alpine.Core/WorldPose.cs`, which uses the E2-06 `WorldTransforms` helper to compose the linear basis and preserves double world translations. In `src/Alpine.Scenes/`, added `SceneActivationPlan.cs` and updated `SceneCatalog.cs`, `SceneComponentSchema.cs`, `SceneDocument.cs`, `SceneFormat.cs`, `SceneJson.cs` and `ScenePayload.cs` for one-level instances, typed CPU asset fields and qualified links. Schema 1 sources without instances still normalize to their E3-08 bytes.
- Added `SceneStage.cs`, `SceneHierarchy.cs`, `SceneRuntime.cs`, `SceneView.cs` and `LiveScene.cs` in `src/Alpine.Runtime/`. Updated `WorldSession.cs` and `WorldViewRing.cs` to share pin management with activated scenes. The public scene runtime stages worker-loaded sources, exposes immutable views and revision-scoped jobs, and supports distinct preserve-local and preserve-world operations. It uses E3-03 structural playback for scene allocation and retirement.
- Added the single project edge `Alpine.Runtime` → `Alpine.Scenes` in `Alpine.Runtime.csproj` and refreshed Runtime, Desktop, Headless and test package locks. NuGet versions and hashes matched the prior locks. Updated `DependencyTests.cs` to check the expanded managed Headless graph. Added `SceneActivationTests.cs`, the three `activation-*.json` scene fixtures, the [activation contract](activation.md) and a cross-reference in [the source format guide](scenes.md).
- Ran the following commands at the Git root. The first sandboxed prerequisite test exited 1 because VSTest could not bind localhost. The successful tests and foundation verifier used localhost access. Locked restores used the offline package cache with remote NuGet audit disabled.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false \
    --filter 'FullyQualifiedName~SceneDocumentTests|FullyQualifiedName~EcsContractTests|FullyQualifiedName~DependencyTests' \
    --logger 'trx;LogFileName=prerequisite-e3-08.trx' --results-directory artifacts/e3-09 \
    -- RunConfiguration.TreatNoTestsAsError=true

  dotnet restore Alpine.slnx --force-evaluate --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  # Repeat the locked restore and Release build above after applying E3-09.
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~SceneActivationTests|FullyQualifiedName~SceneDocumentTests|FullyQualifiedName~EcsQueryTests|FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~CubeProjectionTests|FullyQualifiedName~DependencyTests'
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-focused
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false --filter "$filter" \
      --logger 'console;verbosity=detailed' --logger "trx;LogFileName=$receipt.trx" \
      --results-directory artifacts/e3-09 -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-09 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-09/replay.json
  cmp "$reference" artifacts/e3-09/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- The successful commands exited 0. Both builds reported zero warnings and errors. The focused run passed 60 of 60 in each configuration, including 11 activation tests. The full Release suite and the E1 verifier each passed 234 of 234, with zero failures or skips. All eight automated E1 checks passed, including isolated Core package consumption, the managed Headless dependency boundary, three fresh-process replays and SDL 3.4.20 diagnostics. The three interactive E1 desktop checks reported `manualOptInRequired`.
- At 16, 32 and 64 KiB, the version 1 scene produced 12 entities with six exact resolved links and two distinct CPU reservations per revision. Reversing document rows retained the normalized bytes and persistent targets. ECS child rows preceded parent rows in the fixture, and view order was parent-first. The selective edit recomputed four transforms and kept the clean static branch cached. The three reference points matched within 1 mm before and after the reparent operations. Cycles, a singular parent, shear, ambiguous instancing and a missing required socket failed without publishing partial changes.
- The lifecycle fixture stopped an interrupted load after acquiring a CPU reservation, released the staged owners, and kept the previous scene. Missing-asset and canceled-publication controls also retained the current view. An in-flight callback observed cancellation and joined. A held lease kept its CPU data through retirement, and a delayed callback carrying the previous revision was rejected. Across 25 presentation revisions at 32 KiB and one simulation owner, all 50 CPU leases were released. Each retirement reported zero entities, chunks, links, assets, jobs and leases. The independent simulation used seed 41009 and retained its entity while reaching tick 26. The pose and reference comparisons showed no divergence.
- The display-free schema 1 Gate replay matched the reference bytes with seed 41, 12 ticks, two committed events, one duplicate, five initial tokens, four admitted and one waiting. Conservation and FIFO held. The fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. Retained receipts include `artifacts/e3-09/prerequisite-e3-08.trx`, `artifacts/e3-09/release-all.trx`, `artifacts/e3-09/replay.json` and `artifacts/e1-verify/1d4d706d40c24ad0a4746e24e2c7271d.json`. Their digests and the baseline log digests are in `artifacts/e3-09/SHA256SUMS`, SHA-256 `86ff81b0fed73364c0fc1be4827b0a076ccf6e5371642fee08c85d000b259486`.
- Scene-based CPU, picking and native GPU pose comparison and Windows x64 verification remain open. The existing E1 and E2 native gaps, editor commands and E4 acceptance remain open. Next action is [E3-10 · Reload a checkpoint into a different chunk layout](prompts/10-checkpoint.md) using the public session and scene fixture.

### E3-10 · 2026-12-31

- Started from clean revision `46b5f01d1779277ab31e0b9a94dc89cef495381a`. Tested the local E3-10 changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405 and .NET 10.0.16. Verified E3-09 before editing with a locked restore, a Release build and all 60 scene activation, scene document, query, scheduler, projection and dependency tests.
- Added the binary envelope, typed component codecs, domain binding and public checkpoint methods in `src/Alpine.Runtime/Checkpoint/`. Updated `WorldSession.cs`, `RuntimeHost.cs`, `RuntimeDiagnostics.cs`, `FixedStepClock.cs` and `RouteGraph.cs` for staged startup, exact restored clock fractions, separate diagnostics and graph cache reconstruction. Added `src/Alpine.Ecs/World.Checkpoint.cs` and updated `World.cs` for stable ID allocation, cursor capture and entity visitation. Extracted the existing PNG CRC into `src/Alpine.Core/Crc32.cs` for reuse by the checkpoint and `src/Alpine.Desktop/TrianglePixels.cs`.
- Added `src/Alpine.Headless/Day/DayCheckpoint.cs` and updated `DayFixture.cs` with a binary domain binding and a scheduled ledger inspection. Updated the ECS, Runtime and Headless project files for internal access. Added `DayCheckpointTests.cs`, `SceneCheckpointTests.cs` and `WorldCheckpointTests.cs`, reused the activated scene in `SceneActivationTests.cs` and copied the [portable fixture](examples/checkpoints/a08-conformance-v1.alpine) through the test project. Marked checkpoint fixtures as binary in `.gitattributes` and added the [A08 run guide](checkpoint.md). Project dependency edges and NuGet locks were unchanged.
- Ran the following commands at the Git root. The first sandboxed prerequisite test exited 1 when VSTest could not bind localhost. The successful test runs and foundation verifier used localhost access. The locked restores used the offline package cache with remote NuGet audit disabled. The fixture generation and platform-neutral A08 commands are in the [run guide](checkpoint.md#reproduce).

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  prerequisite='FullyQualifiedName~SceneActivationTests|FullyQualifiedName~SceneDocumentTests|FullyQualifiedName~EcsQueryTests|FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~CubeProjectionTests|FullyQualifiedName~DependencyTests'
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$prerequisite" \
    --logger 'trx;LogFileName=prerequisite-e3-09.trx' --results-directory artifacts/e3-10 \
    -- RunConfiguration.TreatNoTestsAsError=true

  # Repeat the locked restore and Release build above for E3-10.
  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  filter='FullyQualifiedName~DayCheckpointTests|FullyQualifiedName~SceneCheckpointTests|FullyQualifiedName~WorldCheckpointTests'
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-focused
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false --filter "$filter" \
      --logger 'console;verbosity=detailed' --logger "trx;LogFileName=$receipt.trx" \
      --results-directory artifacts/e3-10 -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-10 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-10/replay.json
  cmp "$reference" artifacts/e3-10/replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- The successful commands exited 0. Both builds reported zero warnings and errors. The focused run passed 16 of 16 in each configuration and the full Release suite passed 250 of 250 with zero failures or skips. The E1 verifier passed all eight automated checks, including independent Core package consumption and three fresh-process replays. The three interactive E1 checks reported `manualOptInRequired`. Gate replay matched the existing schema 1 reference bytes with seed 41, 12 ticks, two committed events and one duplicate. The fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. The replay SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.
- Conformance saved at tick 11 with world seed 41007, after the duplicate submission for tick 10. Serial 16 → 64 KiB and reversed two-worker 64 → 16 KiB both ended at tick 20 with agents 10, 20 and 30 in seats 1, 2 and 3, agent 40 waiting and one committed event with departure ID 9001 and sequence 1. The repeated command after load returned Duplicate. The held tick-11 view stayed readable after swap. The 2,734-byte portable fixture reopened without prior ingress. Its SHA-256 is `29d96fcdd51cf90694a518932158bbd830660c3a3cbe961d53a264b5a9685bca`.
- The full day used seed 41007 and arrival seed 7007. At tick 144 there were 180 committed entries, 468 pending commands and one pending ledger inspection. The 16 → 64 KiB restore reversed allocation and used three decision workers, with staging order 2, 1, 0 at tick 145. Inspection 81001 committed at tick 145. All 181 remaining entries, all remaining per-tick digests and the exact tick-288 state matched the uninterrupted run. The domain journal and final state also matched the original E3-07 day. Final totals were 582 parties, 653 boarded people and 6,813 credits. There was no divergence.
- The E3-09 scene test used seed 41010, 12 activated nodes, six exact slot links, 900 filler rows and an empty entity. At both chunk budgets all tested fields, links, empty values and derived poses agreed by ID. The 16 KiB archetype held 178 rows and occupied six chunks. At 64 KiB it held 712 rows and occupied two chunks. The first filler moved from (chunk, row) (0, 12) to (1, 199) on 16 → 64 KiB and from (0, 12) to (5, 21) on 64 → 16 KiB. All 900 filler rows changed placement in each direction.
- The two named pauses preserved 3/7 of a tick and a motion remainder of 331/1,000. Resuming on a different monotonic frequency produced one tick with 1/35 remaining. The next persistent ID, next legacy random value and next scheduler draw all agreed. The v1 hinge migrated to π/2 radians. Truncation, CRC corruption, duplicate IDs, bad links, bad directory offsets and newer required versions preserved the active session and input bytes. A temporary save with invalid domain state preserved the previous published bytes.
- Retained receipts include `artifacts/e3-10/prerequisite-e3-09.trx`, `artifacts/e3-10/debug-focused.trx`, `artifacts/e3-10/release-focused.trx`, `artifacts/e3-10/release-all.trx` and `artifacts/e1-verify/bdd36ca3f9e742f59414bcf83b0468e0.json`. The verified digest manifest `artifacts/e3-10/SHA256SUMS` has SHA-256 `1f8eec1ce534cab1ae5ef807b1f03d506738becbba76741b2a35de0160362978`.
- Open checks are native Windows x64 file replacement and checkpoint parity, both production-store A08 runs in E3-16, the editor-launched conformance leg, scene GPU comparison and the E1 and E2 native gaps. Full interrupted-save and backup recovery are deferred to E7. Next action is [E3-11 · Move carriers across the E2 hillside](prompts/11-carriers.md).

### E3-11 · 2026-12-31

- Started from clean revision `a913bb9ee0569ee82e05fa1f8b8a525a68ac9a66`. Verified E3-10 and the managed E2 prerequisites before editing. The clean locked restore and Release build passed, followed by 42 checkpoint, hillside, chair, cube and material tests with zero failures or skips. Reviewed the E1 and E2 handoffs and the ECS, scene and render contracts. Tested the uncommitted changes on macOS 27.3.1 (26C91), native arm64 OS and process, SDK 10.0.405, .NET 10.0.16 and Python 3.13.7.
- Added the fixture, independent reference, presentation extraction and replay under `samples/Carriers/`. Linked those sources into `src/Alpine.Headless/Alpine.Headless.csproj` and `src/Alpine.Desktop/Alpine.Desktop.csproj`. Added `src/Alpine.Headless/CarriersCli.cs`, `src/Alpine.Desktop/CarrierHillside.cs`, `src/Alpine.Desktop/CarrierImageEvidence.cs`, `tests/Alpine.Tests/CarrierSampleTests.cs`, `tools/Alpine.Carriers/run.py` and [the run guide](carriers.md). Updated both `Program.cs` entry points, `src/Alpine.Desktop/DesktopWindowHost.cs` and `MaterialSession.cs` for pre-render simulation and close hooks, and `src/Alpine.Runtime/WorldSession.cs` for the outstanding view lease count. The samples share managed source. Project dependency edges and NuGet locks were unchanged.
- Ran the following commands at the Git root. Locked restore used the offline package cache with remote NuGet audit disabled. VSTest and the foundation verifier used localhost access. The clean prerequisite pass used the same locked restore and Release build followed by the prerequisite filter.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  prerequisite='FullyQualifiedName~CheckpointTests|FullyQualifiedName~HillsideTests|FullyQualifiedName~ChairTests|FullyQualifiedName~CubeProjectionTests|FullyQualifiedName~DesktopCubeProbeTests|FullyQualifiedName~MaterialTests'
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false --filter "$prerequisite" \
    --logger 'trx;LogFileName=prerequisite.trx' --results-directory artifacts/e3-11 \
    -- RunConfiguration.TreatNoTestsAsError=true

  dotnet build Alpine.slnx --configuration Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  for configuration in Debug Release; do
    receipt=$(printf '%s' "$configuration" | tr '[:upper:]' '[:lower:]')-carriers
    dotnet test Alpine.slnx --configuration "$configuration" --no-build -m:1 -nr:false \
      --filter 'FullyQualifiedName~CarrierSampleTests' --logger "trx;LogFileName=$receipt.trx" \
      --results-directory artifacts/e3-11 -- RunConfiguration.TreatNoTestsAsError=true
  done
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=release-all.trx' \
    --results-directory artifacts/e3-11 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-11/gate-replay.json
  cmp "$reference" artifacts/e3-11/gate-replay.json

  python3 tools/Alpine.RigidCook/verify.py
  python3 tools/Alpine.Carriers/run.py
  python3 tools/Alpine.A03/run.py
  python3 tools/Alpine.Hillside/run.py
  python3 tools/Alpine.Hillside/run.py --stress
  dotnet src/Alpine.Desktop/bin/Release/net10.0/Alpine.Desktop.dll --carriers
  # The preview smoke sent SIGINT after three seconds.
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- The successful commands exited 0. Both builds reported zero warnings and errors. The two focused tests passed in Debug and Release. The full Release suite passed 252 of 252 with zero failures or skips. Gate replay matched the existing schema 1 reference bytes, SHA-256 `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`. All eight automated E1 checks passed. Its three interactive desktop checks reported `manualOptInRequired`. All six rigid cook cases passed. The original A03 cube, sphere, six chair captures and wrong-anchor control agreed with their expectations. The two original small hillside runs matched all eight markers, and the 10,000-transform stress check again used 80 indexed draws.
- The [carrier comparison](../../artifacts/e3-11/verification/osx-arm64/353a7361a466400aae51e17e8e6f132b/comparison.json) used fixture v1, seed 41011 and four ticks per second. Uninterrupted Headless used 29 one-tick advances with 250 ms partitions. Reloaded Headless and Desktop used 27 advances with 125, 625, 375 and 750 ms partitions, capped at marker boundaries, with up to three ticks per advance. They changed from a 16 KiB, one-worker session with slots `[0, 1, 2]` to a 64 KiB, two-worker session with slots `[2, 1, 0]`. All 13 markers agreed on ticks, assignments, dispatches, command outcomes and ledger totals. There was no divergence. The tick-11 save reopened with rider 101 still aboard and dispatched rider 102 at tick 13. At tick 29 there were four departures, four boardings, one alighting, three occupied grips, zero waiting riders, 56 rider credits and 28 station credits.
- Desktop used SDL's actual `metal` driver on Apple M3, E2 hillside seed `0xA17E10`, shader cook key `270d8759ade970c0e2fbd07a4045a1087330333512c1508e11cf7af9afd6f277` and E2-08 rigid chair v1 SHA-256 `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c`. Captured every [named tick](carriers.md#fixed-captures) at 960 × 544. Body and carrier origin errors were 0 m, and maximum Grip translation error was `6.7434956e-7` m against `1e-5` m. The 21 Grip image witnesses reached a maximum 0.6013 px against 0.85 px. The 39 chair fabric swatches differed by at most one code against a four-code tolerance. Each capture used four indexed draws, three instanced draws, three pipeline binds, 3,302–3,306 triangles and 128–192 streamed bytes. The midpoint, stop-start and stop-hold PNGs had identical bytes, and resuming changed the image. An initial native diagnostic exited 1 because the emissive glyph retained a green specular contribution. Setting the glyph material's metallic factor to one with black base color corrected the readback. The final collector exited 0.
- The 750 ms pause held tick 6. The forced window-thread stall measured 122.0374 ms. A reader held tick 17, and three publications were skipped while departure 3 still committed at tick 21. Tick 22 resumed publication. The 800 × 450 resize completed at a 1,600 × 900 drawable before the high-camera capture, with four resize-related events. The view lease count fell from one at session teardown to zero after release, and the reload also retired its held view. One fenced readback and 20 texture references were outstanding at shutdown. All 398 tracked graphics acquisitions retired, with zero outstanding. The separate preview smoke presented 162 frames and closed with zero graphics owners.
- The comparison receipt includes per-marker image and checkpoint digests, and the native folder holds `summary.json`, `mid-ride.alpine` and the 13 PNGs. The [verified digest manifest](../../artifacts/e3-11/SHA256SUMS) covers the test receipts, gate replay, preview, comparison, captures, checkpoints and fresh E1/E2 summaries. Its SHA-256 is `5360479cf0ea6b6e4011b28303c825a1763c1e946bf5581554c16bdbf31c0e55`.
- Open checks are E3-16's production-store macOS run, native Windows x64 Direct3D 12 carrier comparison and the independent E1/E2 platform gaps already in their handoffs. Next action is [E3-12 · Compare the owned store with Arch](prompts/12-trial.md).
### E3-12 · 2026-12-31

- Started from clean revision `74358aaebf88bf58d35dedf65f9b5a6802bbe40b`. Tested the uncommitted changes on macOS 27.3.1 (26C91), Apple M3 with 16 GiB, native arm64 and SDK 10.0.405 with .NET 10.0.16. The clean prerequisite pass exercised 133 focused tests covering E3-01 through E3-10 and the E3-11 managed carrier fixture. All 36 entries in the E3-11 artifact digest manifest matched. The earlier Metal comparison covered 13 markers with zero outstanding owners. Native Direct3D 12 carrier evidence remains open for E3-16-Win.
- Added the isolated `tools/Alpine.EcsTrial/` project with `ArchStorage.cs`, `TrialData.cs`, `StorageWorkloads.cs`, `DayWorkload.cs`, `Program.cs`, `run.py`, trial-local central package versions and the two locked dependency graphs. Added `docs/e3/TRIAL.md` and `docs/e3/examples/trial/v1.json`. The latter pins the E3-07 canonical outcomes, the E3-10 checkpoint digest, and independent expected counts and canonical digests for a four-row micro fixture.
- Added `ITrialStorage.cs` and wired the friend-only storage seam through `World.cs`, `World.Queries.cs`, `WorldQuery.cs` and `World.Checkpoint.cs` in ECS. The trial reuses the E3-07 scheduler through internal hooks in `Alpine.Headless/Day/DayReplay.cs` and the E3-10 restore factory in `Alpine.Runtime/Checkpoint/CheckpointEntities.cs` and `WorldSession.Checkpoint.cs`. The three project files grant internal access to the trial. All seven production Release dependency manifests remained free of Arch packages. Arch 2.1.0 restored as a real net8.0 package on net10.0. Its license and resolved transitive licenses are recorded in the trial guide.
- Ran the following commands from the Git root. The prerequisite build used the same locked restore and serial Release build before edits. VSTest and the E1 verifier had localhost access. The restore that resolved Arch used NuGet. The locked rechecks used local caches and disabled the remote audit.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  focus='FullyQualifiedName~Ecs|FullyQualifiedName~WorldSessionTests|FullyQualifiedName~FixedStepClockTests|FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~RouteGraphTests|FullyQualifiedName~HeadlessDayTests|FullyQualifiedName~SceneDocumentTests|FullyQualifiedName~SceneActivationTests|FullyQualifiedName~CheckpointTests|FullyQualifiedName~DependencyTests|FullyQualifiedName~CarrierSampleTests'
  dotnet test Alpine.slnx -c Release --no-build -m:1 -nr:false --filter "$focus" \
    --logger 'trx;LogFileName=prereq.trx' --results-directory artifacts/e3-12 \
    -- RunConfiguration.TreatNoTestsAsError=true
  shasum -c artifacts/e3-11/SHA256SUMS

  trial=tools/Alpine.EcsTrial
  cache="$PWD/artifacts/e3-12/packages"
  NUGET_PACKAGES="$cache" dotnet restore "$trial" --force-evaluate -m:1 -nr:false
  NUGET_PACKAGES="$cache" dotnet restore "$trial" --locked-mode --source "$cache" -p:NuGetAudit=false -m:1 -nr:false
  NUGET_PACKAGES="$cache" dotnet build "$trial" -c Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  python3 "$trial/run.py" --matrix smoke --output artifacts/e3-12/osx-arm64/smoke-v1

  NUGET_PACKAGES="$cache" dotnet restore "$trial" -p:TrialArch=false --locked-mode --source "$cache" \
    -p:NuGetAudit=false -m:1 -nr:false
  NUGET_PACKAGES="$cache" dotnet build "$trial" -c Release --no-restore -p:TrialArch=false \
    -m:1 -nr:false -p:UseSharedCompilation=false --output artifacts/e3-12/owned-bin
  owned=artifacts/e3-12/owned-bin/Alpine.EcsTrial.dll
  dataset=docs/e3/examples/trial/v1.json
  dotnet "$owned" --candidates
  dotnet "$owned" "$dataset" owned16 verify 4 1 2 none check
  dotnet "$owned" "$dataset" owned64 movement 4 1 1 none check
  # Restore and rebuild the default Arch-enabled trial after the fallback checks.

  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=baseline.trx' \
    --results-directory artifacts/e3-12 -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-12/gate-replay.json
  cmp "$reference" artifacts/e3-12/gate-replay.json
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  git diff --check
  shasum -c artifacts/e3-12/SHA256SUMS
  ```

- The successful commands exited 0. Release builds had zero warnings and errors. The full baseline passed 252 tests with zero failures or skips. The E1 verifier passed all eight automated checks, including independent Core package consumption and three fresh-process replays. The three interactive E1 modes reported `manualOptInRequired`. Gate replay matched the existing schema 1 reference bytes with seed 41, 12 ticks, two committed events and one duplicate. Its SHA-256 is `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`.
- The first trial preflight exited 1 when the midpoint save validation lacked the Day system bindings. Registering the existing systems for validation fixed that failure. All four configurations then passed 28 untimed correctness cases and all 12 control runs exited 4 with the expected diagnostics. Each candidate reused a stale slot and restored the four-party tick-11 checkpoint to tick 20. The full fixture restored at tick 144 with 468 pending commands, resumed with three workers and reversed allocation and staging, and matched the completed journal and remaining state. The canonical midpoint section SHA-256 was `2299436a9baf9b1f2ea50dedb72802ddb6477b04e3e44af40398e60b302eb2ce` for every candidate. The separate owned-only locked build also passed the portable verification and four-row movement checks.
- The smoke runner admitted 36 isolated samples. It covered all seven workloads at 1,000 entities, the day at 40,000 and save extraction at 200,000. Buffer and query workloads used seed 41012 and one worker. Day runs used the original world seed 41007, arrival seed 7007, 288 ticks and three decision workers. The owned configurations used 16, 32 and 64 KiB budgets. Arch used its default policy with the actual capacities recorded in the trial. The day cases had 582 parties, 1,431 people, 653 boarded, 252 dispatches, 36 blocked dispatches, 360 committed events and 6,813 credits. There was no divergence in accepted samples. The 200,000-entity extraction retained identical 12,531,274-byte entity sections.
- The [smoke record](TRIAL.md#e3-12-smoke-record) contains chunk capacities, elapsed times, working sets and the cases omitted from smoke. Per-process raw data, validated inputs and canonical results are in `artifacts/e3-12/osx-arm64/smoke-v1/`. The digest manifest `artifacts/e3-12/SHA256SUMS` covers 109 files, including the prereq and baseline TRX, gate replay, E1 summary, fallback checks, controls and sample receipts. Its SHA-256 is `35a945d76776bfd127ee2c13439cdfb57e1ede408d24e04460445f231452a1c3`.
- Next action is [E3-13 · Automate replay, reload and benchmark checks](prompts/13-verification.md). Both native five-repeat matrices remain pending for E3-14, and E3-15 owns the storage decision. The independent E1 and E2 native platform gaps remain in their handoffs.

### E3-13 · 2026-12-31

- Started from clean revision `2fb318fae3cec42dc6903a8afe34c53ceb7231f8` and tested the uncommitted changes from the Alpine Engine Git root, whose path contains a space. The host was macOS 27.3.1 (26C91), Apple M3, native arm64 OS and .NET process, SDK 10.0.405, .NET 10.0.16 and Python 3.13.7. Verified E3-12 in the clean checkout with all 109 original artifact digests and a fresh locked smoke run with four candidates and 36 samples.
- Added `tools/Alpine.E3Verify/run.py` and `checks.py` with fast, day, trial, production, native, controls and cross-host pair commands, plus `.github/workflows/e3-fast.yml` and [VERIFY.md](VERIFY.md). The verifier reuses the E2 watchdog and the E3-11 carrier comparison. Updated `tools/Alpine.EcsTrial/{run.py,Program.cs,DayWorkload.cs}` to verify receipt completeness and record measured process and scheduler facts. Added OS architecture to the A07 execution metadata in `src/Alpine.Headless/Day/{DayReplay,DayScenario}.cs`. The A08 tests in `tests/Alpine.Tests/{DayCheckpointTests,SceneCheckpointTests}.cs` now emit a portable continuation receipt and exercise the unchanged-layout rejection. Package declarations and locks were unchanged. Release Desktop and Headless inventories passed the trial dependency boundary.
- Ran these commands from the Git root. The offline restores used existing pinned archives with remote NuGet audit disabled. VSTest and the timeout control used localhost access. The Metal run used the local graphical session. The first sandboxed attempts had restricted loopback and no SDL display. The first trial wrapper attempted to populate the default NuGet cache and was denied. The final offline runs used a package cache inside each run directory.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1 MSBUILDDISABLENODEREUSE=1
  shasum -c artifacts/e3-12/SHA256SUMS
  trial=tools/Alpine.EcsTrial
  cache="$PWD/artifacts/e3-12/packages"
  trial_run=$(mktemp -d "$PWD/artifacts/e3-13-legacy.XXXXXXXX")
  baseline_run=$(mktemp -d "$PWD/artifacts/e3-13-baseline.XXXXXXXX")
  NUGET_PACKAGES="$cache" dotnet restore "$trial" --locked-mode --source "$cache" \
    --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  NUGET_PACKAGES="$cache" dotnet build "$trial" -c Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  python3 "$trial/run.py" --matrix smoke --output "$trial_run/smoke"

  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build --logger 'trx;LogFileName=baseline.trx' \
    --results-directory "$baseline_run" -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > "$baseline_run/gate.json"
  cmp "$reference" "$baseline_run/gate.json"
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode \
    --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"

  for suite in fast day production controls; do
    python3 tools/Alpine.E3Verify/run.py "$suite" --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  done
  python3 tools/Alpine.E3Verify/run.py fast --target osx-arm64 --offline-cache "$HOME/.nuget/packages" \
    --checkpoint artifacts/e3-verify/production-347d7b2a3c864f83a17936fb5158f435/local.alpine
  python3 tools/Alpine.E3Verify/run.py trial --matrix smoke --target osx-arm64 \
    --offline-cache "$HOME/.nuget/packages" --offline-cache artifacts/e3-12/packages
  python3 tools/Alpine.E3Verify/run.py native --target osx-arm64 --stage preselection \
    --offline-cache "$HOME/.nuget/packages"
  git diff --check
  ```

- The locked Release baseline built with zero warnings and errors. All 252 tests passed with zero failed or skipped. The E1 verifier passed its eight automated checks and marked the three manual desktop modes skipped. Its unchanged schema 1 Gate report matched reference bytes with seed 41, 12 ticks, two committed events and one duplicate. The fast suite passed 52 focused tests plus the portable replay. The full production rehearsal passed all 252 tests, the portable and local checkpoints, and the Headless carrier continuation.
- A06 observed index 0 advance from generation 1 to 2 with the neighbor and replacement unchanged at 16, 32 and 64 KiB. A08 measured row capacities 178 → 712 and 712 → 178, occupied chunks 6 → 2 and 2 → 6, and all 900 filler rows moved in each direction while the 12 scene nodes and six persistent links matched. The tracked tick-11 save and a generated save both reached tick 20 with journal sequence 1 and dispatch 9001. The continuation state SHA-256 was `b8c50330a5d4105627144bd7529317c1249b82ad82f3f9162d5d60379e00956c`. A separate fast invocation also replayed a supplied local save.
- A07 used world seed 41007 and arrival seed 7007. The 12-tick runs observed one and three workers and executed 12 and 36 decision jobs. All five full-day runs observed one or three workers and executed 288 or 864 jobs. They agreed through 288 ticks on 582 parties, 1,431 people, 653 boarded, 252 dispatches, 36 blocked dispatches, 360 committed events, 936 accepted commands and 6,813 credits. Party 20 won seat 3 of dispatch 100011, and tick 4 closed station 1 before rerouting party 30. The canonical full-day digest was `708c5c6d87c078de606f33cb06a8b3696caf22bcb4825df5a2579a036360d748`.
- The isolated smoke matrix used seed 41012, owned 16, 32 and 64 KiB layouts and Arch 2.1.0. It verified 28 correctness cases, 12 trial rejection cases and 36 matched timing samples. Its full days preserved 288 ticks and three observed workers. Motion-only capacity measured 1,024, 2,048, 4,096 and 682 rows per chunk in candidate order. The direct E3-12 command also passed after the verifier changes. The general controls suite passed all six checks. Child exits were 1 for zero tests, 4 for the wrong seat winner, 1 for unchanged layout, 1 for a missing trial receipt, 124 for the timeout and 1 for a missing capture. The timeout killed the owned descendant and preserved the unrelated process.
- The preselection carrier suite observed SDL 3.4.20 and Apple M3 Metal. Headless and Desktop agreed at all 13 markers with seed 41011. Reload changed 16 → 64 KiB and slots `[0,1,2]` to `[2,1,0]`. The largest oracle pose error was 0.00000067434956 m, and the cross-run position differences for Body and Grip were zero. The largest Grip readback error was 0.601291 px, fabric differed by at most one code value, and all window, GPU and view owners retired. The three stopped PNGs had identical normalized pixels.
- The pair reader verified the macOS portable receipt, including its TRX, source manifest and Headless reports. Giving it the macOS receipt in the Windows slot exited 1 with `wrongPairSummary`. A successful pair requires the Windows run.

| Retained receipt | Repository-relative path | SHA-256 |
|---|---|---|
| Baseline TRX | `artifacts/e3-13-baseline.pBP4vlia/baseline.trx` | `505d8c36e0dd4a536a6447db462bf3e269051aa1f6c9850a47ff24389140d0d1` |
| Baseline Gate replay | `artifacts/e3-13-baseline.pBP4vlia/gate.json` | `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` |
| E1 verifier | `artifacts/e1-verify/ad9102b5254e4aeb8cf829862358f19b.json` | `92cee3916fc0b00a64c885aba1fc8837080f02dec537acd819f9fb5ca837f204` |
| Fast | `artifacts/e3-verify/fast-3082c3ebc9ab466c9d83adb49655ad53/summary.json` | `3878f7ca43238a5cf85f23b33773c03b0c5ad1be57da45953c51a0a56d680bb2` |
| Full day | `artifacts/e3-verify/day-6f1ebbc11bf94bb080e90884228f5906/summary.json` | `1ac8c727cdc12b0568c8b8dd058a549f4530e8f40b3ed89578db87149e6f967f` |
| Production rehearsal | `artifacts/e3-verify/production-d20748970e25473b821f31fc2c025d54/summary.json` | `b4001ff6f48f8248d38924522be4efc09049ed7032a294b0f18c1bd5dc5e51d1` |
| Fast with supplied save | `artifacts/e3-verify/fast-c432c89ff5654011b21371b0771e126c/summary.json` | `317ed35bdfad071ae34d9b4298d70d0322f0470939cbbd6be34c7f654502d9b0` |
| Trial smoke | `artifacts/e3-verify/trial-ce4c8765307d47909f29e7345a21f1c0/summary.json` | `fdc3466d6e90d83c8370fbcdfa3d4dc455137f4575f346664c325dd08441160b` |
| Direct E3-12 smoke | `artifacts/e3-13-legacy.v7kHwbgp/smoke/summary.json` | `fac03f937d3ee06511ee42667c5fe6edc714dd46edf730b823e44af27f243dd2` |
| Preselection Metal | `artifacts/e3-verify/native-291f510e9a784ef5ada3de20e752aee5/summary.json` | `2f5b31f388c3d275b56d0239f9cbabe5f61da596dc124ede2a548863646ff6c9` |
| Negative controls | `artifacts/e3-verify/controls-9a4e9439ed29452693d2fcc110d89604/summary.json` | `33747e1bd97fec905c26bfadb65be122e5e9bcfa285b759197aba29aaf14e51a` |
| Pair target rejection | `artifacts/e3-verify/pair-c541c7a5248b44669f232ed8b4d793fd/summary.json` | `0b0d3da896a30989aab1f9bb254b7a76833fc1adaddc5de46bf75ad74100c34f` |

- Native Windows x64, the E3-14 decision matrices on both hosts, E3-16 final-store verification on both desktops, and the two-host replay comparison remain open. The E1 and E2 platform gaps remain in their handoffs. Next action is [E3-14 · Measure both stores on this computer](prompts/14-measure.md), using the decision matrix and host conditions described in the verification guide.

### E3-14-Mac · 2027-01-01

- Measured clean revision `2954e269bf0d9d1273b578b09f6141e1bdc13697` on native Apple M3 macOS arm64 with SDK 10.0.405 and .NET 10.0.16. All 109 original E3-12 digests verified, the new 215-file trial source manifest matched E3-13 and the locked fast, day, controls and smoke suites exited 0.
- The fresh Release decision run exited 0 with 28 untimed correctness receipts, 12 expected rejections and all 420 matched samples. It covered all seven workloads at 1,000, 40,000 and 200,000 entities across Arch 2.1.0 and each owned budget. Every full day completed 288 ticks and conserved the original party and ledger totals. On this host the owned budgets were within 5.31% of the fastest median, and each used less median sustained working set than Arch at each population.
- The [macOS evidence](evidence/trial-osx-arm64.md) records commands, the timing and memory comparisons, variability and the background-activity limitation. The baseline, conditions and verified digest inventory are in `artifacts/e3-14/osx-arm64/run.lvV2q2sE/`. The decision receipt and raw samples are in `artifacts/e3-verify/trial-5a28d51289204386b60dcbdde40d43b7/`.
- Next action is the native Windows x64 E3-14 run with matching inputs. E3-15 owns the two-host storage decision.

### E3-15 · 2027-01-01

- Started from clean `cad3ceeaec6062fc61a92243a89af07c536808f9` on native Apple M3 macOS arm64, macOS 27.3.1 (26C91), SDK 10.0.405, .NET 10.0.16 and Python 3.13.7. The measured trial revision is `2954e269bf0d9d1273b578b09f6141e1bdc13697`. Verified the original 2,785-file inventory, all 215 archived source inputs, 28 passing preflight checks, 12 expected exit-4 controls and 420 matched Mac samples. The native Windows x64 report and samples were absent. All three owned budgets meet the Mac points of the gate. Owned 32 KiB has the lowest worst Mac ratio at 1.0293 and uses less median sustained RSS than Arch at each Mac population. Selection remains open.
- Added [ECS-DECISION.md](ECS-DECISION.md) and updated this handoff. In `tools/Alpine.Package/build.py`, included the four linked `samples/Carriers` source files in the package snapshot. Both target packages had failed Desktop publish with CS0234 and CS0246 because the snapshot lacked them. The updated snapshot is the sole local difference inside the normalized trial input scope. Public APIs, storage paths, save formats and NuGet locks have no change. The archived measured revision remains the input for Windows E3-14.
- Ran the following commands at the Git root. Locked restore used the offline NuGet cache with remote audit disabled. The baseline Release build exited 0 with zero warnings and errors. The sandboxed VSTest and checkpoint attempts exited 1 when loopback was denied. The successful baseline and focused suites used localhost access. The display-free Gate replay, byte comparison and Git whitespace checks exited 0.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER=1
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false \
    --logger 'trx;LogFileName=baseline-loopback.trx' --results-directory artifacts/e3-15 \
    -- RunConfiguration.TreatNoTestsAsError=true
  reference=docs/e1/examples/gate-reference.json
  env -u DISPLAY -u WAYLAND_DISPLAY SDL_VIDEO_DRIVER=alpine-unavailable SDL_VIDEODRIVER=alpine-unavailable \
    SDL_AUDIO_DRIVER=alpine-unavailable SDL_AUDIODRIVER=alpine-unavailable \
    dotnet run --project src/Alpine.Headless --configuration Release --no-build -- \
    --replay "$reference" --expect "$reference" > artifacts/e3-15/gate.json
  cmp "$reference" artifacts/e3-15/gate.json
  shasum -c artifacts/e3-14/osx-arm64/run.lvV2q2sE/SHA256SUMS
  python3 artifacts/e3-15/audit-trial.py
  for suite in fast day production; do
    python3 tools/Alpine.E3Verify/run.py "$suite" --target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  done
  dotnet restore tools/Alpine.Verify/Alpine.Verify.csproj --locked-mode --source "$HOME/.nuget/packages" \
    -p:NuGetAudit=false -m:1 -nr:false
  dotnet run --project tools/Alpine.Verify --configuration Release --no-restore -- \
    --require-target osx-arm64 --offline-cache "$HOME/.nuget/packages"
  shader_tools=artifacts/e2-03/toolchain
  dxc="$shader_tools/dxc-macos/MacOS/bin/dxc"
  python3 tools/Alpine.Package/build.py --target osx-arm64 --dxc "$dxc" \
    --spirv-cross "$shader_tools/spirv-cross-build/spirv-cross" --feed artifacts/e2-12/feed
  python3 tools/Alpine.Package/build.py --target win-x64 --dxc "$dxc" --feed artifacts/e2-12/feed
  python3 artifacts/e3-15/check-packages.py \
    artifacts/e2-12/packages/osx-arm64/041b8a97915f4a5dbdecb83654a45a1f \
    artifacts/e2-12/packages/win-x64/4a73e3a75a084282b955c783f1eb8606
  git diff --check
  ```

- Baseline and final current-store rehearsal each passed 252 tests with zero failures or skips. Fast passed 52 tests, including both exact dependency tests. The E1 verifier exited 0 with all eight automated checks, including isolated Core consumption and three fresh-process Gate replays. The three interactive E1 modes remained outside this run.
- A06 used seed 41002. Each 16, 32 and 64 KiB case recycled slot 0 from generation 1 to 2, rejected the stale handle and preserved its replacement and neighbor at slot 1. A07 passed both 12-tick runs and all five 288-tick runs with one or three observed decision workers, including reversed staging and irregular frames. World seed 41007 and arrival seed 7007 produced the frozen digest `708c5c6d87c078de606f33cb06a8b3696caf22bcb4825df5a2579a036360d748`, with 582 parties, 1,431 people, 653 boarded, 252 dispatches, 36 blocked dispatches, 360 committed events, 936 accepted commands and 6,813 station credits. Party 20 won seat 3 of dispatch 100011. Tick 4 closed station 1 and rerouted party 30. There was no divergence.
- A08 observed a 16 → 64 KiB move with 178 → 712 rows per chunk, 6 → 2 occupied chunks, and first filler placement (chunk 0, row 12) → (chunk 1, row 199). The 64 → 16 KiB move observed 712 → 178 rows per chunk, 2 → 6 occupied chunks and (chunk 0, row 12) → (chunk 5, row 21). Each direction moved 900 of 900 fillers and preserved 12 scene nodes and six links. The original tick-11 save and a new local save both reached tick 20 with journal sequence 1, dispatch 9001, riders 10/20/30 in seats 1/2/3 and party 40 waiting. Matching journal payload SHA-256 `368b5b4a06efc1db42f06499e60c91193f03c9d86bd6b81a0897aca310ee8043` and final state SHA-256 `b8c50330a5d4105627144bd7529317c1249b82ad82f3f9162d5d60379e00956c` confirmed continuation. The Headless carrier rehearsal passed all 13 version-1 markers at seed 41011 and reversed rider slots after reload.
- The package commands first exited 1 on each target, then exited 0 after the snapshot fix. Verified all 438 inventory payload files per target and both packaged hosts' dependency manifests against the trial lock. Zero trial-only packages or assemblies shipped. The Mac self-contained Headless apphost replayed the reference from a separate working directory with display services disabled and emitted byte-identical output. Windows package evidence is cross-publish and static inspection. Native Windows execution remains open.

| Retained receipt | Repository-relative path | SHA-256 |
|---|---|---|
| Mac timing and receipt audit | `artifacts/e3-15/mac-audit.log` | `efcd6eed4e5dcf7a4a179544394d77f6b19b63073d3d67a0883ea479fcb010f7` |
| Baseline TRX | `artifacts/e3-15/baseline-loopback.trx` | `a226e0f448038a1cc1955b16ecf7a168f956c2efa2b2cdf77bc28a4a79c6d858` |
| Baseline and packaged Gate replay | `artifacts/e3-15/gate.json` and `artifacts/e3-15/packaged-gate.json` | `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7` |
| Fast suite | `artifacts/e3-verify/fast-23fa4970beb6449cb0dbf3b68393a52d/summary.json` | `de9ded7b2f68d062f65359939215f3b7e1f0ed5eec985a68a4a5954307bbdc94` |
| Day suite | `artifacts/e3-verify/day-269b7414e4c4411793f7ba8045f8cea4/summary.json` | `aba30b54a6fa05f0d2b5f25f7b15394727abb53a05efc65d7cf60892f6f62135` |
| Current-store rehearsal after package fix | `artifacts/e3-verify/production-47d79745cd5e4b3eb464068ace4e075e/summary.json` | `caaf695d329e1f68b5a959eabc49e4c0c5e80eb605cda0531040f8ddf0b062c8` |
| E1 verifier | `artifacts/e1-verify/83a24f30b96e4a1380cdbaeba5f05456.json` | `dd505897cbd00c4f5ce67776c8a046aa0f4b98cafa562a7442ef3ad2fdccdcaa` |
| Mac package inventory | `artifacts/e2-12/packages/osx-arm64/041b8a97915f4a5dbdecb83654a45a1f/inventory.json` | `2113b5fc61bb1a5fda54bb198af9584d939656760827cbece549e678d8d0d7a1` |
| Windows package inventory | `artifacts/e2-12/packages/win-x64/4a73e3a75a084282b955c783f1eb8606/inventory.json` | `45b87d9bc065215312e5766ba67418780553e16b898e47874fc37d838a35cb89` |
| Packaged dependency boundary | `artifacts/e3-15/package-boundary.log` | `644f23aa0c740c383f67c1453e082aa58bab7047973fcffd3d43a2ae79c1d056` |

- Next action is native Windows x64 E3-14 from the measured revision. Bring back its report, source manifest and 420 decision samples with correctness receipts. Resume E3-15 to apply the two-host rule, integrate the selected store and repeat final-store checks. Remeasure performance if integration changes the timed path, chunk policy or workload.

### E3-16-Mac · 2027-01-01

- Tested clean revision `6b80dde04e5b0da0cee1a5ef7095f3a836e573a6` on a physical Apple M3 Mac, native arm64, macOS 27.3.1 (26C91), SDK 10.0.405 and .NET 10.0.16. Both verification runs matched the same 204-file normalized source and lock manifest. E3-11's original 36-artifact inventory verified, and its 13 PNGs matched the new Metal captures byte for byte. E3-15 remains blocked on the native Windows x64 E3-14 trial, so this run exercised the current owned store as a rehearsal. Only the Mac report and this handoff were changed.
- The offline locked Release build, 252 tests, two dependency checks, display-free E1 replay and both CPU checkpoint inputs passed. A06 recycled slot 0 from generation 1 to 2 with all stale operations rejected. All five 288-tick A07 runs matched the frozen outcome with one or three observed decision threads. A08 measured different 16 and 64 KiB layouts, matched the shared and local tick-11 saves through tick 20, and matched 181 future journal entries after the tick-144 reload.
- The native preselection run used SDL 3.4.20 `metal` on Apple M3. All 13 committed markers matched Headless exactly, with 0 m cross-run pose error and maximum Grip image error of 0.6013 px against 0.85 px. The stop and hold captures matched, movement resumed, and the mid-ride reload preserved riders and dispatches. All 402 tracked graphics acquisitions and the held view retired. The run includes lossless capture review. Live operator checks remain open.
- Both verification commands exited 0. Reproduction commands, expected and actual results, skipped checks and all retained outputs are in the [Mac evidence report](evidence/osx-arm64.md). The earliest pending prerequisite is E3-14-Win on a physical Windows x64 machine. Complete E3-15 after that handoff, then repeat both E3-16 legs against the same approved store, revision and portable checkpoint.
