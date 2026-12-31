# E3 · ECS and scenes handoff record

Read the [execution guide](README.md), [E1 handoff](../e1/STATUS.md) and [E2 handoff](../e2/STATUS.md) before starting. This file records actual work. Regenerating the deck leaves the record intact.

| Task | State | Evidence or blocker |
|---|---|---|
| E3-01 | Passed | macOS arm64, 15 focused checks and 138 Release tests passed. E1 verifier passed and Headless replay matched the reference bytes. [Contracts](contracts.md) |
| E3-02 | Passed | macOS arm64, A06 passed in Debug and Release at 16, 32 and 64 KiB. 19 focused checks in each configuration and 157 Release tests passed. [Storage contract](storage.md) |
| E3-03 | Pending | Query caching and structural barriers |
| E3-04 | Pending | Fixed ticks, pause, backlog and command retries |
| E3-05 | Pending | Phase plan, parallel jobs and view leases |
| E3-06 | Pending | Synthetic graph, revisions and closures |
| E3-07 | Pending | A07 serial and parallel seat allocation over a full day |
| E3-08 | Pending | Scene serialization, IDs and unknown payloads |
| E3-09 | Pending | Hierarchy, instances and staged activation |
| E3-10 | Pending | A08 changed chunk layout and checkpoint continuation |
| E3-11 | Pending | Headless and desktop moving carriers on the E2 hillside |
| E3-12 | Pending | Arch and owned store trial harness and baseline dataset |
| E3-13 | Pending | Automated verification and evidence collection |
| E3-14-Mac | Pending | Storage trial on osx-arm64 |
| E3-14-Win | Pending | Storage trial on win-x64 |
| E3-15 | Pending | Storage decision and one production implementation |
| E3-16-Mac | Pending | Final A06–A08 and carrier scene on osx-arm64 · Metal |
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
