using System.Text.Json;
using Alpine.Ecs;
using Alpine.Headless;
using Alpine.Runtime;
using static Alpine.EcsTrial.TrialData;

namespace Alpine.EcsTrial;

internal static class DayWorkload
{
    internal static Evidence Run(TrialCase trial, Candidate candidate, Measurement? measurement)
    {
        var input = DayScenario.Create("full");
        var ballast = trial.Population - trial.Dataset.DayParties;
        Require(ballast >= 0, "Full-day population is smaller than the E3-07 party total.");
        var metadata = "";
        var visits = 0L;
        World? world = null;
        WorldQuery? motion = null;
        Layout[] layouts = [];
        var result = DayReplay.Run(input, trial.Workers, reverse: false, [], TextWriter.Null,
            (seed, _) => candidate.Create(seed), (activeWorld, session) =>
            {
                world = activeWorld;
                Register(world);
                Require(world.Components.TryResolve("fixture.day.party", DayScenario.Version, out var partySchema) &&
                    partySchema!.ValueType == typeof(DayParty) && partySchema.Size == 40, "E3-07 party schema differs.");
                metadata = Metadata(world);
                Populate(world, ballast, trial.Seed, mixed: false);
                motion = world.Query(required: [typeof(Motion)]);
                session.RegisterSystem(new("trial-movement", WorldPhase.Settlement, _ =>
                    visits += StorageWorkloads.Move(motion))
                    { WriteComponents = [typeof(Motion)] });
                measurement?.Start();
            }, (session, _) =>
            {
                if (session.CompletedTick != input.Ticks)
                    return;
                measurement?.Stop();
                measurement?.SampleRetained();
                layouts = Candidate.Layouts(world!);
                StorageWorkloads.VerifyMotion(motion!, ballast, trial.Seed, input.Ticks);
            });

        var outcome = result.Outcome;
        var assignments = outcome.Trace[1].Events[0].Event.Assignments;
        if (trial.Control == "changed-winner")
            assignments[1] = assignments[1] with { Party = 30 };
        VerifyDay(outcome, trial.Dataset);
        Require(visits == (long)ballast * input.Ticks && layouts.Sum(row => row.LiveEntities) == trial.Population &&
            result.Execution.DecisionJobs == trial.Workers * input.Ticks &&
            result.Execution.PeakConcurrentJobs == trial.Workers, "Full-day storage population, movement, or scheduler work differs.");

        var totals = outcome.Totals;
        return new(new(visits, result.Execution.DecisionJobs, trial.Population, outcome.Trace.Length - 1,
            totals.AcceptedCommands, totals.CommittedEvents, totals.Parties, totals.People, totals.Dispatches,
            totals.StationBalance, totals.BlockedDispatches, totals.BoardedPeople, totals.Issued, totals.PartyBalance,
            result.Execution.ObservedThreads, result.Execution.PeakConcurrentJobs),
            Hash(outcome), metadata, layouts);
    }

    private static void VerifyDay(DayOutcome outcome, Dataset dataset)
    {
        var dispatch = outcome.Trace[1].Events[0].Event;
        var winner = dispatch.Assignments.Single(assignment => assignment.FirstSeat == 3);
        Require(winner.Party == dataset.FirstWinner,
            $"Winner differs at tick 1, station {dispatch.Station}, dispatch {dispatch.Command}, seat 3. " +
            $"Expected party {dataset.FirstWinner}, actual {winner.Party}.");
        var totals = outcome.Totals;
        Require(outcome.Trace.Length == 289 &&
            (totals.Parties, totals.People, totals.Dispatches, totals.BlockedDispatches, totals.CommittedEvents,
                totals.AcceptedCommands, totals.StationBalance) ==
            (dataset.DayParties, dataset.DayPeople, 252, 36, 360, 936, 6813L) &&
            totals.PartyBalance + totals.StationBalance == totals.Issued &&
            totals.WaitingPeople + totals.BoardedPeople == totals.People,
            "E3-07 day work, population, or ledger totals differ.");
        Require(Hash(outcome) == dataset.DayDigest, "E3-07 canonical trace differs from the frozen baseline.");
    }

    internal static Evidence VerifyPortable(TrialCase trial, Candidate candidate)
    {
        StorageWorkloads.VerifyLifetime(candidate, trial.Seed);

        var conformance = DayScenario.Create("conformance");
        var result = DayReplay.Run(conformance, 2, reverse: true, [], TextWriter.Null,
            (seed, _) => candidate.Create(seed));
        var knownDigest = Hash(result.Outcome);
        Require(knownDigest == trial.Dataset.ConformanceDigest, "Four-party day differs from the frozen result.");

        var portable = trial.CheckpointPath;
        Require(Digest(File.ReadAllBytes(portable)) == trial.Dataset.CheckpointDigest, "Trackable A08 save digest differs.");
        using var probe = new DecisionProbe(2, 10, true);
        var format = DayFixture.CheckpointFormat(conformance with { Commands = [] },
            (active, fixture, _) => fixture.Register(active, probe, reverse: true));
        using (var restored = Load(portable, format, candidate, 2))
        {
            Require(restored.CompletedTick == 11 && restored.Step(9).TicksAdvanced == 9,
                "A08 conformance did not advance from tick 11 to 20.");
            CompareJournal(restored, result.Outcome);
            using var view = restored.AcquireLastView();
            Require(view!.Latest.Items.Single().Data.AsSpan().SequenceEqual(DayFixture.Payload(result.Outcome.Trace[^1].Checkpoint).AsSpan()),
                "A08 conformance final seats differ after loading the tracked file.");
        }

        // Reuse the E3-10 extraction and restore with pending ingress. The resumed day uses
        // different allocation order and three workers and compares every remaining state and journal entry.
        var directory = Directory.CreateTempSubdirectory("alpine-ecs-trial-");
        try
        {
            var path = Path.Combine(directory.FullName, "midday.alpine");
            var input = DayScenario.Create("full");
            using var validationProbe = new DecisionProbe(1, 1, reverse: false);
            var saveFormat = DayFixture.CheckpointFormat(input, (session, fixture, _) =>
                fixture.Register(session, validationProbe, reverse: false));
            var day = DayReplay.Run(input, 1, reverse: false, [], TextWriter.Null, (seed, _) => candidate.Create(seed),
                boundaryReached: (session, _) =>
                {
                    if (session.CompletedTick == 144)
                        session.SaveCheckpoint(path, saveFormat);
                });
            VerifyDay(day.Outcome, trial.Dataset);

            using var parallel = new DecisionProbe(3, 145, reverse: true);
            DayFixture? resumed = null;
            var checkpoint = DayFixture.CheckpointFormat(input with { Commands = [] }, (session, fixture, _) =>
            {
                resumed = fixture;
                fixture.Register(session, parallel, reverse: true);
            });
            using var loaded = Load(path, checkpoint, candidate, 3);
            Require(loaded.CompletedTick == 144 &&
                loaded.CaptureState().Commands.Count(receipt => receipt.Result is null) == 468 &&
                loaded.Step(144).TicksAdvanced == 144 &&
                parallel.StagingOrder.SequenceEqual(new[] { 2, 1, 0 }),
                "E3-10 midpoint or continuation work differs.");
            CompareJournal(loaded, day.Outcome);
            Require(resumed is not null && resumed.States.Count == 145 &&
                resumed.States.Zip(day.Outcome.Trace.Skip(144)).All(pair =>
                    DayFixture.Payload(pair.First).AsSpan().SequenceEqual(
                        DayFixture.Payload(pair.Second with { Events = [] }).AsSpan())),
                "E3-10 state or resource trace differs after reload.");
            var sections = CheckpointEnvelope.Read(path, domainVersion: 1);
            // The container assigns a publication GUID. Compare its four validated sections.
            var canonical = CheckpointData.Encode(writer =>
            {
                foreach (var section in sections.Values.OrderBy(section => section.Type))
                    CheckpointData.WriteBytes(writer, section.Data);
            });
            var totals = result.Outcome.Totals;
            return new(new(0, 0, totals.Parties, result.Outcome.Trace.Length - 1, totals.AcceptedCommands,
                totals.CommittedEvents, totals.Parties, totals.People, totals.Dispatches, totals.Credits,
                totals.BlockedDispatches, totals.BoardedPeople, totals.Issued, totals.PartyBalance),
                knownDigest, null, [], PortableDigest: Digest(canonical));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static WorldSession Load(string path, WorldCheckpointFormat format, Candidate candidate, int workers)
    {
        // Use the opposite owned budget when feasible. Arch retains its own chunk policy.
        var budget = candidate.Budget == 64 * 1024 ? 16 * 1024 : 64 * 1024;
        return WorldSession.LoadCheckpoint(path, format, new(RuntimeHostKind.Headless, sink: new JsonLinesDiagnosticSink(TextWriter.Null)),
            budget, workers, timeSource: null, reverseAllocation: true, candidate.Create);
    }

    private static void CompareJournal(WorldSession session, DayOutcome expected)
    {
        var events = expected.Trace.SelectMany(tick => tick.Events.Select(entry => (tick.Tick, Entry: entry))).ToArray();
        var actual = session.ReadCommittedEvents(0, int.MaxValue);
        Require(actual.Length == events.Length && actual.Zip(events).All(pair =>
            pair.First.Tick == pair.Second.Tick && pair.First.Sequence == pair.Second.Entry.Sequence &&
            pair.First.Payload.AsSpan().SequenceEqual(DayFixture.Payload(pair.Second.Entry.Event).AsSpan())),
            "Portable checkpoint journal differs.");
    }

    private static string Hash(DayOutcome outcome) => Digest(JsonSerializer.SerializeToUtf8Bytes(outcome, DayScenario.Json));
}
