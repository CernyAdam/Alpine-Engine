using System.Buffers.Binary;
using System.Collections.Concurrent;
using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.Tests;

[TestClass]
public sealed class WorldSchedulerTests
{
    private const int Seed = 41005;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public TestContext TestContext { get; set; }

    [TestMethod]
    public void PlanBreaksTiesByKeyAndHonorsBothDependencyDirections()
    {
        using var session = CreateSession(new World(Seed));
        session.RegisterSystem(Idle("publish", WorldPhase.Publication) with { After = ["c"] });
        session.RegisterSystem(Idle("c") with { After = ["a"] });
        session.RegisterSystem(Idle("b") with { Before = ["a", "c"] });
        session.RegisterSystem(Idle("a") with { Before = ["c"] });
        session.RegisterSystem(Idle("d"));
        session.RegisterSystem(Idle("validate", WorldPhase.Ingress));
        Assert.IsTrue(session.Start());
        CollectionAssert.AreEqual(new[] { "Ingress:validate", "Decisions:b", "Decisions:a",
            "Decisions:c,d", "Publication:publish" }, session.PlannedBatches
                .Select(batch => $"{batch.Phase}:{string.Join(',', batch.Systems)}").ToArray());
        Assert.ThrowsExactly<InvalidOperationException>(() => session.RegisterSystem(Idle("late")));

        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        var trace = session.LastSchedule!;
        CollectionAssert.AreEqual(Enum.GetValues<WorldPhase>(), trace.Phases.Select(phase => phase.Phase).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 0, 3, 0, 0, 1 }, trace.Phases.Select(phase => phase.Batches).ToArray());
        CollectionAssert.AreEqual(Enum.GetNames<WorldPhase>(), trace.Phases.Select(phase => phase.Playback.Barrier).ToArray());
    }

    [TestMethod]
    public void StartupReportsTheShortestCycleIncludingSelfDependencies()
    {
        using var session = CreateSession(new World(Seed));
        session.RegisterSystem(Idle("A") with { Before = ["B"] });
        session.RegisterSystem(Idle("B") with { Before = ["C"] });
        session.RegisterSystem(Idle("C") with { Before = ["A"] });
        session.RegisterSystem(Idle("D", WorldPhase.Settlement) with { After = ["E"], Before = ["E"] });
        session.RegisterSystem(Idle("E", WorldPhase.Settlement));
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => session.Start());
        Assert.AreEqual("System dependency cycle: D -> E -> D.", error.Message);
        Assert.AreEqual(RuntimeHostState.Created, session.State);
        session.RegisterSystem(Idle("F") with { After = ["F"] });
        error = Assert.ThrowsExactly<InvalidOperationException>(() => session.Start());
        Assert.AreEqual("System dependency cycle: F -> F.", error.Message);
    }

    [TestMethod]
    public void StartupRejectsMissingInputsAndInvalidDependencies()
    {
        using var session = CreateSession(new World(Seed));
        session.RegisterSystem(Idle("route") with { RequiredResources = [typeof(Seats)], After = ["closures"] });
        var missing = Assert.ThrowsExactly<InvalidOperationException>(() => session.Start());
        StringAssert.Contains(missing.Message, "route");
        StringAssert.Contains(missing.Message, typeof(Seats).FullName!);

        using var unknown = CreateSession(new World(Seed));
        unknown.RegisterSystem(Idle("route") with { After = ["closures"] });
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => unknown.Start()).Message,
            "'route' depends on unknown system 'closures'");

        using var backwards = CreateSession(new World(Seed));
        backwards.RegisterSystem(Idle("closures", WorldPhase.Availability) with { After = ["route"] });
        backwards.RegisterSystem(Idle("route"));
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => backwards.Start()).Message,
            "'route' (Decisions) -> 'closures' (Availability)");
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() =>
            backwards.RegisterSystem(Idle("route"))).Message, "'route' is already registered");

        using var unregistered = CreateSession(new World(Seed));
        unregistered.RegisterSystem(Idle("lookup") with { ReadComponents = [typeof(Marker)] });
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => unregistered.Start()).Message,
            $"'lookup' accesses unregistered component '{typeof(Marker).FullName}'");

        using var malformed = CreateSession(new World(Seed));
        malformed.RegisterSystem(Idle("draw", WorldPhase.Publication) with { WriteComponents = [typeof(Marker)] });
        StringAssert.Contains(Assert.ThrowsExactly<InvalidOperationException>(() => malformed.Start()).Message,
            "'draw' declares writes in Publication");
    }

    [TestMethod]
    public void ConflictsSerializeReaderWriterAndWriterWriterAccess()
    {
        using var world = FixtureWorld();
        using var session = CreateSession(world, workers: 4);
        var entity = world.Create(Id(1));
        world.SetComponent(entity, new Marker(1));
        var actual = new List<int>();

        session.RegisterSystem(new("a-read", WorldPhase.Decisions,
            job => actual.Add(job.ReadResource<Seats>().Count)) { ReadResources = [typeof(Seats)] });
        session.RegisterSystem(new("b-write", WorldPhase.Decisions, job =>
            job.Propose(default, commit =>
            {
                commit.WriteResource(new Seats(2));
                commit.WriteComponent(entity, new Marker(3));
            })) { WriteResources = [typeof(Seats)], WriteComponents = [typeof(Marker)] });
        session.RegisterSystem(new("c-write", WorldPhase.Decisions, job =>
            job.Propose(default, commit =>
            {
                actual.Add(commit.ReadResource<Seats>().Count);
                commit.WriteResource(new Seats(4));
            })) { WriteResources = [typeof(Seats)] });
        session.RegisterSystem(new("d-read", WorldPhase.Decisions, job =>
        {
            Assert.IsTrue(job.TryReadComponent<Marker>(entity, out var value));
            actual.Add(value.Value);
        }) { ReadComponents = [typeof(Marker)], After = ["c-write"] });
        session.RegisterSystem(new("e-write", WorldPhase.Decisions, job =>
            job.Propose(default, commit => commit.WriteComponent(entity, new Marker(5))))
            { WriteComponents = [typeof(Marker)] });

        Assert.IsTrue(session.Start());
        CollectionAssert.AreEqual(new[] { "a-read", "b-write", "c-write", "d-read", "e-write" },
            session.PlannedBatches.Select(batch => batch.Systems.Single()).ToArray());
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, actual);
        Assert.AreEqual(1, session.LastSchedule!.PeakConcurrentJobs);
        Assert.IsTrue(world.TryGetComponent<Marker>(entity, out var final));
        Assert.AreEqual(new Marker(5), final);
    }

    [TestMethod]
    public void IndependentJobsOverlapAndMergeInStableOrderAfterReversedCompletion()
    {
        using var rendezvous = new Barrier(2);
        using var laterFinished = new ManualResetEventSlim();
        using var world = FixtureWorld();
        using var session = CreateSession(world, workers: 2);
        var owner = Environment.CurrentManagedThreadId;
        var threads = new ConcurrentDictionary<int, byte>();
        var returnOrder = new ConcurrentQueue<string>();
        var ownerCommits = new List<int>();

        session.RegisterSystem(new("first", WorldPhase.Decisions, job =>
        {
            threads.TryAdd(Environment.CurrentManagedThreadId, 0);
            Assert.AreEqual(1, job.ReadResource<Seats>().Count);
            Assert.IsTrue(rendezvous.SignalAndWait(Timeout));
            Wait(laterFinished);
            job.Propose(Key(1), commit =>
            {
                Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
                commit.WriteResource(new Seats(0));
                ownerCommits.Add(1);
                commit.Emit(Key(1), 1, [1]);
            });
            returnOrder.Enqueue("first");
        }) { WriteResources = [typeof(Seats)] });

        session.RegisterSystem(new("second", WorldPhase.Decisions, job =>
        {
            threads.TryAdd(Environment.CurrentManagedThreadId, 0);
            Assert.IsTrue(rendezvous.SignalAndWait(Timeout));
            job.Propose(Key(0), commit =>
            {
                Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
                ownerCommits.Add(2);
                commit.Emit(Key(0), 1, [2]);
            });
            returnOrder.Enqueue("second");
            laterFinished.Set();
        }));

        Assert.IsTrue(session.Start());
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        CollectionAssert.AreEqual(new[] { "second", "first" }, returnOrder.ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2 }, ownerCommits);
        CollectionAssert.AreEqual(new byte[] { 1, 2 },
            session.ReadCommittedEvents(0, 10).Select(entry => entry.Payload[0]).ToArray());
        Assert.HasCount(2, threads);
        Assert.AreEqual(2, session.LastSchedule!.PeakConcurrentJobs);
        WriteTrace(session);
    }

    [TestMethod]
    public void PhaseBarriersAndIngressKeepTheLegacySessionOrder()
    {
        using var world = FixtureWorld();
        var legacy = new IngressSimulation();
        using var session = CreateSession(world, simulation: legacy);

        session.RegisterSystem(new("z-create", WorldPhase.Ingress, job =>
        {
            Assert.AreEqual(new Seats(2), job.ReadResource<Seats>());
            var token = job.Create(Id(1));
            job.SetStructuralComponent(token, new Marker(11));
            job.Emit(Key(1), 2, [11]);
        }) { RequestsStructuralChanges = true, WriteComponents = [typeof(Marker)],
            ReadResources = [typeof(Seats)], Before = ["a-create"] });

        session.RegisterSystem(new("a-create", WorldPhase.Ingress, job =>
        {
            Assert.IsFalse(job.TryResolve(Id(1), out _));
            job.Create(Id(2));
        }) { RequestsStructuralChanges = true });

        session.RegisterSystem(new("availability", WorldPhase.Availability, job =>
        {
            Assert.AreEqual(new Seats(3), job.ReadResource<Seats>());
            Assert.IsTrue(job.TryResolve(Id(1), out var first));
            Assert.IsTrue(job.TryResolve(Id(2), out var second));
            Assert.AreEqual(0, first.Local.Index);
            Assert.AreEqual(1, second.Local.Index);
            job.ReadEntities<Marker>((id, _, value) =>
            {
                Assert.AreEqual(Id(1), id);
                Assert.AreEqual(new Marker(11), value);
            });
        }) { ReadResources = [typeof(Seats)], ReadComponents = [typeof(Marker)] });

        session.RegisterSystem(new("motion", WorldPhase.Settlement, job =>
            Assert.AreEqual(new Seats(4), job.ReadResource<Seats>())) { ReadResources = [typeof(Seats)] });

        Assert.IsTrue(session.Start());
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(new(1, 1, 1, 1, 0, 1, [])));
        var due = new ScheduledEvent(999, 1, 1, 3, [12]);
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(due));
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        Assert.IsTrue(session.TryGetCommandResult(1, out var receipt));
        Assert.AreEqual(CommandOutcome.Applied, receipt.Outcome);
        var journal = session.ReadCommittedEvents(0, 10);
        CollectionAssert.AreEqual(new[] { 2, 3 }, journal.Select(entry => entry.Kind).ToArray());
        Assert.AreEqual(due, journal[1].Scheduled);
        var commands = session.LastSchedule!.Phases[0].Playback.Commands;
        Assert.HasCount(3, commands);
        Assert.IsTrue(commands.All(command => command.Outcome == StructuralOutcome.Applied));
    }

    [TestMethod]
    public void StableDrawsAllocationAndEventsMatchAcrossPartitionsAndRegistrationOrders()
    {
        ulong[] reference =
        [
            0xDE80BF1ABCA8A098UL, 0xDACD5017A1106454UL, 0x96FEC9DD7F6E4B37UL, 0xFBCE5175D28E2ECFUL,
            0x7A2C0E4842373609UL, 0xCC0BD96038636ACDUL, 0x8329C6DF28E9A6B8UL, 0x448C6FAB64384301UL,
            0x5C167B5D12478686UL, 0x7A5A166D33FCB1C2UL, 0xBD965A636F676F3DUL, 0x6EE87F9B82F2E2E6UL
        ];

        string[]? previous = null;
        foreach (var (workers, partitions, reverse) in new[] { (1, 1, false), (2, 2, true), (4, 3, true) })
        {
            using var world = FixtureWorld();
            for (var draw = 0; draw < partitions; draw++)
                world.NextRandom();

            using var drawRendezvous = partitions > 1 ? new Barrier(partitions) : null;
            using var session = CreateSession(world, workers);
            WorldSystem[] systems = [Spawn(), Draw(partitions, drawRendezvous), Allocate(), Publish()];
            foreach (var system in reverse ? systems.Reverse() : systems)
                session.RegisterSystem(system);

            Assert.IsTrue(session.Start());
            Assert.AreEqual(3, session.Step(3).TicksAdvanced);
            var events = session.ReadCommittedEvents(0, 100);
            Assert.HasCount(18, events);
            CollectionAssert.AreEqual(reference, events.Where(entry => entry.SystemKey == "draw")
                .Select(entry => BinaryPrimitives.ReadUInt64LittleEndian(entry.Payload.AsSpan())).ToArray());
            CollectionAssert.AreEqual(new byte[] { 1, 0, 0, 0, 0, 0 },
                events.Where(entry => entry.SystemKey == "allocate").Select(entry => entry.Payload[0]).ToArray());
            var canonical = events.Select(entry =>
                $"{entry.Sequence}/{entry.Tick}/{entry.SystemKey}/{entry.OutputKey}/{Convert.ToHexString(entry.Payload.AsSpan())}")
                .ToArray();
            if (previous is not null)
                CollectionAssert.AreEqual(previous, canonical);
            previous = canonical;

            var saved = session.CaptureState();
            Assert.AreEqual(1, saved.RandomStreamVersion);
            CollectionAssert.AreEqual(Enumerable.Range(1, 4)
                .Select(id => new SimulationRandomCursor("draw", Id(id), 3)).ToArray(), saved.RandomCursors.ToArray());
            using var lease = session.AcquireLastView();
            Assert.AreEqual(3L, lease!.Latest.Tick);
            Assert.AreEqual(2L, lease.Previous!.Tick);
            Assert.HasCount(4, lease.Latest.Items);
            Assert.IsTrue(world.TryResolve(Id(1), out var first));
            Assert.AreEqual(0, first.Local.Index);
            Assert.AreEqual(18L, saved.CommittedEventCount);
            Assert.AreEqual(partitions, session.LastSchedule!.PeakConcurrentJobs);
            WriteTrace(session, partitions);
        }
    }

    [TestMethod]
    public void CancellationDuringWorkJoinsAndFinishesTheEntireTick()
    {
        using var cancellation = new CancellationTokenSource();
        using var bothStarted = new Barrier(2);
        using var world = FixtureWorld();
        using var session = CreateSession(world, workers: 2);
        session.RegisterSystem(new("jobs", WorldPhase.Decisions, job =>
        {
            if (job.Tick.Number == 1)
            {
                Assert.IsTrue(bothStarted.SignalAndWait(Timeout));
                if (job.WorkKey == 1)
                    cancellation.Cancel();
            }
            job.Emit(Key(job.WorkKey), 1, [(byte)job.WorkKey]);
        }) { WorkKeys = [2, 1] });
        session.RegisterSystem(Publish());

        Assert.IsTrue(session.Start());
        Assert.AreEqual(1, session.Step(3, cancellation.Token).TicksAdvanced);
        Assert.AreEqual(1L, session.CompletedTick);
        Assert.AreEqual(2, session.LastSchedule!.PeakConcurrentJobs);
        Assert.HasCount(2, session.ReadCommittedEvents(0, 10));
        using var view = session.AcquireLastView();
        Assert.AreEqual(1L, view!.Latest.Tick);
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        Assert.AreEqual(2L, session.CompletedTick);
    }

    [TestMethod]
    public void PinnedReaderRetainsBothSamplesWhileViewsSkipAndTheJournalAdvances()
    {
        using var pinned = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var session = CreateSession(new World(Seed));
        session.RegisterSystem(new("view", WorldPhase.Publication, job =>
        {
            byte[] data = [(byte)job.Tick.Number];
            job.Emit(Key(1), 1, data);
            job.WriteViewItem(Key(1), data);
            data[0] = 99;
        }));
        Assert.IsNull(session.AcquireLastView());

        Assert.IsTrue(session.Start());
        Assert.AreEqual(2, session.Step(2).TicksAdvanced);

        (long Latest, long Previous, byte LatestData, byte PreviousData) sample = default;
        Exception? readerFailure = null;
        var reader = new Thread(() =>
        {
            try
            {
                using var old = session.AcquireLastView();
                pinned.Set();
                Wait(release);
                sample = (old!.Latest.Tick, old.Previous!.Tick, old.Latest.Items[0].Data[0],
                    old.Previous.Items[0].Data[0]);
            }
            catch (Exception error)
            {
                readerFailure = error;
            }
        }) { IsBackground = true };
        reader.Start();
        try
        {
            Wait(pinned);
            Assert.AreEqual(3, session.Step(3).TicksAdvanced);
            Assert.AreEqual(2L, session.SkippedViews);
            using var current = session.AcquireLastView();
            Assert.AreEqual(3L, current!.Latest.Tick);
            Assert.AreEqual(2L, current.Previous!.Tick);
            CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4, 5 },
                session.ReadCommittedEvents(0, 5).Select(entry => entry.Payload[0]).ToArray());
            CollectionAssert.AreEqual(new long[] { 3, 4 },
                session.ReadCommittedEvents(2, 2).Select(entry => entry.Sequence).ToArray());
        }
        finally
        {
            release.Set();
            Assert.IsTrue(reader.Join(Timeout));
        }

        Assert.IsNull(readerFailure);
        Assert.AreEqual((2L, 1L, (byte)2, (byte)1), sample);
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        using var resumed = session.AcquireLastView();
        Assert.AreEqual(6L, resumed!.Latest.Tick);
        Assert.AreEqual(3L, resumed.Previous!.Tick);
        Assert.AreEqual(6L, session.CaptureState().CommittedEventCount);
    }

    [TestMethod]
    public void FaultJoinsWorkersCancelsBuffersAndKeepsTheLastCompleteTickVisible()
    {
        using var bothStarted = new Barrier(2);
        using var faulting = new ManualResetEventSlim();
        var survivorFinished = false;
        using var world = FixtureWorld();
        var diagnostic = new RuntimeDiagnostics(RuntimeHostKind.Headless);
        using var session = CreateSession(world, 2, diagnostic, new IngressSimulation());

        session.RegisterSystem(new("a-stage", WorldPhase.Decisions, job =>
        {
            job.NextRandom(Id(1));
            job.Emit(Key(1), 1, [1]);
            if (job.Tick.Number == 2)
            {
                job.Create(Id(10));
                Assert.IsTrue(bothStarted.SignalAndWait(Timeout));
                Wait(faulting);
                Assert.AreEqual(1L, session.CompletedTick);
                survivorFinished = true;
            }
        }) { RequestsStructuralChanges = true });
        session.RegisterSystem(new("b-fault", WorldPhase.Decisions, job =>
        {
            if (job.Tick.Number == 2)
            {
                Assert.IsTrue(bothStarted.SignalAndWait(Timeout));
                faulting.Set();
                throw new InvalidOperationException("Private detail.");
            }
        }));
        session.RegisterSystem(Publish());

        Assert.IsTrue(session.Start());
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(new(1, 2, 1, 1, 0, 1, [])));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(new(1000, 1, 1, 1, [])));
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        using var held = session.AcquireLastView();
        Assert.AreEqual(0, session.Step(2).TicksAdvanced);
        Assert.IsTrue(survivorFinished);
        Assert.AreEqual(RuntimeHostState.Disposed, session.State);
        Assert.AreEqual(1, session.ExitCode);
        Assert.IsFalse(session.TryGetCommandResult(1, out _));
        Assert.HasCount(1, session.CaptureState().PendingEvents);
        Assert.AreEqual(1UL, session.CaptureState().RandomCursors.Single().Draws);
        Assert.HasCount(1, session.ReadCommittedEvents(0, 10));
        Assert.AreEqual(1L, session.LastSchedule!.Tick);
        Assert.IsFalse(world.TryResolve(Id(10), out _));
        Assert.AreEqual(1L, world.GetStructuralStats().Cancelled);
        using var current = session.AcquireLastView();
        Assert.AreEqual(1L, current!.Latest.Tick);
        var error = diagnostic.GetHistory().Single(item => item.Event == DiagnosticEvent.TickFailed);
        Assert.AreEqual(2L, error.Tick);
        Assert.AreEqual("b-fault", error.SystemKey);
        Assert.AreEqual(WorldPhase.Decisions, error.Phase);
        Assert.IsFalse(error.Message!.Contains("Private detail.", StringComparison.Ordinal));

        session.Dispose();
        Assert.AreEqual(0L, world.GetStorageStats().LiveEntities);
        Assert.ThrowsExactly<ObjectDisposedException>(() => world.TryGetResource<Seats>(out _));
        Assert.IsNull(session.AcquireLastView());
        Assert.AreEqual(1L, held!.Latest.Tick);
    }

    [TestMethod]
    public void UndeclaredAccessAndDuplicateLogicalOutputsFailTheTick()
    {
        foreach (var system in new WorldSystem[]
        {
            new("bad-access", WorldPhase.Decisions, job => job.ReadResource<Seats>()),
            new("duplicate", WorldPhase.Decisions, job => job.Emit(Key(1), 1, [])) { WorkKeys = [1, 2] },
            new("duplicate-stream", WorldPhase.Decisions, job => job.NextRandom(Id(1))) { WorkKeys = [1, 2] },
            new("presentation-stream", WorldPhase.Publication, job => job.NextRandom(Id(1)))
        })
        {
            var diagnostic = new RuntimeDiagnostics(RuntimeHostKind.Headless);
            using var session = CreateSession(FixtureWorld(), 2, diagnostic);
            session.RegisterSystem(system);
            Assert.IsTrue(session.Start());
            Assert.AreEqual(0, session.Step(1).TicksAdvanced);
            Assert.IsEmpty(session.ReadCommittedEvents(0, 10));
            Assert.IsEmpty(session.CaptureState().RandomCursors);
            Assert.IsNull(session.AcquireLastView());
            Assert.AreEqual(system.Key, diagnostic.GetHistory().Single(item => item.Event == DiagnosticEvent.TickFailed)
                .SystemKey);
        }
    }

    private void WriteTrace(WorldSession session, int partitions = 0)
    {
        var trace = session.LastSchedule!;
        TestContext.WriteLine($"fixture=1 seed={Seed} chunkKiB=32 tick={trace.Tick} partitions={partitions} " +
            $"workers={trace.WorkerLimit} peak={trace.PeakConcurrentJobs} " +
            string.Join(" > ", trace.Phases.Select(phase => $"{phase.Phase}({phase.Batches}/{phase.Jobs})")));
    }

    private static WorldSystem Idle(string key, WorldPhase phase = WorldPhase.Decisions) => new(key, phase, _ => { });

    private static WorldSystem Spawn() => new("spawn", WorldPhase.Ingress, job =>
    {
        if (job.Tick.Number != 1)
            return;
        var entity = job.Create(Id(job.WorkKey));
        job.SetStructuralComponent(entity, new Marker(job.WorkKey));
    }) { WriteComponents = [typeof(Marker)], WorkKeys = [4, 2, 1, 3], RequestsStructuralChanges = true };

    private static WorldSystem Draw(int partitions, Barrier? rendezvous) => new("draw", WorldPhase.Decisions, job =>
    {
        if (rendezvous is not null)
            Assert.IsTrue(rendezvous.SignalAndWait(Timeout));
        job.ReadEntities<Marker>((subject, _, marker) =>
        {
            if (marker.Value % partitions != job.WorkKey)
                return;
            Span<byte> data = stackalloc byte[sizeof(ulong)];
            BinaryPrimitives.WriteUInt64LittleEndian(data, job.NextRandom(subject));
            job.Emit(Key(marker.Value), 1, data);
        });
    }) { ReadComponents = [typeof(Marker)], WorkKeys = [.. Enumerable.Range(0, partitions).Reverse()] };

    private static WorldSystem Allocate() => new("allocate", WorldPhase.Allocation, job =>
    {
        var key = Key(3 - job.WorkKey);
        job.Propose(key, commit =>
        {
            var seats = commit.ReadResource<Seats>();
            if (seats.Count > 0)
                commit.WriteResource(new Seats(seats.Count - 1));
            commit.Emit(key, 1, [(byte)(seats.Count > 0 ? 1 : 0)]);
        });
    }) { WorkKeys = [1, 2], WriteResources = [typeof(Seats)] };

    private static WorldSystem Publish() => new("publish", WorldPhase.Publication, job =>
    {
        if (job.WantsView)
            job.ReadEntities<Marker>((_, _, marker) => job.WriteViewItem(Key(marker.Value), [(byte)marker.Value]));
    }) { ReadComponents = [typeof(Marker)] };

    private static World FixtureWorld()
    {
        var world = new World(Seed);
        world.SetResource(new Seats(1));
        world.Components.Register(new ComponentSchema<Marker>("fixture.marker", 1, "E3-05", 4, 4, [],
            value => new(value.GetInt32()), (writer, value) => writer.WriteNumberValue(value.Value)));
        return world;
    }

    private static WorldSession CreateSession(World world, int workers = 1, RuntimeDiagnostics? diagnostics = null,
        IWorldSimulation? simulation = null) =>
        new(world, simulation ?? new NoOpSimulation(), diagnostics ?? new(RuntimeHostKind.Headless),
            new() { MaxWorkers = workers });

    private static void Wait(ManualResetEventSlim signal) => Assert.IsTrue(signal.Wait(Timeout));
    private static PersistentEntityId Id(int value) => new(new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
    private static SimulationOutputKey Key(int id) => new(0, id, Id(id));

    private readonly record struct Seats(int Count);
    private readonly record struct Marker(int Value);

    private sealed class NoOpSimulation : IWorldSimulation
    {
        public long GetRevision(World world) => 0;
        public bool ValidatePayload(in CommandEnvelope command) => true;
        public bool ApplyCommand(World world, in CommandEnvelope command) => true;
        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent) { }
        public void AdvanceTick(World world, in WorldTick tick) { }
    }

    private sealed class IngressSimulation : IWorldSimulation
    {
        public long GetRevision(World world) => 0;
        public bool ValidatePayload(in CommandEnvelope command) => true;
        public bool ApplyCommand(World world, in CommandEnvelope command)
        {
            Increment(world);
            return true;
        }

        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent) => Increment(world);
        public void AdvanceTick(World world, in WorldTick tick) => Increment(world);

        private static void Increment(World world)
        {
            Assert.IsTrue(world.TryGetResource<Seats>(out var value));
            world.SetResource(new Seats(value.Count + 1));
        }
    }
}
