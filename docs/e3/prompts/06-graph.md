# E3-06 · Route requests on a revisioned synthetic graph

Work in the existing Alpine Engine Git root. Execute E3-06 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-05 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the reusable navigation section of docs/engine/08-gameplay.md and the Availability and Decisions phases in 03-ecs.md. Build a small engine-owned test graph for E3-07. Keep permissions, prices and policies in callers. Avoid dependencies on terrain, resort content or a renderer.

1. Give nodes and directed edges stable IDs. Include two competing routes of equal cost, a bottleneck, a one-way connection and an isolated node. Publish immutable, revisioned snapshots at a tick barrier. Validate endpoints, unique IDs and nonnegative integer costs. Reject invalid edits without changing the last good revision.
2. Provide bounded filtered reachability and shortest-path queries with an explicit stable tie-break. Support complete, unreachable, stale and deferred results. Track expansion counts. Prevent overflow and cycles in path reconstruction. Use the same tie-break when inputs arrive in reverse order.
3. Apply a timed closure in Availability before new admissions. Run route proposals in Decisions using worker-local results. Stamp each with graph revision, request ID and caller generation. Recheck before traversal. Discard a delayed result for a superseded request or recycled entity and provide a deterministic retry or waiting outcome.
4. Save a compact fixture and expected paths calculated independently. Include open, closed, reopened, filtered, unreachable and exhausted-budget cases. Document edge IDs, revisions and the tick of each change so later tests can replay identical inputs.

Test graph edits during a held read, shuffled insertion, zero-cost loops, duplicate keys, overflow, interrupted searches and different worker counts. Compare exact chosen edge sequences with the expected paths. Show that a closure at the departure tick prevents new use of the closed connection and that an older lease remains readable.

Run the baseline in docs/e3/STATUS.md, update the E3-06 row and append a dated entry with changed files, commands, results, open checks and the next action.
