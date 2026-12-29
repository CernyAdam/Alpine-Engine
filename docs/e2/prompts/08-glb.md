# E2-08 · Cook a validated rigid GLB chair fixture

Work in the existing Alpine Engine Git root. Execute E2-08 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-07 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/05-content.md, the transform contract in docs/engine/04-scenes.md and the E2-07 material subset. Produce an engine-owned fixture and a bounded offline importer. No game checkout, GPU, editor, asset database or production streaming system is needed.

1. Generate a small original glTF 2.0 GLB chair with distinguishable front and back, asymmetric embedded texture, indexed submeshes, a parent and named attachment node. Record source recipe, rights, stable asset and slot IDs and known bounds and anchor coordinates. Validate the source with the Khronos validator and record the actual result.
2. Document and implement the rigid subset needed by the fixture. Handle embedded buffers and images, accessor offsets and strides, triangle indices, positions, normals, UVs, tangents as needed, node transforms and metallic/roughness material slots. Normalize once to Alpine units, axes and matrix conventions. Preserve generic named sockets. Keep chair semantics out of the importer.
3. Bound input size, decoded dimensions, allocation, hierarchy traversal and worker duration. Validate ranges with checked arithmetic before reading or allocating. Reject truncation, invalid indices, cycles, nonfinite values, external references, unsupported required extensions and out-of-profile features. Report skipped optional extensions and point errors to the offending field.
4. Emit versioned CPU-readable mesh, texture, material and node data plus a deterministic manifest. Separate stable IDs from content hashes. Stage complete outputs in ignored storage, keep the last valid cook on failure and leave raw import tooling out of the player.

Cook twice from empty caches, including a path with spaces and accents. Compare normalized manifests and payloads on one toolchain. Load the cooked fixture without SDL and check geometry counts, bounds, slots and socket transforms against known values. Exercise malformed fixtures and failed publication. Document commands, supported features and limits for E2-09.

Run the baseline in docs/e2/STATUS.md, update the E2-08 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
