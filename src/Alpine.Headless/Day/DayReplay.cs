using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.Headless;

internal static class DayReplay
{
    internal static DayReport Run(DayInput input, int workers, bool reverse, int[] frames, TextWriter errors,
        Func<int, int, World>? createWorld = null, Action<World, WorldSession>? configure = null,
        Action<WorldSession, DayFixture>? boundaryReached = null)
    {
        var timer = Stopwatch.StartNew();
        using var world = createWorld?.Invoke(input.WorldSeed, input.ChunkBytes) ?? new World(input.WorldSeed, input.ChunkBytes);
        var fixture = new DayFixture(input, world, reverse);
        using var probe = new DecisionProbe(workers, input.Scenario == "conformance" ? 10 : 1, reverse);
        var time = new ReplayTime();
        using var session = new WorldSession(world, fixture,
            new(RuntimeHostKind.Headless, sink: new JsonLinesDiagnosticSink(errors)), new()
            {
                DomainTickMilliseconds = input.TickMilliseconds,
                TicksPerWallSecond = 1000 / DayScenario.WallTickMilliseconds,
                MaxTicksPerFrame = DayScenario.MaxTicksPerFrame,
                MaxWorkers = workers,
                CommandCapacity = input.Commands.Length
            }, time);
        fixture.Register(session, probe, reverse);
        configure?.Invoke(world, session);
        Require(session.Start(), "Day session could not start.");

        var ingress = input.Commands.ToLookup(command => command.SubmitAfter);
        var accepted = new Dictionary<long, DayCommand>();
        var duplicates = 0;
        var frameCount = 0;
        var peakJobs = 0;
        var boundaries = input.Checkpoints.Select(tick => (long)tick).Union(ingress.Select(group => (long)group.Key))
            .Order().ToArray();
        foreach (var boundary in boundaries)
        {
            while (session.CompletedTick < boundary && session.ExitCode == 0)
            {
                if (frames.Length == 0)
                {
                    Require(session.Step(1).TicksAdvanced == 1, fixture.Failure ?? "Day step failed.");
                }
                else
                {
                    var elapsed = Math.Min(frames[frameCount % frames.Length],
                        boundary * DayScenario.WallTickMilliseconds - time.GetTimestamp());
                    time.Advance(elapsed);
                    session.AdvanceFrame();
                    frameCount++;
                }

                peakJobs = Math.Max(peakJobs, session.LastSchedule?.PeakConcurrentJobs ?? 0);
            }
            Require(session.ExitCode == 0 && session.CompletedTick == boundary,
                fixture.Failure ?? $"Day stopped at tick {session.CompletedTick} before boundary {boundary}.");

            if (boundary > 0 && input.Checkpoints.Contains((int)boundary))
            {
                using var view = session.AcquireLastView();
                var checkpoint = fixture.States[(int)boundary].Checkpoint;
                Require(view?.Latest.Tick == boundary &&
                    view.Latest.Items.Single().Data.AsSpan().SequenceEqual(DayFixture.Payload(checkpoint).AsSpan()),
                    $"Published state differs at tick {boundary}.");
            }

            var batch = ingress[(int)boundary];
            foreach (var command in reverse ? batch.Reverse() : batch)
            {
                var added = accepted.TryAdd(command.Id, command);
                var status = session.Submit(new(command.Id, command.Tick, command.Source, command.Sequence, 0,
                    (int)command.Kind, DayFixture.Payload(command)));
                Require(status == (added ? SubmissionStatus.Accepted : SubmissionStatus.Duplicate),
                    $"Submission at tick {boundary}, resource station/{command.Station}, event {command.Id}: {status}.");
                if (!added)
                    duplicates++;
            }
            boundaryReached?.Invoke(session, fixture);
        }

        foreach (var command in accepted.Values.OrderBy(command => (command.Tick, command.Source, command.Sequence)))
        {
            Require(session.TryGetCommandResult(command.Id, out var result) &&
                (result.Tick, result.Outcome) == (command.Tick, CommandOutcome.Applied),
                $"Command result at tick {command.Tick}, resource station/{command.Station}, event {command.Id}: {result}.");
        }

        Require(peakJobs == workers && probe.ObservedThreads == workers && probe.Jobs == input.Ticks * workers &&
            (!reverse || probe.StagingOrder.SequenceEqual(Enumerable.Range(0, workers).Reverse())),
            "Decision worker counts or staging order differ from the requested run.");

        var journal = session.ReadCommittedEvents(0, int.MaxValue);
        Require(journal.Length == session.CaptureState().CommittedEventCount, "The session journal is incomplete.");
        var committed = journal.Select(entry =>
        {
            var value = JsonSerializer.Deserialize<DayEvent>(entry.Payload.AsSpan(), DayScenario.Json)!;
            Require(entry.Kind == DayFixture.EventKind &&
                (entry.OutputKey.Group, entry.OutputKey.Order) == (value.Station, value.Command),
                $"Journal key differs at tick {entry.Tick}, resource station/{value.Station}, event {value.Command}.");
            return (entry.Tick, Committed: new DayCommittedEvent(entry.Sequence, value));
        }).ToArray();

        var expectedEvents = accepted.Values.Where(command => command.Kind is
                DayCommandKind.Close or DayCommandKind.Open or DayCommandKind.Depart)
            .OrderBy(command => (command.Tick, command.Source, command.Station, command.Id)).ToArray();
        Require(committed.Length == expectedEvents.Length, "The committed event count differs from the schedule.");
        foreach (var pair in committed.Zip(expectedEvents))
        {
            var ((tick, item), command) = pair;
            var expectedKind = command.Kind switch
            {
                DayCommandKind.Close => item.Event.Kind == "closed",
                DayCommandKind.Open => item.Event.Kind == "opened",
                _ => item.Event.Kind is "departed" or "blocked"
            };
            Require((tick, item.Event.Station, item.Event.Command) == (command.Tick, command.Station, command.Id) &&
                expectedKind, $"Journal order differs at tick {tick}, resource station/{command.Station}, event {command.Id}.");
        }

        var eventsByTick = committed.ToLookup(item => item.Tick, item => item.Committed);
        var traces = fixture.States.Select(state => state with { Events = [.. eventsByTick[state.Tick]] }).ToArray();
        var last = traces[^1].Checkpoint!;
        var totals = Summarize(last, input, accepted.Values, committed, duplicates);

        if (input.Scenario == "conformance")
            CheckConformance(traces, totals);

        var execution = new DayExecution(RuntimeInfo.InformationalVersion, RuntimeInformation.FrameworkDescription,
            RuntimeInformation.RuntimeIdentifier, RuntimeInformation.ProcessArchitecture.ToString(),
            RuntimeInformation.OSArchitecture.ToString(),
            workers, peakJobs, probe.ObservedThreads, probe.Tick, probe.StagingOrder, reverse,
            DayScenario.WallTickMilliseconds, DayScenario.MaxTicksPerFrame, frames, frameCount,
            probe.Jobs, timer.Elapsed.TotalMilliseconds);
        return new(DayScenario.Version, execution, new(input, traces, totals));
    }

    private static DayTotals Summarize(DayState last, DayInput input, IEnumerable<DayCommand> commands,
        (long Tick, DayCommittedEvent Committed)[] committed, int duplicates)
    {
        var events = committed.Select(entry => entry.Committed.Event).ToArray();
        var seated = last.Parties.Where(party => party.Dispatch != 0).ToDictionary(party => party.Id);
        var seats = events.SelectMany(item => item.Assignments).ToArray();
        var postings = events.SelectMany(item => item.Journal).ToArray();
        var issued = input.InitialParties.Sum(party => (long)party.Balance)
            + commands.Sum(command => (long)(command.Party?.Balance ?? 0));
        var stationBalance = last.Stations.Sum(station => station.Balance);
        var debits = postings.Sum(posting => (long)posting.Debit);
        var credits = postings.Sum(posting => (long)posting.Credit);
        Require(debits == credits && credits == stationBalance && seats.Length == seated.Count &&
            seats.Sum(seat => seat.Seats) == seated.Values.Sum(party => party.Size),
            "Final currency or passenger totals differ from the committed journal.");

        foreach (var (tick, entry) in committed)
        {
            var item = entry.Event;
            var station = input.Stations.Single(station => station.Id == item.Station);
            var context = $"tick {tick}, resource station/{item.Station}, event {item.Command}";
            var nextSeat = 1;
            foreach (var assignment in item.Assignments)
            {
                Require(seated.TryGetValue(assignment.Party, out var party) &&
                    (party.Home, party.Station, (long)party.Dispatch, party.FirstSeat, party.Size) ==
                    (assignment.Home, item.Station, item.Command, assignment.FirstSeat, assignment.Seats) &&
                    assignment.FirstSeat == nextSeat && assignment.Seats > 0,
                    $"Seat assignment differs at {context}, party {assignment.Party}.");
                nextSeat += assignment.Seats;
            }
            var expectedJournal = item.Assignments.OrderBy(assignment => assignment.Party)
                .Select(assignment => new DayPosting(assignment.Party, assignment.Seats * station.Fare,
                    assignment.Seats * station.Fare));
            Require(nextSeat <= station.Capacity + 1 && item.Journal.SequenceEqual(expectedJournal),
                $"Capacity or journal differs at {context}.");
        }

        return new(last.Parties.Length, last.Parties.Sum(party => party.Size), last.Parties.Length - seated.Count,
            last.Parties.Sum(party => party.Size) - seated.Values.Sum(party => party.Size), seated.Count,
            seated.Values.Sum(party => party.Size), events.Count(item => item.Kind == "departed"),
            events.Count(item => item.Kind == "blocked"), seated.Values.Count(party => party.Home != party.Station),
            events.Count(item => item.Kind is "closed" or "opened"), postings.Length, issued,
            last.Parties.Sum(party => (long)party.Balance), stationBalance, debits, credits, events.Length,
            commands.Count(), duplicates);
    }

    private static void CheckConformance(DayTick[] trace, DayTotals totals)
    {
        var departure = trace[10].Events.Single().Event;
        Require(departure.Kind == "departed" && departure.Command == 9001 &&
            departure.Assignments.Select(item => (item.Party, item.FirstSeat, item.Seats))
                .SequenceEqual(new[] { (10, 1, 1), (20, 2, 1), (30, 3, 1) }) &&
            totals.Dispatches == 1 && totals.CommittedEvents == 1 && totals.DuplicateCommands == 1,
            "Conformance departure or seat order differs at tick 10, resource station/1, event 9001.");
        Require(trace[9].Checkpoint!.Stations.Single().Stopped,
            "Conformance vehicle was not stopped at tick 9, resource station/1, event 1.");
        foreach (var tick in new[] { 11, 20 })
        {
            var view = trace[tick].Checkpoint!;
            Require(!view.Stations.Single().Stopped && view.Parties
                .Select(party => (party.Id, party.Dispatch, party.FirstSeat))
                .SequenceEqual(new[] { (10, 9001, 1), (20, 9001, 2), (30, 9001, 3), (40, 0, 0) }),
                $"Conformance state differs at tick {tick}, resource station/1, event 9001.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class ReplayTime : TimeProvider
    {
        private long elapsed;

        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => elapsed;
        internal void Advance(long milliseconds) => elapsed += milliseconds;
    }
}
