namespace Alpine.Ecs;

public sealed partial class World
{
    private readonly Dictionary<StructuralWorkKey, StructuralCommandBuffer> pending = [];
    private long entitiesCreated;
    private long entitiesDestroyed;
    private long componentAdds;
    private long componentRemoves;
    private long barrierCount;
    private long commandsApplied;
    private long commandsUnchanged;
    private long commandsRejected;
    private long commandsCancelled;

    /// <summary>Reserves a unique system and work key for the next structural playback.</summary>
    public StructuralCommandBuffer CreateCommandBuffer(StructuralWorkKey key)
    {
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pending.ContainsKey(key))
                throw new ArgumentException("The work key is already pending in this world.", nameof(key));

            var buffer = new StructuralCommandBuffer(this, key);
            pending.Add(key, buffer);
            return buffer;
        }
    }

    /// <summary>Applies submitted commands in system, work and local sequence order.</summary>
    public StructuralPlayback Playback(string barrier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(barrier);
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            RequireUnborrowed();
            if (pending.Values.Any(buffer => !buffer.IsSubmitted))
                throw new InvalidOperationException("Submit or cancel every pending command buffer before playback.");

            var results = new List<StructuralCommandResult>(pending.Values.Sum(buffer => buffer.Commands.Count));
            Interlocked.Increment(ref barrierCount);
            try
            {
                foreach (var buffer in pending.Values.OrderBy(buffer => (buffer.Key.System, buffer.Key.Work)))
                {
                    var resolved = new Dictionary<int, EntityReference>();
                    for (var sequence = 0; sequence < buffer.Commands.Count; sequence++)
                    {
                        var command = buffer.Commands[sequence];
                        var outcome = Apply(buffer, sequence, command, resolved);
                        results.Add(new(buffer.Key, sequence, command.Kind, outcome));
                        switch (outcome)
                        {
                            case StructuralOutcome.Applied: commandsApplied++; break;
                            case StructuralOutcome.NoChange: commandsUnchanged++; break;
                            default: commandsRejected++; break;
                        }
                    }
                }
            }
            finally
            {
                ClosePendingBuffers(cancel: false);
            }

            return new(barrier, results.AsReadOnly());
        }
    }

    public WorldStructuralStats GetStructuralStats()
    {
        lock (EntityGate)
            return new(entitiesCreated, entitiesDestroyed, componentAdds, componentRemoves, barrierCount,
                commandsApplied, commandsUnchanged, commandsRejected, commandsCancelled);
    }

    internal void Submit(StructuralCommandBuffer buffer)
    {
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (!IsPending(buffer))
                throw new InvalidOperationException("The command buffer is no longer pending.");

            buffer.Seal();
        }
    }

    internal bool Cancel(StructuralCommandBuffer buffer)
    {
        lock (EntityGate)
        {
            if (!IsPending(buffer))
                return false;

            pending.Remove(buffer.Key);
            commandsCancelled += buffer.Close();
            return true;
        }
    }

    internal StructuralOutcome ApplySet<T>(EntityReference entity, T value) where T : unmanaged
    {
        if (!Components.TryGet(typeof(T), out var schema))
            return StructuralOutcome.UnregisteredComponent;

        return TryWriteComponent(entity, RequireEntity(entity), schema, value)
            ? StructuralOutcome.Applied : StructuralOutcome.ComponentSetTooLarge;
    }

    internal StructuralOutcome ApplyRemove<T>(EntityReference entity) where T : unmanaged
    {
        if (!Components.TryGet(typeof(T), out var schema))
            return StructuralOutcome.UnregisteredComponent;

        return RemoveComponent(entity, RequireEntity(entity), schema)
            ? StructuralOutcome.Applied : StructuralOutcome.NoChange;
    }

    private StructuralOutcome Apply(StructuralCommandBuffer buffer, int sequence, StructuralCommandBuffer.Command command,
        Dictionary<int, EntityReference> resolved)
    {
        if (command.Kind == StructuralCommandKind.Create)
        {
            var id = command.PersistentId;
            if (!id.IsValid)
                return StructuralOutcome.InvalidPersistentId;
            if (references.ContainsKey(id))
                return StructuralOutcome.DuplicatePersistentId;

            resolved.Add(sequence, CreateEntity(id));
            return StructuralOutcome.Applied;
        }

        var entity = command.Target.Entity;
        if (command.Target.Token is { } token)
        {
            if (token.World != Id)
                return StructuralOutcome.ForeignWorld;
            if (token.Buffer != buffer.Identity)
                return StructuralOutcome.ForeignBuffer;
            if (!resolved.TryGetValue(token.Sequence, out entity))
                return StructuralOutcome.UnresolvedToken;
        }

        if (entity.World != Id)
            return StructuralOutcome.ForeignWorld;
        if (!TryFindLocation(entity, out _))
            return StructuralOutcome.StaleEntity;

        if (command.Kind == StructuralCommandKind.Destroy)
        {
            DestroyEntity(entity);
            return StructuralOutcome.Applied;
        }

        return command.Apply!(this, entity);
    }

    private bool IsPending(StructuralCommandBuffer buffer) =>
        pending.TryGetValue(buffer.Key, out var current) && ReferenceEquals(buffer, current);

    private void ClosePendingBuffers(bool cancel)
    {
        foreach (var buffer in pending.Values)
        {
            var count = buffer.Close();
            if (cancel)
                commandsCancelled += count;
        }

        pending.Clear();
    }
}
