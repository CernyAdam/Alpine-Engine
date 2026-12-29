# E4-14 · Edit typed fields without partial multi-edits

Work in the existing Alpine Engine Git root. Execute E4-14 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-13 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the schema contract in docs/engine/04-scenes.md and inspector behavior in 09-editor.md and 10-editing.md. Use E3 descriptors, E4-02 commands, E4-06 overrides and shared selection. Cover the multi-edit portion of A10 in 14-quality.md.

1. Build searchable component groups from stable field metadata. Show descriptions, units, bounds, defaults, explicit unset, mixed and read-only states. Preserve unknown payloads in a read-only view. Support pinning, reference picking by stable ID, dependency navigation and copy path.
2. Show only common fields for multiple targets. Edit one axis without overwriting the others and support relative adjustments that preserve offsets. Convert displayed degrees to the established rotation representation. Parse typed units and locale input while preserving invariant source serialization.
3. Keep incomplete or invalid input visible with a field-level reason and failing object. Distinguish preview, explicit commit and cancel. Respect composition, text undo and application shortcuts. Prevent focus changes, selection updates or tab switches from silently applying invalid values. Validate all targets together and offer selecting compatible objects as a distinct action.
4. Mark inherited, overridden, conflicting and orphaned values. Connect reset, revert, apply to source with affected-instance preview and compatible component paste to ordinary commands. Recheck revisions at commit. Keep a pinned asset stable when scene selection changes.

For A10 select objects with different allowed ranges and make only the last target reject an edit. Verify zero changes to values, revisions, dirty flags and history. Then apply a valid edit, undo and redo once each. Test two cultures, a missing reference, invalid paste and an incoming source change while typing. Compare inspector, hierarchy, viewport and reopened document values.

Run the baseline in docs/e4/STATUS.md, update the E4-14 row and append a dated entry with changed files, commands, results, open checks and the next action.
