# E3-11 · Move carriers across the E2 hillside

Work in the existing Alpine Engine Git root. Execute E3-11 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-10 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/03-ecs.md, 04-scenes.md and 06-render.md. Verify E2-06 through E2-10, especially the cooked chair, attachment, lit slope, camera and instance batches. Use E3-07 through E3-10 for simulation and save state. If graphics prerequisites are absent, finish CPU tests, identify the missing E2 task and leave the desktop demonstration open.

1. Add an opt-in scene with several distinct carriers on a short, deterministic path above the hillside. Drive travel, stops, departures and occupied attachment points from committed ticks and persistent IDs. Use a documented distance function and known positions at departure, midpoint, stop and wraparound. Keep the path and boarding rules in the sample.
2. Extract instance transforms and attachment poses from immutable completed views. Match adjacent samples by persistent identity and interpolate for display only. Handle births, removals and revision changes without blending unrelated entities. A slow reader, skipped frame or camera change must never affect allocations or motion.
3. Reuse the E2 textured chair, lighting and instanced draws on the window thread. Add named fixed-camera capture ticks. Show that stopping freezes the carrier and its attachments together. Save mid-ride, reload under a different layout and continue with the same occupants and next dispatch.
4. Compare the same input in Headless and Desktop with different frame partitions. Require exact ticks, assignments, dispatches and ledger totals at each marker. Measure pose and socket errors against independent expected positions with declared tolerances. Include a forced stall, resize, pause and shutdown with leases outstanding.

Run the available CPU and native cases. Record commands, fixture versions, actual driver, marker captures, counts, maximum errors and ownership after shutdown. Preserve E2's original graphics checks. Keep GPU types out of the simulation and leave streaming, editor UI and production lift physics out of scope.

Run the baseline in docs/e3/STATUS.md, update the E3-11 row and append a dated entry with changed files, commands, results, open checks and the next action.
