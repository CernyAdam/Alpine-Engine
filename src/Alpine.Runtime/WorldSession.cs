using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Alpine.Ecs;

namespace Alpine.Runtime;

/// <summary>Owns one world and drives its committed ticks on the construction thread.</summary>
public sealed partial class WorldSession : IDisposable
{
    private readonly object ingress = new();
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private readonly World world;
    private readonly IWorldSimulation simulation;
    private readonly RuntimeHost host;
    private readonly TimeProvider? timeSource;
    private readonly Action<long> executeTick;
    private readonly WorldViewRing<WorldViewSample> views;
    private readonly Dictionary<string, WorldSystem> systems = new(StringComparer.Ordinal);
    private readonly Dictionary<(string System, PersistentEntityId Subject), ulong> randomDraws = [];
    private readonly List<CommittedWorldEvent> committedEvents = [];
    private readonly List<CommittedWorldEvent> tickEvents = [];
    private WorldScheduler? scheduler;
    private WorldScheduleTrace? lastSchedule;
    private readonly long maxTick;
    private readonly Dictionary<long, CommandReceipt> receipts = [];
    private readonly SortedDictionary<(long Tick, int Source, long Sequence), CommandEnvelope> commands = [];
    private readonly SortedDictionary<(long Time, int Source, long Sequence), ScheduledEvent> events = [];
    private readonly List<CommandEnvelope> dueCommands = [];
    private readonly List<ScheduledEvent> dueEvents = [];
    private readonly List<CommittedCommandResult> results = [];
    private SortedSet<string> pauseReasons = new(StringComparer.Ordinal);
    private SortedSet<string>? requestedPauses;
    private IDisposable? clockPause;
    private bool accepting;
    private bool advancing;
    private bool disposed;
    private long sealedTick;
    private long sealedEventTime;
    private long completedTick;
    private long completedMotionSteps;
    private int motionRemainder;

    public WorldSession(
        World world, IWorldSimulation simulation, RuntimeDiagnostics diagnostics,
        WorldSessionOptions? options = null, TimeProvider? timeSource = null,
        params IRuntimeService[] services)
    {
        views = new(ingress);
        this.timeSource = timeSource;
        this.world = world ?? throw new ArgumentNullException(nameof(world));
        this.simulation = simulation ?? throw new ArgumentNullException(nameof(simulation));
        Options = options ?? new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Options.DomainTickMilliseconds);
        ArgumentOutOfRangeException.ThrowIfNegative(Options.MotionStepsPerDomainSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Options.MaxWorkers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Options.CommandCapacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Options.EventCapacity);
        ArgumentOutOfRangeException.ThrowIfNegative(Options.MaxPayloadBytes);
        maxTick = long.MaxValue / Options.DomainTickMilliseconds;

        var clock = new FixedStepClock(Options.TicksPerWallSecond, Options.MaxTicksPerFrame,
            timeSource, Options.Scale.Numerator, Options.Scale.Denominator, Options.Backpressure);
        host = new RuntimeHost(diagnostics, clock, services);
        executeTick = ExecuteTick;
    }

    public WorldSessionOptions Options { get; }
    public long CompletedTick
    {
        get { lock (ingress) return completedTick; }
    }
    public RuntimeHostState State => host.State;
    public int ExitCode => host.ExitCode;

    public ImmutableArray<ScheduledBatch> PlannedBatches { get; private set; } = [];

    public WorldScheduleTrace? LastSchedule
    {
        get { lock (ingress) return lastSchedule; }
    }

    public long SkippedViews
    {
        get { lock (ingress) return views.Skipped; }
    }

    /// <summary>Counts acquired completed-view leases, including leases retained after disposal.</summary>
    public int OutstandingViewLeases
    {
        get { lock (ingress) return views.LeaseCount; }
    }

    /// <summary>Registers a system instance for this world before startup.</summary>
    public void RegisterSystem(WorldSystem system)
    {
        RequireBoundary();
        ArgumentNullException.ThrowIfNull(system);
        ArgumentException.ThrowIfNullOrWhiteSpace(system.Key);
        if (State != RuntimeHostState.Created)
            throw new InvalidOperationException("Register systems before starting the session.");
        if (!systems.TryAdd(system.Key, system))
            throw new InvalidOperationException($"System '{system.Key}' is already registered.");
    }

    /// <summary>Pins the two available completed presentation samples. May be called on any thread.</summary>
    public IViewLease? AcquireLastView()
    {
        lock (ingress)
            return views.Acquire() is { } lease ? new SessionViewLease(lease) : null;
    }

    private sealed class SessionViewLease(WorldViewRing<WorldViewSample>.Lease lease) : IViewLease
    {
        public WorldViewSample Latest => lease.Latest;
        public WorldViewSample? Previous => lease.Previous;
        public void Dispose() => lease.Dispose();
    }

    /// <summary>Copies committed journal entries after the supplied sequence. Start with sequence zero.</summary>
    public ImmutableArray<CommittedWorldEvent> ReadCommittedEvents(long afterSequence, int maximumCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(afterSequence);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumCount);
        lock (ingress)
        {
            var start = (int)Math.Min(afterSequence, committedEvents.Count);
            var count = Math.Min(maximumCount, committedEvents.Count - start);
            return ImmutableArray.Create<CommittedWorldEvent>(CollectionsMarshal.AsSpan(committedEvents).Slice(start, count));
        }
    }

    public bool Start(CancellationToken lifetime = default)
    {
        RequireBoundary();
        PrepareSchedule();

        var started = host.Start(lifetime);
        lock (ingress)
            accepting = started;
        return started;
    }

    private void PrepareSchedule()
    {
        if (State != RuntimeHostState.Created || scheduler is not null || systems.Count == 0)
            return;

        var plan = new WorldSchedulePlan(world, systems.Values);
        scheduler = new(world, plan, Options.MaxWorkers);
        PlannedBatches = plan.Trace;
    }

    public SessionAdvanceResult Step(int maximumTicks, CancellationToken stop = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumTicks);
        return Advance(maximumTicks, stop);
    }

    public SessionAdvanceResult AdvanceFrame(CancellationToken stop = default) => Advance(null, stop);

    /// <summary>Accepts commands from producers on any thread. Results become visible after a full tick.</summary>
    public SubmissionStatus Submit(in CommandEnvelope command)
    {
        lock (ingress)
        {
            if (receipts.TryGetValue(command.Id, out var receipt))
            {
                var prior = receipt.Command;
                var identical = (prior with { Payload = command.Payload }) == command &&
                    !command.Payload.IsDefault && prior.Payload.AsSpan().SequenceEqual(command.Payload.AsSpan());
                return identical ? SubmissionStatus.Duplicate : SubmissionStatus.IdConflict;
            }

            if (!accepting)
                return SubmissionStatus.SessionClosed;
            if (command.Id <= 0 || command.Tick <= 0 || command.Tick > maxTick || command.ExpectedRevision < 0 ||
                !ValidEnvelope(command.Source, command.Sequence, command.Kind, command.Payload))
                return SubmissionStatus.InvalidEnvelope;
            if (command.Tick <= sealedTick)
                return SubmissionStatus.TooLate;
            if (commands.ContainsKey(CommandKey(command)))
                return SubmissionStatus.OrderConflict;
            if (commands.Count == Options.CommandCapacity)
                return SubmissionStatus.QueueFull;

            commands.Add(CommandKey(command), command);
            receipts.Add(command.Id, new(command, null));
            return SubmissionStatus.Accepted;
        }
    }

    public bool TryGetCommandResult(long id, out CommittedCommandResult result)
    {
        lock (ingress)
        {
            if (receipts.TryGetValue(id, out var receipt) && receipt.Result is { } committed)
            {
                result = committed;
                return true;
            }
        }

        result = default;
        return false;
    }

    public SubmissionStatus ScheduleEvent(in ScheduledEvent scheduledEvent)
    {
        lock (ingress)
        {
            if (!accepting)
                return SubmissionStatus.SessionClosed;
            if (scheduledEvent.TimeMilliseconds < 0 ||
                scheduledEvent.TimeMilliseconds / Options.DomainTickMilliseconds >= maxTick ||
                !ValidEnvelope(scheduledEvent.Source, scheduledEvent.Sequence, scheduledEvent.Kind, scheduledEvent.Payload))
                return SubmissionStatus.InvalidEnvelope;
            if (scheduledEvent.TimeMilliseconds < sealedEventTime)
                return SubmissionStatus.TooLate;
            if (events.ContainsKey(EventKey(scheduledEvent)))
                return SubmissionStatus.OrderConflict;
            if (events.Count == Options.EventCapacity)
                return SubmissionStatus.QueueFull;

            events.Add(EventKey(scheduledEvent), scheduledEvent);
            return SubmissionStatus.Accepted;
        }
    }

    public void SetPauseReason(string reason, bool active)
    {
        RequireOwner();
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (State != RuntimeHostState.Running)
            throw new InvalidOperationException("Pause reasons require a running session.");

        // A tick can request a pause, but the clock transitions at the completed boundary.
        if (advancing)
        {
            var staged = requestedPauses ??= new(pauseReasons, StringComparer.Ordinal);
            UpdateReason(staged, reason, active);
            return;
        }

        var next = new SortedSet<string>(pauseReasons, StringComparer.Ordinal);
        UpdateReason(next, reason, active);
        ApplyPauses(next);
    }

    public void RebaseWallTime()
    {
        RequireBoundary();
        if (State != RuntimeHostState.Running)
            throw new InvalidOperationException("Rebasing requires a running session.");
        host.Clock.RebaseWallTime();
    }

    public WorldSessionState CaptureState()
    {
        RequireBoundary();
        lock (ingress)
        {
            return new(Options, completedTick, completedMotionSteps, motionRemainder, committedEvents.Count,
                host.Clock.CaptureState(), [.. pauseReasons], [.. receipts.Values.OrderBy(entry => entry.Command.Id)],
                [.. events.Values])
            {
                RandomCursors = [.. randomDraws.OrderBy(item => item.Key.System, StringComparer.Ordinal)
                    .ThenBy(item => item.Key.Subject.Value)
                    .Select(item => new SimulationRandomCursor(item.Key.System, item.Key.Subject, item.Value))]
            };
        }
    }

    public void Dispose()
    {
        RequireOwner();
        if (disposed)
            return;
        RequireBoundary();
        CloseIngress();
        host.Dispose();
        world.Dispose();
        scheduler = null;
        systems.Clear();
        randomDraws.Clear();
        lock (ingress)
        {
            views.Close();
            committedEvents.Clear();
        }
        disposed = true;
    }

    private SessionAdvanceResult Advance(int? maximumTicks, CancellationToken stop)
    {
        RequireBoundary();
        advancing = true;
        try
        {
            double wallSeconds = 0;
            var advanced = maximumTicks is int explicitTicks
                ? host.AdvanceTicks(explicitTicks, executeTick, stop)
                : host.AdvanceFrame(executeTick, stop, out wallSeconds);
            var scale = host.Clock.EffectiveScale;
            if (State != RuntimeHostState.Running)
                scale = scale with { Numerator = 0 };
            return new(completedTick, advanced, host.Clock.OutstandingTicks, scale,
                wallSeconds > 0 ? advanced / wallSeconds : null);
        }
        finally
        {
            advancing = false;
            if (State == RuntimeHostState.Disposed)
                CloseIngress();
        }
    }

    private void ExecuteTick(long tick)
    {
        var milliseconds = Options.DomainTickMilliseconds;
        var end = checked(tick * milliseconds);
        var motion = (long)milliseconds * Options.MotionStepsPerDomainSecond + motionRemainder;
        var context = new WorldTick(tick, end - milliseconds, end, motion / 1000);
        var nextMotion = checked(completedMotionSteps + context.MotionSteps);
        SealIngress(context);
        try
        {
            foreach (var command in dueCommands)
                results.Add(new(command.Id, tick, ApplyCommand(command)));

            WorldScheduler.TickOutput? output = null;
            if (scheduler is null)
            {
                ApplyDueEvents(tick);
                simulation.AdvanceTick(world, context);
            }
            else
            {
                bool wantsView;
                lock (ingress)
                    wantsView = views.CanWrite;
                output = scheduler.Execute(context, wantsView, randomDraws, tickEvents, phase =>
                {
                    if (phase == WorldPhase.Availability)
                        ApplyDueEvents(tick);
                    if (phase == WorldPhase.Settlement)
                        simulation.AdvanceTick(world, context);
                });
                randomDraws.EnsureCapacity(checked(randomDraws.Count + output.Draws.Count));
            }

            if (requestedPauses is { } pauses)
                ApplyPauses(pauses);
            lock (ingress)
            {
                committedEvents.EnsureCapacity(checked(committedEvents.Count + tickEvents.Count));
                foreach (var command in dueCommands)
                    commands.Remove(CommandKey(command));
                foreach (var result in results)
                    receipts[result.Id] = receipts[result.Id] with { Result = result };
                foreach (var scheduledEvent in dueEvents)
                    events.Remove(EventKey(scheduledEvent));
                foreach (var entry in tickEvents)
                    committedEvents.Add(entry with { Sequence = committedEvents.Count + 1L });
                if (output is not null)
                {
                    foreach (var (key, count) in output.Draws)
                        randomDraws[key] = count;
                    views.Publish(output.View);
                    lastSchedule = output.Trace;
                }

                completedMotionSteps = nextMotion;
                motionRemainder = (int)(motion % 1000);
                completedTick = tick;
            }
        }
        finally
        {
            requestedPauses = null;
            dueCommands.Clear();
            dueEvents.Clear();
            results.Clear();
            tickEvents.Clear();
        }
    }

    private void ApplyDueEvents(long tick)
    {
        foreach (var scheduledEvent in dueEvents)
        {
            simulation.ApplyEvent(world, scheduledEvent);
            tickEvents.Add(new(0, tick, scheduledEvent.Kind, scheduledEvent.Payload) { Scheduled = scheduledEvent });
        }
    }

    private void SealIngress(WorldTick tick)
    {
        lock (ingress)
        {
            sealedTick = tick.Number;
            sealedEventTime = tick.EndMilliseconds;
            if (commands.Count > 0)
            {
                foreach (var command in commands.Values)
                {
                    if (command.Tick > sealedTick)
                        break;
                    dueCommands.Add(command);
                }
            }
            if (events.Count > 0)
            {
                foreach (var scheduledEvent in events.Values)
                {
                    if (scheduledEvent.TimeMilliseconds >= sealedEventTime)
                        break;
                    dueEvents.Add(scheduledEvent);
                }
            }
        }
    }

    private CommandOutcome ApplyCommand(in CommandEnvelope command)
    {
        if (!simulation.ValidatePayload(command))
            return CommandOutcome.InvalidPayload;
        if (command.ExpectedRevision != simulation.GetRevision(world))
            return CommandOutcome.RevisionMismatch;
        return simulation.ApplyCommand(world, command) ? CommandOutcome.Applied : CommandOutcome.Rejected;
    }

    private void ApplyPauses(SortedSet<string> next)
    {
        if (next.Count == 0)
        {
            clockPause?.Dispose();
            clockPause = null;
        }
        else
        {
            clockPause ??= host.Clock.Pause();
        }
        pauseReasons = next;
    }

    private static void UpdateReason(SortedSet<string> reasons, string reason, bool active)
    {
        if (active)
            reasons.Add(reason);
        else
            reasons.Remove(reason);
    }

    private bool ValidEnvelope(int source, long sequence, int kind, ImmutableArray<byte> payload) =>
        source >= 0 && sequence >= 0 && kind > 0 && !payload.IsDefault && payload.Length <= Options.MaxPayloadBytes;

    private static (long, int, long) CommandKey(in CommandEnvelope command) =>
        (command.Tick, command.Source, command.Sequence);

    private static (long, int, long) EventKey(in ScheduledEvent scheduledEvent) =>
        (scheduledEvent.TimeMilliseconds, scheduledEvent.Source, scheduledEvent.Sequence);

    private void CloseIngress()
    {
        lock (ingress)
            accepting = false;
    }

    private void RequireOwner()
    {
        if (ownerThread != Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("The session must be driven on its owner thread.");
    }

    private void RequireBoundary()
    {
        RequireOwner();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (advancing)
            throw new InvalidOperationException("This operation requires a completed tick boundary.");
    }
}
