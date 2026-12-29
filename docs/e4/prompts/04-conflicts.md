# E4-04 · Resolve external changes without overwriting local work

Work in the existing Alpine Engine Git root. Execute E4-04 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-03 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/10-editing.md on save conflicts, 04-scenes.md on stable references and 05-content.md on discovery. Extend E4-03 through the document model. Keep the resolution choices usable by both the future editor and tests.

1. Treat file notifications as invalidation hints. Coalesce temporary swaps, rescan on overflow and compare actual disk generations before publishing. Recognize an editor’s own completed writes. Reconcile a relocation by stable identity. Preserve the active selection when reloading a clean document and surface missing targets.
2. For dirty documents, compare the saved base, current disk content and local edits by object, slot and field ID. Merge disjoint edits and collapse identical changes. Flag edit versus delete, incompatible parent changes and unknown payload conflicts. Show broken references with their last known targets.
3. Offer keep local, take disk, save a separate copy or cancel. Preserve both inputs until a choice succeeds. Revalidate the latest disk generation and all affected documents, update the saved base consistently and invalidate unsafe inverses. Route a merge through the same command and recovery path.
4. Coordinate two independent editor processes with a barrier between initial read and publication. Make each try to save a different change to the same base. Reject a stale replacement even when watcher events are missing. Demonstrate that a third disk edit while resolving a conflict prompts a fresh comparison.

Test edits to separate coordinates, conflicting values, an external rename, deletion of a referenced object, a stale command and cancellation during Save All. Verify the resulting files and history after a restart. Document how a user recovers each version without editing JSON.

Run the baseline in docs/e4/STATUS.md, update the E4-04 row and append a dated entry with changed files, commands, results, open checks and the next action.
