# E2-13 · Automate graphics verification and evidence collection

Work in the existing Alpine Engine Git root. Execute E2-13 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-12 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/e1/VERIFY.md, tools/Alpine.Verify, the E2 package recipe and docs/engine/14-quality.md. Create a reproducible verification entry point and docs/e2/VERIFY.md. Use the existing .NET tooling and preserve E1 commands, including the hosted Windows run.

1. Provide a display-free default that checks locked builds, test discovery, dependency boundaries, package consumption, reference replay and managed graphics tests. Reuse E1 results where possible. Separate tool-dependent shader and GLB cooks, packaging and opt-in native desktop runs. Report missing prerequisites and skipped checks by name. A requested suite must fail when required work cannot run.
2. Add target-specific commands for clean builds, the packaged probe, resize and restore, triangle, A03 fixtures, A04 rejection, A05 recovery and the fixed hillside sequence. Check real process architecture and requested versus actual driver. Bound child processes and cleanup. Avoid interactive prompts in CI. Keep hands-on observations separate.
3. Save redacted, machine-readable summaries in ignored per-run directories. Include source identity, target, tools, fixture hashes, sample expectations and errors, counters, ownership, timing scope and relative artifact paths with digests. Require all expected cases and capture markers. Reject stale or incomplete outputs. Compare shared inputs across targets without requiring byte-identical shader binaries or screenshots.
4. Write exact macOS and PowerShell commands, expected observations, exit codes, failure remedies, manual checks and a two-host evidence checklist. Document how to retain the captures for the audit. Keep any CI changes limited to display-free checks. Do not dispatch workflows or upload artifacts.

Run the available suites in a checkout with spaces. Demonstrate nonzero propagation for a failed command, zero tests, missing capture, wrong backend and out-of-tolerance sample using disposable inputs. Confirm timeouts terminate only owned processes. Report pass, fail and skipped counts and the exact native commands still needed.

Run the baseline in docs/e2/STATUS.md, update the E2-13 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
