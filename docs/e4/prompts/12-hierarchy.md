# E4-12 · Share selection between the hierarchy and scene

Work in the existing Alpine Engine Git root. Execute E4-12 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-11 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/04-scenes.md and the selection rules in 09-editor.md and 10-editing.md. Use E4-01 selection, E4-02 history, E3-09 hierarchy validation and E4-11 rays. Cover the hierarchy portion of A10 in 14-quality.md.

1. Build a virtualized hierarchy with nested rows, keyboard traversal, search, component filters, visibility and locks. Disambiguate duplicate names by path. Keep editor visibility distinct from runtime activation and export. Preserve the selection’s stable identity through filtering, row reorder and delayed mesh loads.
2. Synchronize active and ordered selection with the viewport. Support replace, toggle, hierarchy range, visible marquee and explicit through-selection. Filter locked, hidden and helper objects consistently. Select a prefab root first and require an explicit action to select a child. Keep pinned inspection independent.
3. Provide immediate CPU ray feedback against bounds and simple geometry. Highlight the chosen item, frame available bounds and explain operations disabled by missing anchors. Update the selection revision for every newer intent, including clearing selection. Provide the handoff for E4-13 precision results.
4. Route create, rename, duplicate, delete and drag-to-reparent through validated commands. Allocate fresh owned IDs and remap internal links on duplication. Default to preserve-world and offer preserve-local explicitly. Select a surviving parent after deletion. Restore the original selection and active item on undo.

Test same-named children, hidden rows, overlapping hits, selection across a reload and a parent dragged under its descendant. For A10 prove that a cycle changes zero objects, revisions or history entries. Verify a successful reparent and its inverse with world-space markers. Exercise a 10,000-object fixture and retain it for E4-18.

Run the baseline in docs/e4/STATUS.md, update the E4-12 row and append a dated entry with changed files, commands, results, open checks and the next action.
