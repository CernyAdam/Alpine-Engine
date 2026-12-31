# E3-01 world identity and component schemas

## Identity and lifetime

| Type | Allocator and scope | Invalid value | Persistence |
|---|---|---|---|
| `WorldId` | `World` assigns a fresh GUID when constructed. It identifies that live world instance. | Empty GUID | Transient |
| `LocalEntityHandle` | The world assigns a zero-based slot index and a positive generation. E3-01 allocates new slots at generation 1. | Negative index or generation 0 | Transient |
| `EntityReference` | The world pairs its identity with the local handle on creation or persistent-ID lookup. | Either part is invalid | Transient |
| `PersistentEntityId` | The caller supplies a nonempty GUID. The world enforces uniqueness among its entities. The same saved ID can identify the corresponding entity in independent worlds. | Empty GUID | May be serialized |

`IsValid` checks the value's shape. World operations check the owning world, slot and generation before accessing an entity. Serialize entity relationships as persistent IDs and resolve them in the destination world. Keep allocation of persistent IDs with the caller so an authoritative simulation can record and replay the same IDs.

Each world owns its registry, entity values, resources keyed by CLR type, per-type FIFO event queues and seeded random generator. These operations are synchronous and intended for one owner at a time. Component, resource and event values are unmanaged and passed by value. World disposal is idempotent and closes its registry. An immutable schema already obtained from a registry can be used independently of that world's lifetime. The per-world `Random` is suitable for the isolation fixture. The simulation's versioned streams and saved random state are later contracts.

## Schema and payload

Register a `ComponentSchema<T>` explicitly on each world for an unmanaged `T`. Each active key and each CLR type can appear once per world. Keys compare ordinally, require a nonblank string and should be namespaced by their module. The registration supplies a positive version, a diagnostic source name, a declared size and alignment in bytes, field metadata and explicit JSON read and write delegates. Collisions report both keys, versions, CLR types and sources. Enumerating schemas sorts by key and enumerating fields sorts by field ID.

Declared size and power-of-two alignment must match the runtime's managed layout of `T`. That layout is a storage input. The persisted identity is the component key and exact version, with payload written by its explicit codec. Codecs should be pure and use stable field IDs in the payload. A CLR rename can retain the same key, version and field IDs and read existing data through the resolved schema. `ResolveRequired` rejects an unregistered key or unsupported version. `TryResolve` lets callers detect an unavailable optional schema. Older payload versions need a reader or a migration at the document layer.

Each field has a positive ID unique within its schema, a display name and a kind. Metadata can include units, a JSON default, numeric bounds and, for an entity reference, a stable target key. Registration checks metadata consistency and owns a copy of JSON defaults. Component codecs define the actual payload representation and validation. Reference existence, applying defaults, migration execution and preserving unknown optional payloads belong to the scene and checkpoint layers.

## Dependency and verification

`Alpine.Ecs` inherits the solution's .NET 10 settings and uses the base class library. The sole new project edge is `Alpine.Tests` → `Alpine.Ecs`. The dependency checks cover the CPU project graph, ECS managed assembly and existing Headless manifest and output. The fixture uses version 1 schemas for a speed, a link carrying a persistent entity ID, and an optional marker.

From the engine Git root, after locked restore and a Release build, run the focused checks.

```sh
dotnet test Alpine.slnx --configuration Release --no-build --filter 'FullyQualifiedName~EcsContractTests|FullyQualifiedName~DependencyTests' -- RunConfiguration.TreatNoTestsAsError=true
```

Run the [E3 baseline](STATUS.md#recording-a-run) before handoff. The synchronous world operations hide the backing collections. Slot recycling and chunk layout follow in E3-02. E3-12 compares storage implementations through typed operations, and E3-15 selects the production store.
