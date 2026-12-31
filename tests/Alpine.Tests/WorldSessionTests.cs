using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.Tests;

[TestClass]
public sealed class WorldSessionTests
{
    private const int Seed = 41004;

    [TestMethod]
    [DataRow(1, 1, 60)]
    [DataRow(3, 2, 90)]
    [DataRow(4, 1, 240)]
    public void DirectSmoothAndIrregularRunsAgreeAtEqualTicks(int numerator, int denominator, int ticks)
    {
        var options = new WorldSessionOptions
        {
            Scale = new(numerator, denominator),
            MaxTicksPerFrame = 128,
            Backpressure = new(256, 4096)
        };
        var directTime = new ManualTime();
        using var direct = Start(directTime, out var directFixture, options);
        ScheduleFixture(direct);
        Assert.AreEqual(ticks, direct.Step(ticks).TicksAdvanced);
        Assert.AreEqual((Int128)0, direct.CaptureState().Clock.OutstandingTicks);
        Assert.AreEqual(0, directTime.ReadsAfterStartup);
        var expected = direct.CaptureState();
        string[] trace = ["command 11", "command 12", "command 13", "event 999", "event 1000"];
        CollectionAssert.AreEqual(trace, directFixture.Trace.ToArray());

        int[][] partitions = [Enumerable.Repeat(10, 100).ToArray(), [3, 67, 1, 29, 400, 250, 250]];
        foreach (var frames in partitions)
        {
            var time = new ManualTime();
            using var session = Start(time, out var fixture, options);
            ScheduleFixture(session);
            foreach (var elapsed in frames)
            {
                time.Advance(elapsed);
                session.AdvanceFrame();
            }

            var actual = session.CaptureState();
            Assert.AreEqual((long)ticks, actual.CompletedTick);
            Assert.AreEqual(expected.Clock, actual.Clock);
            Assert.AreEqual(expected.CommittedEventCount, actual.CommittedEventCount);
            Assert.AreEqual(2L, actual.CommittedEventCount);
            Assert.AreEqual(0L, actual.CompletedMotionSteps);
            Assert.AreEqual(directFixture.Counters, fixture.Counters);
            Assert.AreEqual(new Counters(3, 6, 2, ticks), fixture.Counters);
            Assert.HasCount(expected.Commands.Length, actual.Commands);
            for (var index = 0; index < expected.Commands.Length; index++)
            {
                var prior = expected.Commands[index];
                var receipt = actual.Commands[index];
                Assert.AreEqual(prior.Result, receipt.Result);
                Assert.AreEqual(prior.Command with { Payload = receipt.Command.Payload }, receipt.Command);
                CollectionAssert.AreEqual(prior.Command.Payload.ToArray(), receipt.Command.Payload.ToArray());
            }
            CollectionAssert.AreEqual(trace, fixture.Trace.ToArray());
            CollectionAssert.AreEqual(directFixture.Ticks.ToArray(), fixture.Ticks.ToArray());
        }
    }

    [TestMethod]
    public void DepartureAtTheBoundaryFollowsTheEventOneMillisecondEarlier()
    {
        using var session = Start(new(), out var fixture, new() { EventCapacity = 3 });
        const int departureKind = 2;
        var departure = Event(1000) with { Kind = departureKind };
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(departure));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(999, source: 2)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(999, source: 1)));
        Assert.AreEqual(SubmissionStatus.OrderConflict, session.ScheduleEvent(Event(999, source: 1)));
        Assert.AreEqual(SubmissionStatus.QueueFull, session.ScheduleEvent(Event(1500)));
        Assert.AreEqual(SubmissionStatus.InvalidEnvelope, session.ScheduleEvent(Event(-1)));
        Assert.AreEqual(SubmissionStatus.InvalidEnvelope, session.ScheduleEvent(Event(long.MaxValue)));

        session.Step(1);
        CollectionAssert.AreEqual(new[] { (999L, 1), (999L, 2) },
            fixture.Events.Select(item => (item.TimeMilliseconds, item.Source)).ToArray());
        Assert.AreEqual(new WorldTick(1, 0, 1000, 0), fixture.Ticks.Single());
        Assert.AreEqual(departure, session.CaptureState().PendingEvents.Single());
        Assert.AreEqual(SubmissionStatus.TooLate, session.ScheduleEvent(Event(999)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(1500)));

        session.Step(1);
        CollectionAssert.AreEqual(new long[] { 999, 999, 1000, 1500 },
            fixture.Events.Select(item => item.TimeMilliseconds).ToArray());
        Assert.AreEqual(departure, fixture.Events.Single(item => item.Kind == departureKind));
        Assert.AreEqual(new WorldTick(2, 1000, 2000, 0), fixture.Ticks.Last());
        Assert.AreEqual(4L, session.CaptureState().CommittedEventCount);
    }

    [TestMethod]
    public void ClockSchedulesSyntheticMotionAndPreservesMotionFraction()
    {
        var options = new WorldSessionOptions { TicksPerWallSecond = 1, MotionStepsPerDomainSecond = 120 };
        var time = new ManualTime();
        using var whole = Start(time, out var fixture, options);
        time.Advance(1000);
        Assert.AreEqual(1, whole.AdvanceFrame().TicksAdvanced);
        Assert.AreEqual(120L, fixture.Ticks.Single().MotionSteps);
        Assert.AreEqual(120L, whole.CaptureState().CompletedMotionSteps);

        using var fraction = Start(new(), out var shorter, options with { DomainTickMilliseconds = 17 });
        fraction.Step(1);
        Assert.AreEqual(2L, fraction.CaptureState().CompletedMotionSteps);
        Assert.AreEqual(40, fraction.CaptureState().MotionRemainder);
        fraction.Step(24);
        Assert.AreEqual(51L, fraction.CaptureState().CompletedMotionSteps);
        Assert.AreEqual(0, fraction.CaptureState().MotionRemainder);
        Assert.AreEqual(3L, shorter.Ticks.Last().MotionSteps);
    }

    [TestMethod]
    public void AdmissionIsBoundedAndRetriesObserveSeparateCommittedOutcomes()
    {
        using var session = Start(new(), out var fixture, new() { CommandCapacity = 2, MaxPayloadBytes = 1 });
        var first = Command(11, 1, source: 1, sequence: 0, revision: 0, payload: 3);
        var stale = Command(12, 1, source: 1, sequence: 1, revision: 0, payload: 7);
        var later = Command(13, 2, source: 0, sequence: 0, revision: 1, payload: 5);
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(stale));
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(first));
        Assert.AreEqual(SubmissionStatus.QueueFull, session.Submit(later with { Payload = [6] }));
        Assert.AreEqual(SubmissionStatus.Duplicate, session.Submit(first with { Payload = [3] }));
        Assert.AreEqual(SubmissionStatus.IdConflict, session.Submit(first with { Payload = [4] }));
        Assert.AreEqual(SubmissionStatus.IdConflict, session.Submit(first with { ExpectedRevision = 1 }));
        Assert.AreEqual(SubmissionStatus.OrderConflict, session.Submit(first with { Id = 22 }));
        Assert.AreEqual(SubmissionStatus.InvalidEnvelope, session.Submit(later with { Payload = [0, 1] }));
        Assert.AreEqual(SubmissionStatus.InvalidEnvelope, session.Submit(later with { ExpectedRevision = -1 }));
        Assert.AreEqual(SubmissionStatus.InvalidEnvelope, session.Submit(later with { Tick = long.MaxValue }));
        Assert.IsFalse(session.TryGetCommandResult(first.Id, out _));
        Assert.IsFalse(session.TryGetCommandResult(stale.Id, out _));

        session.Step(1);
        Result(session, first.Id, 1, CommandOutcome.Applied);
        Result(session, stale.Id, 1, CommandOutcome.RevisionMismatch);
        Assert.AreEqual(SubmissionStatus.Duplicate, session.Submit(first with { Payload = [3] }));
        Assert.AreEqual(SubmissionStatus.IdConflict, session.Submit(first with { Tick = 2 }));
        Assert.AreEqual(SubmissionStatus.TooLate, session.Submit(first with { Id = 31 }));
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(later));
        var malformed = Command(14, 2, 0, 1, 2, 0);
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(malformed));
        session.Step(1);
        Result(session, later.Id, 2, CommandOutcome.Applied);
        Result(session, malformed.Id, 2, CommandOutcome.InvalidPayload);
        var rejected = Command(15, 3, 0, 0, 2, 255);
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(rejected));
        session.Step(1);
        Result(session, rejected.Id, 3, CommandOutcome.Rejected);
        Assert.AreEqual(SubmissionStatus.Duplicate, session.Submit(malformed));
        Assert.AreEqual(new Counters(2, 8, 0, 3), fixture.Counters);
    }

    [TestMethod]
    public void IndependentReasonsAndDeclaredSleepPreserveEarnedTime()
    {
        var time = new ManualTime();
        using var session = Start(time, out _, new() { TicksPerWallSecond = 10, MaxTicksPerFrame = 2 });
        time.Advance(350);
        var earned = session.AdvanceFrame();
        Assert.AreEqual(2, earned.TicksAdvanced);
        Assert.AreEqual((Int128)1, earned.BacklogTicks);
        session.SetPauseReason("user", true);
        session.SetPauseReason("focus", true);
        session.SetPauseReason("focus", true);
        time.Advance(900_000);
        session.SetPauseReason("focus", false);
        session.SetPauseReason("focus", false);
        session.RebaseWallTime();
        var paused = session.CaptureState();
        CollectionAssert.AreEqual(new[] { "user" }, paused.PauseReasons.ToArray());
        Assert.AreEqual(new FixedStepState(1, 1, 2, false), paused.Clock);
        Assert.AreEqual(new TimeScale(0, 1), session.AdvanceFrame().EffectiveScale);
        Assert.AreEqual(0, session.Step(5).TicksAdvanced);

        time.Advance(60_000);
        session.SetPauseReason("user", false);
        Assert.AreEqual(1, session.AdvanceFrame().TicksAdvanced);
        Assert.AreEqual(0, session.AdvanceFrame().TicksAdvanced);
        time.Advance(600_000);
        session.RebaseWallTime();
        time.Advance(49);
        Assert.AreEqual(0, session.AdvanceFrame().TicksAdvanced);
        time.Advance(1);
        Assert.AreEqual(1, session.AdvanceFrame().TicksAdvanced);
        Assert.AreEqual(4L, session.CompletedTick);
    }

    [TestMethod]
    public void ARequestedPauseLatchesAtTheCompletedTickAndSealsThatTicksInputs()
    {
        using var session = Start(new(), out var fixture);
        fixture.DuringTick = tick =>
        {
            if (tick.Number != 1)
                return;
            Assert.AreEqual(0L, session.CompletedTick);
            Assert.AreEqual(SubmissionStatus.TooLate, session.Submit(Command(21, 1, 0, 0, 0, 2)));
            Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(22, 2, 0, 0, 0, 2)));
            Assert.AreEqual(SubmissionStatus.TooLate, session.ScheduleEvent(Event(999)));
            Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(1000)));
            session.SetPauseReason("incident", true);
            session.SetPauseReason("user", true);
            session.SetPauseReason("user", false);
            Assert.AreEqual(0L, session.CompletedTick);
        };

        Assert.AreEqual(1, session.Step(4).TicksAdvanced);
        CollectionAssert.AreEqual(new[] { "incident" }, session.CaptureState().PauseReasons.ToArray());
        Assert.AreEqual(0, session.AdvanceFrame().TicksAdvanced);
        Assert.IsFalse(session.TryGetCommandResult(22, out _));
        session.SetPauseReason("incident", false);
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        Result(session, 22, 2, CommandOutcome.Applied);
        Assert.AreEqual(1000L, fixture.Events.Single().TimeMilliseconds);
    }

    [TestMethod]
    public void OverloadCapsWorkAndReducesAccrualUntilTheBacklogDrains()
    {
        var time = new ManualTime();
        using var session = Start(time, out _, PressureOptions());
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(15, 15, 0, 0, 0, 4)));
        time.Advance(50);
        var overloaded = session.AdvanceFrame();
        Assert.AreEqual(new SessionAdvanceResult(4, 4, 8, new(1, 1), 80), overloaded);
        time.Advance(100);
        var throttled = session.AdvanceFrame();
        Assert.AreEqual(new SessionAdvanceResult(8, 4, 10, new(1, 1), 40), throttled);
        Assert.IsTrue(session.CaptureState().Clock.Throttled);
        Assert.IsFalse(session.TryGetCommandResult(15, out _));

        var drain = new[] { session.AdvanceFrame(), session.AdvanceFrame(), session.AdvanceFrame() };
        CollectionAssert.AreEqual(new[] { 4, 4, 2 }, drain.Select(frame => frame.TicksAdvanced).ToArray());
        Assert.AreEqual((Int128)0, drain.Last().BacklogTicks);
        Assert.AreEqual(new TimeScale(4, 1), drain.Last().EffectiveScale);
        Assert.IsNull(drain.Last().CompletedTicksPerWallSecond);
        Result(session, 15, 15, CommandOutcome.Applied);
        time.Advance(5);
        Assert.AreEqual(1, session.AdvanceFrame().TicksAdvanced);
    }

    [TestMethod]
    public void RunawayBacklogStopsAtABoundaryAndKeepsPendingWork()
    {
        var time = new ManualTime();
        var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Desktop);
        using var session = Start(time, out var fixture, PressureOptions(), diagnostics);
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(1, 1, 0, 0, 0, 2)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(999)));
        time.Advance(350);

        var frame = session.AdvanceFrame();
        Assert.AreEqual(new SessionAdvanceResult(0, 0, 84, new(0, 1), 0), frame);
        Assert.AreEqual(RuntimeHostState.Disposed, session.State);
        Assert.AreEqual(1, session.ExitCode);
        var failure = diagnostics.GetHistory().Single(entry => entry.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual(DiagnosticEvent.ClockBacklogLimitReached, failure.Event);
        Assert.AreEqual(DiagnosticSubsystem.Clock, failure.Subsystem);
        Assert.AreEqual(0L, failure.Tick);
        Assert.IsEmpty(fixture.Trace);
        Assert.IsNull(session.CaptureState().Commands.Single().Result);
        Assert.AreEqual(999L, session.CaptureState().PendingEvents.Single().TimeMilliseconds);
        Assert.AreEqual(SubmissionStatus.SessionClosed, session.Submit(Command(2, 2, 0, 0, 0, 3)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CancellationFinishesTheEntireTickBeforeItStops(bool lifetime)
    {
        using var cancellation = new CancellationTokenSource();
        var time = new ManualTime();
        using var session = Start(time, out var fixture, new() { TicksPerWallSecond = 10 },
            lifetime: lifetime ? cancellation.Token : default);
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(1, 1, 0, 0, 0, 1)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(2, 2, 0, 0, 1, 2)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(999)));
        fixture.DuringTick = _tick =>
        {
            cancellation.Cancel();
            Assert.IsFalse(session.TryGetCommandResult(1, out _));
            Assert.AreEqual(0L, session.CompletedTick);
        };
        time.Advance(300);

        var frame = session.AdvanceFrame(lifetime ? default : cancellation.Token);
        Assert.AreEqual(1, frame.TicksAdvanced);
        Assert.AreEqual(1L, frame.CompletedTick);
        Assert.AreEqual((Int128)2, frame.BacklogTicks);
        Assert.AreEqual(1L, session.CaptureState().CommittedEventCount);
        Result(session, 1, 1, CommandOutcome.Applied);
        Assert.IsFalse(session.TryGetCommandResult(2, out _));
        Assert.AreEqual(new Counters(1, 1, 1, 1), fixture.Counters);
        Assert.AreEqual(0, session.ExitCode);
        Assert.AreEqual(lifetime ? RuntimeHostState.Disposed : RuntimeHostState.Running, session.State);
        if (!lifetime)
        {
            fixture.DuringTick = null;
            Assert.AreEqual(0, session.Step(2, cancellation.Token).TicksAdvanced);
            Assert.AreEqual(2, session.AdvanceFrame().TicksAdvanced);
            Result(session, 2, 2, CommandOutcome.Applied);
        }
    }

    [TestMethod]
    public void AFailedTickLeavesResultsAndCountersAtThePreviousBoundary()
    {
        var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Headless);
        using var session = Start(new(), out var fixture, diagnostics: diagnostics);
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(1, 2, 0, 0, 0, 2)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(1000)));
        fixture.DuringTick = tick =>
        {
            if (tick.Number == 2)
            {
                session.SetPauseReason("incident", true);
                throw new InvalidOperationException("Private detail.");
            }
        };

        Assert.AreEqual(1, session.Step(3).TicksAdvanced);
        var state = session.CaptureState();
        Assert.AreEqual(1L, state.CompletedTick);
        Assert.AreEqual(0L, state.CommittedEventCount);
        Assert.IsNull(state.Commands.Single().Result);
        Assert.AreEqual(1000L, state.PendingEvents.Single().TimeMilliseconds);
        Assert.IsEmpty(state.PauseReasons);
        Assert.AreEqual(1, session.ExitCode);
        var error = diagnostics.GetHistory().Single(entry => entry.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual(DiagnosticEvent.TickFailed, error.Event);
        Assert.AreEqual(2L, error.Tick);
        Assert.IsFalse(error.Message!.Contains("Private detail.", StringComparison.Ordinal));
    }

    [TestMethod]
    public void CaptureCarriesPortableFractionsPauseReasonsAndDeduplication()
    {
        foreach (var frequency in new[] { 1000, 4000 })
        {
            var time = new ManualTime(frequency, initial: 15 * frequency);
            using var session = Start(time, out _, new()
            {
                TicksPerWallSecond = 1, Scale = new(3, 2),
                DomainTickMilliseconds = 17, MotionStepsPerDomainSecond = 120
            });
            Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(2, 1, 0, 0, 0, 2)));
            Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(1, 2, 0, 0, 1, 1)));
            Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(17)));
            session.Step(1);
            time.Advance(frequency / 2);
            session.SetPauseReason("user", true);
            session.SetPauseReason("incident", true);

            var saved = session.CaptureState();
            Assert.AreEqual(new FixedStepState(0, 3, 4, false), saved.Clock);
            Assert.AreEqual(2L, saved.CompletedMotionSteps);
            Assert.AreEqual(40, saved.MotionRemainder);
            CollectionAssert.AreEqual(new[] { "incident", "user" }, saved.PauseReasons.ToArray());
            CollectionAssert.AreEqual(new long[] { 1, 2 }, saved.Commands.Select(item => item.Command.Id).ToArray());
            Assert.IsNull(saved.Commands[0].Result);
            Assert.AreEqual(new CommittedCommandResult(2, 1, CommandOutcome.Applied), saved.Commands[1].Result);
            Assert.AreEqual(17L, saved.PendingEvents.Single().TimeMilliseconds);

            session.SetPauseReason("user", false);
            session.SetPauseReason("incident", false);
            session.Step(1);
            Assert.AreEqual(1L, saved.CompletedTick);
            Assert.IsNull(saved.Commands[0].Result);
            Assert.HasCount(1, saved.PendingEvents);
        }
    }

    [TestMethod]
    public void TwoProducersSubmitOnAnyThreadWhileOnlyTheOwnerDrivesTheWorld()
    {
        using var session = Start(new(), out var fixture);
        var outcomes = new SubmissionStatus[2];
        Exception? wrongThread = null;
        var first = new Thread(() =>
        {
            outcomes[0] = session.Submit(Command(2, 1, 2, 0, 1, 2));
            try
            {
                session.Step(1);
            }
            catch (InvalidOperationException failure)
            {
                wrongThread = failure;
            }
        });
        var second = new Thread(() => outcomes[1] = session.Submit(Command(1, 1, 1, 0, 0, 1)));
        first.Start();
        second.Start();
        Assert.IsTrue(first.Join(TimeSpan.FromSeconds(5)));
        Assert.IsTrue(second.Join(TimeSpan.FromSeconds(5)));
        Assert.IsNotNull(wrongThread);
        CollectionAssert.AreEqual(new[] { SubmissionStatus.Accepted, SubmissionStatus.Accepted }, outcomes);
        Assert.AreEqual(0L, session.CompletedTick);

        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        CollectionAssert.AreEqual(new[] { "command 1", "command 2" }, fixture.Trace.ToArray());
        Assert.AreEqual(new Counters(2, 3, 0, 1), fixture.Counters);
    }

    private static WorldSession Start(ManualTime time, out Fixture fixture, WorldSessionOptions? options = null,
        RuntimeDiagnostics? diagnostics = null, CancellationToken lifetime = default)
    {
        var world = new World(Seed);
        fixture = new Fixture(world);
        var session = new WorldSession(world, fixture, diagnostics ?? new(RuntimeHostKind.Headless), options, time);
        Assert.IsTrue(session.Start(lifetime));
        return session;
    }

    private static WorldSessionOptions PressureOptions() =>
        new() { Scale = new(4, 1), MaxTicksPerFrame = 4, Backpressure = new(8, 80) };

    private static void ScheduleFixture(WorldSession session)
    {
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(13, 1, 2, 0, 2, 3)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(12, 1, 1, 1, 1, 2)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.Submit(Command(11, 1, 1, 0, 0, 1)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(1000)));
        Assert.AreEqual(SubmissionStatus.Accepted, session.ScheduleEvent(Event(999)));
    }

    private static CommandEnvelope Command(long id, long tick, int source, long sequence, long revision, byte payload) =>
        new(id, tick, source, sequence, revision, 1, [payload]);

    private static ScheduledEvent Event(long time, int source = 0) => new(time, source, 0, 1, []);

    private static void Result(WorldSession session, long id, long tick, CommandOutcome outcome)
    {
        Assert.IsTrue(session.TryGetCommandResult(id, out var actual));
        Assert.AreEqual(new CommittedCommandResult(id, tick, outcome), actual);
    }

    private readonly record struct Counters(long Revision, int Total, int Events, long Tick);

    private sealed class Fixture(World world) : IWorldSimulation
    {
        public readonly List<string> Trace = [];
        public readonly List<WorldTick> Ticks = [];
        public readonly List<ScheduledEvent> Events = [];
        public Action<WorldTick>? DuringTick { get; set; }
        public Counters Counters => ReadCounters(world);

        public long GetRevision(World world) => ReadCounters(world).Revision;

        public bool ValidatePayload(in CommandEnvelope command) =>
            command.Kind == 1 && command.Payload.Length == 1 && command.Payload[0] != 0;

        public bool ApplyCommand(World world, in CommandEnvelope command)
        {
            if (command.Payload[0] == 255)
                return false;
            var counters = ReadCounters(world);
            world.SetResource(counters with { Revision = counters.Revision + 1, Total = counters.Total + command.Payload[0] });
            Trace.Add($"command {command.Id}");
            return true;
        }

        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent)
        {
            var counters = ReadCounters(world);
            world.SetResource(counters with { Events = counters.Events + 1 });
            Trace.Add($"event {scheduledEvent.TimeMilliseconds}");
            Events.Add(scheduledEvent);
        }

        public void AdvanceTick(World world, in WorldTick tick)
        {
            DuringTick?.Invoke(tick);
            world.SetResource(ReadCounters(world) with { Tick = tick.Number });
            Ticks.Add(tick);
        }

        private static Counters ReadCounters(World world) =>
            world.TryGetResource<Counters>(out var counters) ? counters : default;
    }

    private sealed class ManualTime(int frequency = 1000, long initial = 0) : TimeProvider
    {
        private long timestamp = initial;
        private int reads;
        public int ReadsAfterStartup => reads - 1;
        public override long TimestampFrequency => frequency;
        public void Advance(long units) => timestamp += units;
        public override long GetTimestamp()
        {
            reads++;
            return timestamp;
        }
    }
}
