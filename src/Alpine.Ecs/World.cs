namespace Alpine.Ecs;

public sealed partial class World : IDisposable
{
    public const int DefaultChunkBudget = 32 * 1024;
    public const int MaxColdBytesPerEntity = 64 * 1024;
    public const int MaxColdBytesPerWorld = 16 * 1024 * 1024;

    private static readonly EqualityComparer<ComponentSchema[]> SignatureComparer =
        EqualityComparer<ComponentSchema[]>.Create(
            (left, right) => left.AsSpan().SequenceEqual(right),
            signature =>
            {
                var hash = new HashCode();
                foreach (var schema in signature)
                    hash.Add(schema);

                return hash.ToHashCode();
            });

    private readonly List<Location> locations = [];
    private readonly Stack<int> reusableSlots = [];
    private readonly Dictionary<PersistentEntityId, EntityReference> references = [];
    private readonly Dictionary<ComponentSchema[], Archetype> archetypes = new(SignatureComparer);
    private readonly Dictionary<int, byte[]> coldData = [];
    private readonly Dictionary<Type, object> resources = [];
    private readonly Dictionary<Type, Queue<object>> events = [];
    private readonly ChunkAllocator allocator = new();
    private readonly Archetype? emptyArchetype;
    private readonly ITrialStorage? trialStorage;
    private readonly Random random;
    private long randomDrawCount;
    private long persistentIdCursor;
    private readonly uint initialGeneration;
    private int retiredSlots;
    private int coldBytes;
    private long coldAllocations;
    private long coldReleases;
    private bool disposed;

    public World(int seed) : this(seed, DefaultChunkBudget) { }

    public World(int seed, int chunkBudget) : this(seed, chunkBudget, initialGeneration: 1) { }

    // The test fixture can reach the last two lifetimes without billions of cycles.
    internal World(int seed, int chunkBudget, uint initialGeneration, ITrialStorage? trialStorage = null)
    {
        if (chunkBudget is not (16 * 1024 or 32 * 1024 or 64 * 1024))
            throw new ArgumentOutOfRangeException(nameof(chunkBudget), "Use a 16, 32 or 64 KiB chunk budget.");

        ArgumentOutOfRangeException.ThrowIfZero(initialGeneration);
        ChunkBudget = chunkBudget;
        Seed = seed;
        this.initialGeneration = initialGeneration;
        random = new(seed);
        Components = new(EntityGate);
        Writer = new(this);
        this.trialStorage = trialStorage;
        if (trialStorage is null)
            emptyArchetype = GetArchetype([]) ?? throw CannotFitRow();
    }

    public WorldId Id { get; } = new(Guid.NewGuid());
    public ComponentRegistry Components { get; }
    public WorldWriter Writer { get; }
    public int ChunkBudget { get; }
    public int Seed { get; }
    internal object EntityGate { get; } = new();

    public EntityReference Create(PersistentEntityId id) => Writer.Create(id);

    public void SetComponent<T>(EntityReference entity, T value) where T : unmanaged =>
        Writer.SetComponent(entity, value);

    public PersistentEntityId GetPersistentId(EntityReference entity)
    {
        lock (EntityGate)
            return RequireEntity(entity).PersistentId;
    }

    public bool TryResolve(PersistentEntityId id, out EntityReference entity)
    {
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return references.TryGetValue(id, out entity);
        }
    }

    public bool TryGetComponent<T>(EntityReference entity, out T value) where T : unmanaged
    {
        lock (EntityGate)
        {
            var location = RequireEntity(entity);
            if (writing)
                throw new InvalidOperationException("Read hot component data through the active exclusive borrow.");

            var schema = Components.Get<T>();
            if (trialStorage is not null)
                return trialStorage.TryGet(entity.Local.Index, out value);

            var archetype = location.Archetype!;
            var column = archetype.FindColumn(schema);
            if (column < 0)
            {
                value = default;
                return false;
            }

            value = archetype.Read<T>(location.Chunk, location.Row, column);
            return true;
        }
    }

    /// <summary>Copies owned cold data and returns its length. An undersized destination receives no bytes.</summary>
    public bool TryCopyColdData(EntityReference entity, Span<byte> destination, out int length)
    {
        lock (EntityGate)
        {
            RequireEntity(entity);
            if (!coldData.TryGetValue(entity.Local.Index, out var buffer))
            {
                length = 0;
                return false;
            }

            length = buffer.Length;
            if (destination.Length < length)
                return false;

            buffer.CopyTo(destination);
            return true;
        }
    }

    /// <summary>Reports storage use, including cumulative allocations and releases after disposal.</summary>
    public WorldStorageStats GetStorageStats()
    {
        lock (EntityGate)
        {
            long liveChunks = 0;
            long capacity = 0;
            long occupiedBytes = 0;
            foreach (var archetype in archetypes.Values)
            {
                liveChunks += archetype.ChunkCount;
                capacity += (long)archetype.ChunkCount * archetype.ChunkCapacity;
                occupiedBytes += (long)archetype.Count * archetype.RowBytes;
            }

            return new(references.Count, archetypes.Count, liveChunks, capacity, occupiedBytes,
                liveChunks * ChunkBudget, allocator.Allocations, allocator.Releases, retiredSlots,
                coldData.Count, coldBytes, coldAllocations, coldReleases);
        }
    }

    internal ITrialStorage? TrialStorage => trialStorage;

    internal (string Signature, int Rows, int Chunks, int Live)[] OwnedLayouts() =>
        [.. archetypes.Values.Select(archetype =>
            (string.Join("+", archetype.Signature.Select(schema => schema.ValueType.Name).Order(StringComparer.Ordinal)),
                archetype.ChunkCapacity, archetype.ChunkCount, archetype.Count))];

    internal EntityReference CreateEntity(PersistentEntityId id)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!id.IsValid)
            throw new ArgumentException("Supply a nonempty persistent entity ID.", nameof(id));
        if (references.ContainsKey(id))
            throw new ArgumentException($"Persistent entity ID '{id.Value}' already exists in this world.", nameof(id));

        var reuse = reusableSlots.TryPeek(out var index);
        if (!reuse)
        {
            index = locations.Count;
            locations.EnsureCapacity(checked(index + 1));
        }

        references.EnsureCapacity(checked(references.Count + 1));
        var generation = reuse ? locations[index].Generation : initialGeneration;
        trialStorage?.Create(index);
        var (chunk, row) = emptyArchetype?.Add(index) ?? (0, 0);
        var location = new Location(generation, emptyArchetype, chunk, row, id);
        if (reuse)
        {
            reusableSlots.Pop();
            locations[index] = location;
        }
        else
        {
            locations.Add(location);
        }

        var reference = new EntityReference(Id, new(index, generation));
        references.Add(id, reference);
        entitiesCreated++;
        return reference;
    }

    internal void WriteComponent<T>(EntityReference entity, T value) where T : unmanaged
    {
        var location = RequireEntity(entity);
        if (!TryWriteComponent(entity, location, Components.Get<T>(), value))
            throw CannotFitRow();
    }

    private bool TryWriteComponent<T>(EntityReference entity, Location location, ComponentSchema schema, T value)
        where T : unmanaged
    {
        if (trialStorage is not null)
        {
            if (trialStorage.Set(entity.Local.Index, value))
                componentAdds++;
            return true;
        }

        var column = location.Archetype!.FindColumn(schema);
        if (column < 0)
        {
            var destination = GetTransition(location.Archetype, schema, add: true);
            if (destination is null)
                return false;

            location = Move(entity.Local.Index, location, destination);
            column = destination.FindColumn(schema);
            componentAdds++;
        }

        location.Archetype!.Write(location.Chunk, location.Row, column, value);
        return true;
    }

    internal bool RemoveComponent<T>(EntityReference entity) where T : unmanaged
    {
        var location = RequireEntity(entity);
        return RemoveComponent(entity, location, Components.Get<T>());
    }

    private bool RemoveComponent(EntityReference entity, Location location, ComponentSchema schema)
    {
        if (trialStorage is not null)
        {
            if (!trialStorage.Remove(entity.Local.Index, schema.ValueType))
                return false;
            componentRemoves++;
            return true;
        }

        if (location.Archetype!.FindColumn(schema) < 0)
            return false;

        var destination = GetTransition(location.Archetype, schema, add: false) ?? throw CannotFitRow();
        Move(entity.Local.Index, location, destination);
        componentRemoves++;
        return true;
    }

    internal void DestroyEntity(EntityReference entity)
    {
        var location = RequireEntity(entity);
        var index = entity.Local.Index;
        var retire = location.Generation == uint.MaxValue;
        if (!retire)
            reusableSlots.EnsureCapacity(checked(reusableSlots.Count + 1));

        if (trialStorage is null)
            RemoveRow(location);
        else
            trialStorage.Destroy(index);
        references.Remove(location.PersistentId);
        ReleaseColdData(index);

        if (retire)
        {
            locations[index] = default;
            retiredSlots++;
        }
        else
        {
            locations[index] = new(location.Generation + 1, null, 0, 0, default);
            reusableSlots.Push(index);
        }

        entitiesDestroyed++;
    }

    internal void WriteColdData(EntityReference entity, ReadOnlySpan<byte> data)
    {
        RequireEntity(entity);
        var index = entity.Local.Index;
        if (data.IsEmpty)
        {
            ReleaseColdData(index);
            return;
        }

        coldData.TryGetValue(index, out var previous);
        var retainedBytes = coldBytes - (previous?.Length ?? 0);
        if (data.Length > MaxColdBytesPerEntity || data.Length > MaxColdBytesPerWorld - retainedBytes)
            throw new ArgumentOutOfRangeException(nameof(data), "The entity or world cold data limit would be exceeded.");

        coldData[index] = data.ToArray();
        coldBytes = retainedBytes + data.Length;
        coldAllocations++;
        if (previous is not null)
            coldReleases++;
    }

    public bool HasResource(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        ObjectDisposedException.ThrowIf(disposed, this);
        return resources.ContainsKey(type);
    }

    public void SetResource<T>(T value) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        resources[typeof(T)] = value;
    }

    public bool TryGetResource<T>(out T value) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return TryGetValue(resources, out value);
    }

    public void Publish<T>(T value) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!events.TryGetValue(typeof(T), out var queue))
            events.Add(typeof(T), queue = new());

        queue.Enqueue(value);
    }

    public bool TryTakeEvent<T>(out T value) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (events.TryGetValue(typeof(T), out var queue) && queue.TryDequeue(out var item))
        {
            value = (T)item;
            return true;
        }

        value = default;
        return false;
    }

    public int NextRandom()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var nextCount = checked(randomDrawCount + 1);
        var result = random.Next();
        randomDrawCount = nextCount;
        return result;
    }

    public void Dispose()
    {
        lock (EntityGate)
        {
            if (disposed)
                return;

            RequireUnborrowed();
            disposed = true;
            ClosePendingBuffers(cancel: true);
            Components.Close();
            trialStorage?.Dispose();
            foreach (var archetype in archetypes.Values)
                archetype.ReleaseChunks();

            queries.Clear();
            archetypes.Clear();
            locations.Clear();
            reusableSlots.Clear();
            retiredSlots = 0;
            references.Clear();
            coldReleases += coldData.Count;
            coldData.Clear();
            coldBytes = 0;
            resources.Clear();
            events.Clear();
        }
    }

    private Location RequireEntity(EntityReference entity)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (TryFindLocation(entity, out var location))
            return location;

        throw new ArgumentException("The reference does not identify a live entity in this world.", nameof(entity));
    }

    private bool TryFindLocation(EntityReference entity, out Location location)
    {
        if (entity.World == Id && (uint)entity.Local.Index < (uint)locations.Count)
        {
            location = locations[entity.Local.Index];
            if (location.PersistentId.IsValid && location.Generation == entity.Local.Generation)
                return true;
        }

        location = default;
        return false;
    }

    private Archetype? GetArchetype(ComponentSchema[] signature)
    {
        if (archetypes.TryGetValue(signature, out var archetype))
            return archetype;

        var layout = new ChunkLayout(signature, ChunkBudget, requireCapacity: false);
        if (layout.Capacity == 0)
            return null;

        archetype = new(signature, layout, allocator);
        archetypes.Add(signature, archetype);
        return archetype;
    }

    private Archetype? GetTransition(Archetype source, ComponentSchema schema, bool add)
    {
        if (source.Transitions.TryGetValue(schema, out var destination))
            return destination;

        var signature = add
            ? source.Signature.Append(schema).OrderBy(item => item.Key, StringComparer.Ordinal).ToArray()
            : source.Signature.Where(item => item != schema).ToArray();
        destination = GetArchetype(signature);
        if (destination is not null)
            source.Transitions.Add(schema, destination);
        return destination;
    }

    private InvalidOperationException CannotFitRow() =>
        new($"The component set cannot fit one row in a {ChunkBudget}-byte chunk.");

    private Location Move(int index, Location source, Archetype destination)
    {
        var (chunk, row) = destination.Add(index);
        source.Archetype!.CopySharedTo(source.Chunk, source.Row, destination, chunk, row);
        RemoveRow(source);
        var updated = source with { Archetype = destination, Chunk = chunk, Row = row };
        locations[index] = updated;
        return updated;
    }

    private void RemoveRow(Location source)
    {
        var movedIndex = source.Archetype!.Remove(source.Chunk, source.Row);
        if (movedIndex >= 0)
            locations[movedIndex] = locations[movedIndex] with { Chunk = source.Chunk, Row = source.Row };
    }

    private void ReleaseColdData(int index)
    {
        if (coldData.Remove(index, out var buffer))
        {
            coldBytes -= buffer.Length;
            coldReleases++;
        }
    }

    private static bool TryGetValue<T>(Dictionary<Type, object> values, out T value) where T : unmanaged
    {
        if (values.TryGetValue(typeof(T), out var item))
        {
            value = (T)item;
            return true;
        }

        value = default;
        return false;
    }

    private readonly record struct Location(uint Generation, Archetype? Archetype, int Chunk, int Row,
        PersistentEntityId PersistentId);
}
