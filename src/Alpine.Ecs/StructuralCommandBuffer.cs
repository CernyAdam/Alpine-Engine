namespace Alpine.Ecs;

public readonly record struct StructuralWorkKey(int System, int Work);

/// <summary>Identifies a pending create within the buffer that recorded it.</summary>
public readonly record struct DeferredEntity
{
    internal DeferredEntity(WorldId world, object buffer, int sequence)
    {
        World = world;
        Buffer = buffer;
        Sequence = sequence;
    }

    internal WorldId World { get; }
    internal object? Buffer { get; }
    internal int Sequence { get; }
}

public readonly struct StructuralTarget
{
    private StructuralTarget(EntityReference entity, DeferredEntity? token)
    {
        Entity = entity;
        Token = token;
    }

    internal EntityReference Entity { get; }
    internal DeferredEntity? Token { get; }

    public static implicit operator StructuralTarget(EntityReference entity) => new(entity, null);

    public static implicit operator StructuralTarget(DeferredEntity entity) => new(default, entity);
}

public enum StructuralCommandKind { Create, Destroy, SetComponent, RemoveComponent }

public enum StructuralOutcome
{
    Applied, NoChange, ForeignWorld, ForeignBuffer, UnresolvedToken, StaleEntity,
    InvalidPersistentId, DuplicatePersistentId, UnregisteredComponent, ComponentSetTooLarge
}

public readonly record struct StructuralCommandResult(StructuralWorkKey Key, int Sequence,
    StructuralCommandKind Kind, StructuralOutcome Outcome);

public sealed record StructuralPlayback(string Barrier, IReadOnlyList<StructuralCommandResult> Commands);

public readonly record struct WorldStructuralStats(long Created, long Destroyed, long ComponentAdds,
    long ComponentRemoves, long Barriers, long Applied, long NoChange, long Rejected, long Cancelled);

/// <summary>One logical producer's private command sequence. Submit it before playback.</summary>
public sealed class StructuralCommandBuffer
{
    private readonly World world;
    private readonly object gate = new();
    private readonly List<Command> commands = [];
    private bool closed;

    internal StructuralCommandBuffer(World world, StructuralWorkKey key)
    {
        this.world = world;
        Key = key;
    }

    public StructuralWorkKey Key { get; }
    internal object Identity { get; } = new();
    internal bool IsSubmitted { get; private set; }
    internal IReadOnlyList<Command> Commands => commands;

    public DeferredEntity Create(PersistentEntityId id) =>
        new(world.Id, Identity, Record(new(StructuralCommandKind.Create, PersistentId: id)));

    public void Destroy(StructuralTarget entity) => Record(new(StructuralCommandKind.Destroy, entity));

    public void SetComponent<T>(StructuralTarget entity, T value) where T : unmanaged =>
        Record(new(StructuralCommandKind.SetComponent, entity,
            Apply: (world, liveEntity) => world.ApplySet(liveEntity, value)));

    public void RemoveComponent<T>(StructuralTarget entity) where T : unmanaged =>
        Record(new(StructuralCommandKind.RemoveComponent, entity,
            Apply: static (world, liveEntity) => world.ApplyRemove<T>(liveEntity)));

    public void Submit() => world.Submit(this);

    /// <summary>Discards an open or submitted buffer and releases its work key.</summary>
    public bool Cancel() => world.Cancel(this);

    // Lifecycle methods run under the world lock. Recording uses only the buffer lock.
    internal void Seal()
    {
        lock (gate)
        {
            RequireRecording();
            IsSubmitted = true;
        }
    }

    internal int Close()
    {
        lock (gate)
        {
            closed = true;
            var count = commands.Count;
            commands.Clear();
            return count;
        }
    }

    private int Record(Command command)
    {
        lock (gate)
        {
            RequireRecording();
            var sequence = commands.Count;
            commands.Add(command);
            return sequence;
        }
    }

    private void RequireRecording()
    {
        if (closed || IsSubmitted)
            throw new InvalidOperationException("The command buffer is no longer recording.");
    }

    internal readonly record struct Command(StructuralCommandKind Kind, StructuralTarget Target = default,
        PersistentEntityId PersistentId = default, Func<World, EntityReference, StructuralOutcome>? Apply = null);
}
