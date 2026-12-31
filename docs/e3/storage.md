# E3-02 owned chunk storage

A world accepts a 16, 32 or 64 KiB chunk budget in bytes. The one-argument constructor currently uses 32 KiB. This default is an experiment setting for the owned prototype. E3-15 selects the production store after the matched trials.

The world groups exact component sets by their registered schema keys. Each native chunk packs an aligned slot-index column and one contiguous typed column per schema, in ordinal key order. Capacity is the largest row count that fits these columns and their alignment padding. Empty signatures use the slot-index column alone. A signature that cannot hold one row is rejected before chunk allocation. The last row of the last chunk fills any gap in its archetype and the world updates the moved entity's location. An empty chunk is released immediately. The world retains the archetype catalog and cached transitions until disposal.

`World.Writer` synchronously creates entities, writes components, adds absent components, removes present components and destroys entities. The original `World.Create` and `World.SetComponent` calls use the same writer. `TryGetComponent` and `RemoveComponent` return false for an absent registered component. Every entity operation rejects a stale or foreign reference with `ArgumentException`. Disposed worlds reject entity operations with `ObjectDisposedException`. Moves preserve shared fields and persistent IDs and acquire the destination row before changing the source. The location table increments the generation before putting an index on the reuse stack. The final generation is `uint.MaxValue`, after which the slot is retired.

`SetColdData` copies an optional byte buffer into separate world ownership and accepts an empty span to release it. Retained data is capped at 64 KiB per entity and 16 MiB per world. A failed limit check preserves the previous buffer. The buffer follows the entity across component moves and is released on replacement, destruction or world disposal. `TryCopyColdData` reports length zero for absent data. With an undersized destination it reports the required length and leaves the destination intact. Use persistent IDs for relationships that cross world lifetimes.

`GetStorageStats` reports the number of live entities, cached signatures, live chunks and their total row capacity. Occupied bytes include the live slot indices and component values. Reserved chunk bytes include alignment padding and unused rows. Cold buffers and bytes are reported separately. Allocation and release counters remain available after teardown. These counters cover chunk buffers and owned cold buffers. They exclude managed metadata, CLR and allocator overhead, and temporary copies.

After the [locked restore and builds](STATUS.md#recording-a-run), run the storage fixture in both configurations. Detailed console output and TRX include the A06 generations and seeded churn totals.

```sh
for configuration in Debug Release; do
  dotnet test Alpine.slnx --configuration "$configuration" --no-build \
    --filter 'FullyQualifiedName~EcsStorageTests' \
    --logger 'console;verbosity=detailed' -- RunConfiguration.TreatNoTestsAsError=true
done
```
