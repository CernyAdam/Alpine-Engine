using System.Text.Json;
using System.Text.Json.Serialization;
using Alpine.Platform.Sdl;
using Alpine.Runtime;

namespace Alpine.Desktop;

internal sealed class DesktopWindowHost(
    IDesktopWindowPlatform platform, TextWriter diagnosticOutput, TimeProvider timeProvider,
    TimeProvider? simulationTime = null, Func<TimeSpan?>? readSleepBias = null)
{
    private const int MaxWaitMilliseconds = 100;
    private const int MaxInputSamples = 240;
    private static readonly TimeSpan InputSampleInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan SleepDetectionThreshold = TimeSpan.FromMilliseconds(50);
    private const string AppName = "Alpine Engine";
    private static readonly string Build = RuntimeInfo.InformationalVersion;
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public WindowRunReport Run(int? smokeMilliseconds, int requestedCycles, CancellationToken cancellation,
        bool inputDiagnostics = false, Action<DesktopAction>? consumeAction = null) =>
        Run(smokeMilliseconds, requestedCycles, cancellation, inputDiagnostics, consumeAction, gpuProbe: null);

    public WindowRunReport RunGpuProbe(DesktopGpuProbe probe, CancellationToken cancellation) =>
        Run(null, 1, cancellation, inputDiagnostics: false, consumeAction: null, gpuProbe: probe);

    private WindowRunReport Run(int? smokeMilliseconds, int requestedCycles, CancellationToken cancellation,
        bool inputDiagnostics, Action<DesktopAction>? consumeAction, DesktopGpuProbe? gpuProbe)
    {
        var started = timeProvider.GetTimestamp();
        var opened = 0;
        var closed = 0;
        var videoReferences = 0;
        string? videoDriver = null;
        WindowState? lastWindow = null;
        var reason = WindowExitReason.Cancelled;
        var runtimeSink = new JsonLinesDiagnosticSink(diagnosticOutput);

        for (var cycle = 1; cycle <= requestedCycles &&
            (gpuProbe is not null || !cancellation.IsCancellationRequested); cycle++)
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
            IRuntimeService[] services = gpuProbe is null ? [video, window] :
            [
                video, window,
                new Stage(() => RunStage("createGpuDevice", gpuProbe.CreateDevice),
                    () => RunStage("destroyGpuDevice", gpuProbe.DestroyDevice)),
                new Stage(() => RunStage("claimGpuWindow", () => gpuProbe.ClaimWindow(cancellation)),
                    () => RunStage("releaseGpuWindow", gpuProbe.ReleaseWindow))
            ];
            using var host = new RuntimeHost(diagnostics,
                new FixedStepClock(ticksPerSecond: 60, maxTicksPerFrame: 8, simulationTime ?? timeProvider), services);

            reason = WindowExitReason.Cancelled;
            if (host.Start(cancellation))
            {
                var stage = gpuProbe is null ? "pumpWindow" : "inspectSwapchain";
                try
                {
                    var initial = Observe(null);
                    if (gpuProbe is null)
                    {
                        reason = Pump(host, initial, smokeMilliseconds, cancellation, Observe,
                            diagnostics.OperationId, cycle, inputDiagnostics, consumeAction);
                    }
                    else
                    {
                        if (!cancellation.IsCancellationRequested)
                            gpuProbe.InspectSwapchain();
                        reason = cancellation.IsCancellationRequested ? WindowExitReason.Cancelled : WindowExitReason.ProbeCompleted;
                    }
                }
                catch (Exception exception)
                {
                    RecordFailure(stage, exception);
                    reason = WindowExitReason.Failed;
                }
            }

            host.Stop();
            if (host.ExitCode != 0)
                reason = WindowExitReason.Failed;

            if (gpuProbe is not null)
            {
                const string unavailable = "unavailable";
                WriteDiagnostic(new
                {
                    severity = reason == WindowExitReason.Failed ? "error" : "information",
                    subsystem = "graphics",
                    @event = "gpuProbe",
                    build = Build,
                    operationId = diagnostics.OperationId,
                    host = "desktop",
                    utc = DateTimeOffset.UtcNow,
                    gpuProbe.Target,
                    reason,
                    requestedDriver = gpuProbe.Request.Driver,
                    actualDriver = gpuProbe.DeviceInfo?.Driver ?? unavailable,
                    adapter = string.IsNullOrWhiteSpace(gpuProbe.DeviceInfo?.Adapter) ? unavailable : gpuProbe.DeviceInfo.Adapter,
                    requestedShaderFormats = gpuProbe.Request.ShaderFormats,
                    supportedShaderFormats = gpuProbe.DeviceInfo?.ShaderFormats ?? unavailable,
                    gpuProbe.DeviceCreated,
                    gpuProbe.WindowClaimed,
                    limits = unavailable,
                    sdlDebugModeRequested = gpuProbe.Request.DebugMode,
                    sdlDebugMode = gpuProbe.DeviceCreated ? gpuProbe.Request.DebugMode ? "enabled" : "disabled" : unavailable,
                    nativeValidation = unavailable,
                    pixelSize = lastWindow is { } state ? new { width = state.DrawableWidth, height = state.DrawableHeight } : null,
                    pixelSizeAvailable = lastWindow.HasValue,
                    swapchainFormat = gpuProbe.Swapchain?.Format ?? unavailable,
                    swapchainColorTargetSupported = gpuProbe.Swapchain?.ColorTargetSupported,
                    outstandingOwnedHandles = new
                    {
                        windows = opened - closed,
                        videoSubsystemReferences = videoReferences,
                        gpuDevices = gpuProbe.OwnsDevice ? 1 : 0,
                        gpuWindowClaims = gpuProbe.OwnsClaim ? 1 : 0
                    }
                });
            }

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

            WindowState Observe(WindowChanged? change)
            {
                var state = platform.ReadWindowState();
                lastWindow = state;
                WriteDiagnostic(new
                {
                    severity = "information",
                    subsystem = "platform",
                    @event = change is null ? "windowOpened" : "windowChanged",
                    build = Build,
                    operationId = diagnostics.OperationId,
                    host = "desktop",
                    utc = DateTimeOffset.UtcNow,
                    cycle,
                    change = change?.Change ?? WindowEvent.None,
                    timestampNanoseconds = change?.Stamp.TimestampNanoseconds,
                    windowId = change?.Stamp.WindowId,
                    videoDriver,
                    window = state
                });
                return state;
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

    private WindowExitReason Pump(RuntimeHost host, WindowState initial, int? smokeMilliseconds,
        CancellationToken cancellation, Func<WindowChanged, WindowState> observe, Guid operationId, int cycle,
        bool inputDiagnostics, Action<DesktopAction>? consumeAction)
    {
        var started = timeProvider.GetTimestamp();
        var transform = new WindowPointerTransform(initial);
        var input = new DesktopInputState(platform, inputDiagnostics);
        var focused = initial.Focused;
        var minimized = initial.Minimized;
        var suspended = false;
        IDisposable? focusPause = null;
        IDisposable? minimizePause = null;
        IDisposable? suspendPause = null;
        var previousSleepBias = readSleepBias?.Invoke();
        var detectedSleeps = 0;
        var suspendEvents = 0;
        var resumeEvents = 0;
        var sampleCount = 0;
        var lastSample = started;

        try
        {
            SetPause(ref focusPause, !focused);
            SetPause(ref minimizePause, minimized);
            UpdateInput(default);
            Sample("inputSnapshot");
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

                var item = platform.WaitForEvent(waitMilliseconds);
                if (cancellation.IsCancellationRequested)
                    break;

                if (readSleepBias?.Invoke() is { } sleepBias)
                {
                    if (previousSleepBias is { } prior && sleepBias - prior >= SleepDetectionThreshold)
                    {
                        detectedSleeps++;
                        host.Clock.RebaseWallTime();
                        Deliver(input.SetAcceptingInput(false, default));
                        UpdateInput(default);
                    }
                    previousSleepBias = sleepBias;
                }

                if (item is WindowChanged change)
                {
                    switch (change.Change)
                    {
                        case WindowEvent.Quit:
                            return WindowExitReason.QuitRequested;
                        case WindowEvent.CloseRequested:
                            return WindowExitReason.WindowClosed;
                        case WindowEvent.FocusLost:
                        case WindowEvent.FocusGained:
                            focused = change.Change == WindowEvent.FocusGained;
                            SetPause(ref focusPause, !focused);
                            break;
                        case WindowEvent.Minimized:
                        case WindowEvent.Restored:
                        case WindowEvent.Maximized:
                            minimized = change.Change == WindowEvent.Minimized;
                            SetPause(ref minimizePause, minimized);
                            break;
                        case WindowEvent.Suspended when !suspended:
                            suspended = true;
                            suspendEvents++;
                            host.Clock.RebaseWallTime();
                            SetPause(ref suspendPause, true);
                            break;
                        case WindowEvent.Resumed:
                            resumeEvents++;
                            Deliver(input.SetAcceptingInput(false, change.Stamp));
                            suspended = false;
                            host.Clock.RebaseWallTime();
                            SetPause(ref suspendPause, false);
                            break;
                    }

                    transform = new WindowPointerTransform(observe(change));
                    UpdateInput(change.Stamp);
                }
                else if (item is DesktopInput inputEvent)
                {
                    Deliver(input.Handle(inputEvent, transform));
                }

                host.AdvanceFrame(static _ => { });
                if (host.ExitCode != 0)
                    return WindowExitReason.Failed;
                if (inputDiagnostics && sampleCount < MaxInputSamples &&
                    timeProvider.GetElapsedTime(lastSample) >= InputSampleInterval)
                    Sample("inputSnapshot");
            }
            return WindowExitReason.Cancelled;
        }
        finally
        {
            Sample("inputSummary");
            suspendPause?.Dispose();
            minimizePause?.Dispose();
            focusPause?.Dispose();
        }

        void SetPause(ref IDisposable? lease, bool paused)
        {
            if (paused)
                lease ??= host.Clock.Pause();
            else
            {
                lease?.Dispose();
                lease = null;
            }
        }

        void Deliver(DesktopAction? action)
        {
            if (action is { } value)
                consumeAction?.Invoke(value);
        }

        void UpdateInput(InputStamp stamp) =>
            Deliver(input.SetAcceptingInput(focused && !minimized && !suspended && transform.HasSurface, stamp));

        void Sample(string eventName)
        {
            if (!inputDiagnostics)
                return;
            sampleCount++;
            lastSample = timeProvider.GetTimestamp();
            WriteDiagnostic(new
            {
                severity = "information",
                subsystem = "input",
                @event = eventName,
                build = Build,
                operationId,
                host = "desktop",
                utc = DateTimeOffset.UtcNow,
                cycle,
                focused,
                minimized,
                suspended,
                window = transform.Surface,
                pointerLogical = input.LogicalPointer,
                pointerPixels = !minimized && input.LogicalPointer is { } point ? transform.Map(point)?.Framebuffer : null,
                input.HasCapture,
                input.TextFocused,
                input.HeldShortcuts,
                input.Clicks,
                input.PointerDowns,
                input.PointerUps,
                input.IgnoredPointerUps,
                input.CaptureCancellations,
                input.Shortcuts,
                input.KeyRepeats,
                input.Scrolls,
                input.PinchUpdates,
                input.Compositions,
                input.TextCommits,
                input.CompositionCancellations,
                suspendEvents,
                resumeEvents,
                detectedSleeps,
                completedTicks = host.CompletedTicks,
                outstandingTicks = host.Clock.OutstandingTicks,
                paused = host.Clock.IsPaused
            });
        }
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

internal enum WindowExitReason { TimedOut, WindowClosed, QuitRequested, Cancelled, Failed, ProbeCompleted }

internal sealed record OwnedWindowHandles(int Windows, int VideoSubsystemReferences);

internal sealed record WindowRunReport(
    string Build, int RequestedCycles, int? SmokeMillisecondsPerCycle, WindowExitReason ExitReason,
    int Opened, int Closed, double ElapsedMilliseconds, string? VideoDriver, WindowState? LastWindow,
    OwnedWindowHandles OutstandingOwnedHandles)
{
    public int ExitCode => ExitReason == WindowExitReason.Failed ? 1 : 0;
}
