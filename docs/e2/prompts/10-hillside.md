# E2-10 · Light a hillside and batch moving instances

Work in the existing Alpine Engine Git root. Execute E2-10 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-09 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/06-render.md and the E2 row and sessions 8–10 in docs/engine/15-roadmap.md. Use the existing cube, chair, material and camera fixtures. Build a repeatable graphics demonstration without ECS storage, resort rules, world streaming, shadows or editor features.

1. Generate a small deterministic indexed hillside in meters from a recorded seed and height function. Compute normals, UVs and bounds. Light it with the existing sun and ambient term. Frame the rotating textured chair against the slope and keep a clear foreground depth reference.
2. Draw a moving group from shared geometry and a compact transform and tint stream. Batch compatible submeshes and materials. Give several instances visibly distinct identifiers and placements. Exercise nonzero offsets and batch boundaries. Verify the correct instances move and remain identifiable after reordering.
3. Add fixed camera poses and a short repeatable orbit with named tick markers. Produce a capture and fenced samples at each marker. Record expected instance counts, visible counts, draws, triangles, upload bytes, resource peaks, pipeline changes and wait times. Separate CPU timings from measured GPU timings and label unavailable counters.
4. Provide a separate 10,000-transform stress mode to use after basic parity. Count actual managed draw submissions, check batch limits and verify representative instance indices. Keep this measurement separate from the small E2 correctness fixture and later performance gates.

Test deterministic geometry, instance ordering, empty groups and boundary sizes. Compare two runs of the small scene with the same inputs on the available host. Require matching workload counters, expected sample regions and correct foreground occlusion. Document the path, seed, poses, controls and commands for both platforms. Report timing variation separately from correctness.

Run the baseline in docs/e2/STATUS.md, update the E2-10 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
