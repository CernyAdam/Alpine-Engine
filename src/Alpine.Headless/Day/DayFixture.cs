using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.Headless;

internal sealed partial class DayFixture : IWorldSimulation
{
    internal const int EventKind = 1;
    internal const int InspectLedgerEventKind = 2;
    private const int Destination = 4;
    private readonly DayInput input;
    private RouteGraph graph = new();
    private readonly Dictionary<RouteEdgeId, int> liftStations;
    private readonly SortedDictionary<int, DayStation> stations = [];
    private readonly Dictionary<int, DayPartyInput> entrants = [];
    private readonly HashSet<int> boarded = [];
    private readonly HashSet<long> dispatched = [];
    private readonly List<DayCommand> changes = [];
    private readonly SortedDictionary<int, long> departures = [];
    private readonly List<Request> requests = [];
    private readonly List<Manifest> manifests = [];
    private long issued;
    private int people;

    private static readonly ComponentSchema<DayParty> PartySchema = new(
        "fixture.day.party", DayScenario.Version, "E3-07", 40, 4, [],
        json => json.Deserialize<DayParty>(DayScenario.Json),
        (writer, value) => JsonSerializer.Serialize(writer, value, DayScenario.Json));

    private DayFixture(DayInput input)
    {
        this.input = input;
        liftStations = input.Edges.Where(edge => edge.To == Destination)
            .ToDictionary(edge => new RouteEdgeId(edge.Id), edge => edge.From);
    }

    internal DayFixture(DayInput input, World world, bool reverse) : this(input)
    {
        world.Components.Register(PartySchema);

        if (input.Scenario != "conformance")
        {
            foreach (var station in input.Stations)
                Spawn(station.Id);
        }
        foreach (var party in reverse ? input.InitialParties.Reverse() : input.InitialParties)
            Enqueue(world, party);

        var initial = input.InitialParties.Select(ToParty).OrderBy(party => party.Id).ToArray();
        States.Add(Capture(0, initial));
    }

    internal List<DayTick> States { get; } = [];
    internal string? Failure { get; private set; }

    internal void Register(WorldSession session, DecisionProbe probe, bool reverse)
    {
        WorldSystem[] systems =
        [
            new("day-availability", WorldPhase.Availability, work =>
                work.Propose(default, commit => PublishAvailability(work.Tick.Number, commit))),
            new("day-decisions", WorldPhase.Decisions, work => Decide(work, probe))
            {
                WorkKeys = [.. Enumerable.Range(0, probe.Workers)],
                ReadComponents = [typeof(DayParty)]
            },
            new("day-allocation", WorldPhase.Allocation, work =>
                work.Propose(default, commit => Allocate(work.Tick.Number, commit)))
                { ReadComponents = [typeof(DayParty)] },
            new("day-settlement", WorldPhase.Settlement, work =>
                work.Propose(default, commit => Settle(work.Tick.Number, commit)))
                { WriteComponents = [typeof(DayParty)] },
            new("day-publication", WorldPhase.Publication, PublishState)
                { ReadComponents = [typeof(DayParty)] }
        ];

        foreach (var system in reverse ? systems.Reverse() : systems)
            session.RegisterSystem(system);
    }

    public long GetRevision(World world) => 0;

    public bool ValidatePayload(in CommandEnvelope command)
    {
        var entry = ReadCommand(command);
        return (entry.Id, entry.Tick, entry.Source, entry.Sequence, (int)entry.Kind) ==
            (command.Id, command.Tick, command.Source, command.Sequence, command.Kind);
    }

    public bool ApplyCommand(World world, in CommandEnvelope command)
    {
        var entry = ReadCommand(command);
        switch (entry.Kind)
        {
            case DayCommandKind.Spawn:
                Spawn(entry.Station);
                break;
            case DayCommandKind.Enqueue:
                Enqueue(world, entry.Party!);
                break;
            case DayCommandKind.Close:
            case DayCommandKind.Open:
                changes.Add(entry);
                break;
            case DayCommandKind.Depart:
                if (!departures.TryAdd(entry.Station, entry.Id))
                    return false;
                // The day timetable brings the station vehicle back before each service slot.
                if (input.Edges.Length > 0)
                    stations[entry.Station] = stations[entry.Station] with { Stopped = true };
                break;
            default:
                return false;
        }
        return true;
    }

    public void ApplyEvent(World world, in ScheduledEvent scheduledEvent)
    {
        if (scheduledEvent.Kind != InspectLedgerEventKind || !scheduledEvent.Payload.IsEmpty)
            throw new InvalidOperationException("Unknown day inspection event.");

        var wallets = entrants.Keys.Sum(id =>
        {
            if (!world.TryResolve(Subject(id), out var entity) || !world.TryGetComponent(entity, out DayParty party))
                throw new InvalidOperationException($"Ledger inspection lost party {id}.");
            return (long)party.Balance;
        });
        if (wallets + stations.Values.Sum(station => station.Balance) != issued)
            throw new InvalidOperationException("Scheduled ledger inspection found an imbalance.");
    }

    public void AdvanceTick(World world, in WorldTick tick) { }

    internal static ImmutableArray<byte> Payload<T>(T value) =>
        ImmutableArray.CreateRange(JsonSerializer.SerializeToUtf8Bytes(value, DayScenario.Json));

    private static DayCommand ReadCommand(in CommandEnvelope command) =>
        JsonSerializer.Deserialize<DayCommand>(command.Payload.AsSpan(), DayScenario.Json)!;

    private void Spawn(int id)
    {
        var spec = input.Stations.Single(station => station.Id == id);
        stations.Add(id, new(id, spec.Capacity, spec.Fare, Open: true, Stopped: true, Balance: 0));
    }

    private void Enqueue(World world, DayPartyInput party)
    {
        entrants.Add(party.Id, party);
        people += party.Size;
        issued += party.Balance;
        world.SetComponent(world.Create(Subject(party.Id)), ToParty(party));
    }

    private static DayParty ToParty(DayPartyInput party) => new(party.Id, party.Home, party.Size,
        party.Policy, party.ArrivalTick, party.Balance, (party.OffsetTenthsOfMillimeter + 5) / 10, 0, 0, 0);

    private void PublishAvailability(long tick, SystemCommit commit)
    {
        foreach (var change in changes)
        {
            var station = stations[change.Station];
            var open = change.Kind == DayCommandKind.Open;
            Require(station.Open != open, tick, station.Id, change.Id, "repeated availability change");
            stations[station.Id] = station with { Open = open };
            Emit(commit, new(open ? "opened" : "closed", station.Id, change.Id, [], []));
        }

        if (input.Edges.Length > 0 && (tick == 1 || changes.Count > 0))
        {
            var edges = input.Edges.Select(edge => new RouteEdge(new(edge.Id), new(edge.From), new(edge.To),
                edge.CostMillimeters, edge.To != Destination || stations[edge.From].Open));
            if (!graph.TryPublish(tick, input.Stations.Select(station => new RouteNodeId(station.Id))
                    .Append(new(Destination)), edges, out var error))
                throw new InvalidOperationException(error);
        }
        changes.Clear();
    }

    private void Decide(SystemWork work, DecisionProbe probe)
    {
        var local = new List<Request>();
        if (departures.Count > 0)
        {
            var snapshot = graph.AcquireSnapshot();
            work.ReadEntities<DayParty>((_, entity, party) =>
            {
                if ((party.Id ^ (party.Id / 10)) % probe.Workers != work.WorkKey || party.Dispatch != 0 ||
                    party.ArrivalTick > work.Tick.Number || party.OffsetMillimeters > DayScenario.BoardingLimitMillimeters)
                    return;

                if (input.Edges.Length == 0)
                {
                    local.Add(new(party.Home, party, entity, null));
                    return;
                }

                var route = snapshot.Propose(new(party.Id, entity, new(party.Home), new(Destination)), 4);
                if (route.Path.Status == RouteSearchStatus.Complete)
                {
                    var station = liftStations[route.Path.Edges[^1]];
                    local.Add(new(station, party, entity, route));
                }
            });
        }

        probe.Stage(work, () => work.Propose(new(0, work.WorkKey, default), _ => requests.AddRange(local)));
    }

    private void Allocate(long tick, SystemCommit commit)
    {
        var byStation = requests.OrderBy(request =>
            (request.Station, request.Party.Policy, request.Party.ArrivalTick, request.Party.Id))
            .ToLookup(request => request.Station);
        requests.Clear();

        foreach (var (stationId, dispatch) in departures)
        {
            var station = stations[stationId];
            Require(dispatched.Add(dispatch), tick, stationId, dispatch, "dispatch ID reused");
            var ready = station.Open && station.Stopped;
            var seatsUsed = 0;
            var assignments = new List<Boarding>();
            if (ready)
            {
                foreach (var request in byStation[stationId])
                {
                    var party = request.Party;
                    var fare = checked(party.Size * station.Fare);
                    if (party.Size > station.Capacity - seatsUsed || party.Balance < fare)
                        continue;

                    var current = new RouteRequest(party.Id, request.Entity, new(party.Home), new(Destination));
                    Require(commit.TryReadComponent(request.Entity, out DayParty live) && live == party &&
                        party.Dispatch == 0 && party.ArrivalTick <= tick &&
                        party.OffsetMillimeters <= DayScenario.BoardingLimitMillimeters &&
                        (request.Route is { } route
                            ? liftStations[route.Path.Edges[^1]] == stationId &&
                                graph.CheckTraversal(route, current) == RouteTraversal.Ready
                            : input.Edges.Length == 0 && party.Home == stationId),
                        tick, stationId, dispatch, $"party {party.Id} is ineligible");
                    assignments.Add(new(request, seatsUsed + 1, fare));
                    seatsUsed += party.Size;
                }
            }
            Require(seatsUsed <= station.Capacity, tick, stationId, dispatch, "capacity exceeded");
            manifests.Add(new(station, dispatch, ready, [.. assignments]));
        }
        departures.Clear();
    }

    private void Settle(long tick, SystemCommit commit)
    {
        foreach (var manifest in manifests)
        {
            var (station, dispatch, ready, assignments) = manifest;
            var journal = new List<DayPosting>();
            var balance = station.Balance;
            foreach (var boarding in assignments.OrderBy(assignment => assignment.Request.Party.Id))
            {
                var (request, firstSeat, fare) = boarding;
                var party = request.Party;
                Require(boarded.Add(party.Id), tick, station.Id, dispatch, $"party {party.Id} boarded twice");
                var newBalance = checked(party.Balance - fare);
                var newStationBalance = checked(balance + fare);
                var posting = new DayPosting(party.Id, party.Balance - newBalance, (int)(newStationBalance - balance));
                Require(newBalance >= 0 && posting.Debit == posting.Credit, tick, station.Id, dispatch,
                    $"party {party.Id} has an unbalanced posting");
                balance = newStationBalance;
                journal.Add(posting);
                commit.WriteComponent(request.Entity, party with
                {
                    Balance = newBalance, Station = station.Id, Dispatch = checked((int)dispatch), FirstSeat = firstSeat
                });
            }

            stations[station.Id] = station with { Stopped = !ready && station.Stopped, Balance = balance };
            Emit(commit, new(ready ? "departed" : "blocked", station.Id, dispatch,
                [.. assignments.Select(boarding => new DayAssignment(boarding.Request.Party.Id, boarding.Request.Party.Home,
                    boarding.FirstSeat, boarding.Request.Party.Size,
                    boarding.Request.Route?.Path.Edges.Select(edge => edge.Value).ToArray() ?? []))],
                [.. journal]));
        }
        manifests.Clear();
    }

    private void PublishState(SystemWork work)
    {
        var parties = new List<DayParty>();
        work.ReadEntities<DayParty>((id, _, party) =>
        {
            Require(id == Subject(party.Id), work.Tick.Number, party.Home, party.Dispatch, "party identity changed");
            parties.Add(party);
        });
        var tick = work.Tick.Number;
        var ordered = parties.OrderBy(party => party.Id).ToArray();

        ValidateParties(tick, ordered);
        var state = Capture(tick, ordered);
        States.Add(state);

        if (state.Checkpoint is { } checkpoint)
            work.WriteViewItem(default, Payload(checkpoint).AsSpan());
    }

    private void ValidateParties(long tick, DayParty[] ordered)
    {
        Require(ordered.Length == entrants.Count && ordered.Sum(party => party.Size) == people &&
            ordered.DistinctBy(party => party.Id).Count() == entrants.Count &&
            ordered.Count(party => party.Dispatch != 0) == boarded.Count,
            tick, 0, 0, "party or passenger conservation failed");

        foreach (var party in ordered)
        {
            var settled = party.Dispatch != 0;
            Require(entrants.TryGetValue(party.Id, out var entry) && party.Size == entry.Size &&
                settled == boarded.Contains(party.Id) && (settled
                    ? party.FirstSeat > 0 && dispatched.Contains(party.Dispatch) && stations.ContainsKey(party.Station) &&
                        party.Balance == entry.Balance - party.Size * stations[party.Station].Fare
                    : party.Station == 0 && party.FirstSeat == 0 && party.Balance == entry.Balance),
                tick, party.Home, party.Dispatch, $"party {party.Id} differs from its queue or settlement record");
        }

        Require(ordered.Sum(party => (long)party.Balance) + stations.Values.Sum(station => station.Balance) == issued,
            tick, 0, 0, "currency conservation failed");
    }

    private DayTick Capture(long tick, DayParty[] parties)
    {
        var snapshot = graph.AcquireSnapshot();
        var topology = new DayGraph(snapshot.Revision,
            snapshot.Edges.Where(edge => edge.IsOpen).Select(edge => edge.Id.Value).ToArray());
        var state = new DayState(topology, [.. stations.Values], parties);
        var resources = new List<DayResource> { new("graph", Digest(topology)) };
        foreach (var spec in input.Stations)
        {
            resources.Add(new($"station/{spec.Id}", Digest(new
            {
                station = stations.GetValueOrDefault(spec.Id),
                parties = parties.Where(party => party.Home == spec.Id).ToArray()
            })));
        }

        return new(tick, [.. resources], [], input.Checkpoints.Contains((int)tick) ? state : null);
    }

    private static string Digest<T>(T value) =>
        Convert.ToHexStringLower(SHA256.HashData(Payload(value).AsSpan()));

    private static void Emit(SystemCommit commit, DayEvent value) =>
        commit.Emit(new(value.Station, value.Command, default), EventKind, Payload(value).AsSpan());

    private static PersistentEntityId Subject(int id) => new(new Guid(id, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));

    private void Require(bool condition, long tick, int station, long command, string message)
    {
        if (condition)
            return;

        var resource = station == 0 ? "day" : $"station/{station}";
        Failure = $"tick {tick}, resource {resource}, event {command}: {message}";
        throw new InvalidOperationException(Failure);
    }

    private sealed record Request(int Station, DayParty Party, EntityReference Entity, RouteProposal? Route);
    private sealed record Boarding(Request Request, int FirstSeat, int Fare);
    private sealed record Manifest(DayStation Station, long Dispatch, bool Ready, Boarding[] Assignments);
}

internal sealed class DecisionProbe : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private readonly Barrier started;
    private readonly ManualResetEventSlim[] staged;
    private readonly System.Collections.Concurrent.ConcurrentQueue<(int Key, int Thread)> observed = new();
    private readonly bool reverse;
    private int jobs;

    internal DecisionProbe(int workers, long tick, bool reverse)
    {
        Workers = workers;
        Tick = tick;
        this.reverse = reverse;
        started = new(workers);
        staged = Enumerable.Range(0, workers).Select(_ => new ManualResetEventSlim()).ToArray();
    }

    internal int Workers { get; }
    internal long Tick { get; }
    internal int Jobs => jobs;
    internal int[] StagingOrder => observed.Select(item => item.Key).ToArray();
    internal int ObservedThreads => observed.Select(item => item.Thread).Distinct().Count();

    internal void Stage(SystemWork work, Action stage)
    {
        Interlocked.Increment(ref jobs);
        if (work.Tick.Number != Tick)
        {
            stage();
            return;
        }

        var key = work.WorkKey;
        if (!started.SignalAndWait(Timeout) || (reverse && key + 1 < Workers && !staged[key + 1].Wait(Timeout)))
            throw new InvalidOperationException("Decision workers failed to rendezvous.");
        stage();
        observed.Enqueue((key, Environment.CurrentManagedThreadId));
        staged[key].Set();
    }

    public void Dispose()
    {
        started.Dispose();
        foreach (var signal in staged)
            signal.Dispose();
    }
}
