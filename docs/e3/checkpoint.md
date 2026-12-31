# A08 checkpoint and continuation

[A08](../engine/14-quality.md) exercises the prototype ECS through the public `WorldSession.SaveCheckpoint`, `LoadCheckpoint` and `ReloadCheckpoint` APIs. Save runs on the session owner at a completed barrier. It captures the session ingress and committed journal together, then copies the stable entity IDs, registered component fields, cold bytes and domain state. The day binding writes the full route graph revision and publication tick, station occupancy and balances, party records and used dispatch IDs. The session captures pending ingress, deduplication receipts, scheduler random cursors, pause reasons and fractional clock and motion state.

The loader creates a fresh world and registers the current schemas. It allocates all persistent IDs before reading component fields, so reference codecs can resolve fresh handles even when the target row is allocated later. The domain binding then validates its invariants and rebuilds derived state. The day rebuilds graph indexes and party bookkeeping. The E3-09 scene test starts from an activated scene, saves its live typed fields and exact slot targets, and rebuilds parent-first poses and active flags without opening the scene files during restore. The session rebuilds the schedule before publication. Presentation samples are regenerated as ticks publish, and a lease on the previous session remains readable until released.

## Binary v1

The checkpoint follows the [shipping envelope](../engine/13-shipping.md#proposed-binary-envelope). Container kind 2 uses 64-byte headers and 64-byte directory entries. Numeric fields are little-endian and UUIDs use RFC 4122 byte order. The writer emits four uncompressed required chunks, each with a schema version and CRC32.

| Type | Payload |
|---|---|
| 1 | Project manifest with engine generation range, game version, source units, content dependency IDs and license notices |
| 2 | Session time and limits, ingress, receipts, pause reasons, random streams and committed events |
| 3 | World seed and persistent ID and legacy random cursors, followed by entities keyed by persistent UUID and component records keyed by schema key and version |
| 4 | Game-defined versioned domain state |

Version 1 bounds the complete file at 32 MiB, the directory at 16 entries, the principal record lists at 200,000 and each entity at 64 components with individual field payloads up to 64 KiB. Cold data follows the ECS limits. The legacy `World.NextRandom` cursor resumes the seeded sequence by skipping up to one million draws. Scheduler streams restore their explicit counters directly. Command and event payloads are opaque ingress bytes. Callers supply the destination chunk budget and worker configuration. The format uses stable domain identity and schema keys independently of source documents, diagnostic replay files, ECS placement and the host's monotonic timestamp epoch.

Save flushes a temporary sibling and validates it through the same staging reader before publishing it. A failed stage leaves the previous file available. Load opens its input read-only and swaps only after validation and startup. The v1 prototype requires drained ECS structural buffers and uses the domain binding for persistent resources and events. General crash recovery, backup rotation and native file-replacement parity are later checks.

## Reproduce

Run from the Git root with the pinned SDK.

```sh
dotnet restore Alpine.slnx --locked-mode
filter='FullyQualifiedName~DayCheckpointTests|FullyQualifiedName~SceneCheckpointTests|FullyQualifiedName~WorldCheckpointTests'
for configuration in Debug Release; do
  dotnet build Alpine.slnx --configuration "$configuration" --no-restore
  dotnet test Alpine.slnx --configuration "$configuration" --no-build --filter "$filter" \
    --logger 'console;verbosity=detailed' -- RunConfiguration.TreatNoTestsAsError=true
done
```

The [portable fixture](examples/checkpoints/a08-conformance-v1.alpine) is a 2,734-byte conformance save at tick 11, made with world seed 41007 and 16 KiB chunks. SHA-256 is `29d96fcdd51cf90694a518932158bbd830660c3a3cbe961d53a264b5a9685bca`. The loader starts at tick 11 with no prior ingress and continues to tick 20. To produce another v1 fixture in ignored storage, run the command below after the Release build. Each save has a fresh package UUID.

```sh
mkdir -p artifacts/e3-10
ALPINE_A08_FIXTURE_OUTPUT="$PWD/artifacts/e3-10/a08-conformance-v1.alpine" \
  dotnet test Alpine.slnx --configuration Release --no-build \
  --filter FullyQualifiedName~DepartureAtTickTenSurvivesReloadAndRetry \
  -- RunConfiguration.TreatNoTestsAsError=true
```

## Expected results

- Conformance submits departure 9001 twice at tick 9 for tick 10. The receipt is applied at tick 10 and a retry after load is duplicate. At ticks 11 and 20, agents 10, 20 and 30 occupy seats 1, 2 and 3. Agent 40 waits. The journal contains one event at tick 10 with sequence 1 and departure ID 9001. The reversed two-worker test stages work in order 1, 0.
- The full day uses world seed 41007 and arrival seed 7007. The tick-144 checkpoint has 468 pending commands and inspection 81001 pending for tick 145. The resumed three-worker run matches the uninterrupted run across all 181 remaining entries, all remaining per-tick state digests and the exact final state. The domain journal also agrees with the original E3-07 day. The final state is 582 parties, 653 boarded people and 6,813 credits.
- The scene has 12 original nodes, six exact slot links, 900 filler rows and an empty entity. All persistent fields, missing optional fields, cold bytes, parents and links agree by ID. At 16 and 64 KiB the measured archetype capacities were 178 and 712 rows. The occupied chunks changed from 6 to 2 on 16 → 64 KiB and from 2 to 6 on 64 → 16 KiB. The first filler moved from (chunk, row) (0, 12) to (1, 199) and (5, 21), respectively.
- Two pause reasons preserve 3/7 of a tick and a motion remainder of 331/1,000. With a different monotonic frequency, clearing both reasons and advancing resumes with 1/35 of a tick left after the next tick. The next persistent ID, next legacy random value and next scheduler draw agree. A v1 hinge stored in degrees loads into the v2 schema at π/2 radians.
- Truncation, a bad CRC, duplicate entity IDs, a broken link, an invalid directory offset, a newer container, a newer required chunk and a newer required component fail before swap. The active session continues and file bytes stay identical. A temporary save with invalid domain state retains the last published bytes.
