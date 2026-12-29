# E2 · Graphics handoff record

Read the [execution guide](README.md) and [E1 handoff](../e1/STATUS.md) before starting. This file tracks actual work. Opening the deck and regenerating the documents leave these rows unchanged.

| Task | State | Evidence or blocker |
|---|---|---|
| E2-01 | Pending | E1 handoff, GPU probe and window claim |
| E2-02 | Pending | Presentation, resize and frame fences |
| E2-03 | Pending | Offline shader builds and reflection |
| E2-04 | Pending | Triangle and fenced readback |
| E2-05 | Pending | A04 live pipeline replacement |
| E2-06 | Pending | Indexed cube, depth and projection |
| E2-07 | Pending | Material sphere and texture checks |
| E2-08 | Pending | Rigid GLB cook and validation |
| E2-09 | Pending | A03 rotating chair, mirror and anchors |
| E2-10 | Pending | Lit hillside and moving instances |
| E2-11 | Pending | A05 close, loss and recreation |
| E2-12 | Pending | Self-contained desktop and headless packages |
| E2-13 | Pending | Automated and interactive verification |
| E2-14-Mac | Pending | Native osx-arm64 · Metal |
| E2-14-Win | Pending | Native win-x64 · Direct3D 12 |
| E2-15 | Pending | Graphics acceptance and binding decision |

## Recording a run

Use Pending, In progress, Blocked or Passed. Check the actual implementation before resuming. Record which E1 checks remain open and how they affect this step. Keep missing platform observations explicit even when the local implementation passes. A skipped check supplies no evidence.

For E2-01 through E2-13, run the relevant focused tests and this baseline from the Git root. Use the existing [verifier](../e1/VERIFY.md) for the full foundation check. When changing a dependency, review and refresh its lock before the locked restore.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
git diff --check
```

Record date, task, revision and local changes, OS and architecture, SDK, changed interfaces, commands, exit codes, test counts, expected and observed results, deferred checks and next action. For native runs include the actual GPU driver, format, validation mode and artifact identifiers. Keep raw logs, caches, captures and packages in ignored storage. Omit usernames, hostnames, absolute local paths and secrets from shared reports.

E2-14 writes one report per target in `docs/e2/evidence/`. Retain the matching captures and summaries for review alongside the reports. Reconcile both rows in the audit checkout. If implementation inputs change, identify the earliest affected task and repeat dependent checks on both platforms. E2-15 records the verdict in `docs/e2/ACCEPTANCE.md`.

## Session log

Append a dated entry for each run below.
