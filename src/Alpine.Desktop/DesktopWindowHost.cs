using System.Text.Json;
using System.Text.Json.Serialization;
using Alpine.Platform.Sdl;
using Alpine.Runtime;

namespace Alpine.Desktop;

internal sealed class DesktopWindowHost(
    IDesktopWindowPlatform platform, TextWriter diagnosticOutput, TimeProvider timeProvider)
{
    private const int MaxWaitMilliseconds = 100;
    private const string AppName = "Alpine Engine";
    private static readonly string Build = RuntimeInfo.InformationalVersion;
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public WindowRunReport Run(int? smokeMilliseconds, int requestedCycles, CancellationToken cancellation)
    {
        var started = timeProvider.GetTimestamp();
        var opened = 0;
        var closed = 0;
        var videoReferences = 0;
        string? videoDriver = null;
        WindowState? lastWindow = null;
        var reason = WindowExitReason.Cancelled;
        var runtimeSink = new JsonLinesDiagnosticSink(diagnosticOutput);

        for (var cycle = 1; cycle <= requestedCycles && !cancellation.IsCancellationRequested; cycle++)
        {
            var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Desktop, sink: runtimeSink);
            var video = new Stage(
                () => RunStage("initializeVideo", () =>
                {
                    platform.InitializeVideo(AppName, Build);
                    videoReferences++;
                }),
                () => RunStage("quitVideo", () =>
                {
                    platform.QuitVideo();
                    videoReferences--;
                }));
            var window = new Stage(
                () => RunStage("createWindow", () =>
                {
                    videoDriver = platform.GetVideoDriver();
                    platform.CreateWindow($"{AppName} — {Build}", 960, 540);
                    opened++;
                }),
                () => RunStage("destroyWindow", () =>
                {
                    platform.DestroyWindow();
                    closed++;
                }));
            using var host = new RuntimeHost(diagnostics,
                new FixedStepClock(ticksPerSecond: 60, maxTicksPerFrame: 8), video, window);

            reason = WindowExitReason.Cancelled;
            if (host.Start(cancellation))
            {
                try
                {
                    Observe("windowOpened");
                    reason = Pump(smokeMilliseconds, cancellation, change => Observe("windowChanged", change));
                }
                catch (Exception exception)
                {
                    RecordFailure("pumpWindow", exception);
                    reason = WindowExitReason.Failed;
                }
            }

            host.Stop();
            if (host.ExitCode != 0)
                reason = WindowExitReason.Failed;

            WriteDiagnostic(new
            {
                severity = reason == WindowExitReason.Failed ? "error" : "information",
                subsystem = "platform",
                @event = "windowCycleEnded",
                build = Build,
                operationId = diagnostics.OperationId,
                host = "desktop",
                utc = DateTimeOffset.UtcNow,
                cycle,
                reason,
                opened,
                closed,
                outstandingOwnedHandles = new OwnedWindowHandles(opened - closed, videoReferences)
            });

            if (reason != WindowExitReason.TimedOut)
                break;

            void RunStage(string stage, Action action)
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    RecordFailure(stage, exception);
                    throw;
                }
            }

            void Observe(string eventName, WindowEvent change = WindowEvent.None)
            {
                lastWindow = platform.ReadWindowState();
                WriteDiagnostic(new
                {
                    severity = "information",
                    subsystem = "platform",
                    @event = eventName,
                    build = Build,
                    operationId = diagnostics.OperationId,
                    host = "desktop",
                    utc = DateTimeOffset.UtcNow,
                    cycle,
                    change,
                    videoDriver,
                    window = lastWindow
                });
            }

            void RecordFailure(string stage, Exception exception)
            {
                var native = exception as WindowPlatformException;
                var message = native?.Message ?? exception.GetType().Name;
                WriteDiagnostic(new
                {
                    severity = "error",
                    subsystem = "platform",
                    @event = "windowPlatformFailed",
                    build = Build,
                    operationId = diagnostics.OperationId,
                    host = "desktop",
                    utc = DateTimeOffset.UtcNow,
                    cycle,
                    stage,
                    operation = native?.Operation,
                    message = message[..Math.Min(message.Length, 512)]
                });
            }
        }

        if (reason == WindowExitReason.TimedOut && cancellation.IsCancellationRequested && closed < requestedCycles)
            reason = WindowExitReason.Cancelled;

        return new WindowRunReport(Build, requestedCycles, smokeMilliseconds, reason, opened, closed,
            timeProvider.GetElapsedTime(started).TotalMilliseconds, videoDriver, lastWindow,
            new OwnedWindowHandles(opened - closed, videoReferences));
    }

    private WindowExitReason Pump(int? smokeMilliseconds, CancellationToken cancellation, Action<WindowEvent> observe)
    {
        var started = timeProvider.GetTimestamp();
        while (!cancellation.IsCancellationRequested)
        {
            var waitMilliseconds = MaxWaitMilliseconds;
            if (smokeMilliseconds is int lifetime)
            {
                var remaining = lifetime - timeProvider.GetElapsedTime(started).TotalMilliseconds;
                if (remaining <= 0)
                    return WindowExitReason.TimedOut;
                waitMilliseconds = (int)Math.Ceiling(Math.Min(remaining, MaxWaitMilliseconds));
            }

            var change = platform.WaitForEvent(waitMilliseconds);
            if (change == WindowEvent.Quit)
                return WindowExitReason.QuitRequested;
            if (change == WindowEvent.CloseRequested)
                return WindowExitReason.WindowClosed;
            if (change != WindowEvent.None)
                observe(change);
        }

        return WindowExitReason.Cancelled;
    }

    private void WriteDiagnostic<T>(T entry)
    {
        try
        {
            diagnosticOutput.WriteLine(JsonSerializer.Serialize(entry, JsonOptions));
        }
        catch (Exception)
        {
            // A failed diagnostic sink must not interrupt window teardown.
        }
    }

    private sealed class Stage(Action initialize, Action release) : IRuntimeService
    {
        public void Initialize() => initialize();
        public void Dispose() => release();
    }
}

internal enum WindowExitReason { TimedOut, WindowClosed, QuitRequested, Cancelled, Failed }

internal sealed record OwnedWindowHandles(int Windows, int VideoSubsystemReferences);

internal sealed record WindowRunReport(
    string Build, int RequestedCycles, int? SmokeMillisecondsPerCycle, WindowExitReason ExitReason,
    int Opened, int Closed, double ElapsedMilliseconds, string? VideoDriver, WindowState? LastWindow,
    OwnedWindowHandles OutstandingOwnedHandles)
{
    public int ExitCode => ExitReason == WindowExitReason.Failed ? 1 : 0;
}
