# Rigid chair cook

From the engine Git root, cook the source and verify the resulting CPU data with Python 3. The commands below were exercised with CPython 3.13.7 and zlib 1.2.12.

```sh
python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
python3 tools/Alpine.RigidCook/verify.py
```

The first command publishes `artifacts/rigid/461daa4a-9c38-4490-90a0-169a5e282520.rigid`. Use `--cache <directory>` for another destination. The verifier regenerates the source, cooks from two empty directories including `Siège des Alpes` and `Dépôt A`, and compares every ZIP member and the complete archive. Its CPU checks read the published bytes. The player has no dependency on Python, Node or the raw GLB.

## Source and independent references

The engine owns the five-box geometry and both images. The recipe builds a broad cushion, a rear backrest, two side rails and an offset upright ending at the grip. The source faces glTF +Z. The backrest and open front distinguish the two views. The 8 × 8 upholstery chart has four different quadrants. A separate 1 × 1 tangent-space normal contains RGBA8 `(128,128,255,255)`. The source sidecar records the rights grant and stable mappings. Regenerate to a scratch path with `python3 content/fixtures/chair/generate.py --out artifacts/e2-08/regenerated.glb`. [Source recipe](../../content/fixtures/chair/generate.py) · [Rights and stable IDs](../../content/fixtures/chair/chair.asset.json)

| Reference | Expected cooked value |
|---|---|
| Asset | `461daa4a-9c38-4490-90a0-169a5e282520` |
| Upholstery slot | `cccc9222-474f-4efb-8491-ddc40c907f68` · vertices 0–47, indices 0–71, 24 triangles |
| Alloy slot | `56dc7640-ec97-48ba-b9b2-7cb52d4748d2` · vertices 48–119, indices 72–179, 36 triangles |
| Hierarchy | Carrier → Body (mesh 0) → Grip |
| Body origin in world meters | `(-0.25, 0.375, 0.125)` |
| World geometry bounds at authored pose | min `(-1, 0.375, -0.375)`, max `(0.5, 2.25, 0.5)` |
| Grip socket | `42631588-60d4-462f-8db0-5d292633430a` |
| Grip origin | Body-local `(-0.125, 1.875, 0.3125)`, world `(-0.375, 2.25, 0.4375)` |
| Grip axes in world | X points +X, Y points −Z, Z points +Y |
| Front backrest face | Body-local top-left vertex 44 at `(0.75, 0.75, 0.25)`, normal −Z, tangent `(-1,0,0,-1)`, UV `(0,0)` |
| Chart quadrants, top row then bottom | sRGB bytes `(224,86,45)`, `(34,144,151)`, `(49,62,119)`, `(239,191,81)`. Alpha 255 throughout. |

Khronos glTF Validator `2.0.0-dev.3.10` reported **0 errors, 0 warnings, 1 information message and 0 hints** for the 8,744-byte GLB. The information message was `NODE_EMPTY` at `/nodes/2`, the named Grip transform. The validator counted 120 vertices, 60 triangles, two draw calls and two materials. No issues were suppressed. To repeat the independent check, unpack the pinned validator once, then run it locally.

```sh
mkdir -p artifacts/e2-08
curl -fLsS https://registry.npmjs.org/gltf-validator/-/gltf-validator-2.0.0-dev.3.10.tgz -o artifacts/e2-08/gltf-validator.tgz
echo '4e03dbdc3bc0d1342afd5d2d7ae341a7e3474502ccb872b02dbbaddaee0fdec6  artifacts/e2-08/gltf-validator.tgz' | shasum -a 256 -c -
tar -xzf artifacts/e2-08/gltf-validator.tgz -C artifacts/e2-08
node tools/Alpine.RigidCook/validate.cjs artifacts/e2-08/package content/fixtures/chair/chair.glb > artifacts/e2-08/validator.json
```

## Input profile and budgets

| Area | `alpine.rigid/1` contract |
|---|---|
| Container | One GLB 2.0 JSON chunk and one BIN chunk. One embedded buffer. The sidecar names a GLB in its own directory. Input limits are 4 MiB GLB, 128 KiB JSON, 16 KiB sidecar and 32 nested metadata levels. |
| Geometry | One rigid mesh instance, up to 32 triangle-list primitives, 256 accessors and 256 views. Every primitive has a material, indices and float32 POSITION, NORMAL, TANGENT and TEXCOORD_0. Unit, orthogonal tangent frames and a sign of ±1 are required. Index input may be unsigned 8, 16 or 32 bit. Across expanded primitives the limits are 8,192 vertices and 32,768 indices. |
| Binary ranges | Offsets are relative to the owning view or buffer. Check component alignment, element width, count, stride, declared bounds, primitive-restart values and index domain before publication. Range products use Python integers without fixed-width wraparound. Validate view extent before slicing and accessor extent before unpacking. |
| Textures | Up to eight embedded PNG images, eight samplers and 16 textures. Each image is 1–256 pixels per axis, noninterlaced RGBA8, with IHDR, one IDAT using filter 0 on each row, and IEND. Check chunk extents and CRC, then bound inflation to the declared row count and pitch. The aggregate decoded image budget is at most 2 MiB. |
| Materials | Up to 32 named slots. UV0, explicit nearest/clamp or linear/repeat samplers, OPAQUE or MASK, cutoff and double-sided are supported. Base RGB and emissive RGB use sRGB. Alpha, normal, packed roughness G / metallic B and occlusion R use linear values. Scalar factors, normal scale, occlusion strength and cutoff are in [0,1] in this profile. |
| Transforms | One scene, up to 64 reachable, uniquely named nodes and depth 16 including the root. Support finite TRS or affine decomposable matrices, including signed scales. Reject repeated children, multiple parents, singular local transforms, matrix shear and cycles. Socket names explicitly map to UUIDs in the sidecar. Unresolved slots or sockets fail the cook. |
| Unsupported inputs | External and data URIs, sparse or normalized accessors, extra vertex attributes, morph targets, skins, animation, cameras, blend alpha, other UV sets and required extensions fail with a field diagnostic. Optional extensions declared in `extensionsUsed` are skipped and listed in the manifest and CLI receipt. |

The worker has a 10-second wall-clock limit. Geometry allocation is capped at 393,216 vertex bytes and 65,536 index bytes, in addition to the bounded intermediate streams. Each job writes a complete bundle in a temporary directory on the cache volume. The publisher checks the sidecar and source hashes again under the publication lock, then uses a single atomic file replacement. A worker failure, timeout, busy publication lock or failed replacement leaves the prior bundle readable. A hard process exit can leave an unreferenced staging directory.

## Reading the cooked revision in E2-09

1. Open the `.rigid` file as a stored ZIP, e.g. with .NET `ZipArchive`. Read `manifest.json`, require schema 1, importer `alpine.rigid/1` and the expected stable asset ID. The manifest records source and sidecar hashes, rights, skipped extensions and each dependency's byte count and SHA-256. Read every member from the same open bundle and verify its recorded length and digest. The bundle hash identifies the exact published revision.
2. Read `scene.json` schema 1. Bind `vertices.f32le` as little-endian position(3), normal(3), tangent(4), UV0(2) at byte offsets 0, 12, 24 and 40, stride 48. Bind `indices.u16le` as unsigned 16-bit. Each submesh's `firstIndex` and `indexCount` are in elements. Indices already address the combined vertex buffer, so use base vertex **zero** for both draws. Resolve each `slotId` to its material.
3. Each `images[]` record names a tightly packed, top-row-first RGBA8 level 0. Pitch is width × 4 bytes. Use the encoding and sampler from the material map binding. For a missing optional map, use the matching named E2-07 neutral resource. Both authored materials are single-sided opaque. Upholstery has a chart and normal map, metallic 0 and roughness 0.875. Alloy has a normal map, base factor `(0.375, 0.4375, 0.5, 1)`, metallic 0.75 and roughness 0.375. [Material bindings and neutral resources](material-readback.md)
4. Nodes are in source index order. Resolve `parent` by index, and find the attachment by `socketId`. Each node contains 16-number local and rest-world matrices, in System.Numerics row order. The cook applies a proper 180° Y rotation `diag(-1,1,-1,1)` to positions and directions and conjugates local matrices by the same basis. Units are meters. Winding, tangent W and UVs are preserved. For a moving pose compose `local * parentWorld` in parent-first traversal. The shader adapter handles GPU matrix upload. [Engine transform contract](../engine/04-scenes.md)

| SHA-256, verified on the recorded toolchain | Value |
|---|---|
| Source GLB | `30d9c8dcbf6178d2fc4e1a8219fb2b2288d74fd8e50dd936f5523306b8562cbc` |
| Cooked manifest bytes | `3961cba9083564942724e36c1f2c28e2900f2afada9bd4219653984302921d74` |
| Complete 9,877-byte bundle | `86bcb27308471654cf5cd1463865d93227743fd296843e60ada54bfaa2ae5d9c` |
