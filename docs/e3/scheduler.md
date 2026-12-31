# E3-05 world scheduling and completed views

Register `WorldSystem` instances on each `WorldSession` before `Start`. Each descriptor supplies an ordinal system key, a phase, resource prerequisites, component and resource read/write sets, structural intent, dependency keys and a synchronous job callback. Register component schemas and create required world resources before startup. A write declaration includes read access. Required resources without an access declaration are checked for presence at startup.

`Start` validates the graph before the host initializes. Unknown dependencies and dependencies that run backwards across phases report both names. A cycle reports the shortest closed path, with ordinal key order breaking ties. `PlannedBatches` reports the resulting topological order. Systems whose dependencies are satisfied enter the plan in ordinal key order. A conflict or dependency ends the current batch, preserving the same sequence at every worker limit.

| Phase | Session and scheduler boundary |
|---|---|
| Ingress | Apply E3-04 due commands in envelope order, then run registered Ingress systems |
| Availability | Deliver E3-04 scheduled events for the half-open tick interval, then run Availability systems |
| Decisions | Run jobs against the stabilized topology and state |
| Allocation | Commit proposals on the owner by system order and logical output key |
| Settlement | Call the existing simulation's tick hook on the owner, run Settlement systems and play structural changes |
| Publication | Read completed writes. Stage ordered events and optional view items |

Each phase joins its jobs before playing its named E3-03 barrier. A structural request becomes visible after that barrier, including to a system with a dependency in a later phase. Within a phase, dependent systems can see earlier batches' resource and component value commits. A session with no registered systems uses the existing E3-04 callback sequence.

## Jobs and logical ordering

`WorldSessionOptions.MaxWorkers` defaults to one. The bound includes the coordinator when it participates in a batch. `WorkKeys` are distinct nonnegative logical partition IDs. The default is one job with key zero. Independent systems and partitions of read-only systems can overlap. Conflicting component or resource accesses use separate batches. Partitions of a system with declared writes run their job callbacks serially until there is a disjointness proof. All jobs in a batch read the state at its beginning. They hold no world writer. `ReadEntities` uses a scoped E3-03 query borrow, and visits storage order.

Jobs produce private proposals, structural commands, events and view items. For each system, the owner merges proposals by `SimulationOutputKey` in ascending group, order and persistent subject ID order. A system can encode the relevant policy and arrival order in those keys. Distinct output keys within each category give the same resolution across partition assignments. A duplicate key fails the tick. Proposals receive a `SystemCommit` with the declared resource and component access. Allocation and accounting commits on that interface run on the world owner, one at a time.

Structural requests record a caller-supplied persistent ID for a create and can set components on its deferred handle in the same buffer. Local handles are assigned in plan order, logical work key order and buffer sequence order. Choose work keys and command order from stable domain inputs for structural producers. Job callbacks and their outputs are scoped to one world. Keep mutable simulation state in declared components and resources.

## Random draws, journal and backpressure

Version 1 of `SystemWork.NextRandom` hashes a version byte, the little-endian 32-bit world seed, the UTF-8 ordinal system key and the subject's UUID bytes in RFC 4122 order with FNV-1a 64. SplitMix64 produces a 64-bit draw at the zero-based counter. One job of that system owns a subject's stream per tick. The snapshot reports the version and the number of committed draws per system and subject. Cursor state from a failing tick is discarded. Fixture generation can use its own generator, including the legacy `World.NextRandom`. Visual noise uses a presentation-owned generator. Publication callbacks cannot advance simulation streams. On-disk cursor encoding and load are part of E3-10.

`ReadCommittedEvents` pages the session journal by one-based sequence. The journal includes due E3-04 events and system outputs, in tick, phase, system and logical key order. Due events precede the registered Availability outputs. Journal entries remain available throughout the session, including after a terminal tick failure. Journal memory grows with committed events and is released on session disposal.

`AcquireLastView` is safe from a presentation thread. It returns a lease over up to two completed samples, or null until the first publication. A three-slot ring reserves one slot for writing. When that slot is pinned, the tick skips its view and continues to commit events. `WantsView` lets Publication avoid encoding view items on that tick. Emit authoritative events independently of `WantsView`. Event and view payloads are copied to immutable storage. Dispose leases as soon as the presentation consumer finishes reading them. A held lease can still be read during session teardown.

Cancellation takes effect at the next complete tick. A worker fault joins active jobs, cancels the phase's pending buffers and stops the host. A failed tick leaves the last completed trace, command receipts, random cursors, events and views accessible. Earlier phases can already have mutated the terminal world, so recovery uses the last completed state. Tick diagnostics include the failing registered system and phase. The session owner calls `Dispose` to release the world, query storage, journal and unpinned views.

## Verification

Run the scheduler fixture after building. Separate invocations use fresh test processes and check the same version 1 reference draws.

```sh
dotnet test Alpine.slnx --configuration Release --no-build \
  --filter 'FullyQualifiedName~WorldSchedulerTests' \
  --logger 'console;verbosity=detailed' -- RunConfiguration.TreatNoTestsAsError=true
```

The trace prints configured workers, peak concurrent jobs and per-phase batch and job counts. The fixture varies both logical partition assignments and registration order, compares the full journal and asserts overlap in the parallel runs.
