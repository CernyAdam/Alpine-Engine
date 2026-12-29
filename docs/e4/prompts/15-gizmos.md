# E4-15 · Undo a complete transform drag in one step

Work in the existing Alpine Engine Git root. Execute E4-15 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-14 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read manipulators and the command protocol in docs/engine/10-editing.md, shortcuts in 09-editor.md and A10 in 14-quality.md. Reuse E4-11 rays, E4-12 root selection and E4-14 numeric validation. Implement the scene transform tools for the chair workflow.

1. Connect select, translate, rotate and scale to the toolbar and Q, W, E and R in the focused viewport. Support local and world axes, active, center and individual pivots, typed values with units and snapping. Keep handles a consistent screen size. Exclude selected shapes from placement hits and show socket compatibility.
2. Capture initial transforms, selected roots, pivot, camera, tool options, snap basis and participating revisions on pointer-down. Compute each preview from the original capture. Show transient bounds and numeric values. Transform descendants of selected parents exactly once. Keep committed state and the recovery journal unchanged during preview.
3. Handle near-parallel axes with a signed screen-space fallback, angle wraparound with accumulated rotation and snapped angles with normalized quaternion storage. Reject zero scale, invalid transforms and unsupported shear. Require explicit confirmation for reflection. Route typed and pointer edits through the same patch validation.
4. Commit one transaction on release. Cancel on Escape, focus loss or stale targets, and handle a tool switch without leaking capture. Restore the last committed pose on cancel. Suppress no-op history and restore the active item on undo.

For A10 replay a three-second drag over 100 objects with sparse and dense pointer events. Compare final poses against independent expected transforms, then prove one undo restores all starting poses and one redo reapplies the move. Check exactly one new history entry and one committed journal transaction for the drag. Include a parent and child, snap, negative direction, scaling change and loss of focus.

Run the baseline in docs/e4/STATUS.md, update the E4-15 row and append a dated entry with changed files, commands, results, open checks and the next action.
