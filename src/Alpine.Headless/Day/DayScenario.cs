using System.Text.Json;
using System.Text.Json.Serialization;
using Alpine.Ecs;

namespace Alpine.Headless;

internal static class DayScenario
{
    internal const int Version = 1;
    internal const int BoardingLimitMillimeters = 1000;
    internal const int WallTickMilliseconds = 100;
    internal const int MaxTicksPerFrame = 8;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    internal static DayInput Create(string name)
    {
        if (name == "conformance")
        {
            return new(name, 41007, 0, 1000, 20, World.DefaultChunkBudget,
                [new(1, 3, 0)], [], [], [0, 1, 9, 10, 11, 20],
                [
                    new(1, 1, 0, 0, DayCommandKind.Spawn, 1),
                    .. new[] { 40, 20, 30, 10 }.Select((id, order) =>
                        new DayCommand(id, 1, 1, order, DayCommandKind.Enqueue, 1, new(id, 1, 1, 0, 1, 0, 0))),
                    new(9001, 10, 3, 0, DayCommandKind.Depart, 1, SubmitAfter: 9),
                    new(9001, 10, 3, 0, DayCommandKind.Depart, 1, SubmitAfter: 9)
                ]);
        }

        var ticks = name == "full" ? 288 : 12;
        const uint arrivalSeed = 7007;
        DayStationInput[] stations = [new(1, 3, 7), new(2, 4, 11), new(3, 5, 13)];
        DayPartyInput[] initial =
        [
            new(30, 1, 1, 0, 1, 100, 10004),
            new(20, 1, 1, 0, 1, 100, 10004),
            new(10, 1, 2, 0, 1, 100, 10004),
            new(40, 1, 6, -1, 1, 100, 0),
            new(50, 2, 1, 0, 1, 100, 10005),
            new(60, 3, 1, 0, 1, 12, 0)
        ];
        DayEdgeInput[] edges =
        [
            new(101, 1, 4, 1000), new(102, 2, 4, 1000), new(103, 3, 4, 1000),
            new(12, 1, 2, 2000), new(13, 1, 3, 3000),
            new(21, 2, 1, 2000), new(23, 2, 3, 3000),
            new(31, 3, 1, 2000), new(32, 3, 2, 3000)
        ];

        var commands = new List<DayCommand>();
        var random = arrivalSeed;
        var partyId = 100;
        for (var tick = 1; tick <= ticks; tick++)
        {
            var slot = (tick - 1) % 24;
            if (slot is 3 or 6 or 9 or 12 or 15 or 18)
            {
                var station = (slot + 3) / 6;
                var kind = slot % 6 == 3 ? DayCommandKind.Close : DayCommandKind.Open;
                commands.Add(new(200_000 + tick, tick, 2, 0, kind, station));
            }

            if (slot % 3 == 0)
            {
                foreach (var station in stations)
                    commands.Add(new(100_000 + 10 * tick + station.Id, tick, 3, station.Id,
                        DayCommandKind.Depart, station.Id));
            }

            if (slot % 3 == 1)
            {
                for (var order = 0; order < 6; order++)
                {
                    var home = 1 + Draw(ref random, 3);
                    var party = new DayPartyInput(++partyId, home, 1 + Draw(ref random, 4), Draw(ref random, 3),
                        tick, 30 + Draw(ref random, 71), 9950 + Draw(ref random, 100));
                    commands.Add(new(party.Id, tick, 1, order, DayCommandKind.Enqueue, home, party));
                }
            }
        }

        var checkpoints = new[] { 0, 1, 4, 7, 10, 12, 72, 144, 216, 288 }.Where(tick => tick <= ticks).ToArray();
        return new(name, 41007, arrivalSeed, 300_000, ticks, World.DefaultChunkBudget, stations, initial,
            edges, checkpoints, [.. commands.OrderBy(command => (command.Tick, command.Source, command.Sequence))]);
    }

    private static int Draw(ref uint state, uint range)
    {
        state = unchecked(state * 1664525u + 1013904223u);
        return (int)((state >> 16) % range);
    }
}

internal enum DayCommandKind { Spawn = 1, Enqueue, Close, Open, Depart }

internal sealed record DayInput(string Scenario, int WorldSeed, uint ArrivalSeed, int TickMilliseconds,
    int Ticks, int ChunkBytes, DayStationInput[] Stations, DayPartyInput[] InitialParties,
    DayEdgeInput[] Edges, int[] Checkpoints, DayCommand[] Commands);
internal sealed record DayStationInput(int Id, int Capacity, int Fare);
internal sealed record DayPartyInput(int Id, int Home, int Size, int Policy, int ArrivalTick, int Balance,
    int OffsetTenthsOfMillimeter);
internal sealed record DayEdgeInput(int Id, int From, int To, int CostMillimeters);
internal sealed record DayCommand(long Id, int Tick, int Source, int Sequence, DayCommandKind Kind, int Station,
    DayPartyInput? Party = null, int SubmitAfter = 0);

internal readonly record struct DayParty(int Id, int Home, int Size, int Policy, int ArrivalTick,
    int Balance, int OffsetMillimeters, int Station, int Dispatch, int FirstSeat);
internal sealed record DayStation(int Id, int Capacity, int Fare, bool Open, bool Stopped, long Balance);
internal sealed record DayAssignment(int Party, int Home, int FirstSeat, int Seats, int[] Route);
internal sealed record DayPosting(int Party, int Debit, int Credit);
internal sealed record DayEvent(string Kind, int Station, long Command, DayAssignment[] Assignments, DayPosting[] Journal);
internal sealed record DayGraph(long Revision, int[] OpenEdges);
internal sealed record DayState(DayGraph Graph, DayStation[] Stations, DayParty[] Parties);
internal sealed record DayResource(string Resource, string Digest);
internal sealed record DayTick(long Tick, DayResource[] Resources, DayCommittedEvent[] Events, DayState? Checkpoint);
internal sealed record DayCommittedEvent(long Sequence, DayEvent Event);
internal sealed record DayTotals(int Parties, int People, int WaitingParties, int WaitingPeople, int BoardedParties,
    int BoardedPeople, int Dispatches, int BlockedDispatches, int ReroutedParties, int ClosureChanges,
    int JournalEntries, long Issued, long PartyBalance, long StationBalance, long Debits, long Credits,
    int CommittedEvents, int AcceptedCommands, int DuplicateCommands);
internal sealed record DayOutcome(DayInput Input, DayTick[] Trace, DayTotals Totals);
internal sealed record DayExecution(string Build, string Runtime, string Platform, string Architecture, string OsArchitecture, int WorkerLimit,
    int PeakConcurrentJobs, int ObservedThreads, long CompletionProbeTick, int[] StagingOrder, bool Reversed,
    int WallTickMilliseconds, int MaxTicksPerFrame, int[] FrameMilliseconds, int FrameCount, int DecisionJobs,
    double ElapsedMilliseconds);
internal sealed record DayReport(int Schema, DayExecution Execution, DayOutcome Outcome);
