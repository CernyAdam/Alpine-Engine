# E3-08 · Round-trip scene IDs and component fields

Work in the existing Alpine Engine Git root. Execute E3-08 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-07 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/04-scenes.md, the schema rules in 01-sdk.md and the format responsibilities in 13-shipping.md. Inspect E3-01 registrations and any E2 asset identifiers. Create a CPU-only scene document layer with a small independent fixture. Keep source scenes, derived data and live world state separate.

1. Define project, 128-bit asset, scene-local object, instance and component slot identities. Resolve source objects by asset and object ID. Store stable type keys, versions and field IDs. Keep display names, file paths, transient entity handles and storage offsets out of reference identity.
2. Read and write bounded, versioned UTF-8 JSON with invariant numbers, deterministic field order and normalized valid quaternions. Reject duplicates, invalid numeric values, dangling required references and unsupported document versions with object and field context. Validate before replacing a good document.
3. Preserve unknown components as read-only payloads through unrelated edits. Block cooking a required unknown type. Show a versioned field migration on a copy, including failure that leaves the input intact. Demonstrate that changing a CLR class name leaves the serialized contract stable.
4. Use a door and hinge based on the chapter example, two same-named children and a reference to a specific component slot. Reorder, rename and relocate the asset with stable IDs. Copy it with fresh owned IDs, remap internal links as one operation and preserve external targets. Detect an ambiguous duplicate before activation.

Run normalize, reload and normalize again under two cultures. Compare bytes for the same normalized source and compare typed values and resolved targets after edits. Include malformed and unknown payload fixtures. Document the schema, limits, ID rules and example command. Leave editor interaction, override editing and undo to E4.

Run the baseline in docs/e3/STATUS.md, update the E3-08 row and append a dated entry with changed files, commands, results, open checks and the next action.
