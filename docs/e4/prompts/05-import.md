# E4-05 · Keep asset and socket identities through a chair reimport

Work in the existing Alpine Engine Git root. Execute E4-05 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-04 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/05-content.md and the identity rules in 04-scenes.md. Verify E2-08 and E2-09 and reuse their rigid GLB chair, material slots, attachment node and cooker. Integrate with E4-03 recovery and E4-04 disk checks. Keep chair-specific expectations in fixtures.

1. Index source files and tracked sidecars with stable 128-bit IDs, import settings and versions, sub-asset maps, provenance and project-relative paths. Preserve IDs on move with the sidecar. Remap owned IDs on copy. Block duplicate IDs, case and Unicode collisions and offer explicit repair for missing sidecars. Keep derived files outside source.
2. Resolve typed dependencies and report cycles and missing requirements. Fingerprint content, settings, dependencies, tool versions, schema and target. Run the existing importer in a bounded worker, stage complete outputs and check input revisions before publishing an immutable result. Coordinate index changes with document recovery.
3. Preserve socket IDs, frames, semantic types and tolerances on a compatible reimport. Provide a mapping decision when paths change ambiguously. Never silently bind to a same-named node. Expose a last valid preview and actionable diagnostics for a failed or stale import. Retire replaced resources after their readers finish.
4. Supply two versions of the E2 chair fixture with reordered nodes and a known socket correspondence plus ambiguous and malformed variants. Rename the GLB with its sidecar, reimport and verify references, normalized units, material slots and expected attachment coordinates independently of node order.

Race two jobs so the older one finishes last, cancel a worker, simulate a disk failure and reopen with an empty cache. Verify only the intended revision publishes, a failed replacement preserves the previous result and a required unresolved socket blocks Play. Record commands, identities and expected mappings for E4-06. Leave regional cooking and A15 to E5.

Run the baseline in docs/e4/STATUS.md, update the E4-05 row and append a dated entry with changed files, commands, results, open checks and the next action.
