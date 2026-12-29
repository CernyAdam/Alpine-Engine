# E4-16 · Complete the chair workflow in the asset browser

Work in the existing Alpine Engine Git root. Execute E4-16 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-15 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/05-content.md, 09-editor.md and A09 in 14-quality.md. Connect E4-05 and E4-06 to the docked workspace, inspector and scene tools. Use the actual E2 model and limited material support. Leave advanced material tools to E6.

1. Add a content dock with folders, search, type and tag filters, bounded thumbnails, provenance, dependencies and reference users. Expose import, locate, rename, move, reimport and create prefab actions. Show queue state, safe cancellation, linked diagnostics and last valid previews. Keep input responsive while a worker runs.
2. Drag a valid asset into the viewport or a compatible inspector slot. Preview placement and commit once. Create a reusable chair prefab, assign a material, duplicate and align a second instance, then set visibly distinct overrides. Show inherited and overridden values and navigate to the correct source. Reject incompatible drops without mutation.
3. Exercise the E4-06 sequence using registered UI actions. Rename the GLB with its sidecar, reimport the reordered sockets and reparent one chair while preserving world pose. Offer explicit remapping for ambiguous sockets and repair for missing sidecars. Keep the old preview on failure and expose the reason Play is blocked.
4. Save All, close, reopen in a fresh session and compare both instances with the independent A09 reference. Check IDs, parent, material slots, overrides, world-space samples and anchors. Capture the selected object in the hierarchy, viewport and inspector. Document a repeatable workflow using only visible controls and inline hints.

Run valid and broken imports, an older worker completing last, a missing dependency and undo during thumbnail generation. Confirm no lost text input, stale publication or dirty changes from preview alone. Verify the saved project can rebuild without local thumbnails, absolute paths or editor preferences.

Run the baseline in docs/e4/STATUS.md, update the E4-16 row and append a dated entry with changed files, commands, results, open checks and the next action.
