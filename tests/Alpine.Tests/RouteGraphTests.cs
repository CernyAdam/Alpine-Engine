using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.Tests;

[TestClass]
public sealed class RouteGraphTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly Fixture GraphFixture = JsonSerializer.Deserialize<Fixture>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "route-graph-v1.json")))!;

    public TestContext TestContext { get; set; }

    [TestMethod]
    public void FixtureMatchesExactPathsForNormalReversedAndShuffledInsertion()
    {
        Assert.AreEqual(1, GraphFixture.Version);
        var random = new Random(GraphFixture.Seed);
        PublishAndCheck([.. GraphFixture.Nodes.Select(Node)], GraphFixture.Edges);
        PublishAndCheck([.. GraphFixture.Nodes.Reverse().Select(Node)], [.. GraphFixture.Edges.Reverse()]);
        for (var trial = 0; trial < 8; trial++)
        {
            var nodes = GraphFixture.Nodes.Select(Node).ToArray();
            var edges = GraphFixture.Edges.ToArray();
            random.Shuffle(nodes);
            random.Shuffle(edges);
            PublishAndCheck(nodes, edges);
        }

        static void PublishAndCheck(RouteNodeId[] nodes, FixtureEdge[] edges)
        {
            var graph = new RouteGraph();
            foreach (var publication in GraphFixture.Publications)
            {
                Publish(graph, publication, nodes, edges);
                var snapshot = graph.AcquireSnapshot();
                CollectionAssert.AreEqual(GraphFixture.Nodes, snapshot.Nodes.Select(node => node.Value).ToArray());
                CollectionAssert.AreEqual(GraphFixture.Edges.Select(edge => edge.Id).ToArray(),
                    snapshot.Edges.Select(edge => edge.Id.Value).ToArray());

                foreach (var expected in GraphFixture.Paths.Where(path => path.Revision == publication.Revision))
                    CheckPath(expected, snapshot.FindPath(Node(expected.From), Node(expected.To), expected.Budget,
                        edge => !expected.Exclude.Contains(edge.Id.Value), expected.Revision));
            }
        }
    }

    [TestMethod]
    public void ReachabilityHonorsDirectionFiltersBudgetAndRevision()
    {
        var graph = new RouteGraph();
        Publish(graph, GraphFixture.Publications[0]);
        var open = graph.AcquireSnapshot();

        var forward = open.FindReachable(Node(1), 5, edge => edge.Id.Value != 105);
        Assert.AreEqual(RouteSearchStatus.Complete, forward.Status);
        Assert.AreEqual(4, forward.Expansions);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, forward.Nodes.Select(node => node.Value).ToArray());

        var reverse = open.FindReachable(Node(5), 5, reverse: true);
        Assert.AreEqual(RouteSearchStatus.Complete, reverse.Status);
        Assert.AreEqual(5, reverse.Expansions);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5 }, reverse.Nodes.Select(node => node.Value).ToArray());
        var deferred = open.FindReachable(Node(5), 4, reverse: true);
        Assert.AreEqual(RouteSearchStatus.Deferred, deferred.Status);
        Assert.AreEqual(4, deferred.Expansions);
        Assert.IsEmpty(deferred.Nodes);

        var missing = open.FindReachable(Node(9), 10);
        Assert.AreEqual(RouteSearchStatus.Unreachable, missing.Status);
        Assert.AreEqual(0, missing.Expansions);
        Assert.AreEqual(RouteSearchStatus.Deferred, open.FindPath(Node(6), Node(6), 0).Status);
        var sameNode = open.FindPath(Node(6), Node(6), 1);
        Assert.AreEqual(RouteSearchStatus.Complete, sameNode.Status);
        Assert.AreEqual<UInt128?>(0, sameNode.Cost);
        Assert.IsEmpty(sameNode.Edges);

        Publish(graph, GraphFixture.Publications[1]);
        var closed = graph.AcquireSnapshot();
        var stale = closed.FindPath(Node(1), Node(5), 5, expectedRevision: open.Revision);
        Assert.AreEqual(RouteSearchStatus.Stale, stale.Status);
        Assert.AreEqual(2L, stale.Revision);
        Assert.AreEqual(0, stale.Expansions);
        Assert.IsEmpty(stale.Edges);
        Assert.AreEqual(RouteSearchStatus.Stale, closed.FindReachable(Node(1), 5, expectedRevision: 1).Status);
        var restricted = closed.FindReachable(Node(5), 5, reverse: true, filter: _ => true);
        CollectionAssert.AreEqual(new[] { Node(5) }, restricted.Nodes.ToArray());
    }

    [TestMethod]
    public void InvalidPublicationsPreserveTheLastGoodSnapshotAndAllowSameTickRetry()
    {
        var graph = new RouteGraph();
        Publish(graph, GraphFixture.Publications[0]);
        var held = graph.AcquireSnapshot();
        Reject(2, [.. held.Nodes, held.Nodes[0]], held.Edges, "node ID");
        Reject(2, held.Nodes, [.. held.Edges, held.Edges[0] with { Cost = 999 }], "edge ID");
        Reject(2, held.Nodes, [held.Edges[0] with { To = Node(99), IsOpen = false }], "endpoint");
        Reject(2, held.Nodes, [held.Edges[0] with { From = Node(99) }], "endpoint");
        Reject(2, held.Nodes, [held.Edges[0] with { Cost = -1 }], "negative cost");
        Reject(1, held.Nodes, held.Edges, "Publication tick");

        Publish(graph, GraphFixture.Publications[1]);
        CheckPath(GraphFixture.Paths[0], held.FindPath(Node(1), Node(5), 5));

        void Reject(long tick, IEnumerable<RouteNodeId> nodes, IEnumerable<RouteEdge> edges, string message)
        {
            Assert.IsFalse(graph.TryPublish(tick, nodes, edges, out var error));
            StringAssert.Contains(error!, message);
            Assert.AreSame(held, graph.AcquireSnapshot());
        }
    }

    [TestMethod]
    public async Task HeldReadFinishesOnItsOriginalRevisionWhileClosureIsPublished()
    {
        var graph = new RouteGraph();
        Publish(graph, GraphFixture.Publications[0]);
        var old = graph.AcquireSnapshot();
        using var reading = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var reader = Task.Run(() => old.FindPath(Node(1), Node(5), 5, edge =>
        {
            if (edge.Id.Value == 101)
            {
                reading.Set();
                Assert.IsTrue(resume.Wait(Timeout));
            }
            return true;
        }));

        try
        {
            Assert.IsTrue(reading.Wait(Timeout));
            Publish(graph, GraphFixture.Publications[1]);
            CheckPath(GraphFixture.Paths[1], graph.AcquireSnapshot().FindPath(Node(1), Node(5), 4));
            Assert.IsFalse(reader.IsCompleted);
        }
        finally
        {
            resume.Set();
        }

        CheckPath(GraphFixture.Paths[0], await reader.WaitAsync(Timeout));
        Assert.IsTrue(old.Edges.Single(edge => edge.Id.Value == 105).IsOpen);
    }

    [TestMethod]
    public void ZeroCostCyclesAndParallelEdgesSettleOnceAndKeepFirstPredecessor()
    {
        RouteEdge[] edges = [Edge(11, 1, 2, 0), Edge(10, 1, 2, 0), Edge(12, 2, 2, 0), Edge(13, 2, 1, 0),
            Edge(14, 2, 3, 0), Edge(15, 3, 2, 0), Edge(16, 3, 4, 0)];
        var graph = new RouteGraph();
        foreach (var tick in new[] { 1, 2 })
        {
            Assert.IsTrue(graph.TryPublish(tick, [Node(4), Node(2), Node(1), Node(3)], edges, out var error), error);
            var path = graph.AcquireSnapshot().FindPath(Node(1), Node(4), 4);
            Assert.AreEqual(RouteSearchStatus.Complete, path.Status);
            Assert.AreEqual<UInt128?>(0, path.Cost);
            Assert.AreEqual(4, path.Expansions);
            CollectionAssert.AreEqual(new[] { 10, 14, 16 }, EdgeIds(path));
            Array.Reverse(edges);
        }
    }

    [TestMethod]
    public void ExpensiveRoutesCannotWrapAndObsoleteQueueEntriesDoNotConsumeBudget()
    {
        var graph = new RouteGraph();
        Assert.IsTrue(graph.TryPublish(1, [Node(1), Node(2), Node(3), Node(4), Node(5)],
            [Edge(1, 1, 2, long.MaxValue - 1), Edge(2, 2, 3, long.MaxValue), Edge(3, 1, 3, long.MaxValue),
            Edge(4, 3, 4, long.MaxValue), Edge(5, 2, 5, long.MaxValue), Edge(6, 3, 2, 0),
            Edge(7, 1, 5, long.MaxValue), Edge(8, 2, 5, 0)], out var error), error);
        var snapshot = graph.AcquireSnapshot();
        var direct = snapshot.FindPath(Node(1), Node(3), 4);
        CollectionAssert.AreEqual(new[] { 3 }, EdgeIds(direct));
        Assert.AreEqual<UInt128?>((UInt128)long.MaxValue, direct.Cost);

        var wide = snapshot.FindPath(Node(1), Node(4), 5);
        Assert.AreEqual(RouteSearchStatus.Complete, wide.Status);
        Assert.AreEqual(5, wide.Expansions);
        Assert.AreEqual<UInt128?>(2 * (UInt128)long.MaxValue, wide.Cost);
        CollectionAssert.AreEqual(new[] { 3, 4 }, EdgeIds(wide));

        var all = snapshot.FindReachable(Node(1), 5);
        Assert.AreEqual(RouteSearchStatus.Complete, all.Status);
        Assert.AreEqual(5, all.Expansions);
    }

    [TestMethod]
    public void InterruptedSearchDefersWithoutReturningAPathAndCanBeRetried()
    {
        var graph = new RouteGraph();
        Publish(graph, GraphFixture.Publications[0]);
        var snapshot = graph.AcquireSnapshot();
        using var cancel = new CancellationTokenSource();
        var interrupted = snapshot.FindPath(Node(1), Node(5), 5, edge =>
        {
            Assert.AreEqual(101, edge.Id.Value);
            cancel.Cancel();
            return true;
        }, cancellationToken: cancel.Token);

        Assert.AreEqual(RouteSearchStatus.Deferred, interrupted.Status);
        Assert.AreEqual(1, interrupted.Expansions);
        Assert.AreEqual<UInt128?>(null, interrupted.Cost);
        Assert.IsEmpty(interrupted.Edges);
        var neverStarted = snapshot.FindReachable(Node(1), 5, cancellationToken: cancel.Token);
        Assert.AreEqual(RouteSearchStatus.Deferred, neverStarted.Status);
        Assert.AreEqual(0, neverStarted.Expansions);
        Assert.IsEmpty(neverStarted.Nodes);
        CheckPath(GraphFixture.Paths[0], snapshot.FindPath(Node(1), Node(5), 5));
    }

    [TestMethod]
    public void AdmissionDiscardsDelayedResultsForSupersededRequestsAndRecycledGenerations()
    {
        using var world = new World(GraphFixture.Seed);
        var subject = Subject(1);
        var caller = world.Create(subject);
        var graph = new RouteGraph();
        Publish(graph, GraphFixture.Publications[0]);
        var snapshot = graph.AcquireSnapshot();
        var request = new RouteRequest(41, caller, Node(1), Node(5));
        var delayed = snapshot.Propose(request, 5);
        Assert.AreEqual(RouteTraversal.Ready, graph.CheckTraversal(delayed, request));
        Assert.AreEqual(RouteTraversal.Retry, graph.CheckTraversal(snapshot.Propose(request, 0), request));
        Assert.AreEqual(RouteTraversal.Discarded, graph.CheckTraversal(delayed, request with { Id = 42 }));

        world.Writer.Destroy(caller);
        Assert.IsFalse(world.TryResolve(subject, out _));
        Assert.AreEqual(RouteTraversal.Discarded, graph.CheckTraversal(delayed, null));

        // Reuse even the persistent ID and request number to isolate the generation check.
        world.Create(subject);
        Assert.IsTrue(world.TryResolve(subject, out var replacement));
        Assert.AreEqual(caller.Local.Index, replacement.Local.Index);
        Assert.AreNotEqual(caller.Local.Generation, replacement.Local.Generation);
        var current = request with { Caller = replacement };
        Assert.AreEqual(RouteTraversal.Discarded, graph.CheckTraversal(delayed, current));
        Assert.AreEqual(RouteTraversal.Ready, graph.CheckTraversal(snapshot.Propose(current, 5), current));

        var otherGraph = new RouteGraph();
        Publish(otherGraph, GraphFixture.Publications[0]);
        Assert.AreEqual(RouteTraversal.Retry, otherGraph.CheckTraversal(delayed, request));
    }

    [TestMethod]
    public void ClosureAtDeparturePrecedesDecisionsAndAdmissionAcrossWorkerCounts()
    {
        var serial = RunSession(1);
        var parallel = RunSession(2);
        CollectionAssert.AreEqual(serial, parallel);
        CollectionAssert.AreEqual(new[]
        {
            "1:1:1:Ready:101,103,105", "1:2:1:Ready:101,103,105",
            "2:1:2:Waiting:", "2:2:2:Waiting:",
            "3:1:3:Ready:101,103,105", "3:2:3:Ready:101,103,105"
        }, serial);
    }

    private string[] RunSession(int workers)
    {
        using var started = new Barrier(2);
        using var secondStaged = new ManualResetEventSlim();
        var completion = new ConcurrentQueue<int>();
        var graph = new RouteGraph();
        using var world = new World(GraphFixture.Seed);
        var requests = new Dictionary<int, RouteRequest>
        {
            [2] = new(2, world.Create(Subject(2)), Node(1), Node(5)),
            [1] = new(1, world.Create(Subject(1)), Node(1), Node(5))
        };
        var simulation = new TimedAvailability();
        using var session = new WorldSession(world, simulation, new(RuntimeHostKind.Headless),
            new() { MaxWorkers = workers, DomainTickMilliseconds = 1000 });
        var proposals = new List<RouteProposal>();
        RouteProposal? held = null;

        var availability = new WorldSystem("route-availability", WorldPhase.Availability, job =>
            job.Propose(default, _ => Publish(graph, GraphFixture.Publications[simulation.ChangeIndex])));
        var decisions = new WorldSystem("route-decisions", WorldPhase.Decisions, job =>
        {
            if (workers == 2 && job.Tick.Number == 1)
            {
                Assert.IsTrue(started.SignalAndWait(Timeout));
                if (job.WorkKey == 1)
                    Assert.IsTrue(secondStaged.Wait(Timeout));
            }

            var request = requests[job.WorkKey];
            var snapshot = graph.AcquireSnapshot();
            Assert.AreEqual(job.Tick.Number, snapshot.Tick);
            var proposal = snapshot.Propose(request, 5);
            job.Propose(new(0, request.Id, Subject(job.WorkKey)), _ => proposals.Add(proposal));
            if (job.Tick.Number == 1)
            {
                completion.Enqueue(job.WorkKey);
                if (job.WorkKey == 2)
                    secondStaged.Set();
            }
        }) { WorkKeys = [2, 1] };
        var allocation = new WorldSystem("route-admission", WorldPhase.Allocation, job => job.Propose(default, commit =>
        {
            CollectionAssert.AreEqual(new[] { 1L, 2L }, proposals.Select(proposal => proposal.Request.Id).ToArray());
            foreach (var proposal in proposals)
            {
                var id = proposal.Request.Id;
                Assert.IsTrue(commit.TryResolve(Subject((int)id), out var caller));
                var request = requests[(int)id] with { Caller = caller };
                var result = graph.CheckTraversal(proposal, request);
                var path = proposal.Path;
                var text = $"{job.Tick.Number}:{id}:{path.Revision}:{result}:{string.Join(',', EdgeIds(path))}";
                commit.Emit(new(0, id, Subject((int)id)), 2, Encoding.UTF8.GetBytes(text));
            }

            if (job.Tick.Number == 1)
                held = proposals[0];
            if (job.Tick.Number == GraphFixture.DepartureTick)
            {
                Assert.IsTrue(simulation.DepartureDue);
                Assert.AreEqual(RouteTraversal.Retry, graph.CheckTraversal(held!, requests[1]));
                CheckPath(GraphFixture.Paths[0], held!.Path);
                Assert.AreEqual(RouteTraversal.Waiting, graph.CheckTraversal(proposals[0], requests[1]));
            }
            proposals.Clear();
        }));

        foreach (var system in workers == 1 ? new[] { availability, decisions, allocation } : [allocation, decisions, availability])
            session.RegisterSystem(system);
        Assert.IsTrue(session.Start());
        foreach (var publication in GraphFixture.Publications)
            Assert.AreEqual(SubmissionStatus.Accepted,
                session.ScheduleEvent(new((publication.Tick - 1) * 1000, 0, publication.Revision, 1,
                    [(byte)(publication.Revision - 1)])));
        Assert.AreEqual(SubmissionStatus.Accepted,
            session.ScheduleEvent(new((GraphFixture.DepartureTick - 1) * 1000, 1, 4, 2, [])));

        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        var trace = session.LastSchedule!;
        Assert.AreEqual(workers, trace.PeakConcurrentJobs);
        CollectionAssert.AreEqual(workers == 1 ? new[] { 1, 2 } : [2, 1], completion.ToArray());
        Assert.AreEqual(2, session.Step(2).TicksAdvanced);
        var events = session.ReadCommittedEvents(0, 20);
        Assert.HasCount(10, events);
        Assert.AreEqual(GraphFixture.DepartureTick,
            events.Single(entry => entry.Scheduled is { Kind: 2 }).Tick);

        TestContext.WriteLine($"fixture={GraphFixture.Version} seed={GraphFixture.Seed} chunkKiB={world.ChunkBudget / 1024} " +
            $"ticks={session.CompletedTick} workers={trace.WorkerLimit} peak={trace.PeakConcurrentJobs} " +
            $"events={events.Length} " + string.Join(" > ", trace.Phases.Select(phase => $"{phase.Phase}({phase.Batches}/{phase.Jobs})")));
        return events.Where(entry => entry.SystemKey == "route-admission")
            .Select(entry => Encoding.UTF8.GetString(entry.Payload.AsSpan())).ToArray();
    }

    private static void Publish(RouteGraph graph, Publication publication, RouteNodeId[]? nodes = null, FixtureEdge[]? edges = null)
    {
        Assert.IsTrue(graph.TryPublish(publication.Tick, nodes ?? GraphFixture.Nodes.Select(Node),
            (edges ?? GraphFixture.Edges).Select(edge => Edge(edge.Id, edge.From, edge.To, edge.Cost) with
            { IsOpen = !publication.ClosedEdges.Contains(edge.Id) }), out var error), error);
        Assert.AreEqual(publication.Revision, graph.AcquireSnapshot().Revision);
    }

    private static void CheckPath(ExpectedPath expected, RoutePath actual)
    {
        Assert.AreEqual(expected.Revision, actual.Revision, expected.Name);
        Assert.AreEqual(Enum.Parse<RouteSearchStatus>(expected.Status), actual.Status, expected.Name);
        Assert.AreEqual(expected.Expansions, actual.Expansions, expected.Name);
        Assert.AreEqual((UInt128?)expected.Cost, actual.Cost, expected.Name);
        CollectionAssert.AreEqual(expected.Edges, EdgeIds(actual), expected.Name);
    }

    private static int[] EdgeIds(RoutePath path) => path.Edges.Select(edge => edge.Value).ToArray();
    private static RouteNodeId Node(int id) => new(id);
    private static RouteEdge Edge(int id, int from, int to, long cost) => new(new(id), Node(from), Node(to), cost);
    private static PersistentEntityId Subject(int id) => new(new Guid(id, 0, 0, new byte[8]));

    private sealed record Fixture(int Version, int Seed, int[] Nodes, FixtureEdge[] Edges, Publication[] Publications,
        long DepartureTick, ExpectedPath[] Paths);
    private sealed record FixtureEdge(int Id, int From, int To, long Cost);
    private sealed record Publication(long Tick, long Revision, int[] ClosedEdges);
    private sealed record ExpectedPath(string Name, long Revision, int From, int To, int[] Exclude, int Budget,
        string Status, int Expansions, long? Cost, int[] Edges);

    private sealed class TimedAvailability : IWorldSimulation
    {
        public int ChangeIndex { get; private set; }
        public bool DepartureDue { get; private set; }

        public long GetRevision(World world) => 0;
        public bool ValidatePayload(in CommandEnvelope command) => false;
        public bool ApplyCommand(World world, in CommandEnvelope command) => false;

        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent)
        {
            if (scheduledEvent.Kind == 1)
                ChangeIndex = scheduledEvent.Payload[0];
            else
                DepartureDue = true;
        }

        public void AdvanceTick(World world, in WorldTick tick) { }
    }
}
