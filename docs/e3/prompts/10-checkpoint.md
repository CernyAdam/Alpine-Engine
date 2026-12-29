# E3-10 · Reload a checkpoint into a different chunk layout

Work in the existing Alpine Engine Git root. Execute E3-10 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-09 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/01-sdk.md, 03-ecs.md, 04-scenes.md, the v1 envelope and save sequence in 13-shipping.md and A08 in 14-quality.md. Use the public session, E3-07 scenarios and E3-09 scene. Keep the checkpoint independent of source JSON, replay logs and storage layout.

1. Capture actual state at a completed barrier. Include persistent identities and allocator state, typed fields and references, graph revision, occupancy, ledger, pending commands and events, deduplication, random streams, pause reasons and fractional clock or motion state. Exclude row addresses, handles, native resources and machine timestamps.
2. Encode a minimal ALPINE01 checkpoint with explicit little-endian fields, a versioned directory, required manifest and per-chunk integrity checks. Reuse existing format code. Bound counts, sizes and offsets before allocation. Validate a temporary sibling before publishing. Retain the prior good file on failure.
3. Load into a fresh staging world with different chunk capacity and a different allocation order. Migrate by version, restore persistent IDs, allocate fresh handles, fix references in a second pass and rebuild derived caches. Swap only after validation. Use enough rows to cross a chunk boundary and record actual capacities and placements. Compare every persistent target and field by ID, including empty and optional values.
4. Complete the public conformance test. Save at tick 11 after the duplicate tick-10 departure, reload and step to 20. Require agents 10, 20 and 30 still seated in order, agent 40 waiting and one committed event with the original ID. Repeat with reversed two-worker submissions. Continue a mid-day save with a pending event and compare the entire remaining journal and final state to uninterrupted E3-07.

Exercise at least 16 → 64 KiB and the reverse on the prototype, a held view, paused fractional time, a repeated command after load, truncation, duplicate IDs, bad links and newer required versions. Verify failed loads preserve the active world and input bytes. Keep a compact portable fixture, expected values and exact commands for A08. Defer the full E7 recovery suite.

Run the baseline in docs/e3/STATUS.md, update the E3-10 row and append a dated entry with changed files, commands, results, open checks and the next action.
