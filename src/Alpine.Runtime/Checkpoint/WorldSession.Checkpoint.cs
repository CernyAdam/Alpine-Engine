using System.Collections.Immutable;
using System.Text;
using Alpine.Ecs;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Runtime;

public sealed partial class WorldSession
{
    /// <summary>Captures the completed owner barrier, then validates and publishes a temporary sibling.</summary>
    public void SaveCheckpoint(string path, WorldCheckpointFormat format)
    {
        RequireRunningBoundary();
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(format);

        WorldSessionState state;
        ImmutableArray<CommittedWorldEvent> journal;
        lock (ingress)
        {
            state = CaptureState();
            journal = [.. committedEvents];
        }

        CheckpointEnvelope.Write(path,
        [
            new(CheckpointEnvelope.Section.Manifest, 1, format.Manifest()),
            new(CheckpointEnvelope.Section.Session, 1, CheckpointSessionState.Capture(state, journal)),
            new(CheckpointEnvelope.Section.Entities, 1, CheckpointEntities.Capture(world, format)),
            new(CheckpointEnvelope.Section.Domain, format.DomainVersion,
                Encode(writer => format.WriteDomain(writer, world, simulation)))
        ], temporary =>
        {
            using var validation = StageCheckpoint(temporary, format, host.Diagnostics.Fork(publish: false), world.ChunkBudget,
                Options.MaxWorkers, timeSource, reverseAllocation: false);
        });
    }

    /// <summary>Loads a checkpoint into a new running session on the caller's owner thread.</summary>
    public static WorldSession LoadCheckpoint(string path, WorldCheckpointFormat format, RuntimeDiagnostics diagnostics,
        int chunkBudget, int maxWorkers = 1, TimeProvider? timeSource = null, bool reverseAllocation = false) =>
        LoadCheckpoint(path, format, diagnostics, chunkBudget, maxWorkers, timeSource, reverseAllocation, null);

    internal static WorldSession LoadCheckpoint(string path, WorldCheckpointFormat format, RuntimeDiagnostics diagnostics,
        int chunkBudget, int maxWorkers, TimeProvider? timeSource, bool reverseAllocation,
        Func<int, int, World>? createWorld)
    {
        var staged = StageCheckpoint(path, format, diagnostics, chunkBudget, maxWorkers, timeSource, reverseAllocation,
            createWorld);
        try
        {
            if (!staged.Start())
                throw new InvalidOperationException("Checkpoint session startup failed.");
            return staged;
        }
        catch
        {
            staged.Dispose();
            throw;
        }
    }

    /// <summary>Replaces the caller's active session after successful staging. Existing view leases remain readable.</summary>
    public static void ReloadCheckpoint(ref WorldSession active, string path, WorldCheckpointFormat format,
        int chunkBudget, int? maxWorkers = null, TimeProvider? timeSource = null, bool reverseAllocation = false)
    {
        active.RequireRunningBoundary();
        active.world.RequireCheckpointBarrier();
        var diagnostics = active.host.Diagnostics.Fork(publish: true);
        var staged = LoadCheckpoint(path, format, diagnostics, chunkBudget, maxWorkers ?? active.Options.MaxWorkers,
            timeSource ?? active.timeSource, reverseAllocation);
        var previous = active;
        active = staged;
        previous.Dispose();
    }

    private static WorldSession StageCheckpoint(string path, WorldCheckpointFormat format, RuntimeDiagnostics diagnostics,
        int chunkBudget, int maxWorkers, TimeProvider? timeSource, bool reverseAllocation,
        Func<int, int, World>? createWorld = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxWorkers);
        if (chunkBudget is not (16 * 1024 or 32 * 1024 or 64 * 1024))
            throw new ArgumentOutOfRangeException(nameof(chunkBudget), "Use a 16, 32 or 64 KiB chunk budget.");

        World? stagedWorld = null;
        WorldSession? staged = null;
        try
        {
            var chunks = CheckpointEnvelope.Read(path, format.DomainVersion);
            format.ValidateManifest(chunks[CheckpointEnvelope.Section.Manifest].Data);
            var (state, journal) = CheckpointSessionState.Read(chunks[CheckpointEnvelope.Section.Session].Data, maxWorkers);
            stagedWorld = CheckpointEntities.Restore(chunks[CheckpointEnvelope.Section.Entities].Data, format,
                chunkBudget, reverseAllocation, createWorld);
            var domain = chunks[CheckpointEnvelope.Section.Domain];
            var binding = Decode(domain.Data, reader =>
                format.ReadDomain(reader, domain.Version, stagedWorld, state.CompletedTick));
            staged = new(stagedWorld, binding.Simulation, diagnostics, state.Options, timeSource);
            binding.Configure?.Invoke(staged);
            staged.RestoreCheckpointState(state, journal);
            staged.PrepareSchedule();
            return staged;
        }
        catch (Exception error) when (error is EndOfStreamException or DecoderFallbackException or OverflowException)
        {
            Release();
            throw new InvalidDataException("Malformed checkpoint fields.", error);
        }
        catch
        {
            Release();
            throw;
        }

        void Release()
        {
            if (staged is not null)
                staged.Dispose();
            else
                stagedWorld?.Dispose();
        }
    }

    private void RestoreCheckpointState(WorldSessionState state, ImmutableArray<CommittedWorldEvent> journal)
    {
        var tick = state.CompletedTick;
        Require(tick >= 0 && tick <= maxTick, "Invalid checkpoint tick.");
        var endTime = tick * Options.DomainTickMilliseconds;
        var motion = (Int128)endTime * Options.MotionStepsPerDomainSecond;
        Require(state.CompletedMotionSteps == motion / 1000 && state.MotionRemainder == motion % 1000,
            "Invalid checkpoint motion state.");

        foreach (var receipt in state.Commands)
        {
            var command = receipt.Command;
            Require(command.Id > 0 && command.Tick > 0 && command.Tick <= maxTick &&
                command.ExpectedRevision >= 0 && ValidEnvelope(command.Source, command.Sequence, command.Kind, command.Payload) &&
                receipts.TryAdd(command.Id, receipt), "Invalid or duplicate checkpoint command receipt.");
            if (receipt.Result is { } result)
            {
                Require(command.Tick <= tick && Enum.IsDefined(result.Outcome), "Invalid checkpoint command result.");
            }
            else
            {
                Require(command.Tick > tick && commands.Count < Options.CommandCapacity &&
                    commands.TryAdd(CommandKey(command), command), "Invalid or duplicate checkpoint pending command.");
            }
        }
        foreach (var entry in state.PendingEvents)
            Require(ValidEvent(entry) && entry.TimeMilliseconds >= endTime &&
                events.TryAdd(EventKey(entry), entry), "Invalid or duplicate checkpoint pending event.");

        long lastTick = 0;
        foreach (var entry in journal)
        {
            Require(entry.Sequence == committedEvents.Count + 1L && entry.Tick > 0 && entry.Tick >= lastTick &&
                entry.Tick <= tick && entry.Kind > 0, "Invalid checkpoint journal order.");
            if (entry.Scheduled is { } source)
            {
                var start = (entry.Tick - 1) * Options.DomainTickMilliseconds;
                Require(entry.SystemKey is null && ValidEvent(source) && source.Kind == entry.Kind &&
                    source.TimeMilliseconds >= start && source.TimeMilliseconds < start + Options.DomainTickMilliseconds &&
                    source.Payload.AsSpan().SequenceEqual(entry.Payload.AsSpan()), "Invalid checkpoint scheduled journal entry.");
            }
            else
                Require(entry.SystemKey is not null && systems.ContainsKey(entry.SystemKey),
                    "Unknown checkpoint journal system.");
            committedEvents.Add(entry);
            lastTick = entry.Tick;
        }

        foreach (var cursor in state.RandomCursors)
            Require(cursor.Subject.IsValid && cursor.Draws > 0 && systems.ContainsKey(cursor.SystemKey) &&
                randomDraws.TryAdd((cursor.SystemKey, cursor.Subject), cursor.Draws), "Invalid or duplicate checkpoint random stream.");
        foreach (var reason in state.PauseReasons)
            Require(!string.IsNullOrWhiteSpace(reason) && pauseReasons.Add(reason), "Invalid or duplicate checkpoint pause reason.");

        sealedTick = completedTick = tick;
        sealedEventTime = endTime;
        completedMotionSteps = state.CompletedMotionSteps;
        motionRemainder = state.MotionRemainder;
        host.RestoreCompletedTicks(tick);
        host.Clock.RestoreState(state.Clock);
        if (pauseReasons.Count != 0)
            clockPause = host.Clock.RestorePause();
    }

    private bool ValidEvent(ScheduledEvent entry) => entry.TimeMilliseconds >= 0 &&
        entry.TimeMilliseconds / Options.DomainTickMilliseconds < maxTick &&
        ValidEnvelope(entry.Source, entry.Sequence, entry.Kind, entry.Payload);

    private void RequireRunningBoundary()
    {
        RequireBoundary();
        if (State != RuntimeHostState.Running)
            throw new InvalidOperationException("Checkpoint operations require a running session at a completed barrier.");
    }
}
