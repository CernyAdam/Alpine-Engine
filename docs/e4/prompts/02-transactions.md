# E4-02 · Commit, undo and redo one validated edit

Work in the existing Alpine Engine Git root. Execute E4-02 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-01 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the command protocol and undo budget in docs/engine/10-editing.md and identity rules in 04-scenes.md. Use E4-01 read views. Exercise the same entry points that controls and automation will call.

1. Define versioned edit intents with command and transaction IDs, stable targets, expected revisions for all affected documents, payload and active selection. Prepare a patch on staged data. Capture before and after values, dependencies, dirty bounds and selection. Return a rejection with the failing target, field, reason and suggested fix.
2. Implement preview, cancel and commit for a field edit, a deletion and a scene plus prefab change. Acquire edit rights in stable document order, recheck every precondition and validate the combined result before publication. Publish all revisions, notifications and one history entry together. Obsolete derived work cannot publish into a later revision.
3. Validate inverse and forward patches on undo and redo. Restore selection and active item. Increase revisions even on undo, derive dirty state from saved content identity and discard redo only after a new successful branch. Show which documents an inverse affects and protect intervening changes in another document.
4. Account for retained deltas and deletion before-images within the proposed 256 MiB project budget. Keep handles and graphics resources out of history. Expose projected cost and cancel safely if an inverse cannot fit. Connect checkpoint storage in E4-03. Exercise an intentionally small budget in tests.

Test 100 targets with only the final value invalid, a revision change between prepare and commit, reversed document order and an outdated callback. Compare all document bytes, revisions, history, selection and notifications before and after rejection. Verify that preview and cancel leave no durable change and undo to a saved value clears dirty state.

Run the baseline in docs/e4/STATUS.md, update the E4-02 row and append a dated entry with changed files, commands, results, open checks and the next action.
