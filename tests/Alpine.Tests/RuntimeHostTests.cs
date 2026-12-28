using System.Text.Json;
using Alpine.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class RuntimeHostTests
{
    [TestMethod]
    [DataRow(1, "start 1")]
    [DataRow(2, "start 1,start 2,stop 1")]
    [DataRow(3, "start 1,start 2,start 3,stop 2,stop 1")]
    [DataRow(4, "start 1,start 2,start 3,stop 3,stop 2,stop 1")]
    public void StartupFailuresUnwindOnlySuccessfulStagesInReverse(int failingStage, string expectedCalls)
    {
        var calls = new List<string>();
        var time = new FakeMonotonicTime { FailTimestampRead = failingStage == 4 };
        using var stderr = new StringWriter();
        var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Headless, sink: new JsonLinesDiagnosticSink(stderr));
        var services = Enumerable.Range(1, 3)
            .Select(stage => new TestService(
                () =>
                {
                    calls.Add($"start {stage}");
                    if (stage == failingStage)
                        throw new InvalidOperationException("/private/example/path user=example environment=secret");
                },
                () => calls.Add($"stop {stage}")))
            .ToArray();
        using var host = new RuntimeHost(diagnostics, new FixedStepClock(1, 8, time), services);

        Assert.IsFalse(host.Start());
        Assert.AreNotEqual(0, host.ExitCode);
        Assert.AreEqual(RuntimeHostState.Disposed, host.State);
        host.Stop();
        host.Dispose();
        CollectionAssert.AreEqual(expectedCalls.Split(','), calls);

        var history = diagnostics.GetHistory();
        var error = history.Single(entry => entry.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual(failingStage == 4 ? DiagnosticEvent.ClockInitializationFailed :
            DiagnosticEvent.ServiceInitializationFailed, error.Event);
        Assert.AreEqual(failingStage == 4 ? (int?)null : failingStage, error.ServiceStage);
        CollectionAssert.AreEqual(new[]
        {
            DiagnosticEvent.Initializing, error.Event, DiagnosticEvent.Stopping, DiagnosticEvent.Disposed
        }, history.Select(entry => entry.Event).ToArray());

        var persisted = stderr.ToString();
        var lines = persisted.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount(4, lines);
        using var persistedError = JsonDocument.Parse(lines[1]);
        var entry = persistedError.RootElement;
        Assert.AreEqual("error", entry.GetProperty("severity").GetString());
        Assert.AreEqual(failingStage == 4 ? "clock" : "lifecycle", entry.GetProperty("subsystem").GetString());
        Assert.AreEqual(RuntimeInfo.InformationalVersion, entry.GetProperty("build").GetString());
        Assert.AreEqual(diagnostics.OperationId, entry.GetProperty("operationId").GetGuid());
        Assert.AreEqual(TimeSpan.Zero, entry.GetProperty("utc").GetDateTimeOffset().Offset);
        Assert.IsFalse(entry.TryGetProperty("tick", out _));
        Assert.IsFalse(string.IsNullOrWhiteSpace(entry.GetProperty("message").GetString()));
        Assert.IsFalse(persisted.Contains("/private/example/path", StringComparison.Ordinal));
        Assert.IsFalse(persisted.Contains("user=example", StringComparison.Ordinal));
        Assert.IsFalse(persisted.Contains("environment=secret", StringComparison.Ordinal));
        Assert.IsFalse(persisted.Contains("Private provider detail", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void CancellationOrDisposalDuringTickFinishesItBeforeOrderedCleanup(bool cancel)
    {
        var time = new FakeMonotonicTime();
        using var cancellation = new CancellationTokenSource();
        var calls = new List<string>();
        using var host = new RuntimeHost(new RuntimeDiagnostics(RuntimeHostKind.Desktop),
            new FixedStepClock(1, 8, time),
            new TestService(() => calls.Add("start first"), () => calls.Add("stop first")),
            new TestService(() => calls.Add("start second"), () => calls.Add("stop second")));
        Assert.AreEqual(RuntimeHostState.Created, host.State);
        Assert.IsTrue(host.Start(cancellation.Token));
        Assert.AreEqual(RuntimeHostState.Running, host.State);
        time.Advance(30);

        Assert.AreEqual(1, host.AdvanceFrame(tick =>
        {
            calls.Add($"begin tick {tick}");
            if (cancel)
                cancellation.Cancel();
            else
                host.Dispose();

            Assert.AreEqual(RuntimeHostState.Running, host.State);
            Assert.AreEqual(0L, host.CompletedTicks);
            calls.Add($"finish tick {tick}");
        }));

        Assert.AreEqual(1L, host.CompletedTicks);
        Assert.AreEqual((Int128)2, host.Clock.OutstandingTicks);
        Assert.AreEqual(RuntimeHostState.Disposed, host.State);
        Assert.AreEqual(0, host.ExitCode);
        host.Stop();
        host.Dispose();
        CollectionAssert.AreEqual(new[]
        {
            "start first", "start second", "begin tick 1", "finish tick 1", "stop second", "stop first"
        }, calls);
    }

    [TestMethod]
    public void CancellationDuringStartupUnwindsCompletedInitialization()
    {
        using var cancellation = new CancellationTokenSource();
        var calls = new List<string>();
        using var host = new RuntimeHost(new RuntimeDiagnostics(RuntimeHostKind.Headless),
            new FixedStepClock(1, 8),
            new TestService(cancellation.Cancel, () => calls.Add("stop first")),
            new TestService(() => calls.Add("start second"), () => calls.Add("stop second")));

        Assert.IsFalse(host.Start(cancellation.Token));
        Assert.AreEqual(0, host.ExitCode);
        Assert.AreEqual(RuntimeHostState.Disposed, host.State);
        CollectionAssert.AreEqual(new[] { "stop first" }, calls);
    }

    [TestMethod]
    public void IndependentSessionsCanRunAndStopInTheSameLifetime()
    {
        var playerTime = new FakeMonotonicTime();
        var replayTime = new FakeMonotonicTime();
        using var player = new RuntimeHost(new RuntimeDiagnostics(RuntimeHostKind.Desktop),
            new FixedStepClock(1, 8, playerTime));
        using var replay = new RuntimeHost(new RuntimeDiagnostics(RuntimeHostKind.Headless),
            new FixedStepClock(1, 8, replayTime));
        Assert.IsTrue(player.Start());
        Assert.IsTrue(replay.Start());

        var playerTicks = new List<long>();
        var replayTicks = new List<long>();
        using var pause = player.Clock.Pause();
        playerTime.Advance(100);
        Assert.AreEqual(0, player.AdvanceFrame(playerTicks.Add));
        Assert.AreEqual(2, replay.AdvanceTicks(2, replayTicks.Add));
        replay.Dispose();

        Assert.AreEqual(RuntimeHostState.Running, player.State);
        Assert.AreEqual(RuntimeHostState.Disposed, replay.State);
        Assert.AreNotEqual(player.Diagnostics.OperationId, replay.Diagnostics.OperationId);
        pause.Dispose();
        playerTime.Advance(10);
        Assert.AreEqual(1, player.AdvanceFrame(playerTicks.Add));
        CollectionAssert.AreEqual(new long[] { 1 }, playerTicks);
        CollectionAssert.AreEqual(new long[] { 1, 2 }, replayTicks);
        Assert.HasCount(2, player.Diagnostics.GetHistory());
        Assert.HasCount(4, replay.Diagnostics.GetHistory());
    }

    [TestMethod]
    public void CleanupContinuesAfterAServiceAndTheDiagnosticSinkFail()
    {
        var calls = new List<string>();
        var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Headless, historyCapacity: 3, sink: new FailingSink());
        using var host = new RuntimeHost(diagnostics, new FixedStepClock(1, 8),
            new TestService(() => { }, () => calls.Add("stop first")),
            new TestService(() => { }, () => throw new IOException("Private cleanup detail.")));

        Assert.IsTrue(host.Start());
        host.Stop();
        host.Dispose();

        Assert.AreEqual(RuntimeHostState.Disposed, host.State);
        Assert.AreNotEqual(0, host.ExitCode);
        Assert.AreEqual(5, diagnostics.SinkFailureCount);
        CollectionAssert.AreEqual(new[] { "stop first" }, calls);
        var history = diagnostics.GetHistory();
        CollectionAssert.AreEqual(new[]
        {
            DiagnosticEvent.Stopping, DiagnosticEvent.ServiceDisposalFailed, DiagnosticEvent.Disposed
        }, history.Select(entry => entry.Event).ToArray());
        Assert.AreEqual(2, history[1].ServiceStage);
    }

    [TestMethod]
    public void FailedTickIsReportedWithoutCommittingIt()
    {
        var time = new FakeMonotonicTime();
        var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Headless);
        using var host = new RuntimeHost(diagnostics, new FixedStepClock(1, 8, time));
        Assert.IsTrue(host.Start());
        time.Advance(20);

        Assert.AreEqual(1, host.AdvanceFrame(tick =>
        {
            if (tick == 2)
                throw new InvalidOperationException("Private tick detail.");
        }));

        Assert.AreEqual(1L, host.CompletedTicks);
        Assert.AreEqual((Int128)1, host.Clock.OutstandingTicks);
        Assert.AreNotEqual(0, host.ExitCode);
        Assert.AreEqual(RuntimeHostState.Disposed, host.State);
        var error = diagnostics.GetHistory().Single(entry => entry.Severity == DiagnosticSeverity.Error);
        Assert.AreEqual(DiagnosticEvent.TickFailed, error.Event);
        Assert.AreEqual(DiagnosticSubsystem.Simulation, error.Subsystem);
        Assert.AreEqual(2L, error.Tick);
    }

    private sealed class TestService(Action initialize, Action dispose) : IRuntimeService
    {
        public void Initialize() => initialize();
        public void Dispose() => dispose();
    }

    private sealed class FailingSink : IRuntimeDiagnosticSink
    {
        public void Write(RuntimeDiagnostic entry) => throw new IOException("Test sink is unavailable.");
    }
}
