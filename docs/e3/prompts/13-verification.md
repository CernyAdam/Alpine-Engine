# E3-13 · Automate replay, reload and benchmark checks

Work in the existing Alpine Engine Git root. Execute E3-13 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-12 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read tools/Alpine.Verify, docs/e1/VERIFY.md, docs/e2/VERIFY.md if present, docs/e3/TRIAL.md and A06–A08 in docs/engine/14-quality.md. Build on existing verification commands. Keep earlier automation usable. Separate checks that require the trial project from those that will run on the selected production store.

1. Add a fast display-free suite covering locked Release builds, test discovery, dependency checks, the unchanged E1 replay, A06, scheduling, a short serial and parallel fixture, scene validation and an A08 round trip. Run the actual headless process without display services. Keep timing gates and physical GPU work out of ordinary CI.
2. Provide explicit commands for the full A07 day, storage matrix, final production verification and E3-11 native markers. Check actual process architecture, worker participation, workload counts, observed layout changes and required artifacts. Give each run its own ignored directory. Bound child lifetimes and clean up only owned outputs.
3. Emit redacted machine-readable summaries with input identity, revision and local changes, tool and package versions, settings, seeds, counts, expected and actual outcomes, timings, file digests and relative artifact paths. Compare discrete results exactly and transforms against declared tolerances. Reject missing or stale required evidence. Preserve separate pass, fail and skipped counts.
4. Write docs/e3/VERIFY.md with macOS and PowerShell commands, environment requirements, expected results, failure remedies and the two stages of native evidence collection. Explain how to replay the same portable checkpoint and compare results across hosts. Keep trial tools out of final player and headless outputs.

Run available suites from a path with spaces. Use disposable fixtures to show that zero tests, a wrong seat winner, unchanged layout, missing trial case, timeout and missing capture cause nonzero exits in the relevant suites. Report remaining native runs explicitly. Do not dispatch workflows or upload anything.

Run the baseline in docs/e3/STATUS.md, update the E3-13 row and append a dated entry with changed files, commands, results, open checks and the next action.
