# E3-09 · Activate a scene and preserve its hierarchy

Work in the existing Alpine Engine Git root. Execute E3-09 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-08 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/04-scenes.md and the dependency rules in 01-sdk.md. Use the E3-08 documents, E3-03 barriers and E3-05 leases. Reuse E2-06 math when present. Define any missing shared CPU conventions once in Core and record the pending GPU comparison.

1. Resolve a small source scene into a validated staging graph with typed components, CPU assets and required links. Support one level of reusable instances with a stable instance-to-source map. Reject cycles and unresolved required sockets. Allocate runtime entities, then resolve forward and cross-instance links in a second pass.
2. Keep hierarchy order independent of chunk order. Use meters, +Y up, −Z forward and row-vector scale, rotation, translation, then parent. Use precise root positions and bounded local floats. Update dirty descendants parent-first. Keep runtime activation separate from visibility, selection, collision and export flags.
3. Implement distinct preserve-local and preserve-world reparent operations. For the latter use the old world matrix times the inverse new parent world matrix. Reject cycles, singular parents or unrepresentable shear without partial changes. Test against three independently calculated points and declared tolerances.
4. Publish only a fully validated scene at a barrier. On failure release staged resources and retain the prior scene. On unload stop new work, cancel by revision, join jobs, drain leases and retire references before freeing slots. Keep independent simulation state alive when a presentation scene is retired.

Instantiate the same source twice with distinct persistent IDs. Exercise a disabled parent, a clean static subtree, reversed row order, an interrupted load, a delayed callback after unload and repeated scene swaps. Verify exact reference targets, surviving world state and zero leaked ownership. Document the activation sequence. Leave editor commands and E4 acceptance open.

Run the baseline in docs/e3/STATUS.md, update the E3-09 row and append a dated entry with changed files, commands, results, open checks and the next action.
