# E3-16 · Verify the selected store and moving carriers

Work in the existing Alpine Engine Git root. Execute E3-16 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4.

Run once on physical Apple Silicon macOS with Metal and once on physical Windows x64 with Direct3D 12. Test only this computer. Read docs/e3/VERIFY.md, docs/e3/ECS-DECISION.md and A06–A08 in docs/engine/14-quality.md. Verify E3-11 and E3-15. Use the reviewed production implementation. Leave code, fixtures, baselines, tolerances and trial evidence unchanged.

1. Match the final source, local changes, locks, selected store, scene, seed, commands and portable checkpoint across hosts. Record OS, hardware, process architecture, memory, SDK, runtime, power mode, GPU, actual driver and display settings. Run a clean Release build, tests, dependency checks and E1 replay. Confirm Headless runs without display services.
2. For A06 record recycled index, generations, rejected accesses and unchanged replacement data. For A07 run the entire day with one and several workers. Record observed parallel work and compare ordered party and seat allocations, dispatch IDs, currency totals, event counts and checkpoints. Include the last-seat tie and closure tick.
3. For A08 load the shared portable fixture and a new local save into different chunk configurations. Record observed layout differences, resolved IDs and field comparisons. Exercise the tick-11 save through tick 20 and a mid-ride continuation. Compare future events with uninterrupted execution. Retain portable outputs for the other host.
4. Run the E3-11 desktop scene with fixed capture ticks. Compare attachments and motion before and after pause, stop and reload against CPU expectations. Record exact simulation parity with Headless, numeric pose errors, visible results, ownership at shutdown and any missing operator checks. Keep lossless captures and summaries in ignored storage with relative paths and digests.

Only complete native evidence can pass this host. Keep skipped work visible. Identify the earliest repair task on failure. Cross-publishing and hosted checks cannot replace physical desktop observations.

Write only the matching tracked report in docs/e3/evidence/osx-arm64.md or win-x64.md, update E3-16-Mac or E3-16-Win and append a dated entry to docs/e3/STATUS.md. Include reproduction commands, expected and actual results, artifact inventory, gaps and next action. Leave the other host's record intact.
