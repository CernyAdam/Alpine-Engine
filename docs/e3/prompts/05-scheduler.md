# E3-05 · Schedule six phases and publish immutable views

Work in the existing Alpine Engine Git root. Execute E3-05 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-04 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the scheduling, replay and backpressure contracts in docs/engine/03-ecs.md, the session API in 01-sdk.md and the thread rules in 02-host.md. Connect E3-03 barriers to E3-04. Use a single world owner for commits.

1. Register per-world systems with stable keys, phases, required resources, read and write sets, structural requests and before/after constraints. Build a deterministic plan for Ingress, Availability, Decisions, Allocation, Settlement and Publication. Reject missing resources, invalid dependencies and cycles at startup with the shortest useful chain of names.
2. Serialize conflicting access unless disjoint partitions are proven. Run independent work with a bounded worker count and private outputs. Join before each dependent phase. Use stable logical keys to merge proposals, assign identities and play structural changes. Keep global allocation and accounting commits ordered.
3. Derive versioned simulation streams from the world seed, system key and stable subject ID. Record draw counters or state. Isolate fixture generation and visual noise. Test the same stream across processes, worker partitions and registration orders.
4. Publish read-only leases on completed data with two presentation samples and an in-flight writer slot. Skip a redundant view when pinned. Preserve all committed events. On a worker fault join outstanding work, prevent publication of a partial tick and report the failing system. Release world-owned resources during shutdown.

Test known dependency graphs, conflicting readers and writers, actual overlapping independent jobs, reversed completion, cancellation, a pinned slow reader and a throwing worker. Use controlled synchronization with timeouts. Compare serial and parallel event sequences and verify that an old lease never observes new writes. Record the observed worker count and phase trace.

Run the baseline in docs/e3/STATUS.md, update the E3-05 row and append a dated entry with changed files, commands, results, open checks and the next action.
