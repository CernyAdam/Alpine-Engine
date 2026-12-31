namespace Alpine.Ecs;

public sealed class World(int seed) : IDisposable
{
    private readonly List<Entity> entities = [];
    private readonly Dictionary<PersistentEntityId, EntityReference> references = [];
    private readonly Dictionary<Type, object> resources = [];
    private readonly Dictionary<Type, Queue<object>> events = [];
    private readonly Random random = new(seed);
    private bool disposed;

    public WorldId Id { get; } = new(Guid.NewGuid());
    public ComponentRegistry Components { get; } = new();

    public EntityReference Create(PersistentEntityId id)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!id.IsValid)
            throw new ArgumentException("Supply a nonempty persistent entity ID.", nameof(id));

        var reference = new EntityReference(Id, new(entities.Count, 1));
        if (!references.TryAdd(id, reference))
            throw new ArgumentException($"Persistent entity ID '{id.Value}' already exists in this world.", nameof(id));

        entities.Add(new(id));
        return reference;
    }

    public PersistentEntityId GetPersistentId(EntityReference entity) => RequireEntity(entity).Id;

    public bool TryResolve(PersistentEntityId id, out EntityReference entity)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return references.TryGetValue(id, out entity);
    }

    public void SetComponent<T>(EntityReference entity, T value) where T : unmanaged
    {
        var target = RequireEntity(entity);
        Components.Get<T>();
        target.Components[typeof(T)] = value;
    }

    public bool TryGetComponent<T>(EntityReference entity, out T value) where T : unmanaged
    {
        var target = RequireEntity(entity);
        Components.Get<T>();
        return TryGetValue(target.Components, out value);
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
        return random.Next();
    }

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        Components.Close();
        entities.Clear();
        references.Clear();
        resources.Clear();
        events.Clear();
    }

    private Entity RequireEntity(EntityReference entity)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (entity.World != Id || entity.Local.Generation != 1 ||
            (uint)entity.Local.Index >= (uint)entities.Count)
            throw new ArgumentException("The reference does not identify a live entity in this world.", nameof(entity));

        return entities[entity.Local.Index];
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

    private sealed class Entity(PersistentEntityId id)
    {
        public PersistentEntityId Id { get; } = id;
        public Dictionary<Type, object> Components { get; } = [];
    }
}
