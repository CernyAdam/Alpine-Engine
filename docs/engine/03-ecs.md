# ECS, jobs and time

The world owns entity identity, component storage and the right to publish a completed tick. The game supplies its systems and its domain clock. The engine executes those systems in the same order in a headless replay, an editor-launched session and a standalone player.

## Storage experiment

Start with a small C# archetype store. An archetype is the exact set of component types attached to an entity. Group entities with the same set into chunks. Give each component a contiguous column and each entity one row. Store infrequently accessed data separately by handle. Prototype 16, 32 and 64 KiB chunk budgets and choose from measurements. Do not implement three production stores.

Use an index and generation for local entity handles. Include world identity in debug checks and external references. A location table resolves index to generation, archetype, chunk and row. Destroy increments generation before reuse. When removing a row, move the last row into its place and update the moved entity's location. Retire a slot before generation wraparound. Saving uses persistent IDs, never these transient handles.

- A component registration supplies a stable type key, version, declared data size, alignment, serializer and editor metadata. Runtime component columns favor unmanaged values. Variable-length data uses explicit buffers with allocation budgets.
- Cache query matches by required, optional and excluded type sets. Refresh only when the archetype catalog changes. Queries can read stable data or request exclusive writes. Transient changes such as waiting and boarding use state values, avoiding structural moves every tick.
- A structural command buffer records creates, destroys and component changes. Playback occurs at named barriers after readers complete. In debug builds invalidate borrowed spans after playback. Systems must not retain row numbers as identity.
- Dispose worlds independently. Opening the preview scene, entering play and running a test must never share mutable singletons, random generators or event queues.

Compare this prototype with [Arch](https://github.com/genaray/Arch), a C# archetype and chunk ECS. Use the same typed operations, seeded command stream, machine and optimized runtime. Measure spawn/despawn churn, stable movement, sparse queries, changes to component sets, queue allocation, save extraction and a full simulated day. Test 1,000, 40,000 and 200,000 entities. Entity count is a storage test and is independent of the resort's visitor count.

Choose once at E3. Reject any implementation that loses a party, changes ledger results, cannot expose editor metadata or fails its supported-platform build. If both pass and the custom version is within 15% of the faster full-day time without higher sustained memory pressure, prefer the owned implementation. Otherwise prefer Arch behind the public API when it wins on throughput and maintenance. If neither meets the gate, profile the failing workload before selecting a rewrite. Archive the trial in a decision record with exact versions and a baseline dataset.

## Scheduling contract

A system descriptor declares phase, required resources, read and write sets, structural requests and explicit before/after dependencies. Validate at startup. Reject cycles with the shortest useful chain of names. Two systems can run concurrently only if neither writes a component or resource the other accesses, or a scheduler can prove disjoint partitions. Global money, identity assignment, bookings and queue order require ordered commits.

| Phase | Inputs | Outputs and barrier |
|---|---|---|
| 0 · Ingress | Commands ordered by tick, source and sequence | Validate revisions and create a deterministic work list |
| 1 · Availability | Committed state, due events, closures | Apply restrictions and invalidate unreachable routes before admission |
| 2 · Decisions | Read-only topology and party state | Independent paths, movement proposals, reservation requests |
| 3 · Allocation | Proposed requests and available seats | Sort per resource by policy, arrival tick and stable ID. Assign once. |
| 4 · Settlement | Approved movement, service and construction results | Write positions, balances and structural changes in stable order |
| 5 · Publication | Completed writes and new graph revisions | Emit events, diagnostics, optional checkpoint and a read-only view |

For example, partition route decisions by chunk. Each worker writes to a private request buffer. Merge buffers by stable request key. Use a single owner per station for boarding and order the resulting journal entries by tick, station, dispatch and party. A thread count change cannot change who got the last seat. The renderer is never a tie-breaker.

Use separate streams for simulation randomness, test generation and visual noise. Seed a domain stream from world seed, system key and stable subject ID using a documented versioned mapping. Record generator state or draw counters in saves. Use integer time and fixed currency units. Quantize authoritative grade and position inputs before branching. Avoid unconstrained parallel floating-point reductions in authoritative choices.

## Clock model

| Clock | Unit and ownership | Paused behavior |
|---|---|---|
| Wall | Monotonic host duration | Continues for editor input and diagnostics |
| Domain | Whole game ticks, game-defined duration | No new authorizations or settlement while paused |
| Motion | Fixed physical steps in an active local scene | Freeze controller, contacts and local elapsed time |
| Visual | Display frames and interpolation | UI and camera may continue, authoritative motion stays frozen |
| Audio | Hardware sample frames | Fade world buses or hold loops according to policy |

The engine accepts rational time scales. Maintain an integer accumulator and carry fractional remainders between frames. The ski game uses one domain tick per game second. Management at normal speed advances 60 domain ticks per wall second and at 4× requests 240. Boarding can have fractional times inside a tick. Store event times in integer milliseconds and process half-open intervals so a departure at exactly 10:00:00 belongs to the interval starting then.

In live skiing, a wall second advances one domain second and 120 proposed local motion steps. Schedule a domain boundary every 120 motion steps, preserving the substep remainder across a save. Emit events in timestamp order. During management, offscreen physical objects follow analytic or scheduled paths. Fast-forward must never request thousands of rigid-body steps per wall second. Enter live play at a committed boundary and initialize motion from authoritative position and velocity. On exit, release the player reservation and restore the old clock only after outstanding pauses clear.

An emergency latches a pause reason at the first consistent barrier. Do not advance to a subsequent business tick while showing the incident modal. Freeze any remaining motion work, save pending events, and clear wall-time debt on resume. Preserve legitimate fractional simulation time. User pause, critical issue and missing collision data are independent tokens. Releasing one cannot cancel another.

## Backpressure and replay

At overload, bound work per presentation frame, retain unprocessed ticks, publish effective speed and reduce requested acceleration. Allow an explicit skip-to-decision runner to process ticks without drawing. Never drop authoritative events. Stop and report a runaway workload if the backlog grows without bound. Keep two completed presentation samples and an in-flight writer slot. If a reader holds a slot, skip publishing a redundant view instead of recycling its memory.

Record scenario, build, data versions, seeds, initial checkpoint and ordered commands. Compare canonical sorted outputs at each checkpoint. Locate the first divergent tick, resource and event. Compare critical discrete outcomes across both platforms and allow explicit tolerances for visual transforms. Cross-platform floating-point physics is not a lockstep guarantee. A checkpoint stores actual state, so loading a resort never requires replaying fifty hours.
