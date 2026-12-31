using System.Runtime.CompilerServices;
using Alpine.Ecs;
using Arch.Core;
using Archetype = Arch.Core.Archetype;
using Chunk = Arch.Core.Chunk;
using ArchWorld = Arch.Core.World;
using AlpineRegistry = Alpine.Ecs.ComponentRegistry;

namespace Alpine.EcsTrial;

internal sealed class ArchStorage : ITrialStorage
{
    private readonly ArchWorld world = ArchWorld.Create();
    private readonly List<Entity> entities = [];
    private readonly List<int> slots = [];
    private readonly Dictionary<Archetype, ComponentSchema[]> signatures = new(ReferenceEqualityComparer.Instance);

    public void Create(int slot)
    {
        entities.EnsureCapacity(slot + 1);
        // Arch IDs and Alpine slots can recycle at different times. Both mappings use dense lists.
        var entity = world.Create(Signature.Null);
        if (slot == entities.Count)
            entities.Add(entity);
        else
            entities[slot] = entity;

        while (slots.Count <= entity.Id)
            slots.Add(-1);
        slots[entity.Id] = slot;
    }

    public void Destroy(int slot)
    {
        var entity = entities[slot];
        world.Destroy(entity);
        slots[entity.Id] = -1;
        entities[slot] = Entity.Null;
    }

    public bool TryGet<T>(int slot, out T value) where T : unmanaged => world.TryGet(entities[slot], out value);

    public bool Set<T>(int slot, T value) where T : unmanaged
    {
        var entity = entities[slot];
        if (world.Has<T>(entity))
        {
            world.Set(entity, value);
            return false;
        }

        world.Add(entity, value);
        return true;
    }

    public bool Remove(int slot, Type type)
    {
        var entity = entities[slot];
        if (!world.Has(entity, type))
            return false;

        world.Remove(entity, type);
        return true;
    }

    public ComponentSchema[] GetSignature(int slot, AlpineRegistry registry)
    {
        var archetype = world.GetArchetype(entities[slot]);
        if (!signatures.TryGetValue(archetype, out var signature))
        {
            signature = archetype.Signature.Components.ToArray().Select(type => registry.Get(type.Type))
                .OrderBy(schema => schema.Key, StringComparer.Ordinal).ToArray();
            signatures.Add(archetype, signature);
        }
        return signature;
    }

    public Func<IEnumerable<ITrialChunk>> CreateQuery(ComponentSchema[] required, ComponentSchema[] excluded)
    {
        var description = new QueryDescription(
            all: new Signature(required.Select(schema => (ComponentType)schema.ValueType).ToArray()),
            none: new Signature(excluded.Select(schema => (ComponentType)schema.ValueType).ToArray()));
        var query = world.Query(description);
        var matches = Array.Empty<Archetype>();
        var catalogSize = -1;
        return () =>
        {
            // Arch refreshes a mutable list on first enumeration after a catalog change.
            // Publish a stable archetype list before readers enumerate chunks concurrently.
            lock (query)
            {
                if (catalogSize != world.Archetypes.Count)
                {
                    var current = new List<Archetype>();
                    foreach (var archetype in query.GetArchetypeIterator())
                        current.Add(archetype);
                    matches = [.. current];
                    catalogSize = world.Archetypes.Count;
                }
                return ReadChunks(matches);
            }
        };
    }

    private IEnumerable<ITrialChunk> ReadChunks(Archetype[] matches)
    {
        foreach (var archetype in matches)
        {
            for (var index = 0; index < archetype.ChunkCount; index++)
            {
                var chunk = archetype.GetChunk(index);
                if (chunk.Count != 0)
                    yield return new ChunkView(chunk, slots);
            }
        }
    }

    internal Layout[] Layouts()
    {
        var layouts = new List<Layout>();
        foreach (var archetype in world.Archetypes.AsSpan())
        {
            var names = archetype.Signature.Components.ToArray().Select(type => type.Type.Name).Order(StringComparer.Ordinal);
            layouts.Add(new(string.Join("+", names), archetype.EntitiesPerChunk, archetype.ChunkCount,
                archetype.EntityCount, Unsafe.SizeOf<Entity>()));
        }
        return [.. layouts.OrderBy(layout => layout.Signature, StringComparer.Ordinal)];
    }

    public void Dispose() => ArchWorld.Destroy(world);

    private sealed class ChunkView(Chunk chunk, List<int> slots) : ITrialChunk
    {
        public int Count => chunk.Count;
        public int SlotAt(int row) => slots[chunk.Entity(row).Id];
        public bool Has<T>() where T : unmanaged => chunk.Has<T>();
        public T Read<T>(int row) where T : unmanaged => chunk.Get<T>(row);
        public void Write<T>(int row, T value) where T : unmanaged => chunk.Get<T>(row) = value;
    }
}

