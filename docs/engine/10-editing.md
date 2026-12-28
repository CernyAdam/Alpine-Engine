# Selection, edits and recovery

All changes pass through the document model. A gizmo, numeric field, plugin and test script must produce the same validated change. The editor must support a three-second drag over thousands of terrain samples with one undo step, and an interrupted save must leave a usable document.

## Selection and picking

Represent selection as ordered stable object references with one active item, selection scope and revision. Hierarchy and viewport observe that same collection. A pinned inspector has a separate explicit target. Single-click replaces, modifier-click toggles and Shift selects ranges in the hierarchy. Marquee defaults to visible objects. Provide an explicit through-selection option. Hidden, locked and helper-only objects follow separate filters. Selecting a prefab first selects its root, with a second explicit action to select a child or enter isolation.

Use a CPU ray against bounds and simple geometry for immediate feedback. Add a GPU ID pass where precise picking is needed. Encode frame-local IDs into an integer target and map them through the frame's immutable table. Convert logical pointer coordinates to physical viewport pixels with render scale, panel offsets, origin direction and high-DPI conversion. Inspector selection is authoritative only after validating object generation, camera revision, scene and request. Discard a delayed result if the user moved on. A transparent window can offer a cycle-through list.

A selected object outside the streamed area retains its identity in the hierarchy. **Frame selection** requests its bounds and a preview. Allow editing name and metadata while the mesh loads. Disable operations requiring missing anchors with a visible reason. Deleting a selection picks the nearest surviving parent after commit. Undo restores the previous selection and active object.

## Manipulators

| Tool | Proposed behavior | Special cases |
|---|---|---|
| Translate | Axis, plane and free move with local/world modes and typed distance | Near-parallel rays use a stable screen-space fallback. Preserve signed direction. |
| Rotate | Axis rings, trackball and typed angle with optional 15° snap | Use accumulated angle across wraparound and quaternion storage. Avoid Euler flips on commit. |
| Scale | Uniform or per-axis with numeric multipliers | Reject zero. Explicitly confirm reflection and flag unsupported negative collider scale. |
| Place | Snap bottom, pivot, socket, grid, surface or vertex | Ignore selected shapes in hit tests. Show compatible and incompatible sockets. |
| Multi-edit | Active pivot, selection center or individual origins | Transform selected roots once. Children of selected parents inherit exactly once. |
| Spline | Move tangent, split segment, smooth, break handle and edit left/right offsets | Preserve knot IDs where possible. Reject self-intersection when the tool requires a simple boundary. |
| Terrain | Radius, falloff, strength, target elevation and stroke preview | Include the border halo in the before-image. Preview never modifies committed samples. |

At pointer-down, capture the initial selection, transforms, pivot, tool options, camera, snap basis and participating revisions. Derive every preview from that captured state. Avoid compounding floating-point error across events. Temporarily constrain by axis or plane, type exact amounts with units and preview the transformed bounds. On focus loss cancel the drag and return to the last committed state. Screen-space handles keep consistent size at different camera distances.

## Command protocol

```text
EditIntent
  commandId, transactionId, schemaVersion, actionType
  affectedDocumentIds, expectedRevisionByDocument
  targetRefs, operationPayload, activeSelection

Prepare(intent, readView)
  → ValidatedPatch(before, after, dependencies, dirtyBounds, selectionAfter)
  → or Rejection(field, reason, suggestedFix)

Preview(patch) → transient geometry and inspector values
Commit(patch)  → new revisions, one history entry, change notifications
Undo(entry)    → validate preconditions, apply inverse, new revisions
Redo(entry)    → validate preconditions, apply forward, new revisions
```

A document revision increases even when undo restores an older value. Compute dirty state from content identity against the saved revision. Store stable references and minimal field changes, plus before-images for deletions and brush strokes. Do not retain direct pointers to components or prior graphics resources in history. A new successful command after undo discards the redo branch. A rejection or cancel does not.

A history entry owns all affected documents. Acquire document edit rights in stable ID order. Check every expected revision before modifying any. Apply changes to a staging view, validate relationships and readiness, then publish all document revisions together. Changes to derived data trigger rebuilds from that revision. If another edit invalidates it, obsolete jobs may complete but cannot publish. Avoid undoing unrelated work across tabs. Present the list of affected documents for multi-document inverses.

Start with a per-project 256 MiB undo budget. Compress large deltas or spill them to the session journal. Show estimated storage before a destructive bulk operation. If a valid inverse cannot be retained, offer a named checkpoint before continuing or cancel. An undo budget must never silently turn a reversible action into an irreversible one.

## Inspector behavior

Build controls from the schema descriptors in the [scene contract](04-scenes.md). Use labeled units, ranges, description, mixed-value indicator and explicit unset/default state. Group related fields into collapsible sections with search. Add reference pickers, a dependency jump, copy path, reset-to-inherited, copy component and paste-compatible-values commands. Custom controls must produce ordinary edit intents.

For multiple objects, display common fields. Editing a single coordinate changes only that axis. Relative operations preserve offsets. If one selected object rejects a value, show which one and leave all unchanged. Offer a filtered selection of compatible objects as a separate user action. A read-only live field displays its source system, last tick and whether an authorized debug command exists.

## Save conflicts and recovery

After every committed edit, journal the transaction ID, base content identity and patch. Flush on a bounded interval and before deactivation or play. Show the last recoverable revision separately from the last saved file. Periodically compact into a checkpoint plus later patches. Store recovery data per user and project outside source control.

For Save All, write and verify candidate documents, persist a transaction manifest with previous and proposed versions, then replace files. Mark completion only after all replacements succeed. File systems do not make a sequence of replacements atomic. On startup, inspect the manifest and finish or roll back the entire set using the retained previous versions. Block import publication until consistent. Present recovered work as a separate comparison against disk.

When an external edit appears, automatically reload a clean document after preserving selection. For a dirty one, compare saved base, disk and local values by stable ID. Merge disjoint changes. Conflicting fields offer keep local, take disk or save a separate copy. A deleted referenced object remains a visible broken reference until addressed. Test two simultaneous editors, an external rename, full storage, a crash between replacements and a stale plugin command.
