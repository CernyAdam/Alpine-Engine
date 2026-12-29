# E3-14 · Measure both stores on this computer

Work in the existing Alpine Engine Git root. Execute E3-14 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4.

Run once on native Apple Silicon macOS and once on native Windows x64. Test only the available computer. Read docs/e3/TRIAL.md, docs/e3/VERIFY.md and the storage rule in docs/engine/03-ecs.md. Verify E3-12 and E3-13. Keep code, inputs, thresholds and earlier reports unchanged. This step collects evidence before selecting a store.

1. Record OS, CPU, memory, process architecture, power and thermal conditions, .NET SDK and runtime, GC settings, worker count, build options and exact dependency versions. Identify the reviewed source including local changes and hash the trial inputs, locks and dataset. Match the other host's inputs when available.
2. Build clean optimized binaries. Run both candidates' correctness checks, including A06, party and ledger parity, editor metadata and save extraction. Record any unsupported build or rejected candidate with reproducible diagnostics. Distinguish a missing prerequisite from an implementation failure.
3. Follow the prespecified trial protocol on the same machine for Arch and all three owned chunk budgets. Cover all seven workloads at 1,000, 40,000 and 200,000 entities. Retain per-run samples, medians, spread, full-day times, work counts, allocations, collections and sustained memory. Record actual completed ticks and conserved totals. Do not extrapolate smoke results.
4. Compare like-for-like times within this host. Show each valid full-day time relative to the fastest valid time and record the memory comparison. Investigate outliers and keep failed or interrupted attempts identifiable. Preserve the reproducible baseline and raw results in ignored storage with digests. Leave the cross-host decision to E3-15.

A missing computer or unrun case remains pending. Emulation, cross-compilation and another host's timings cannot fill a measurement. A documented, reproducible candidate rejection is evidence. A skipped case without an explanation is a gap.

Write only the matching tracked report in docs/e3/evidence/trial-osx-arm64.md or trial-win-x64.md, update E3-14-Mac or E3-14-Win and append a dated entry to docs/e3/STATUS.md. Include commands, results, artifact inventory, gaps and next action. Leave the other host's record intact.
