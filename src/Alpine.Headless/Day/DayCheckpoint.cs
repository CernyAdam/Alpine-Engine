using Alpine.Ecs;
using Alpine.Runtime;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Headless;

internal sealed partial class DayFixture
{
    internal static WorldCheckpointFormat CheckpointFormat(DayInput input,
        Action<WorldSession, DayFixture, World>? configure = null) =>
        new(new Guid("93419354-0b41-4dd9-9e8e-c1ec27e6dc36"), DayScenario.Version, 1,
        [
            new WorldCheckpointComponent<DayParty>(PartySchema, (writer, _, party) => WriteParty(writer, party),
                (reader, _, _) => ReadParty(reader))
        ], (writer, _, simulation) => ((DayFixture)simulation).WriteDomain(writer),
        (reader, _, world, tick) =>
        {
            var fixture = new DayFixture(input);
            fixture.ReadDomain(reader, world, tick);
            return new CheckpointSimulation(fixture, session => configure?.Invoke(session, fixture, world));
        });

    private static void WriteParty(BinaryWriter writer, DayParty party)
    {
        writer.Write(party.Id);
        writer.Write(party.Home);
        writer.Write(party.Size);
        writer.Write(party.Policy);
        writer.Write(party.ArrivalTick);
        writer.Write(party.Balance);
        writer.Write(party.OffsetMillimeters);
        writer.Write(party.Station);
        writer.Write(party.Dispatch);
        writer.Write(party.FirstSeat);
    }

    private static DayParty ReadParty(BinaryReader reader) => new(reader.ReadInt32(), reader.ReadInt32(),
        reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
        reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

    private void WriteDomain(BinaryWriter writer)
    {
        var snapshot = graph.AcquireSnapshot();
        writer.Write(snapshot.Revision);
        writer.Write(snapshot.Tick);
        WriteList(writer, snapshot.Nodes, (output, node) => output.Write(node.Value));
        WriteList(writer, snapshot.Edges, (output, edge) =>
        {
            output.Write(edge.Id.Value);
            output.Write(edge.From.Value);
            output.Write(edge.To.Value);
            output.Write(edge.Cost);
            output.Write(edge.IsOpen);
        });
        WriteList(writer, [.. stations.Values], (output, station) =>
        {
            output.Write(station.Id);
            output.Write(station.Capacity);
            output.Write(station.Fare);
            output.Write(station.Open);
            output.Write(station.Stopped);
            output.Write(station.Balance);
        });
        WriteList(writer, [.. dispatched.Order()], (output, id) => output.Write(id));
        WriteList(writer, [.. entrants.Values.OrderBy(party => party.Id)], (output, party) =>
        {
            output.Write(party.Id);
            output.Write(party.Home);
            output.Write(party.Size);
            output.Write(party.Policy);
            output.Write(party.ArrivalTick);
            output.Write(party.Balance);
            output.Write(party.OffsetTenthsOfMillimeter);
        });
    }

    private void ReadDomain(BinaryReader reader, World world, long tick)
    {
        var revision = reader.ReadInt64();
        var publishedAt = reader.ReadInt64();
        var nodes = ReadList(reader, input.Stations.Length + 1, 4, entry => new RouteNodeId(entry.ReadInt32()));
        var edges = ReadList(reader, input.Edges.Length, 21, entry => new RouteEdge(new(entry.ReadInt32()),
            new(entry.ReadInt32()), new(entry.ReadInt32()), entry.ReadInt64(), ReadFlag(entry)));
        var savedStations = ReadList(reader, input.Stations.Length, 22, entry => new DayStation(entry.ReadInt32(),
            entry.ReadInt32(), entry.ReadInt32(), ReadFlag(entry), ReadFlag(entry), entry.ReadInt64()));
        foreach (var station in savedStations)
        {
            CheckpointData.Require(input.Stations.Any(spec => (spec.Id, spec.Capacity, spec.Fare) ==
                (station.Id, station.Capacity, station.Fare)) && station.Balance >= 0 &&
                stations.TryAdd(station.Id, station), "Invalid or duplicate checkpoint station.");
        }

        CheckpointData.Require(publishedAt <= tick, "Checkpoint graph publication is in the future.");
        graph = RouteGraph.Restore(revision, publishedAt, nodes, edges);
        if (input.Edges.Length > 0 && tick > 0)
        {
            var expectedNodes = input.Stations.Select(station => station.Id).Append(Destination).Order();
            CheckpointData.Require(revision > 0 && stations.Count == input.Stations.Length &&
                expectedNodes.SequenceEqual(nodes.Select(node => node.Value).Order()) &&
                input.Edges.OrderBy(edge => edge.Id).Select(edge => new RouteEdge(new(edge.Id), new(edge.From),
                    new(edge.To), edge.CostMillimeters, edge.To != Destination || stations[edge.From].Open))
                    .SequenceEqual(edges.OrderBy(edge => edge.Id.Value)), "Checkpoint graph and stations disagree.");
        }
        else
            CheckpointData.Require(revision == 0, "Unexpected published checkpoint graph.");

        foreach (var id in ReadList(reader, MaxRecords, 8, entry => entry.ReadInt64()))
            CheckpointData.Require(id > 0 && dispatched.Add(id), $"Invalid or duplicate checkpoint departure ID {id}.");

        var parties = new List<DayParty>();
        foreach (var entry in ReadList(reader, MaxRecords, 28, item => new DayPartyInput(item.ReadInt32(),
            item.ReadInt32(), item.ReadInt32(), item.ReadInt32(), item.ReadInt32(), item.ReadInt32(), item.ReadInt32())))
        {
            var party = GetParty(world, entry);
            parties.Add(party);
            issued = checked(issued + entry.Balance);
            people = checked(people + entry.Size);
            if (party.Dispatch != 0)
                boarded.Add(party.Id);
        }

        var partyQuery = world.Query(required: [typeof(DayParty)]);
        var storedParties = 0;
        using (var borrow = partyQuery.BorrowRead())
            foreach (var chunk in borrow)
                storedParties += chunk.Count;
        CheckpointData.Require(storedParties == parties.Count, "Unregistered checkpoint day party.");

        foreach (var dispatch in parties.Where(party => party.Dispatch != 0).GroupBy(party => party.Dispatch))
        {
            var first = dispatch.First();
            var seat = 1;
            foreach (var party in dispatch.OrderBy(party => party.FirstSeat))
            {
                CheckpointData.Require(party.FirstSeat == seat && party.Station == first.Station &&
                    stations.TryGetValue(first.Station, out var station) && party.Size <= station.Capacity - seat + 1,
                    "Invalid checkpoint seat occupancy.");
                seat = checked(seat + party.Size);
            }
        }
        try { ValidateParties(tick, [.. parties]); }
        catch (InvalidOperationException failure) { throw new InvalidDataException("Invalid checkpoint day ledger.", failure); }
        States.Add(Capture(tick, [.. parties]));
    }

    private DayParty GetParty(World world, DayPartyInput entry)
    {
        CheckpointData.Require(entry.Id > 0 && entry.Size > 0 && entry.Balance >= 0 &&
            input.Stations.Any(station => station.Id == entry.Home) && entrants.TryAdd(entry.Id, entry),
            "Invalid or duplicate checkpoint party.");
        if (!world.TryResolve(Subject(entry.Id), out var entity) || !world.TryGetComponent(entity, out DayParty party))
            throw new InvalidDataException($"Missing checkpoint party entity {entry.Id}.");
        var initial = ToParty(entry);
        CheckpointData.Require((party.Id, party.Home, party.Policy, party.ArrivalTick, party.OffsetMillimeters) ==
            (initial.Id, initial.Home, initial.Policy, initial.ArrivalTick, initial.OffsetMillimeters) &&
            party.Dispatch >= 0 && party.Balance >= 0, "Checkpoint party fields disagree with the entrant.");
        return party;
    }
}
