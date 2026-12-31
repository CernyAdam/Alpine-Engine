using System.Collections.Immutable;
using Alpine.Ecs;

namespace Alpine.Runtime;

public enum WorldPhase { Ingress, Availability, Decisions, Allocation, Settlement, Publication }

/// <summary>One world's registration. Work keys identify logical partitions and default to a single job.</summary>
public sealed record WorldSystem(string Key, WorldPhase Phase, Action<SystemWork> Execute)
{
    public ImmutableArray<Type> RequiredResources { get; init; } = [];
    public ImmutableArray<Type> ReadResources { get; init; } = [];
    public ImmutableArray<Type> WriteResources { get; init; } = [];
    public ImmutableArray<Type> ReadComponents { get; init; } = [];
    public ImmutableArray<Type> WriteComponents { get; init; } = [];
    public ImmutableArray<string> Before { get; init; } = [];
    public ImmutableArray<string> After { get; init; } = [];
    public ImmutableArray<int> WorkKeys { get; init; } = [0];
    public bool RequestsStructuralChanges { get; init; }
}

/// <summary>Orders one system's outputs by domain keys, independent of partition and completion order.</summary>
public readonly record struct SimulationOutputKey(long Group, long Order, PersistentEntityId Subject)
    : IComparable<SimulationOutputKey>
{
    public int CompareTo(SimulationOutputKey other) =>
        (Group, Order, Subject.Value).CompareTo((other.Group, other.Order, other.Subject.Value));
}

public readonly record struct SimulationRandomCursor(string SystemKey, PersistentEntityId Subject, ulong Draws);
public readonly record struct ScheduledBatch(WorldPhase Phase, ImmutableArray<string> Systems);
public readonly record struct PhaseTrace(WorldPhase Phase, int Batches, int Jobs, StructuralPlayback Playback);
public sealed record WorldScheduleTrace(long Tick, int WorkerLimit, int PeakConcurrentJobs,
    ImmutableArray<PhaseTrace> Phases);

public readonly record struct CommittedWorldEvent(long Sequence, long Tick, int Kind, ImmutableArray<byte> Payload)
{
    public ScheduledEvent? Scheduled { get; init; }
    public string? SystemKey { get; init; }
    public SimulationOutputKey OutputKey { get; init; }
}

public readonly record struct WorldViewItem(string SystemKey, SimulationOutputKey Key, ImmutableArray<byte> Data);
public sealed record WorldViewSample(long Tick, ImmutableArray<WorldViewItem> Items);

public interface IViewLease : IDisposable
{
    WorldViewSample Latest { get; }
    WorldViewSample? Previous { get; }
}
