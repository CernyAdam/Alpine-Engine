# E4-03 · Recover Save All after a real interruption

Work in the existing Alpine Engine Git root. Execute E4-03 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-02 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read Save and Close in docs/engine/09-editor.md, recovery in 10-editing.md, format ownership in 13-shipping.md and A11 in 14-quality.md. Use E4-02 transactions and the two real documents from E4-01. Confine fault injection to a disposable project and an owned child process.

1. Journal each committed transaction with its base identity, affected documents and patch in per-user project storage. Bound flush latency, flush before deactivation and Play, compact to a checkpoint plus later patches and distinguish saved from recoverable revisions. Offer a named checkpoint or cancel when undo capacity is exhausted.
2. Implement Save and Save All. Validate and normalize frozen revisions, check disk generations, stage and verify all candidates, retain verified original copies and persist a manifest of old and proposed identities before replacing any file. Recheck under exclusive publication rights. Mark completion only after durable replacement of the full set. Keep edits made after the snapshot dirty.
3. On startup, inspect unfinished manifests before opening documents, publishing imports or launching Play. Finish or roll back the entire set using validated files. Preserve originals, stop on ambiguous external changes and present recovered unsaved edits as a separate comparison. Avoid replaying an already applied transaction. Document filesystem guarantees and limits on both hosts.
4. Add a deterministic A11 fault point immediately after replacing file one and before replacing file two. Prove the child reached the mixed state, terminate it without ordinary cleanup and restart in a fresh process. Verify a complete old or new pair, working cross-references, intact original bytes and identical results on a second restart.

Exercise full storage, a failed replacement, truncated journal tail, crash during recovery and an interrupted first save. Assert no false clean state or publication from a partial set. Record transaction IDs, fault markers, before and after digests, backup locations and a repeatable command. Never interrupt a user session or fill a real disk.

Run the baseline in docs/e4/STATUS.md, update the E4-03 row and append a dated entry with changed files, commands, results, open checks and the next action.
