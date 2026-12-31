using System.Buffers.Binary;

namespace Alpine.Ecs;

public sealed partial class World
{
    /// <summary>Reserves the next world-owned persistent ID. Caller-supplied IDs can coexist with this sequence.</summary>
    public PersistentEntityId AllocatePersistentId()
    {
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            RequireUnborrowed();
            Span<byte> bytes = stackalloc byte[16];
            "ALPINEID"u8.CopyTo(bytes);
            PersistentEntityId id;
            do
            {
                persistentIdCursor = checked(persistentIdCursor + 1);
                BinaryPrimitives.WriteInt64BigEndian(bytes[8..], persistentIdCursor);
                id = new(new Guid(bytes, bigEndian: true));
            } while (references.ContainsKey(id));

            return id;
        }
    }

    internal (long IdCursor, long RandomDraws) CheckpointCursors => (persistentIdCursor, randomDrawCount);
    internal const int MaxCheckpointRandomDraws = 1_000_000;

    internal void RestoreCheckpointCursors(long idCursor, long randomDraws)
    {
        if (idCursor < 0 || randomDraws is < 0 or > MaxCheckpointRandomDraws)
            throw new InvalidDataException("Invalid world allocator or legacy random cursor.");
        for (long draw = 0; draw < randomDraws; draw++)
            random.Next();
        (persistentIdCursor, randomDrawCount) = (idCursor, randomDraws);
    }

    internal void VisitCheckpointEntities(int maximum, Action<PersistentEntityId, EntityReference,
        ComponentSchema[], byte[]> visit)
    {
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            RequireUnborrowed();
            if (pending.Count != 0 || resources.Count != 0 || events.Values.Any(queue => queue.Count != 0))
                throw new InvalidOperationException(
                    "Checkpoint requires drained ECS buffers and domain-owned persistent resources and events.");
            if (references.Count > maximum)
                throw new InvalidOperationException("Too many checkpoint entities.");

            foreach (var (id, entity) in references.OrderBy(pair => pair.Key.Value))
            {
                var location = RequireEntity(entity);
                var signature = trialStorage?.GetSignature(entity.Local.Index, Components) ?? location.Archetype!.Signature;
                visit(id, entity, signature, coldData.GetValueOrDefault(entity.Local.Index) ?? []);
            }
        }
    }

    internal void RequireCheckpointBarrier()
    {
        lock (EntityGate)
            RequireUnborrowed();
    }

    internal (int Capacity, int Chunk, int Row) GetPlacement(EntityReference entity)
    {
        lock (EntityGate)
        {
            var location = RequireEntity(entity);
            return (location.Archetype!.ChunkCapacity, location.Chunk, location.Row);
        }
    }
}
