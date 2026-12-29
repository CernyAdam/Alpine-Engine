# E3-04 · Drive a world session from fixed ticks

Work in the existing Alpine Engine Git root. Execute E3-04 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-03 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/01-sdk.md, 02-host.md, 03-ecs.md and docs/e1/headless-replay.md. Inspect RuntimeHost, FixedStepClock, GateFixture and their tests. Preserve the schema 1 gate replay byte for byte. Use the existing monotonic clock and owner thread.

1. Connect a world session to explicit stepping and frame accrual. Expose the committed tick and bounded command submission. Order ingress by tick, source and sequence. Validate revision and payload. Separate queue acceptance from the committed result. Make identical retries idempotent and reject ID reuse with changed contents. A full queue must allow retry.
2. Keep integer ticks, rational scaling, whole-tick debt and fractional remainders. Process timestamped events in half-open intervals. Test a boundary departure and an event one millisecond earlier. Exercise 60 and 240 domain ticks per wall second and a synthetic 120 motion steps per domain second without introducing game policy or physics.
3. Apply independent pause reasons at safe boundaries. Preserve earned simulation time, exclude suspended wall time and prevent a catch-up burst on resume. Bound ticks per frame, expose backlog and effective speed, reduce acceleration under load and diagnose runaway debt without dropping commands. Stop cooperative cancellation after a complete tick.
4. Define the portable session state needed for E3-10, including pending work, deduplication, pause reasons and fractional time. Exclude machine timestamps and disposable handles. Keep authoritative counters independent of view publication.

Use injected time to compare direct, smooth and irregular frames at equal committed ticks. Test overlapping pauses, sleep, overload and drain, duplicate submissions, queue saturation, invalid revisions and cancellation during a tick. Preserve E1 diagnostics and failure behavior.

Run the baseline in docs/e3/STATUS.md, update the E3-04 row and append a dated entry with changed files, commands, results, open checks and the next action.
