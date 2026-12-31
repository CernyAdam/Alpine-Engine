# E3-04 world session and fixed ticks

`Alpine.Runtime.WorldSession` takes ownership of an `Alpine.Ecs.World` and runs it through the managed `RuntimeHost`. Construct, start, drive, capture and dispose the session on the same thread. The world and its `IWorldSimulation` callbacks belong to that thread. Producers can submit commands and events and poll committed command results from other threads.

## Ingress and tick boundaries

- `Submit` checks the envelope, including its payload size, future tick and unique `(tick, source, sequence)`. Supply an immutable payload, using an empty array for an empty payload. The session seals the current interval before calling the simulation. Submissions for that interval are then too late.
- Accepted commands run in the order `(tick, source, sequence)`. The simulation validates the payload and supplies the current revision before each command is applied. An earlier command may change the revision seen by a later command in the same tick. The result records the original ID, the completed tick and the outcome. It becomes readable when the full tick returns successfully.
- An accepted ID reserves its entire envelope for the lifetime of the session. A byte-identical retry returns `Duplicate` and uses no queue slot. Changed contents return `IdConflict`. `QueueFull` and other admission rejections reserve no ID or slot. The command capacity bounds pending work. The exact deduplication history grows with the number of accepted IDs.
- Tick `n` processes events in `[(n - 1) × tickMilliseconds, n × tickMilliseconds)`. After command ingress, events are delivered in `(timestamp, source, sequence)` order. An event at the interval end remains pending for the next tick. The bounded event queue reserves an order key while the event is pending.
- `AdvanceTick` receives the interval and a synthetic motion-step count. This count uses the configured steps per domain second and carries any remainder in thousandths of a step. Motion is disabled by default.

`Step` requests an explicit number of new ticks without sampling wall time or spending frame debt. `AdvanceFrame` spends at most the configured frame budget. A per-call cancellation token stops at the next complete tick and allows later calls. The lifetime token passed to `Start` uses normal host shutdown. A throwing callback stops the host with the E1 tick diagnostic and leaves that tick’s receipts and counters uncommitted. The failed world is terminal since callbacks may already have written to it.

## Pauses, pressure and capture

Pause reasons are case-sensitive keys. Several can be active at once. Reason changes requested inside a tick take effect at its completed boundary. The first reason preserves accrued time, and the final release rebases the monotonic sample. Call `RebaseWallTime` after a declared interruption to exclude the unsampled gap and retain previously earned debt and fraction.

A frame reports the cap’s effect through the remaining whole-tick backlog and, for positive sampled wall time, completed ticks per wall second. The effective scale is the rate for the next wall sample. At the configured throttle threshold the clock reduces an accelerated scale to 1×. It restores the requested scale when backlog falls to half the threshold. At the stop threshold the host records `clockBacklogLimitReached` and stops before starting a new tick. Pending commands, pending events and accrued debt remain available for inspection.

`CaptureState` takes an immutable session snapshot at a boundary. It carries session options, committed tick and event counts, motion counts and remainder, normalized fractional tick time, whole-tick debt, throttle state, active reason keys, pending events and deduplication receipts. Clock fractions are reduced rationals independent of the timestamp frequency. A receipt without a result is pending work. The snapshot can be taken without a renderer or a view. E3-10 will combine it with authoritative world and simulation state and define the checkpoint encoding and load path.

The E1 Gate fixture continues to use its schema 1 command and replay contract. Both paths use the shared clock, tick loop and diagnostics.

From the Git root, run the focused session tests after a Release build.

```sh
dotnet test Alpine.slnx --configuration Release --no-build \
  --filter 'FullyQualifiedName~WorldSessionTests|FullyQualifiedName~FixedStepClockTests|FullyQualifiedName~RuntimeHostTests|FullyQualifiedName~HeadlessReplayTests|FullyQualifiedName~DependencyTests' \
  -- RunConfiguration.TreatNoTestsAsError=true
```
