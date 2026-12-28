# Scenes, identity and prefabs

Keep three representations explicit. A source scene is a versioned authoring document. Cooking resolves its references into runtime data. A running world instantiates entities and can diverge from both. Stopping play discards that divergence unless an author explicitly applies a supported edit.

## Identity rules

| Key | Scope and lifetime | Survives |
|---|---|---|
| Project ID | Stable namespace in the manifest | Repository moves and checkout changes |
| Asset ID | 128-bit identifier in a tracked sidecar or native document header | Rename, move, recook, variant generation |
| Object ID | Stable authored ID unique within its scene or prefab | Reorder, reparent, component edits |
| Instance reference | Instance ID plus source object ID and component slot | Changing an instance name or moving a source node |
| Persistent world ID | Allocated by the game's world authority, serialized | Runtime creation, retirement records, save and reload |
| Entity handle | World-local index and generation | Only the current entity lifetime |
| Resource handle | Pool slot and generation with a revision | Only the current device and resource lifetime |

A reference to a source object is a pair of scene asset ID and object ID. Component slots have stable identifiers when multiples are allowed. Resolve references by ID. Display names and file paths are conveniences. Copying an asset allocates fresh owned IDs and remaps internal references in one operation. Moving a file preserves its sidecar and IDs. Ambiguous duplicate IDs block publication until resolved.

## Authoring document

Use UTF-8 JSON with invariant numbers, deterministic field order and stable component type keys. Store rotations as normalized quaternions. The inspector may show degrees. This partial example shows the source contract for a hinged door.

```json
{
  "schema": 1,
  "assetId": "d0444a8f-001a-4b23-adea-57d313154053",
  "objects": [
    {
      "id": "bedc2f80-e638-4efb-abc7-c4978b901caa",
      "name": "East Door",
      "parent": null,
      "components": [
        {
          "type": "alpine.transform",
          "version": 1,
          "value": {"position": [3,0,-6], "rotation": [0,0,0,1], "scale": [1,1,1]}
        },
        {
          "type": "gallery.hinge",
          "version": 1,
          "value": {"axis": [0,1,0], "openRadians": 1.57079633}
        }
      ]
    }
  ]
}
```

Component schemas specify stable field IDs, type, units, default, min/max, reference target, serialization rules, read-only status, inspector hint, migration and validation. Persist keys independently of CLR class names. A refactor renaming a class should have no effect on existing scenes. For unknown components, show a read-only placeholder with the original payload. Preserve it through unrelated edits. Required unknown components block cooking. Opening a document must never silently erase them.

## Transform system

Use a right-handed world with +X right, +Y up, forward −Z and meters. Define matrix conventions once in Core. With System.Numerics row-vector math, compose scale, rotation and translation in that order, then multiply by the parent world transform. The shader upload adapter converts explicitly to the declared shader convention. A test compares three non-collinear points through CPU, picking and shader paths.

Store root positions in doubles or tile-relative metric coordinates. Child-local translation, scale and orientation can use floats within bounded local scenes. Keep hierarchy lists and topology order separate from the ECS storage order. Mark affected descendants dirty after a parent edit. Process parents before children. Avoid recalculating a static forest each tick. For reparent with world pose preserved, multiply the old world matrix by the inverse new parent world matrix. Reject cycles, singular parents and decompositions with unrepresentable shear. Offer preserve-local as a separate intentional action.

Activation masks distinguish editor visibility, runtime active, selectable, collidable and export eligibility. An author hiding a roof to inspect a room must not remove it from an export. An inactive parent suppresses child simulation while preserving local settings. Terrain snapping changes the object transform through the normal command path.

## Prefabs and overrides

Begin with one level of reusable prefab instances. A source defines a rooted set of objects and exposed fields. An instance stores its own root ID, source asset ID, source revision and sparse patches keyed by source object, component slot and field. A patch stores the expected base value or revision. Never match child nodes by display name or array index.

1. Instantiate a prefab in memory using a stable instance-to-source map. Validate required references and anchor sockets. Allocate runtime handles in a second pass.
2. Editing an inherited value creates or updates an override. Returning to the base value removes redundant patches. The inspector marks inherited, overridden and conflicting values.
3. On source changes, compare old base, local override and new base. Unchanged local fields inherit. Identical edits collapse. Two different edits to the same field require an explicit choice. Preserve overrides that lost their target in an orphan list.
4. **Apply to source** previews every affected open instance and produces one reversible multi-document edit. **Revert field** removes one patch. **Unpack** converts an instance to owned objects with remapped internal references.
5. Reject dependency cycles before saving. For the first milestone, require flattening a nested authoring arrangement into an ordinary scene or one prefab. Later nesting needs instance paths, propagation limits and migration fixtures.

## Scene lifecycle

Parse and validate off the main thread. Resolve schemas, referenced assets and external scene ports into a staging graph. Allocate entities, resolve local and cross-scene links, acquire required CPU resources, activate systems in dependency order, then publish the new scene at a barrier. A failed stage releases its reservations and leaves the previous scene usable.

On unload, mark the scene retiring, prevent new deferred references, cancel jobs by revision and wait for outstanding consumers. Unregister links and input actions, dispose local physical handles, queue GPU retirement, then free entity slots. Keep persistent region systems in a separate world partition. Unloading a presentation tile cannot delete a booking or a chair passenger.

**Acceptance sequence.** Save a scene containing two copies of the gallery door. Override one hinge. Rename the source object, relocate the asset, recook and reload. Confirm only the intended instance retains its override. Delete the hinge in the source and verify the editor explains the unresolved patch. Undo and compare normalized files with the original versions.
