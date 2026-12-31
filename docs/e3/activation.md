# E3-09 scene activation

`Alpine.Scenes` validates and expands source documents. `Alpine.Runtime` owns the staging, presentation ECS world, hierarchy and completed views. The runtime depends on the CPU-only scene format library. Scene retirement has no ownership of the authoritative `WorldSession`.

## Source and runtime identity

Schema 1 accepts an optional `instances` array. Each entry has `id`, `sourceAssetId` and a containing-scene object ID or null in `parent`. A prefab has one root and can have any number of ordinary descendants within the scene limits. Its root attaches to the declared parent. Its descendants retain their source-local IDs. The source catalog rejects nested instances, including recursive dependencies. A source may expand to at most 4,096 live objects. Scene documents with an empty instance list retain their E3-08 serialized form.

A source reference may carry `instanceId` in addition to its asset, object and optional slot. This qualifier selects one instance declared by the referring document. Within a prefab, an unqualified reference to its own asset resolves inside the current copy. An unqualified reference to another prefab resolves when the containing scene has exactly one copy of that target. An object in the containing scene is addressed by its asset and object ID. Required targets must survive cooking and resolve to the expected slot type. Optional unavailable targets are omitted. Source copying allocates new instance IDs and remaps attachment parents and explicit links with the other owned IDs.

`SceneNodeAddress` carries the source address and any instance ID. `SceneView.Resolve` maps an instance ID, source object and optional slot to the exact runtime entity. The application supplies the persistent ID for each address when staging. IDs must be unique within the expanded scene. ECS handles also carry a world ID and generation, so resolving the same persistent ID in a replacement does not make an old handle valid there.

## Activation and retirement

1. Register the source schemas in `SceneFormat`. The built-in version 1 transform uses position, quaternion and scale in fields 1–3. The version 1 scene flags use optional booleans in fields 1–5 for runtime activity, visibility, selection, collision and export. Absent flags default to true. A schema field of kind `AssetReference` stores a stable asset UUID and declares its CPU asset type in `TargetType`.
2. Call `SceneStage.PrepareAsync` with parsed documents or a worker callback that reads them. It validates the catalog and hierarchy, expands instances, checks persistent IDs, decodes typed component values and reserves CPU assets. One reservation covers each asset and type pair per scene. A missing required reservation or cancellation releases all acquired reservations. Dispose a stage abandoned before publication.
3. Call `SceneRuntime.PublishAtBarrier` on the owner boundary. It consumes the stage, allocates a private ECS world using the E3-03 structural buffer, resolves all entity and slot links in a second pass and commits the activation barrier. The world and its first immutable view become current together. The previous revision remains available if candidate construction or publication is interrupted before that point.
4. Use `AcquireView` to pin the current revision. A view contains entities in parent-first order, plus typed components and resolved `SceneEntityLink` fields per slot. `GetAsset<T>` uses the pinned revision's reservations. Consume CPU assets within the lease lifetime. A copy of an immutable sample may be kept for comparison, with its entity handles scoped to its original world.
5. A swap or unload closes old view and job admission under the publication gate. `TryStartJob` requires the current revision. The retiring revision cancels and joins its jobs, then waits for external leases using the E3-05 completed-view pin mechanism. Retirement clears runtime links, releases CPU reservations and plays destruction before disposing the world. `LastRetirement` reports the remaining ownership after a completed drain. Release leases before calling blocking barriers on the same thread. Jobs and asset callbacks must finish without waiting for a barrier that is draining them.

The presentation caller owns asset loading through the CPU resolver and can pin a revision while extracting a view. No renderer or editor dependency is needed. Native GPU resource retirement, scene-based GPU and picking parity, and editor commands are pending. The separate E2-06 cube projection and shader-adapter checks still exercise the existing float upload convention.

## Hierarchy and precision

Hierarchy adjacency is indexed independently of ECS chunks. Local transform edits evaluate the affected subtree parent-first and publish completed results at a barrier. A rejected edit leaves the previous subtree intact. Clean branches keep their cached world poses. A fully pinned write slot delays the pending view until a later barrier. A disabled parent's runtime activity masks its descendants while preserving each node's authored flags and local activity.

Core's `WorldTransforms` and `WorldPose` share +X right, +Y up, −Z forward, meters and row-vector scale, rotation, translation, then parent. World poses keep translation in binary64 and the linear basis in `Matrix4x4`. Roots store double positions. Child offsets and all scales use floats bounded to 100,000 per axis. Rotations use unit quaternions within float precision. Core composes the linear basis with the E2-06 helper and applies it to the translation using double intermediates.

`ReparentPreserveLocal` keeps the local values within the destination representation. `ReparentPreserveWorld` computes old world times inverse new parent world in split affine form. It decomposes the result and checks reconstruction before changing hierarchy or transform data. It rejects a singular inverse, shear, a cycle, an out-of-range child offset or a result outside the recomposed basis and position tolerances. The basis check is `1e-5` per element relative to the largest element of each axis, with a `1e-6` axis-scale floor. The recomposed world position allows 5 mm error on each axis. The fixture compares three independently calculated non-collinear points within 1 mm Euclidean error at a root X of 1,000,000,000,000.125 m.

| Input point | Initial and preserve-world point, relative to root X | Preserve-local point under the alternate parent, relative to root X |
|---|---|---|
| (0, 0, 0) | (1, 17, 32) | (12, 26, 38) |
| (1, 2, 3) | (13, 19, 38) | (36, 38, 34) |
| (−2, 1, −1) | (−3, 13, 35) | (4, 32, 46) |

The initial expectations apply the witness scale `(2, 3, 4)`, a 90° turn about +Y and translation `(1, 2, 3)`, then the hall's 90° turn about +X and its world translation. The alternate parent applies uniform scale 2 and translation `(root X + 10, 22, 32)`.

## Fixture

The version 1 [hall](examples/scenes/activation-hall.json) loads two copies of the [door](examples/scenes/activation-door.json) and one [stop](examples/scenes/activation-stop.json). The hall selects distinct socket slots across the two door copies. Each door resolves its own forward socket and the stop instance. The fixture reverses source, component and instance order and verifies 12 entities, six resolved links and two distinct CPU reservations per revision at all three chunk budgets. It covers a disabled parent, a clean static branch, invalid graphs, an interrupted load, stale callbacks, pinned view backpressure and 25 successive presentation revisions while an independent simulation continues for 26 ticks.

After the [locked restore and builds](STATUS.md#recording-a-run), run the scene activation tests with the existing scene, query, scheduler and projection tests.

```sh
filter='FullyQualifiedName~SceneActivationTests|FullyQualifiedName~SceneDocumentTests|FullyQualifiedName~EcsQueryTests|FullyQualifiedName~WorldSchedulerTests|FullyQualifiedName~CubeProjectionTests|FullyQualifiedName~DependencyTests'
for configuration in Debug Release; do
  dotnet test Alpine.slnx --configuration "$configuration" --no-build --filter "$filter" \
    --logger 'console;verbosity=detailed' -- RunConfiguration.TreatNoTestsAsError=true
done
```
