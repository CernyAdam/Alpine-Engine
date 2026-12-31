namespace Alpine.Runtime;

public enum RuntimeHostState { Created, Initializing, Running, Stopping, Disposed }

public interface IRuntimeService : IDisposable
{
    void Initialize();
}

public sealed class RuntimeHost : IDisposable
{
    private readonly IRuntimeService[] services;
    private int initializedCount;
    private bool workInProgress;
    private bool stopRequested;
    private CancellationToken cancellation;

    public RuntimeHost(RuntimeDiagnostics diagnostics, FixedStepClock clock, params IRuntimeService[] services)
    {
        Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        Clock = clock ?? throw new ArgumentNullException(nameof(clock));
        ArgumentNullException.ThrowIfNull(services);
        this.services = (IRuntimeService[])services.Clone();
        if (this.services.Any(service => service is null) ||
            this.services.Distinct(ReferenceEqualityComparer.Instance).Count() != this.services.Length)
            throw new ArgumentException("Register each service instance once and in dependency order.", nameof(services));
    }

    public RuntimeDiagnostics Diagnostics { get; }
    public FixedStepClock Clock { get; }
    public RuntimeHostState State { get; private set; } = RuntimeHostState.Created;
    public long CompletedTicks { get; private set; }
    public int ExitCode { get; private set; }

    private bool ShouldStop => stopRequested || cancellation.IsCancellationRequested;

    internal void RestoreCompletedTicks(long tick)
    {
        if (State != RuntimeHostState.Created)
            throw new InvalidOperationException("Restore the tick before starting the host.");
        CompletedTicks = tick;
    }

    public bool Start(CancellationToken cancellationToken = default)
    {
        if (State != RuntimeHostState.Created)
            throw new InvalidOperationException("A host session can only be started once.");

        cancellation = cancellationToken;
        State = RuntimeHostState.Initializing;
        workInProgress = true;
        try
        {
            Diagnostics.Record(DiagnosticEvent.Initializing);
            while (initializedCount < services.Length && !ShouldStop)
            {
                try
                {
                    services[initializedCount].Initialize();
                    initializedCount++;
                }
                catch (Exception)
                {
                    Fail(DiagnosticEvent.ServiceInitializationFailed, serviceStage: initializedCount + 1);
                    return false;
                }
            }

            if (ShouldStop)
                return false;

            try
            {
                Clock.RebaseWallTime();
            }
            catch (Exception)
            {
                Fail(DiagnosticEvent.ClockInitializationFailed, DiagnosticSubsystem.Clock);
                return false;
            }

            if (ShouldStop)
                return false;

            State = RuntimeHostState.Running;
            Diagnostics.Record(DiagnosticEvent.Running);
            return !ShouldStop;
        }
        finally
        {
            workInProgress = false;
            if (State != RuntimeHostState.Running || ShouldStop)
                Stop();
        }
    }

    public int AdvanceFrame(Action<long> executeTick) => AdvanceFrame(executeTick, default, out _);

    public int AdvanceTicks(int count, Action<long> executeTick) => AdvanceTicks(count, executeTick, default);

    internal int AdvanceFrame(Action<long> executeTick, CancellationToken stop, out double wallSeconds) =>
        Advance(executeTick, requestedTicks: null, stop, out wallSeconds);

    internal int AdvanceTicks(int count, Action<long> executeTick, CancellationToken stop)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return Advance(executeTick, count, stop, out _);
    }

    public void Stop()
    {
        if (State is RuntimeHostState.Stopping or RuntimeHostState.Disposed)
            return;

        stopRequested = true;
        if (workInProgress)
            return;

        State = RuntimeHostState.Stopping;
        Diagnostics.Record(DiagnosticEvent.Stopping);
        while (initializedCount > 0)
        {
            var stage = initializedCount--;
            try
            {
                services[stage - 1].Dispose();
            }
            catch (Exception)
            {
                Fail(DiagnosticEvent.ServiceDisposalFailed, serviceStage: stage);
            }
        }

        State = RuntimeHostState.Disposed;
        Diagnostics.Record(DiagnosticEvent.Disposed);
    }

    public void Dispose() => Stop();

    private int Advance(Action<long> executeTick, int? requestedTicks, CancellationToken stop, out double wallSeconds)
    {
        ArgumentNullException.ThrowIfNull(executeTick);
        if (State != RuntimeHostState.Running || workInProgress)
            throw new InvalidOperationException("Tick execution requires a running host with no tick in progress.");

        workInProgress = true;
        wallSeconds = 0;
        try
        {
            if (ShouldStop || stop.IsCancellationRequested)
                return 0;

            int budget;
            try
            {
                budget = requestedTicks ?? Clock.BeginFrame(out wallSeconds);
            }
            catch (Exception)
            {
                Fail(DiagnosticEvent.ClockSamplingFailed, DiagnosticSubsystem.Clock);
                return 0;
            }

            if (requestedTicks is null && !Clock.IsPaused && Clock.BacklogLimitReached)
            {
                Fail(DiagnosticEvent.ClockBacklogLimitReached, DiagnosticSubsystem.Clock, tick: CompletedTicks);
                return 0;
            }

            var completed = 0;
            while (completed < budget && !ShouldStop && !stop.IsCancellationRequested && !Clock.IsPaused)
            {
                long? nextTick = null;
                try
                {
                    nextTick = checked(CompletedTicks + 1);
                    executeTick(nextTick.Value);
                }
                catch (Exception error)
                {
                    Fail(DiagnosticEvent.TickFailed, DiagnosticSubsystem.Simulation, tick: nextTick,
                        systemFailure: error as SystemExecutionException);
                    break;
                }

                if (requestedTicks is null)
                    Clock.CompleteTick();

                CompletedTicks = nextTick.Value;
                completed++;
            }

            return completed;
        }
        finally
        {
            workInProgress = false;
            if (ShouldStop)
                Stop();
        }
    }

    private void Fail(
        DiagnosticEvent eventId,
        DiagnosticSubsystem subsystem = DiagnosticSubsystem.Lifecycle,
        int? serviceStage = null,
        long? tick = null,
        SystemExecutionException? systemFailure = null)
    {
        ExitCode = 1;
        stopRequested = true;
        Diagnostics.Record(eventId, subsystem, serviceStage, tick, systemFailure);
    }
}
