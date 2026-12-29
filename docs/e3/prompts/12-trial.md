# E3-12 · Compare the owned store with Arch

Work in the existing Alpine Engine Git root. Execute E3-12 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4.

Read the storage experiment in docs/engine/03-ecs.md, dependency rules in 01-sdk.md, measurement protocol in 14-quality.md and ECS decision in 15-roadmap.md. Verify E3-01 through E3-10. Check the E3-11 handoff. A missing GPU capture does not prevent CPU trials. Reuse the same representative E3-07 day and E3-10 extraction.

1. Add an isolated .NET comparison tool. Verify and centrally pin a compatible Arch version, its license, dependencies and lock files in the trial. Keep Arch types out of public signatures and production packages during comparison. If unavailable, report the exact dependency failure and run the owned cases. Never substitute a simulated competitor.
2. Run the same typed operations, seeded command streams, queries, metadata, serializer, scheduler and worker settings against real storage for both candidates. Include 16, 32 and 64 KiB owned chunks. Document actual capacities, adapter costs and differences. Verify identical work counts and canonical outcomes before admitting timing data.
3. At 1,000, 40,000 and 200,000 entities measure spawn/despawn churn, stable movement, sparse queries, component set changes, queue allocation, save extraction and a full simulated day. Distinguish entity population from visitor count. Include a small known-result case. Test stale handles, metadata access, party conservation, dispatches, balances and portable state for each candidate.
4. Write docs/e3/TRIAL.md with reproducible commands, dataset versions, correctness criteria and a fixed comparison method before collecting decision runs. Specify warm-up, repeated trials, alternating order, isolated processes, timing boundaries, allocation and sustained memory measures, and how the full-day results across sizes and hosts inform the 15% rule. Keep raw samples separate by host.

Run a reduced smoke matrix and demonstrate that omitted work, a changed winner or missing metadata invalidates a result. Record real results and unrun cases. Keep inputs and a small baseline dataset under version control. Leave native measurement to E3-14 and selection to E3-15.

Run the baseline in docs/e3/STATUS.md, update the E3-12 row and append a dated entry with changed files, commands, results, open checks and the next action.
