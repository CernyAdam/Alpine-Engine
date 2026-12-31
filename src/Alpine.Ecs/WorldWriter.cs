namespace Alpine.Ecs;

/// <summary>Applies synchronous mutations for a world with a single owner.</summary>
public sealed class WorldWriter
{
    private readonly World world;

    internal WorldWriter(World world) => this.world = world;

    public EntityReference Create(PersistentEntityId id)
    {
        lock (world.EntityGate)
        {
            world.RequireUnborrowed();
            return world.CreateEntity(id);
        }
    }

    public void SetComponent<T>(EntityReference entity, T value) where T : unmanaged
    {
        lock (world.EntityGate)
        {
            world.RequireUnborrowed();
            world.WriteComponent(entity, value);
        }
    }

    public bool RemoveComponent<T>(EntityReference entity) where T : unmanaged
    {
        lock (world.EntityGate)
        {
            world.RequireUnborrowed();
            return world.RemoveComponent<T>(entity);
        }
    }

    public void Destroy(EntityReference entity)
    {
        lock (world.EntityGate)
        {
            world.RequireUnborrowed();
            world.DestroyEntity(entity);
        }
    }

    /// <summary>Copies an entity's cold data into world ownership. An empty value releases it.</summary>
    public void SetColdData(EntityReference entity, ReadOnlySpan<byte> data)
    {
        lock (world.EntityGate)
        {
            world.RequireUnborrowed();
            world.WriteColdData(entity, data);
        }
    }
}
