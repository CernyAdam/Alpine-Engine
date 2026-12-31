using System.Diagnostics;
using System.Numerics;
using Alpine.Runtime;

namespace Alpine.CarrierSample;

internal sealed record CarrierRunEvidence(int FixtureVersion, int Seed, CarrierLayout InitialLayout,
    CarrierLayout? ReloadedLayout, int[] FramePartitionsMilliseconds, int FrameAdvances, int LargestTickAdvance,
    int PausedWallMilliseconds, long? PausedTick, double? ForcedStallMilliseconds, long SkippedViews,
    bool HeldViewSurvivedStall, long? DispatchWithoutViewTick, int ReloadLeasesBefore, int ReloadLeasesAfter, bool HeldViewSurvivedReload,
    int ShutdownLeasesBefore, int ShutdownLeasesAtClose, int ShutdownLeasesAfter, bool HeldViewSurvivedShutdown, CarrierMarkerResult[] Markers);

internal sealed class CarrierTime : TimeProvider
{
    internal long Milliseconds { get; set; }
    public override long GetTimestamp() => Milliseconds;
    public override long TimestampFrequency => 1000;
}

internal sealed class CarrierRun : IDisposable
{
    private readonly CarrierTime clock = new();
    private readonly int[] partitions;
    private readonly List<CarrierMarkerResult> markers = [];
    private readonly CarrierLayout initial;
    private WorldSession session;
    private IViewLease? slowReader;
    private CarrierLayout? reloaded;
    private int frames, largestAdvance, revision = 1;
    private double? stallMilliseconds;
    private long? pausedTick, dispatchWithoutViewTick;
    private long skipped;
    private int reloadBefore, reloadAfter, shutdownBefore, shutdownAtClose, shutdownAfter;
    private bool survivedStall, survivedReload, survivedShutdown, closed;
    internal const int NativeStallMilliseconds = 120;
    private const int PauseMilliseconds = 750;
    private const int MillisecondsPerTick = 1000 / CarrierSimulation.TicksPerSecond;

    internal CarrierRun(RuntimeHostKind kind, bool irregularFrames)
    {
        partitions = irregularFrames ? [125, 625, 375, 750] : [250];
        session = CarrierSimulation.Start(kind, clock, out initial);
    }

    internal CarrierPose[] Reach(CarrierMarker marker, Matrix4x4 body, Matrix4x4 socket,
        string? checkpointPath = null, Action? stall = null)
    {
        if (checkpointPath is not null && marker.Name == "stop-hold")
        {
            session.SetPauseReason("carrier-sample.pause", true);
            pausedTick = session.CompletedTick;
            Advance(PauseMilliseconds);
            if (session.CompletedTick != pausedTick)
                throw new InvalidOperationException("The paused carrier session advanced.");
            session.SetPauseReason("carrier-sample.pause", false);
        }

        if (checkpointPath is not null && marker.Name == "third-dispatch")
            ExerciseStall(stall);

        if (checkpointPath is not null && marker.Name == "after-reload")
            Reload(checkpointPath);

        ReachTick(marker.Tick);
        using var lease = session.AcquireLastView() ?? throw new InvalidOperationException("Missing completed carrier view.");
        var latest = CarrierSampleView.Read(lease.Latest, revision);
        var previous = lease.Previous is { } prior ? CarrierSampleView.Read(prior, revision) : null;
        var poses = CarrierPresentation.Extract(latest, previous, marker.Alpha, body, socket, CarrierReference.Scale);
        var dispatches = CarrierSimulation.Dispatches(session).ToArray();
        var boarded = dispatches.Count(entry => entry.Boarded.HasValue);
        var alighted = dispatches.Count(entry => entry.Alighted.HasValue);
        var occupied = poses.Count(pose => pose.Rider.HasValue);
        var arrived = CarrierSimulation.ArrivalsAt(marker.Tick);
        var fare = boarded * CarrierSimulation.Fare;
        var applied = session.CaptureState().Commands.Where(receipt => receipt.Result?.Outcome == CommandOutcome.Applied)
            .Select(receipt => receipt.Command.Id).ToArray();
        if (latest.Tick != session.CompletedTick || occupied != boarded - alighted)
            throw new InvalidOperationException($"Carrier publication differs at {marker.Name}.");
        var state = new CarrierCommitted(latest.Tick, poses.Select(pose => new CarrierAssignment(pose.Id, pose.Rider)).ToArray(),
            dispatches, new(dispatches.Length, boarded, alighted, occupied, arrived - boarded, arrived * 21 - fare, fare), applied);
        CarrierReference.Verify(marker, state);
        markers.Add(new(marker.Name, state, previous?.Tick, revision, marker.Alpha, CarrierReference.Measure(marker, poses)));

        if (checkpointPath is not null && marker.Name == "loop-midpoint")
            slowReader = session.AcquireLastView();
        if (checkpointPath is not null && marker.Name == "save-mid-ride")
            session.SaveCheckpoint(checkpointPath, CarrierSimulation.Checkpoint());
        return poses;
    }

    private void ExerciseStall(Action? stall)
    {
        var pinned = slowReader?.Latest ?? throw new InvalidOperationException("The slow reader missed tick 17.");
        if (stall is not null)
        {
            var started = Stopwatch.GetTimestamp();
            stall();
            stallMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }

        ReachTick(21);
        using var laggingView = session.AcquireLastView();
        var departures = CarrierSimulation.Dispatches(session);
        if (laggingView?.Latest.Tick == 18 && departures.Length == 3 && departures[^1].Tick == 21)
            dispatchWithoutViewTick = departures[^1].Tick;

        survivedStall = ReferenceEquals(pinned, slowReader!.Latest) && session.SkippedViews == 3;
        slowReader.Dispose();
        slowReader = null;
        if (!survivedStall || dispatchWithoutViewTick is null)
            throw new InvalidOperationException("Expected a committed departure while a reader held publication.");
    }

    private void ReachTick(long tick)
    {
        var deadline = clock.Milliseconds + (tick - session.CompletedTick) * MillisecondsPerTick;
        while (session.CompletedTick < tick && clock.Milliseconds < deadline)
            Advance((int)Math.Min(partitions[frames % partitions.Length], deadline - clock.Milliseconds));
        if (session.CompletedTick != tick)
            throw new InvalidOperationException($"Expected carrier tick {tick}, received {session.CompletedTick}.");
    }

    private void Advance(int milliseconds)
    {
        clock.Milliseconds += milliseconds;
        var result = session.AdvanceFrame();
        frames++;
        largestAdvance = Math.Max(largestAdvance, result.TicksAdvanced);
        if (session.ExitCode != 0)
            throw new InvalidOperationException("Carrier simulation failed.");
    }

    private void Reload(string path)
    {
        var priorSession = session;
        using var lease = priorSession.AcquireLastView() ?? throw new InvalidOperationException("Missing pre-reload view.");
        var saved = lease.Latest;
        reloadBefore = priorSession.OutstandingViewLeases;
        skipped += priorSession.SkippedViews;
        WorldSession.ReloadCheckpoint(ref session, path, CarrierSimulation.Checkpoint(layout => reloaded = layout),
            CarrierSimulation.ReloadBudget, maxWorkers: 2, reverseAllocation: true);
        revision++;
        using var restoredView = session.AcquireLastView();
        survivedReload = ReferenceEquals(saved, lease.Latest) && session.CompletedTick == saved.Tick &&
            restoredView is null;
        lease.Dispose();
        reloadAfter = priorSession.OutstandingViewLeases;
        if (!survivedReload || reloadAfter != 0 || reloaded is null || reloaded.Slots.SequenceEqual(initial.Slots))
            throw new InvalidOperationException("The carrier checkpoint did not swap layouts and retire its held view.");
    }

    internal CarrierMarkerResult LastMarker => markers[^1];

    internal CarrierRunEvidence Evidence() => new(CarrierSimulation.Version, CarrierSimulation.Seed, initial, reloaded,
        partitions, frames, largestAdvance, pausedTick.HasValue ? PauseMilliseconds : 0, pausedTick, stallMilliseconds,
        skipped, survivedStall, dispatchWithoutViewTick, reloadBefore, reloadAfter, survivedReload,
        shutdownBefore, shutdownAtClose, shutdownAfter, survivedShutdown, [.. markers]);

    public void Dispose()
    {
        if (closed)
            return;
        closed = true;
        slowReader?.Dispose();
        using var lease = session.AcquireLastView();
        var final = lease?.Latest;
        shutdownBefore = session.OutstandingViewLeases;
        skipped += session.SkippedViews;
        session.Dispose();
        shutdownAtClose = session.OutstandingViewLeases;
        using var closedView = session.AcquireLastView();
        survivedShutdown = lease is not null && ReferenceEquals(final, lease.Latest) && closedView is null;
        lease?.Dispose();
        shutdownAfter = session.OutstandingViewLeases;
    }
}
