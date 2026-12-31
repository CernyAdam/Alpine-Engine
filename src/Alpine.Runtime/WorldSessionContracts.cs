using System.Collections.Immutable;
using Alpine.Ecs;

namespace Alpine.Runtime;

public sealed record WorldSessionOptions
{
    public int TicksPerWallSecond { get; init; } = 60;
    public TimeScale Scale { get; init; } = new(1, 1);
    public int MaxTicksPerFrame { get; init; } = 8;
    public FixedStepBackpressure Backpressure { get; init; } = new(32, 4096);
    public int DomainTickMilliseconds { get; init; } = 1000;
    public int MotionStepsPerDomainSecond { get; init; }
    public int MaxWorkers { get; init; } = 1;
    public int CommandCapacity { get; init; } = 256;
    public int EventCapacity { get; init; } = 256;
    public int MaxPayloadBytes { get; init; } = 4096;
}

public readonly record struct CommandEnvelope(
    long Id, long Tick, int Source, long Sequence, long ExpectedRevision, int Kind, ImmutableArray<byte> Payload);

public readonly record struct ScheduledEvent(
    long TimeMilliseconds, int Source, long Sequence, int Kind, ImmutableArray<byte> Payload);

public enum SubmissionStatus
{
    Accepted, Duplicate, IdConflict, OrderConflict, InvalidEnvelope, TooLate, QueueFull, SessionClosed
}

public enum CommandOutcome { Applied, RevisionMismatch, InvalidPayload, Rejected }
public readonly record struct CommittedCommandResult(long Id, long Tick, CommandOutcome Outcome);

public readonly record struct WorldTick(
    long Number, long StartMilliseconds, long EndMilliseconds, long MotionSteps);

public interface IWorldSimulation
{
    long GetRevision(World world);
    bool ValidatePayload(in CommandEnvelope command);
    bool ApplyCommand(World world, in CommandEnvelope command);
    void ApplyEvent(World world, in ScheduledEvent scheduledEvent);
    void AdvanceTick(World world, in WorldTick tick);
}

public readonly record struct SessionAdvanceResult(
    long CompletedTick, int TicksAdvanced, Int128 BacklogTicks, TimeScale EffectiveScale,
    double? CompletedTicksPerWallSecond);

public readonly record struct CommandReceipt(CommandEnvelope Command, CommittedCommandResult? Result);

public sealed record WorldSessionState(
    WorldSessionOptions Options,
    long CompletedTick,
    long CompletedMotionSteps,
    int MotionRemainder,
    long CommittedEventCount,
    FixedStepState Clock,
    ImmutableArray<string> PauseReasons,
    ImmutableArray<CommandReceipt> Commands,
    ImmutableArray<ScheduledEvent> PendingEvents)
{
    public int RandomStreamVersion { get; init; } = SimulationRandom.Version;
    public ImmutableArray<SimulationRandomCursor> RandomCursors { get; init; } = [];
}
