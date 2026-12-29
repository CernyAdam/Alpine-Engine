# E3-02 · Store entities in chunks and reject stale handles

Work in the existing Alpine Engine Git root. Execute E3-02 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-01 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/03-ecs.md, the identity table in 04-scenes.md and A06 in 14-quality.md. Use E3-01 to implement the owned prototype. Its chunk budget is an experiment parameter until the storage decision.

1. Group exact component sets into archetypes with aligned, contiguous typed columns. Compute capacity with checked arithmetic for 16, 32 and 64 KiB budgets. Handle empty signatures and reject an impossible layout before allocation. Keep cold or variable data out of hot columns with explicit ownership and limits.
2. Resolve a handle through a location table containing generation, archetype, chunk and row. Validate the world on external access. On removal fill the hole from the last row, repair the moved entity's location and release retired data. Increment generation before reuse and retire slots before wraparound.
3. Support create, read, write, destroy and component addition or removal through a controlled writer. Preserve shared values and persistent identity across moves. Make invalid operations leave existing entities intact. Expose live counts, capacity, occupied bytes and allocation counters for later measurements.
4. Prove A06 by destroying a known entity, forcing reuse of that exact index and recording both generations. Attempt reads, writes and destruction with the expired handle. Assert rejection and compare every field and reference of the replacement and the moved neighbor before and after.

Run A06 in Release as well as Debug. Test foreign worlds with matching local indices, repeated destruction, near-wrap retirement, chunk boundaries, failed moves and teardown. Compare seeded churn against a simple test-only map after every operation for all three budgets. Report the seed and first differing operation on failure.

Run the baseline in docs/e3/STATUS.md, update the E3-02 row and append a dated entry with changed files, commands, results, open checks and the next action.
