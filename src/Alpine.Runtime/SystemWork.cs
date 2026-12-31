using System.Collections.Immutable;
using Alpine.Ecs;

namespace Alpine.Runtime;

/// <summary>Thread-affine access to the data declared by a scheduled system.</summary>
public abstract class WorldSystemAccess
{
    private readonly Thread owner = Thread.CurrentThread;
    private bool closed;
    private protected readonly World World;
    private protected readonly WorldSystem System;

    private protected WorldSystemAccess(World world, WorldSystem system)
    {
        World = world;
        System = system;
    }

    public T ReadResource<T>() where T : unmanaged
    {
        RequireDeclared(typeof(T), System.ReadResources, System.WriteResources);
        return World.TryGetResource<T>(out var value) ? value :
            throw new InvalidOperationException($"Resource '{typeof(T).FullName}' is unavailable.");
    }

    public bool TryReadComponent<T>(EntityReference entity, out T value) where T : unmanaged
    {
        RequireDeclared(typeof(T), System.ReadComponents, System.WriteComponents);
        return World.TryGetComponent(entity, out value);
    }

    public bool TryResolve(PersistentEntityId id, out EntityReference entity)
    {
        RequireActive();
        return World.TryResolve(id, out entity);
    }

    /// <summary>Visits matches with a scoped ECS read borrow. Rows are in storage order.</summary>
    public void ReadEntities<T>(Action<PersistentEntityId, EntityReference, T> visit) where T : unmanaged
    {
        RequireDeclared(typeof(T), System.ReadComponents, System.WriteComponents);
        ArgumentNullException.ThrowIfNull(visit);
        using var borrow = World.Query(required: [typeof(T)]).BorrowRead();
        foreach (var chunk in borrow)
        {
            chunk.TryGetColumn<T>(out var column);
            for (var row = 0; row < column.Count; row++)
            {
                var entity = chunk.GetEntity(row);
                visit(World.GetPersistentId(entity), entity, column[row]);
            }
        }
    }

    internal void Close() => closed = true;

    private protected void RequireActive()
    {
        if (Thread.CurrentThread != owner || closed)
            throw new InvalidOperationException("System access is valid only on its executing thread during the callback.");
    }

    private protected void RequireDeclared(Type type, ImmutableArray<Type> declared,
        ImmutableArray<Type> alsoDeclared = default)
    {
        RequireActive();
        if (!declared.Contains(type) && (alsoDeclared.IsDefault || !alsoDeclared.Contains(type)))
            throw new InvalidOperationException($"System '{System.Key}' did not declare access to '{type.FullName}'.");
    }
}

/// <summary>One job's read access and private outputs.</summary>
public sealed class SystemWork : WorldSystemAccess
{
    private readonly StructuralCommandBuffer? structural;
    private readonly IReadOnlyDictionary<(string, PersistentEntityId), ulong> committedDraws;
    private readonly Dictionary<PersistentEntityId, (ulong Stream, ulong Draws)> random = [];

    internal SystemWork(World world, WorldSystem system, WorldTick tick, int workKey, bool wantsView,
        StructuralCommandBuffer? structural, IReadOnlyDictionary<(string, PersistentEntityId), ulong> committedDraws)
        : base(world, system)
    {
        Tick = tick;
        WorkKey = workKey;
        WantsView = wantsView && system.Phase == WorldPhase.Publication;
        this.structural = structural;
        this.committedDraws = committedDraws;
    }

    public WorldTick Tick { get; }
    public int WorkKey { get; }
    public bool WantsView { get; }
    internal Dictionary<SimulationOutputKey, Action<SystemCommit>> Proposals { get; } = [];
    internal Dictionary<SimulationOutputKey, (int Kind, ImmutableArray<byte> Payload)> Events { get; } = [];
    internal Dictionary<SimulationOutputKey, ImmutableArray<byte>> ViewItems { get; } = [];
    internal IEnumerable<KeyValuePair<PersistentEntityId, ulong>> Draws =>
        random.Select(item => KeyValuePair.Create(item.Key, item.Value.Draws));

    public ulong NextRandom(PersistentEntityId subject)
    {
        RequireActive();
        if (System.Phase == WorldPhase.Publication)
            throw new InvalidOperationException("Publication cannot advance simulation random streams.");
        if (!subject.IsValid)
            throw new ArgumentException("Random streams require a stable subject ID.", nameof(subject));

        if (!random.TryGetValue(subject, out var state))
            state = (SimulationRandom.StreamKey(World.Seed, System.Key, subject),
                committedDraws.GetValueOrDefault((System.Key, subject)));

        var value = SimulationRandom.Draw(state.Stream, state.Draws);
        random[subject] = (state.Stream, checked(state.Draws + 1));
        return value;
    }

    /// <summary>Stages one owner-thread operation for this logical key.</summary>
    public void Propose(SimulationOutputKey key, Action<SystemCommit> commit)
    {
        RequireActive();
        ArgumentNullException.ThrowIfNull(commit);
        Proposals.Add(key, commit);
    }

    public void Emit(SimulationOutputKey key, int kind, ReadOnlySpan<byte> payload)
    {
        RequireActive();
        AddEvent(Events, key, kind, payload);
    }

    public void WriteViewItem(SimulationOutputKey key, ReadOnlySpan<byte> data)
    {
        RequireActive();
        if (System.Phase != WorldPhase.Publication)
            throw new InvalidOperationException("Only Publication systems can write view items.");
        if (WantsView)
            ViewItems.Add(key, ImmutableArray.Create(data));
    }

    // Persistent identity is a domain input. The world assigns local handles at the phase barrier.
    public DeferredEntity Create(PersistentEntityId id) => Structural().Create(id);
    public void Destroy(StructuralTarget entity) => Structural().Destroy(entity);

    public void SetStructuralComponent<T>(StructuralTarget entity, T value) where T : unmanaged
    {
        RequireDeclared(typeof(T), System.WriteComponents);
        Structural().SetComponent(entity, value);
    }

    public void RemoveStructuralComponent<T>(StructuralTarget entity) where T : unmanaged
    {
        RequireDeclared(typeof(T), System.WriteComponents);
        Structural().RemoveComponent<T>(entity);
    }

    internal static void AddEvent(Dictionary<SimulationOutputKey, (int Kind, ImmutableArray<byte> Payload)> events,
        SimulationOutputKey key, int kind, ReadOnlySpan<byte> payload)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(kind);
        events.Add(key, (kind, ImmutableArray.Create(payload)));
    }

    private StructuralCommandBuffer Structural()
    {
        RequireActive();
        return structural ?? throw new InvalidOperationException($"System '{System.Key}' did not declare structural changes.");
    }
}

/// <summary>Owner-thread access during one ordered proposal commit.</summary>
public sealed class SystemCommit : WorldSystemAccess
{
    private readonly Dictionary<SimulationOutputKey, (int Kind, ImmutableArray<byte> Payload)> events;

    internal SystemCommit(World world, WorldSystem system,
        Dictionary<SimulationOutputKey, (int Kind, ImmutableArray<byte> Payload)> events)
        : base(world, system) => this.events = events;

    public void WriteResource<T>(T value) where T : unmanaged
    {
        RequireDeclared(typeof(T), System.WriteResources);
        World.SetResource(value);
    }

    public void WriteComponent<T>(EntityReference entity, T value) where T : unmanaged
    {
        RequireDeclared(typeof(T), System.WriteComponents);
        if (!World.TryGetComponent<T>(entity, out _))
            throw new InvalidOperationException("Adding a component requires a structural command.");
        World.Writer.SetComponent(entity, value);
    }

    public void Emit(SimulationOutputKey key, int kind, ReadOnlySpan<byte> payload)
    {
        RequireActive();
        SystemWork.AddEvent(events, key, kind, payload);
    }
}
