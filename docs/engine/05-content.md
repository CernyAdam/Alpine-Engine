# Import and asset cooking

A developer should be able to replace a chair model in a modeling tool, return to the editor and see the new mesh with the same project references, material overrides and attachment points. A failed reimport keeps the last successful version available.

## Data ownership

| Location | Ownership | Check into source control |
|---|---|---|
| Content and sidecars | Source scenes, imported originals, stable IDs, import settings and attribution | Yes, use large-file storage for heavy binaries where appropriate |
| Toolchain lock | Compiler, converter, import schema, shader translator and target profile versions | Yes |
| Derived cache | Immutable cooked objects, thumbnails and dependency index | No, regenerable |
| Local editor state | Window placement, selection, personal shortcuts, recent searches | No |
| Staging output | Incomplete candidate packages and import jobs | No |
| Published manifest | Build ID, content hashes, dependency list, target, tool versions and notices | Retain with release artifacts |

A sidecar records asset ID, source-relative path, importer key/version, import options, sub-asset ID mappings, provenance and any allowed redistribution restrictions. Asset paths use normalized separators and deterministic case checks. Reject names that collide across Windows and Mac, including Unicode normalization collisions. Preserve display spelling separately. A moved asset missing its sidecar gets a repair workflow, not an automatic new ID.

## Import transaction

1. **Discover.** Reconcile watcher events after a short debounce. Coalesce temporary file swaps. Re-scan on overflow. A watcher is an invalidation hint. The file snapshot is authoritative.
2. **Fingerprint.** Compute a cache key from source bytes, normalized import settings, ordered dependency fingerprints, tool versions, platform, quality tier and output schema. Keep stable asset identity separate from the content hash.
3. **Analyze.** Build a typed dependency graph. A material references textures and a shader layout. A scene references models, material overrides and prefabs. Report cycles with the dependency path. Distinguish required and optional references.
4. **Transform.** Launch an isolated worker with bounded input size, memory, duration and output. Decode, normalize coordinates, generate derived data, validate and serialize to staging. Return structured warnings linked to a source primitive or field.
5. **Publish.** Check that every source revision still matches. Install immutable outputs and atomically update the asset index. If a newer reimport started, discard the stale result. Notify dependents once.
6. **Reload.** Prepare replacement handles, swap at a frame barrier, invalidate inspector previews and retire old GPU resources only after completion. Preserve the old working resource and flag it stale when the new one cannot bind.
7. **Clean.** Retain pinned build manifests and recently used revisions. A cache cleanup deletes only unreferenced derived objects after checking active readers. Deleting the cache must never delete source art.

## Initial interchange profiles

Use the [Khronos glTF 2.0 specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html) and the [Khronos validator](https://github.com/KhronosGroup/glTF-Validator) for the initial model pipeline. Start with GLB, rigid nodes and metallic/roughness materials. Add skins, clips and external-buffer glTF only after the rigid path is reliable. Reject unsupported required extensions explicitly. A skipped optional extension appears in the report.

| Source | Normalization | Derived outputs and checks |
|---|---|---|
| Mesh | Meters, Y up, consistent handedness, normalized normals and tangents | Indexed vertex streams, bounds, submesh ranges, LODs, material slots and collision proxy. Reject invalid indices and nonfinite positions. |
| Material | Stable slot IDs, linear coefficients, explicit alpha and sidedness | Parameter layout, fallback textures, render classification and pipeline variants |
| Texture | Color and emissive maps in sRGB, normal and scalar channels linear | Mip chain, channel swizzle, platform format, preview and byte estimate. Preserve alpha coverage for foliage. |
| Skeleton and clip | Validate joint hierarchy, bind transforms, sample times and channel sizes | Compressed local keys with error report, events and optional root motion |
| Sound | Declared sample rate, channels, duration, loop tags and loudness metadata | Buffered short effects or streamable long audio, with byte and decode budgets |
| Terrain | Metric datum, scale, raw source recipe and border ownership | Tiled heights, conservative bounds, error levels, masks and optional collision data |
| Shader | HLSL, explicit entry, resource schema and target | Compiled artifact, resource layout, build log and used permutation set |
| Scene or prefab | Stable object IDs, validated fields and external asset references | Compact component pages, activation order, external dependencies and version table |

An artist marks named sockets using exported transform nodes or editor-authored sidecar records. Store slot, coordinate frame, semantic type and tolerance. Show ambiguity when a reimport changes node paths. Require explicit mapping if two source nodes qualify. For a lift, the game extension requires attachment, passenger and clearance points. The generic importer sees typed sockets and does not infer a chair from a filename.

## Packaging and memory

Build a dependency closure from selected entry scenes and explicitly declared dynamic assets. Fail when a script-only lookup has no registry entry. Separate always-resident metadata, startup assets, streaming cells and language packs. Emit a sorted directory with key, type, schema, offset, stored size, expanded size, alignment and integrity value. Store chunks separately for random access, with compression decided per type. Reusing an asset in 500 placements adds 500 lightweight references rather than 500 mesh copies.

Provide a reference-counted handle with states absent, queued, reading, decoded, uploading, ready, stale, failed and retiring. Cache requests by ID, revision, target and quality. Merge simultaneous requests. A low-resolution texture may appear early. Required collision data cannot be replaced with a visual placeholder. Every asset carries a retention reason such as visible, selected, needed by physics, in transit or pinned by a document.

## Reproducibility tests

Cook an identical project twice in empty caches. Compare normalized manifests and payloads on the same toolchain. Do not expect equivalent GPU binaries from different compilers or targets. Modify one texture. Verify that only its derived objects and affected dependencies change. Restore it and require a cache hit. Kill a worker during publication, restart, and verify either the complete old revision or the complete new one. Test missing dependencies, a malformed GLB, paths with spaces and accents, renamed sockets and a disk-full failure.
