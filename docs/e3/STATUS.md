# E3 · ECS and scenes handoff record

Read the [execution guide](README.md), [E1 handoff](../e1/STATUS.md) and [E2 handoff](../e2/STATUS.md) before starting. This file records actual work. Regenerating the deck leaves the record intact.

| Task | State | Evidence or blocker |
|---|---|---|
| E3-01 | Pending | World identity, registration and dependency checks |
| E3-02 | Pending | A06 slot reuse and generation checks |
| E3-03 | Pending | Query caching and structural barriers |
| E3-04 | Pending | Fixed ticks, pause, backlog and command retries |
| E3-05 | Pending | Phase plan, parallel jobs and view leases |
| E3-06 | Pending | Synthetic graph, revisions and closures |
| E3-07 | Pending | A07 serial and parallel seat allocation over a full day |
| E3-08 | Pending | Scene serialization, IDs and unknown payloads |
| E3-09 | Pending | Hierarchy, instances and staged activation |
| E3-10 | Pending | A08 changed chunk layout and checkpoint continuation |
| E3-11 | Pending | Headless and desktop moving carriers on the E2 hillside |
| E3-12 | Pending | Arch and owned store trial harness and baseline dataset |
| E3-13 | Pending | Automated verification and evidence collection |
| E3-14-Mac | Pending | Storage trial on osx-arm64 |
| E3-14-Win | Pending | Storage trial on win-x64 |
| E3-15 | Pending | Storage decision and one production implementation |
| E3-16-Mac | Pending | Final A06–A08 and carrier scene on osx-arm64 · Metal |
| E3-16-Win | Pending | Final A06–A08 and carrier scene on win-x64 · Direct3D 12 |
| E3-17 | Pending | Cross-host comparison and E3 acceptance |

## Recording a run

Use Pending, In progress, Blocked or Passed. Inspect the checkout before resuming. Record which prerequisites are missing and which checks can run independently. A skipped check supplies no evidence. Keep platform gaps explicit.

For E3-01 through E3-13 and E3-15, run focused checks and this baseline from the Git root. Review and refresh affected locks before the locked restore when changing dependencies. Keep the existing [foundation verifier](../e1/VERIFY.md) runnable.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
git diff --check
```

Record date, task, revision and local changes, OS and architecture, SDK, changed interfaces, commands, exit codes, test counts, expected and actual results, gaps and next action. For simulation runs include fixture version, seed, workers, storage layout, ticks, counts and any first divergence. For desktop runs include driver, capture markers, pose errors and ownership totals. Keep raw logs, traces, packages and captures in ignored storage. Omit usernames, hostnames, absolute local paths and secrets.

## Evidence for the audit

| Step | Record | What to keep with it |
|---|---|---|
| E3-12 and E3-13 | `TRIAL.md` and `VERIFY.md` | Fixed workload definitions, comparison method, baseline dataset and reproduction commands |
| E3-14 | `evidence/trial-osx-arm64.md` and `evidence/trial-win-x64.md` | Matching trial inputs, correctness checks and per-host performance and memory samples |
| E3-15 | `ECS-DECISION.md` | Selection arithmetic, rejected alternatives and changes made to integrate the chosen store |
| E3-16 | `evidence/osx-arm64.md` and `evidence/win-x64.md` | Matching production inputs, A06–A08 results, portable checkpoint, carrier captures and ownership reports |
| E3-17 | `ACCEPTANCE.md` | Requirement matrix, evidence references, verdict and next action |

Paths are relative to `docs/e3/`. Record a digest and relative location for each retained artifact. Exclude reports and generated outputs when comparing source inputs. Bring both hosts' reports and access to their artifacts to the decision and audit checkout. If implementation inputs change, identify the earliest affected task and repeat the dependent checks.

## Session log

Append a dated entry for each run below.
