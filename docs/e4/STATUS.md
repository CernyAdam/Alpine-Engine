# E4 · Visual editor handoff record

Read the [execution guide](README.md) and the [E1](../e1/STATUS.md), [E2](../e2/STATUS.md) and [E3](../e3/STATUS.md) handoffs. This file records actual work. Regenerating the prompt deck leaves it intact.

| Task | State | Evidence or blocker |
|---|---|---|
| E4-01 | Pending | Editor model, scene fixtures and dependency checks |
| E4-02 | Pending | Atomic commands, selection history and undo budget |
| E4-03 | Pending | A11 journal, interrupted Save All and recovery |
| E4-04 | Pending | External changes, concurrent saves and conflict resolution |
| E4-05 | Pending | Asset index, sidecars, socket mapping and reimport failures |
| E4-06 | Pending | A09 two instances, independent patches and preserve-world reparent |
| E4-07 | Pending | Widget trial, reference markers and native input procedure |
| E4-08-Mac | Pending | Widget trial on osx-arm64 · Metal |
| E4-08-Win | Pending | Widget trial on win-x64 · Direct3D 12 |
| E4-09 | Pending | Widget decision, command routing and docked workspace |
| E4-10 | Pending | Project picker, SDK lock, trust and close workflow |
| E4-11 | Pending | Docked scene rendering, camera and coordinate conversion |
| E4-12 | Pending | Hierarchy, CPU selection and A10 cycle rejection |
| E4-13 | Pending | A12 precise picking and stale readbacks |
| E4-14 | Pending | Schema inspector and A10 invalid multi-edit |
| E4-15 | Pending | Manipulators and A10 single undo |
| E4-16 | Pending | Asset browser, material assignment and A09 through the UI |
| E4-17 | Pending | Staged player launch, controls and source isolation |
| E4-18 | Pending | Automated editing loop and native verification recipes |
| E4-19-Mac | Pending | Final A09–A12, high DPI and chair project on osx-arm64 · Metal |
| E4-19-Win | Pending | Final A09–A12, high DPI and chair project on win-x64 · Direct3D 12 |
| E4-20 | Pending | Saved chair project reopened on the other operating system |
| E4-21 | Pending | Cross-host comparison and E4 acceptance |

## Recording a run

Use Pending, In progress, Blocked or Passed. Check prerequisites against the checkout and complete independent checks when an input is missing. Identify any deferred desktop checks. A skipped check supplies no evidence. Keep separate machine records when moving between hosts.

For E4-01 through E4-07 and E4-09 through E4-18, run focused checks and this baseline from the Git root. Review and refresh affected locks before the locked restore when changing dependencies. Keep the [foundation verifier](../e1/VERIFY.md) and prior milestone suites usable.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet test Alpine.slnx --configuration Release --no-build -- RunConfiguration.TreatNoTestsAsError=true
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
git diff --check
```

Append the date, task, revision and local changes, OS, architecture, SDK, changed interfaces, commands, exit codes, test counts, expected and actual results, open checks and next action. For edits record fixture, stable targets, revisions, content identities and history depth. For native runs include backend, scaling, logical and drawable sizes, input device, capture markers, timings and outstanding ownership.

## Evidence for the audit

| Step | Record | What to keep with it |
|---|---|---|
| E4-07 and E4-08 | `WIDGET-TRIAL.md`, `evidence/widgets-osx-arm64.md` and `evidence/widgets-win-x64.md` | Matched versions, native typing, clipboard, docking, keyboard, DPI and render state checks |
| E4-09 | `WIDGET-DECISION.md` | Evidence for the chosen adapter, rejected candidates and any integration changes |
| E4-18 | `VERIFY.md` | Commands, expected A09–A12 results, tolerances, input script, timing protocol and transfer format |
| E4-19 | `evidence/osx-arm64.md` and `evidence/win-x64.md` | Final inputs, desktop observations, recovery files, captures, measurements and portable source archives |
| E4-20 | `evidence/reopen-<sender>-to-<receiver>.md` | Use osx-arm64 and win-x64 for the two names. Record the shared archive digest and comparison against the sender. |
| E4-21 | `ACCEPTANCE.md` | Per-host results, exchange direction, evidence references, verdict and next action |

Paths are relative to `docs/e4/`. Keep raw logs, captures, dumps, caches and project archives in ignored storage. Reference them by relative path and digest. Omit usernames, machine names, absolute local paths, private clipboard contents and secrets. Compare implementation inputs separately from generated reports. Keep failed attempts identifiable. If inputs change, identify the earliest affected task and repeat the dependent checks.

## Session log

Append a dated entry for each run below.
