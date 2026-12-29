# E4-01 · Open a scene in a widget-independent document model

Work in the existing Alpine Engine Git root. Execute E4-01 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5.

Read docs/e1/STATUS.md, docs/e2/STATUS.md, docs/e3/STATUS.md and available acceptance reports. Review docs/engine/01-sdk.md, 04-scenes.md, 09-editor.md, 10-editing.md and the E4 row of 15-roadmap.md. Check E3-01, E3-08 and E3-09 against the checkout. Identify missing inputs for the chair, renderer and player separately. Run available checks and report the earliest missing prerequisite. Keep previous handoffs intact.

1. Add the smallest testable editor/Alpine.Editor.Model boundary to Alpine.slnx using existing .NET settings and lock files. Reuse scene schemas, validators, transforms and asset metadata. Keep widgets, SDL, graphics and live world access out of the model. Check transitive dependencies in both directions. Runtime, player and Headless must work without editor assemblies.
2. Open one active source scene and a related prefab as separate documents in a project session. Track stable identity, scope, current and saved revisions, normalized content identity, disk generation and pending validation. Distinguish authored values, temporary previews, cooked data and runtime snapshots.
3. Represent ordered selection, active item, scope and selection revision using stable references. Keep pinned inspection separate. Expose read views for tests and future panels. Keep personal selection, layout, camera and shortcuts out of shared source.
4. Build a disposable project fixture from the E3 door and hinge with two instances, duplicate display names, a reference to a specific slot and an optional unknown payload. Open via the real loader, isolate two sessions and close one without disturbing the other. Keep the current document on a failed replacement.

Verify normalized source bytes and resolved references under two cultures, read-only unknown fields, rejection of an unknown required type for cooking and zero writes on open and close. Run the model tests without a display and document the fixture and dependency changes. Leave commands to E4-02.

Run the baseline in docs/e4/STATUS.md, update the E4-01 row and append a dated entry with changed files, commands, results, open checks and the next action.
