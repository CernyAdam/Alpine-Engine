# E3-08 scene documents

`Alpine.Scenes` is a CPU-only source format library. A `SceneDocument` holds authoring objects and versioned component fields. `SceneCatalog` indexes sources within a project and resolves declared links. `PrepareCook` derives a plan of object IDs, parent IDs and readable components after validating the source set. Live entity allocation and hierarchy activation use the [E3-09 activation contract](activation.md).

## Schema 1

The required root properties are `schema`, `projectId`, `assetId` and `objects`. E3-09 adds the optional [`instances` array](activation.md#source-and-runtime-identity). Each object has `id`, `name`, a local `parent` ID or null, and `components`. Each component has `slotId`, `type`, `version`, `required` and a JSON object of `fields`. A known schema uses positive integer field IDs spelled in decimal as property names. Component versions are positive integers independent of the document version. The `required` component flag controls whether a cook can omit the component when its schema is unavailable.

| Identity | Scope and rule |
|---|---|
| `ProjectId` | Stable project namespace shared by the root and all documents in its catalog. |
| `AssetId` | 128-bit source identity. The scene header carries the ID using the same GUID representation as the E2 chair sidecar. Renaming or moving the scene preserves its asset ID. |
| `SceneObjectId` | Unique within an asset. `SourceObjectId` combines asset ID and object ID. |
| `ComponentSlotId` | Unique within an object, including when several components share a type. Append it to a source object address to resolve one component. |
| `SceneInstanceId` | Scoped to the containing scene. `SceneInstanceAddress` combines an instance ID, source object ID and optional component slot. E3-09 resolves this address in an activated scene. |

IDs are nonempty GUIDs in hyphenated D format. A source link is an object containing `assetId`, `objectId` and, for a component link, `slotId`. A field can require a particular component type. Required links must resolve before save or cook. Optional links can be absent, null or unresolved, and a resolved link must satisfy the declared target type. Object names and file paths are authoring metadata. Runtime entity handles and storage offsets belong to their own representations.

`Read` validates the source structure, field values and required local links. Load the external documents independently, then pass the complete source set to `Validate`, `Normalize`, `Save` or `PrepareCook`. The catalog rejects a duplicate asset ID before resolving any links. `Save` validates and normalizes in memory, then flushes a temporary sibling file and replaces the destination. A validation failure leaves the existing destination bytes intact.

`Copy` keeps the project ID, allocates a fresh asset ID and fresh object and slot IDs, then remaps local parents and declared internal links together. It preserves external links, including links to external objects with the same local ID as a copied object. Copy requires a registered schema for every copied component so that it can identify the links to remap.

## Normalization and limits

The writer emits UTF-8 without a BOM, using invariant JSON numbers and LF line endings. Envelope properties have a fixed order. Objects and components sort by GUID, and known fields sort by numeric field ID. Numbers and vectors use finite binary64 values, with signed zero written as zero. Integers use signed 64-bit values. Quaternions store `[x,y,z,w]`. The reader rejects zero rotations and normalizes nonzero rotations to a unit norm within binary64 tolerance. It preserves values with squared length within 1e-14 of one and picks the sign with positive `w`, then positive first nonzero axis when `w` is zero.

| Limit | Value |
|---|---:|
| Document size, including normalized output | 1,048,576 bytes |
| JSON nesting | 32 levels |
| Objects per scene | 4,096 |
| Component slots per object | 64 |
| Fields per known component schema | 128 |
| Display name and known string field | 256 and 4,096 UTF-16 code units, respectively |
| Component type key | 128 ASCII characters from `a-z`, `0-9`, `.`, `-` and `_` |
| Opaque field object | 65,536 UTF-8 bytes |

Duplicate JSON properties, including escaped spellings of the same name, fail validation. The reader also rejects duplicate authored IDs within their scopes, invalid UTF-8, unsupported document versions, invalid numbers and undeclared fields in a known schema version. Diagnostics identify the object, slot and field when those IDs are available.

An unavailable type or exact version retains its original field object as a read-only JSON payload, including property order, escapes and numeric spelling. The payload still has to satisfy the JSON, size, duplicate-property and finite-number checks. Optional opaque components stay in source through unrelated edits and are omitted from the cook plan. A required opaque component or a required link to an omitted slot blocks cooking.

## Gallery fixture

The [gallery door](examples/scenes/gallery-door.json) has two children called Pivot. One child has two hinge slots. A door link selects the second slot, and a separate link targets the [external stop](examples/scenes/gallery-anchor.json) by its distinct asset ID. The fixture renames and reorders the source, moves its file, copies the asset and checks the resolved targets after reload. It also exercises an [unknown version](examples/scenes/unknown-component.json) and a [duplicate field](examples/scenes/duplicate-field.json).

Hinge v1 stores degrees at field 2. The registered v1-to-v2 migration converts the angle to radians at field 3 and retains the axis at field 1. The source copy keeps its IDs, and a field value outside the v2 range fails the migration with field context. Publish a successful migration to a separate file so the original remains available. The fixture binds the migrated payload to two differently named E3-01 CLR types under the same key, version and field IDs and compares their encoded payloads byte for byte.

From the Git root, run the focused fixture after locked restore and a Release build. The round-trip case runs normalize, reload and normalize under both `en-US` and `fr-FR` and compares bytes, typed values and resolved slots.

```sh
dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~SceneDocumentTests' -- RunConfiguration.TreatNoTestsAsError=true
```
