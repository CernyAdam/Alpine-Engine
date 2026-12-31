using System.Collections.Immutable;
using Alpine.Ecs;

namespace Alpine.Runtime;

internal sealed class WorldScheduler(World world, WorldSchedulePlan plan, int workerLimit)
{
    internal TickOutput Execute(WorldTick tick, bool wantsView,
        IReadOnlyDictionary<(string, PersistentEntityId), ulong> committedDraws,
        List<CommittedWorldEvent> events, Action<WorldPhase> enterPhase)
    {
        var trace = ImmutableArray.CreateBuilder<PhaseTrace>(WorldSchedulePlan.Phases.Length);
        var items = ImmutableArray.CreateBuilder<WorldViewItem>();
        var draws = new Dictionary<(string, PersistentEntityId), ulong>();
        var batches = plan.Batches.AsSpan();
        var next = 0;
        var peak = 0;

        foreach (var phase in WorldSchedulePlan.Phases)
        {
            enterPhase(phase);
            var firstBatch = next;
            var phaseJobs = 0;
            var buffers = new List<StructuralCommandBuffer>();
            try
            {
                while (next < batches.Length && batches[next].Phase == phase)
                {
                    var batch = batches[next++];
                    var jobs = RunBatch(batch, tick, wantsView, committedDraws, buffers, ref peak);
                    phaseJobs += jobs.Length;
                    foreach (var systemJobs in jobs.GroupBy(job => job.System.Key, StringComparer.Ordinal))
                        Merge(systemJobs, tick.Number, events, items, draws);
                }

                foreach (var buffer in buffers)
                    buffer.Submit();
                var playback = world.Playback(phase.ToString());
                trace.Add(new(phase, next - firstBatch, phaseJobs, playback));
            }
            finally
            {
                // A failed job or commit can leave this phase's buffers open or submitted.
                foreach (var buffer in buffers)
                    buffer.Cancel();
            }
        }

        return new(draws, wantsView ? new(tick.Number, items.ToImmutable()) : null,
            new(tick.Number, workerLimit, peak, trace.MoveToImmutable()));
    }

    private Job[] RunBatch(WorldSchedulePlan.Batch batch, WorldTick tick, bool wantsView,
        IReadOnlyDictionary<(string, PersistentEntityId), ulong> committedDraws,
        List<StructuralCommandBuffer> buffers, ref int peak)
    {
        var lanes = new List<Job[]>();
        foreach (var system in batch.Systems)
        {
            var jobs = system.WorkKeys.Order().Select(key =>
            {
                StructuralCommandBuffer? buffer = null;
                if (system.RequestsStructuralChanges)
                {
                    buffer = world.CreateCommandBuffer(new(plan.SystemOrder[system.Key], key));
                    buffers.Add(buffer);
                }
                return new Job(system, key, buffer);
            }).ToArray();

            // There is no partition proof for live writes. Run those jobs serially within the system.
            if (WorldSchedulePlan.HasWrites(system))
                lanes.Add(jobs);
            else
                foreach (var job in jobs)
                    lanes.Add([job]);
        }

        var active = 0;
        var batchPeak = 0;
        var failed = 0;
        void RunLane(Job[] lane)
        {
            foreach (var job in lane)
            {
                if (Volatile.Read(ref failed) != 0)
                    return;

                var count = Interlocked.Increment(ref active);
                UpdatePeak(count);
                SystemWork? work = null;
                try
                {
                    work = new(world, job.System, tick, job.WorkKey, wantsView, job.Buffer, committedDraws);
                    job.System.Execute(work);
                    job.Output = work;
                }
                catch (Exception error)
                {
                    job.Failure = new(job.System, error);
                    Volatile.Write(ref failed, 1);
                }
                finally
                {
                    work?.Close();
                    Interlocked.Decrement(ref active);
                }
            }
        }

        void UpdatePeak(int count)
        {
            var prior = Volatile.Read(ref batchPeak);
            while (count > prior)
            {
                var observed = Interlocked.CompareExchange(ref batchPeak, count, prior);
                if (observed == prior)
                    return;
                prior = observed;
            }
        }

        if (workerLimit == 1 || lanes.Count == 1)
        {
            foreach (var lane in lanes)
                RunLane(lane);
        }
        else
        {
            Parallel.ForEach(lanes, new ParallelOptions
            {
                MaxDegreeOfParallelism = workerLimit,
                TaskScheduler = TaskScheduler.Default
            }, RunLane);
        }

        peak = Math.Max(peak, batchPeak);
        var ordered = lanes.SelectMany(lane => lane).ToArray();
        foreach (var job in ordered)
            if (job.Failure is { } failure)
                throw failure;
        return ordered;
    }

    private void Merge(IEnumerable<Job> jobs, long tick, List<CommittedWorldEvent> journal,
        ImmutableArray<WorldViewItem>.Builder view, Dictionary<(string, PersistentEntityId), ulong> draws)
    {
        var system = jobs.First().System;
        try
        {
            var proposals = new Dictionary<SimulationOutputKey, Action<SystemCommit>>();
            var events = new Dictionary<SimulationOutputKey, (int Kind, ImmutableArray<byte> Payload)>();
            var items = new Dictionary<SimulationOutputKey, ImmutableArray<byte>>();
            foreach (var job in jobs)
            {
                var output = job.Output!;
                AddUnique(proposals, output.Proposals);
                AddUnique(events, output.Events);
                AddUnique(items, output.ViewItems);
                foreach (var (subject, count) in output.Draws)
                    if (!draws.TryAdd((system.Key, subject), count))
                        throw new InvalidOperationException($"Random subject '{subject}' belongs to multiple work items.");
            }

            var commit = new SystemCommit(world, system, events);
            try
            {
                foreach (var proposal in proposals.OrderBy(item => item.Key))
                    proposal.Value(commit);
            }
            finally
            {
                commit.Close();
            }

            foreach (var (key, entry) in events.OrderBy(item => item.Key))
                journal.Add(new(0, tick, entry.Kind, entry.Payload) { SystemKey = system.Key, OutputKey = key });
            foreach (var (key, data) in items.OrderBy(item => item.Key))
                view.Add(new(system.Key, key, data));
        }
        catch (Exception error)
        {
            throw new SystemExecutionException(system, error);
        }
    }

    private static void AddUnique<T>(Dictionary<SimulationOutputKey, T> destination,
        Dictionary<SimulationOutputKey, T> source)
    {
        foreach (var (key, value) in source)
            if (!destination.TryAdd(key, value))
                throw new InvalidOperationException($"Duplicate output key '{key}'.");
    }

    private sealed record Job(WorldSystem System, int WorkKey, StructuralCommandBuffer? Buffer)
    {
        internal SystemWork? Output { get; set; }
        internal SystemExecutionException? Failure { get; set; }
    }

    internal sealed record TickOutput(Dictionary<(string, PersistentEntityId), ulong> Draws, WorldViewSample? View, WorldScheduleTrace Trace);
}

internal sealed class SystemExecutionException(WorldSystem system, Exception inner)
    : Exception($"System '{system.Key}' failed in {system.Phase}.", inner)
{
    internal string SystemKey => system.Key;
    internal WorldPhase Phase => system.Phase;
}
