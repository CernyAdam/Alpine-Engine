# E4-06 · Preserve two chair overrides across rename and reparent

Work in the existing Alpine Engine Git root. Execute E4-06 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-05 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/04-scenes.md, 10-editing.md and A09 in 14-quality.md. Reuse the E3-09 one-level instance map, E4-02 history, E4-03 Save All and E4-05 chair assets. Build a repeatable display-free test and a portable source fixture for the desktop tasks.

1. Key sparse overrides by instance, source object, component slot and field with an expected base revision or value. Distinguish inherited, overridden, conflicting and orphaned values. Remove a redundant patch. Compare old base, local and new base on source changes. Keep conflicting edits for an explicit choice.
2. Implement revert field, preview and apply to source across all affected open documents as one undoable command, and unpack with remapped internal links. Reject cycles and unsupported nesting. Delete the E3 hinge, show the orphan, undo and compare the normalized door files.
3. Place two instances of one chair prefab on the hillside with different overrides of the same exposed field, such as two distinct material tints. Include a named support and two transformed parents. Record expected IDs, values, resolved socket targets and world-space reference points before changing the model.
4. For A09 rename the model with its sidecar, reimport the reordered sockets and reparent one instance using preserve-world. Use the E3 transform convention. Save All, clear only the disposable derived cache, recook, reopen and resolve both instances by ID. Compare both distinct overrides exactly and both world poses and anchors against independent expectations with declared tolerances.

Test an ambiguous socket remap, a singular parent, unrepresentable shear and a dependency cycle. Show that rejected operations change no source or history. Exercise an explicit preserve-local command separately. Retain the fixture recipe, commands and numeric comparison for E4-16 and the cross-OS reopen.

Run the baseline in docs/e4/STATUS.md, update the E4-06 row and append a dated entry with changed files, commands, results, open checks and the next action.
