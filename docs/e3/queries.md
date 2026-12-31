# E3-03 query borrows and structural playback

`World.Query` accepts required, optional and excluded sets of registered component types. The sets must be disjoint. Equivalent sets share one query plan per world regardless of input order or duplicates. Required components must all be present and excluded components must all be absent. Optional components affect column access. `TryGetColumn<T>` returns false for an absent optional component and rejects types outside the required and optional sets.

The plan caches matching archetypes and refreshes on its first borrow and on the next borrow after the archetype catalog grows. Iteration resolves each matching archetype's current chunks. Empty archetypes remain cached and yield no chunks until repopulated. Value changes, chunk allocation and release, and moves between known archetypes leave matches valid. Use `GetEntity(row)` for a world-qualified handle and persistent IDs for stable comparisons. Chunk and row order may change.

`BorrowRead` supports concurrent readers. `BorrowWrite` grants exclusive access across the world's component storage. Acquire, use and dispose a borrow on the same thread. Columns carry the borrow and expose checked by-value indexing. A read borrow rejects writes. Immediate entity mutations, playback and world disposal fail while any borrow is live. Held columns and iterators reject use after release and report a structural barrier after playback in both Debug and Release. Update transient fields such as occupied through a write borrow.

Create one `StructuralCommandBuffer` per logical producer and supply a unique pending `StructuralWorkKey`. The producer records its local sequence and calls `Submit` when finished. Call `Cancel` to discard an open or submitted buffer before playback. The world owner calls `Playback` with a barrier name after consumers finish and every pending buffer has been submitted or cancelled. A call rejected for a live borrow or unfinished buffer leaves the pending commands available to retry.

Playback orders commands by ascending system key, work key and zero-based local sequence. A successful create makes its token available to later commands in the same buffer. To resolve the created entity after playback, use its persistent ID. Each command validates its target at application time, including world and generation. A set updates an existing value or adds an absent component. Later successful edits see the earlier results. Removing an absent component reports `NoChange`. Destroying an entity invalidates its old reference and any token that resolved to it, including after reuse of its slot or persistent ID.

The playback receipt lists outcomes in application order. Foreign handles or tokens, tokens from other buffers, tokens whose create failed, stale generations, invalid or duplicate persistent IDs, unregistered components, and signatures too large for the chunk budget produce per-command outcomes. Valid commands continue after those rejections. An unexpected runtime exception propagates, preserves completed edits and closes the batch so previously applied commands cannot be replayed. World disposal cancels pending commands and releases chunk storage.

`GetQueryStats` reports cached plans and cumulative refreshes. `GetStructuralStats` counts explicit creates and destroys, component additions and removals, barriers, and deferred outcomes. Destroy counts as one structural operation. In-place writes and rejected commands leave the entity topology counters unchanged. Explicit cancellation and disposal count the commands discarded.

After the [locked restore and builds](STATUS.md#recording-a-run), run the query fixture and A06 in both configurations.

```sh
for configuration in Debug Release; do
  dotnet test Alpine.slnx --configuration "$configuration" --no-build \
    --filter 'FullyQualifiedName~EcsQueryTests|FullyQualifiedName~EcsStorageTests' \
    --logger 'console;verbosity=detailed' -- RunConfiguration.TreatNoTestsAsError=true
done
```
