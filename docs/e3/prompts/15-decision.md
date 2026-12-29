# E3-15 · Choose one production ECS store

Work in the existing Alpine Engine Git root. Execute E3-15 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4.

Read docs/engine/03-ecs.md, the decision table in 15-roadmap.md, docs/e3/TRIAL.md and both E3-14 reports under docs/e3/evidence/. Inspect the underlying samples, versions and workload definitions. Verify the reviewed trial revision and local changes. If evidence is incomplete, record the available comparisons and precise missing runs. Keep selection open until justified.

1. Reconcile results by host, population, chunk budget and workload. Confirm both stores executed equivalent seeded work. Reject any implementation that loses a party, changes ledger results, cannot expose editor metadata or fails a supported-platform build. Investigate any other correctness discrepancy before accepting timings.
2. Apply the documented comparison method. If both pass, prefer the owned implementation when its full-day time is at most 1.15 times the fastest valid time without higher sustained memory pressure. Otherwise prefer Arch behind the public API when it wins on throughput and maintenance. Show the calculation, memory evidence and maintenance tradeoffs. Avoid pooling raw times across machines. If neither qualifies or results are inconclusive, profile the smallest failing case and identify the next experiment.
3. Write docs/e3/ECS-DECISION.md with the alternatives, exact versions, benchmark inputs, full-day and microbenchmark tables, baseline dataset, rejections, risks, chosen configuration and reproduction steps. Preserve a reproducible trial snapshot or isolated benchmark project. Distinguish measured results from untested assumptions.
4. Once justified, route all production operations through the selected store. Retire the other production path and remove unused dependencies and switches. Keep any comparison code confined to tooling. Update locks, notices and exact dependency tests. Preserve world identity, schemas, save compatibility and public APIs. Record the change from measured trial inputs to final production inputs.

Rerun the selected store's fast and full-day suites, A06–A08, the pre-decision checkpoint, dependency and package checks. Show the two genuinely different storage layouts used for A08. Verify no trial-only dependency ships. Report any work requiring new measurements. Leave E3-15 Blocked if selection or integration remains unresolved.

Run the baseline in docs/e3/STATUS.md, update the E3-15 row and append a dated entry with changed files, commands, results, open checks and the next action.
