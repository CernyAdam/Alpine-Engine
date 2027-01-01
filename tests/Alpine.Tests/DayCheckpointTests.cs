using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Alpine.Ecs;
using Alpine.Headless;
using Alpine.Runtime;

namespace Alpine.Tests;

[TestClass]
public sealed class DayCheckpointTests
{
    [TestMethod]
    [DataRow(16, 64, 1, false)]
    [DataRow(64, 16, 2, true)]
    public void DepartureAtTickTenSurvivesReloadAndRetry(int from, int to, int workers, bool reverse)
    {
        var input = DayScenario.Create("conformance");
        using var probe = new DecisionProbe(workers, 10, reverse);
        var (active, fixture) = Start(input, from, probe, reverse);
        var directory = Directory.CreateTempSubdirectory("alpine-a08-");
        try
        {
            Submit(active, input, 0, reverse);
            Assert.AreEqual(9, active.Step(9).TicksAdvanced, fixture.Failure);
            var duplicate = Submit(active, input, 9, reverse);
            Assert.AreEqual(1, duplicate);
            Assert.AreEqual(2, active.Step(2).TicksAdvanced, fixture.Failure);
            Assert.AreEqual(workers, probe.ObservedThreads);
            if (reverse)
                CollectionAssert.AreEqual(new[] { 1, 0 }, probe.StagingOrder);

            using var held = active.AcquireLastView()!;
            var oldView = held.Latest;
            Assert.AreEqual(11L, oldView.Tick);
            var departure = input.Commands.Last();
            var before = active.ReadCommittedEvents(0, 10).Single();
            AssertDeparture(before);
            AssertSeats(oldView.Items.Single().Data);
            var path = Path.Combine(directory.FullName, "conformance.alpine");
            active.SaveCheckpoint(path, DayFixture.CheckpointFormat(input,
                (session, restored, _) => restored.Register(session, probe, reverse)));
            if (!reverse && Environment.GetEnvironmentVariable("ALPINE_A08_FIXTURE_OUTPUT") is { } output)
                File.Copy(path, output, overwrite: true);

            var frozen = File.ReadAllBytes(path);
            WorldSession.ReloadCheckpoint(ref active, path, DayFixture.CheckpointFormat(input with { Commands = [] },
                (session, restored, _) => restored.Register(session, probe, reverse)), to * 1024, workers,
                reverseAllocation: true);
            Assert.AreEqual(11L, active.CompletedTick);
            Assert.AreSame(oldView, held.Latest);
            Assert.AreEqual(SubmissionStatus.Duplicate, active.Submit(Envelope(departure)));
            Assert.IsTrue(active.TryGetCommandResult(9001, out var receipt));
            Assert.AreEqual(new CommittedCommandResult(9001, 10, CommandOutcome.Applied), receipt);
            Assert.AreEqual(9, active.Step(9).TicksAdvanced);
            var after = active.ReadCommittedEvents(0, 10).Single();
            AssertJournal([before], [after]);
            AssertDeparture(after);
            using var view = active.AcquireLastView()!;
            Assert.AreEqual(20L, view.Latest.Tick);
            AssertSeats(view.Latest.Items.Single().Data);
            CollectionAssert.AreEqual(frozen, File.ReadAllBytes(path));
            Console.WriteLine($"A08 conformance {from} -> {to} KiB, {workers} workers, tick 11 -> 20, event 9001 (sequence 1).");
        }
        finally
        {
            active.Dispose();
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void PortableFixtureContinuesWithoutPriorIngress()
    {
        var input = DayScenario.Create("conformance") with { Commands = [] };
        var path = Environment.GetEnvironmentVariable("ALPINE_A08_FIXTURE_INPUT") ??
            Path.Combine(AppContext.BaseDirectory, "checkpoints", "a08-conformance-v1.alpine");
        var inputDigest = SHA256.HashData(File.ReadAllBytes(path));
        using var probe = new DecisionProbe(1, 10, false);
        using var session = WorldSession.LoadCheckpoint(path, DayFixture.CheckpointFormat(input,
                (active, fixture, _) => fixture.Register(active, probe, reverse: false)),
            new(RuntimeHostKind.Headless), 64 * 1024, reverseAllocation: true);
        Assert.AreEqual(11L, session.CompletedTick);
        Assert.AreEqual(9, session.Step(9).TicksAdvanced);
        var departure = session.ReadCommittedEvents(0, 2).Single();
        AssertDeparture(departure);
        using var lease = session.AcquireLastView()!;
        var state = lease.Latest.Items.Single().Data;
        Assert.AreEqual(20L, lease.Latest.Tick);
        AssertSeats(state);
        CollectionAssert.AreEqual(inputDigest, SHA256.HashData(File.ReadAllBytes(path)));
        if (Environment.GetEnvironmentVariable("ALPINE_A08_RECEIPT_OUTPUT") is { } output)
        {
            var payload = JsonSerializer.Deserialize<DayEvent>(departure.Payload.AsSpan(), DayScenario.Json)!;
            using var receipt = File.Open(output, FileMode.CreateNew);
            JsonSerializer.Serialize(receipt, new
            {
                schema = 1, input.WorldSeed, checkpointSha256 = Convert.ToHexStringLower(inputDigest),
                loadedTick = 11, completedTick = lease.Latest.Tick,
                journal = new { departure.Tick, departure.Sequence, payload.Command, payload.Assignments },
                journalPayloadSha256 = Convert.ToHexStringLower(SHA256.HashData(departure.Payload.AsSpan())),
                finalStateSha256 = Convert.ToHexStringLower(SHA256.HashData(state.AsSpan()))
            }, DayScenario.Json);
        }
    }

    [TestMethod]
    public void EntireRemainingDayJournalAndStateMatchAfterMiddayReload()
    {
        var input = DayScenario.Create("full");
        using var serial = new DecisionProbe(1, 1, false);
        using var parallel = new DecisionProbe(3, 145, true);
        var (reference, referenceDay) = Start(input, 16, serial, reverse: false);
        using var uninterrupted = reference;
        var (active, activeDay) = Start(input, 16, serial, reverse: false);
        var directory = Directory.CreateTempSubdirectory("alpine-a08-");
        try
        {
            const int midpoint = 144;
            var inspection = new ScheduledEvent((long)midpoint * input.TickMilliseconds, 7, 81001,
                DayFixture.InspectLedgerEventKind, []);
            foreach (var session in new[] { uninterrupted, active })
            {
                Assert.AreEqual(0, Submit(session, input, 0, reverse: false));
                Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(inspection));
                Assert.AreEqual(midpoint, session.Step(midpoint).TicksAdvanced);
            }

            var state = active.CaptureState();
            var prefix = active.ReadCommittedEvents(0, 500);
            Assert.AreEqual(1, state.PendingEvents.Length);
            Assert.IsGreaterThan(0, state.Commands.Count(receipt => receipt.Result is null));
            Assert.IsGreaterThan(0, activeDay.States[^1].Checkpoint!.Graph.Revision);
            var path = Path.Combine(directory.FullName, "midday.alpine");
            active.SaveCheckpoint(path, DayFixture.CheckpointFormat(input,
                (session, restored, _) => restored.Register(session, serial, reverse: false)));

            DayFixture? restoredDay = null;
            WorldSession.ReloadCheckpoint(ref active, path, DayFixture.CheckpointFormat(input with { Commands = [] },
                (session, fixture, _) =>
                {
                    fixture.Register(session, parallel, reverse: true);
                    restoredDay = fixture;
                }), 64 * 1024, 3, reverseAllocation: true);
            CollectionAssert.AreEqual(DayFixture.Payload(activeDay.States[^1]).ToArray(),
                DayFixture.Payload(restoredDay!.States[0]).ToArray());
            AssertJournal(prefix, active.ReadCommittedEvents(0, 500));
            Assert.AreEqual(1, active.CaptureState().PendingEvents.Length);
            Assert.AreEqual(144, active.Step(144).TicksAdvanced, restoredDay.Failure);
            Assert.AreEqual(144, uninterrupted.Step(144).TicksAdvanced, referenceDay.Failure);
            Assert.AreEqual(3, parallel.ObservedThreads);
            CollectionAssert.AreEqual(new[] { 2, 1, 0 }, parallel.StagingOrder);

            var expected = uninterrupted.ReadCommittedEvents(prefix.Length, 500);
            var actual = active.ReadCommittedEvents(prefix.Length, 500);
            AssertJournal(expected, actual);
            Assert.AreEqual(1, actual.Count(entry => entry.Scheduled?.Sequence == 81001 && entry.Tick == 145));
            Assert.AreEqual(361, active.ReadCommittedEvents(0, 500).Length);
            CollectionAssert.AreEqual(DayFixture.Payload(referenceDay.States.Skip(midpoint + 1).ToArray()).ToArray(),
                DayFixture.Payload(restoredDay.States.Skip(1).ToArray()).ToArray());
            var final = restoredDay.States[^1].Checkpoint!;
            Assert.AreEqual(582, final.Parties.Length);
            Assert.AreEqual(653, final.Parties.Where(party => party.Dispatch != 0).Sum(party => party.Size));
            Assert.AreEqual(6813L, final.Stations.Sum(station => station.Balance));
            var e307 = DayReplay.Run(input, 1, reverse: false, [], TextWriter.Null).Outcome;
            CollectionAssert.AreEqual(DayFixture.Payload(e307.Trace[^1].Checkpoint).ToArray(),
                DayFixture.Payload(final).ToArray());
            var domainJournal = active.ReadCommittedEvents(0, 500).Where(entry => entry.Scheduled is null)
                .Select(entry => (entry.Tick, Payload: entry.Payload.ToArray())).ToArray();
            var e307Journal = e307.Trace.SelectMany(tick => tick.Events
                .Select(entry => (tick.Tick, Payload: DayFixture.Payload(entry.Event).ToArray()))).ToArray();
            Assert.AreEqual(e307Journal.Length, domainJournal.Length);
            for (var index = 0; index < e307Journal.Length; index++)
            {
                Assert.AreEqual(e307Journal[index].Tick, domainJournal[index].Tick);
                CollectionAssert.AreEqual(e307Journal[index].Payload, domainJournal[index].Payload);
            }
            Assert.AreEqual(0, active.CaptureState().PendingEvents.Length);
            Assert.IsTrue(active.CaptureState().Commands.All(receipt => receipt.Result?.Outcome == CommandOutcome.Applied));
            Console.WriteLine($"A08 full day tick 144 -> 288, {state.Commands.Count(receipt => receipt.Result is null)} pending commands, " +
                $"inspection 81001, prefix {prefix.Length}, remaining {actual.Length}, 582 parties, 653 boarded, 6813 credits.");
        }
        finally
        {
            active.Dispose();
            directory.Delete(recursive: true);
        }
    }

    private static (WorldSession Session, DayFixture Fixture) Start(DayInput input, int kib, DecisionProbe probe, bool reverse)
    {
        var world = new World(input.WorldSeed, kib * 1024);
        var fixture = new DayFixture(input, world, reverse);
        var session = new WorldSession(world, fixture, new(RuntimeHostKind.Headless), new()
        {
            DomainTickMilliseconds = input.TickMilliseconds,
            TicksPerWallSecond = 1000 / DayScenario.WallTickMilliseconds,
            MaxTicksPerFrame = DayScenario.MaxTicksPerFrame,
            MaxWorkers = probe.Workers,
            CommandCapacity = input.Commands.Length
        });
        fixture.Register(session, probe, reverse);
        Assert.IsTrue(session.Start());
        return (session, fixture);
    }

    private static int Submit(WorldSession session, DayInput input, int boundary, bool reverse)
    {
        var commands = input.Commands.Where(command => command.SubmitAfter == boundary);
        var seen = new HashSet<long>();
        var duplicates = 0;
        foreach (var command in reverse ? commands.Reverse() : commands)
        {
            var status = session.Submit(Envelope(command));
            Assert.AreEqual(seen.Add(command.Id) ? SubmissionStatus.Accepted : SubmissionStatus.Duplicate, status);
            if (status == SubmissionStatus.Duplicate)
                duplicates++;
        }
        return duplicates;
    }

    private static CommandEnvelope Envelope(DayCommand command) =>
        new(command.Id, command.Tick, command.Source, command.Sequence, 0, (int)command.Kind, DayFixture.Payload(command));

    private static void AssertDeparture(CommittedWorldEvent entry)
    {
        Assert.AreEqual((1L, 10L, 9001L, "day-settlement"), (entry.Sequence, entry.Tick, entry.OutputKey.Order, entry.SystemKey));
        var payload = JsonSerializer.Deserialize<DayEvent>(entry.Payload.AsSpan(), DayScenario.Json)!;
        Assert.AreEqual(("departed", 9001L), (payload.Kind, payload.Command));
        CollectionAssert.AreEqual(new[] { (10, 1), (20, 2), (30, 3) },
            payload.Assignments.Select(assignment => (assignment.Party, assignment.FirstSeat)).ToArray());
    }

    private static void AssertSeats(ImmutableArray<byte> bytes)
    {
        var state = JsonSerializer.Deserialize<DayState>(bytes.AsSpan(), DayScenario.Json)!;
        CollectionAssert.AreEqual(new[] { (10, 9001, 1), (20, 9001, 2), (30, 9001, 3), (40, 0, 0) },
            state.Parties.Select(party => (party.Id, party.Dispatch, party.FirstSeat)).ToArray());
    }

    private static void AssertJournal(ImmutableArray<CommittedWorldEvent> expected, ImmutableArray<CommittedWorldEvent> actual)
    {
        Assert.AreEqual(expected.Length, actual.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            var left = expected[index];
            var right = actual[index];
            Assert.AreEqual(left with { Payload = right.Payload, Scheduled = right.Scheduled }, right, $"Journal entry {index}.");
            CollectionAssert.AreEqual(left.Payload.ToArray(), right.Payload.ToArray(), $"Journal entry {index} payload.");
            Assert.AreEqual(left.Scheduled.HasValue, right.Scheduled.HasValue);
            if (left.Scheduled is { } source)
            {
                var other = right.Scheduled!.Value;
                Assert.AreEqual(source with { Payload = other.Payload }, other);
                CollectionAssert.AreEqual(source.Payload.ToArray(), other.Payload.ToArray());
            }
        }
    }
}
