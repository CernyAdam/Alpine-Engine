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
    private const int DrawableRetryMilliseconds = 16;
    private const int MaxPolledEvents = 64;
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

    public WindowRunReport RunRender(DesktopGpuProbe device, DesktopClearRenderer renderer,
        CancellationToken cancellation, bool inputDiagnostics = false, Action<DesktopAction>? consumeAction = null,
        Action? afterRender = null) =>
        Run(null, 1, cancellation, inputDiagnostics, consumeAction, device, renderer, afterRender);

    private WindowRunReport Run(int? smokeMilliseconds, int requestedCycles, CancellationToken cancellation,
        bool inputDiagnostics, Action<DesktopAction>? consumeAction, DesktopGpuProbe? gpuProbe,
        DesktopClearRenderer? renderer = null, Action? afterRender = null)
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
            var triangle = renderer?.Triangle;
            var cube = renderer?.Cube;
            var material = renderer?.Material;
            var recovery = material?.Recovery;
            string? graphicsFailure = null;
            var diagnostics = new RuntimeDiagnostics(RuntimeHostKind.Desktop, sink: runtimeSink);
            var video = new Stage(
                () => RunStage("initializeVideo", () =>
                {
                    platform.InitializeVideo(AppName, Build);
                    videoReferences++;
                    renderer?.Register(FrameResourceKind.VideoReference);
                }),
                () => RunStage("quitVideo", () =>
                {
                    platform.QuitVideo();
                    videoReferences--;
                    renderer?.Retire(FrameResourceKind.VideoReference);
                }));
            var window = new Stage(
                () => RunStage("createWindow", () =>
                {
                    videoDriver = platform.GetVideoDriver();
                    platform.CreateWindow($"{AppName} — {Build}", 960, 540);
                    opened++;
                    renderer?.Register(FrameResourceKind.Window);
                }),
                () => RunStage("destroyWindow", () =>
                {
                    platform.DestroyWindow();
                    closed++;
                    renderer?.Retire(FrameResourceKind.Window);
                }));
            IRuntimeService[] services = gpuProbe is null ? [video, window] :
            [
                video, window,
                new Stage(() => RunStage("createGpuDevice", () =>
                    {
                        gpuProbe.CreateDevice();
                        renderer?.Register(FrameResourceKind.Device);
                    }),
                    () => RunStage("destroyGpuDevice", () =>
                    {
                        if (gpuProbe.OwnsDevice)
                            DestroyGpu();
                    })),
                new Stage(() => RunStage("claimGpuWindow", () =>
                    {
                        gpuProbe.ClaimWindow(cancellation);
                        if (gpuProbe.OwnsClaim)
                            renderer?.Register(FrameResourceKind.WindowClaim);
                    }),
                    () => RunStage("releaseGpuWindow", () =>
                    {
                        gpuProbe.ReleaseWindow();
                        renderer?.Retire(FrameResourceKind.WindowClaim);
                    }))
            ];
            if (triangle is not null)
            {
                services =
                [
                    .. services, new Stage(() => RunStage("initializeTriangle", () => triangle.Start(gpuProbe!.Target, renderer!)),
                        () => RunStage("releaseTriangle", triangle.Release))
                ];
            }
            if (cube is not null)
            {
                services =
                [
                    .. services, new Stage(() => RunStage("initializeCube", () => cube.Start(gpuProbe!.Target, renderer!)),
                        () => RunStage("releaseCube", cube.Release))
                ];
            }
            if (material is not null)
            {
                services =
                [
                    .. services, new Stage(() => RunStage("initializeMaterial", () => material.Start(gpuProbe!.Target, renderer!)),
                        () => RunStage("releaseMaterial", material.Release))
                ];
            }
            if (renderer is not null)
            {
                services =
                [
                    .. services, new Stage(() => RunStage("initializeFrames", renderer.Start),
                        () => renderer.Drain(error => RecordFailure("drainFrames", error)))
                ];
            }
            using var host = new RuntimeHost(diagnostics,
                new FixedStepClock(ticksPerSecond: 60, maxTicksPerFrame: 8, simulationTime ?? timeProvider), services);

            reason = WindowExitReason.Cancelled;
            if (host.Start(cancellation))
            {
                var stage = renderer is not null ? "renderFrame" : gpuProbe is null ? "pumpWindow" : "inspectSwapchain";
                Exception? finishFailure = null;
                try
                {
                    var initial = Observe(null);
                    if (recovery is not null && !cancellation.IsCancellationRequested)
                        InspectRecoveryDevice();
                    if (gpuProbe is null || renderer is not null)
                    {
                        reason = Pump(host, initial, smokeMilliseconds, cancellation, Observe,
                            diagnostics.OperationId, cycle, inputDiagnostics, consumeAction, renderer,
                            gpuProbe is null ? null : gpuProbe.InspectSwapchain,
                            error => finishFailure = error, recovery is null ? null : RecoverGpu, afterRender);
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
                    if (finishFailure is not null)
                        RecordFailure("finishFrame", finishFailure);
                    reason = WindowExitReason.Failed;
                }
            }

            var pumpExit = host.ExitCode == 0 ? reason : WindowExitReason.Failed;
            var readbackPendingAtStop = triangle?.ReadbackPending ?? false;
            var shutdownStarted = timeProvider.GetTimestamp();
            host.Stop();
            if (recovery is not null)
                recovery.ShutdownMilliseconds = timeProvider.GetElapsedTime(shutdownStarted).TotalMilliseconds;
            if (host.ExitCode != 0)
                reason = WindowExitReason.Failed;

            if (triangle is not null)
            {
                try
                {
                    var report = triangle.Finish(diagnostics.OperationId, gpuProbe!, renderer!, pumpExit,
                        readbackPendingAtStop, graphicsFailure);
                    if (!report.Passed)
                        reason = WindowExitReason.Failed;
                    WriteDiagnostic(new
                    {
                        severity = report.Passed ? "information" : "error",
                        subsystem = "graphics",
                        @event = "triangleSummary",
                        report
                    });
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    RecordFailure("writeTriangleEvidence", new WindowPlatformException("writeTriangleEvidence", exception.Message));
                    reason = WindowExitReason.Failed;
                }
            }

            if (cube is not null)
            {
                try
                {
                    var report = cube.Finish(diagnostics.OperationId, gpuProbe!, renderer!, pumpExit, graphicsFailure, JsonOptions);
                    if (!report.Passed)
                        reason = WindowExitReason.Failed;
                    WriteDiagnostic(new
                    {
                        severity = report.Passed ? "information" : "error",
                        subsystem = "graphics",
                        @event = "cubeSummary",
                        report
                    });
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    RecordFailure("writeCubeEvidence", exception);
                    reason = WindowExitReason.Failed;
                }
            }

            if (material is not null)
            {
                try
                {
                    var report = material.Finish(diagnostics.OperationId, gpuProbe!, renderer!, pumpExit, graphicsFailure, JsonOptions);
                    if (!report.Passed)
                        reason = WindowExitReason.Failed;
                    WriteDiagnostic(new
                    {
                        severity = report.Passed ? "information" : "error",
                        subsystem = "graphics",
                        @event = material.SummaryEvent,
                        report = (object)report
                    });
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    RecordFailure("writeMaterialEvidence", exception);
                    reason = WindowExitReason.Failed;
                }
            }

            if (gpuProbe is not null && renderer is null)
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

            if (renderer is not null && gpuProbe is not null)
            {
                WriteDiagnostic(new
                {
                    severity = reason == WindowExitReason.Failed ? "error" : "information",
                    subsystem = "graphics",
                    @event = "renderSummary",
                    build = Build,
                    operationId = diagnostics.OperationId,
                    host = "desktop",
                    utc = DateTimeOffset.UtcNow,
                    gpuProbe.Target,
                    reason,
                    requestedDriver = gpuProbe.Request.Driver,
                    actualDriver = gpuProbe.DeviceInfo?.Driver ?? "unavailable",
                    adapter = gpuProbe.DeviceInfo?.Adapter ?? "unavailable",
                    sdlDebugMode = gpuProbe.DeviceCreated ? gpuProbe.Request.DebugMode ? "enabled" : "disabled" : "unavailable",
                    nativeValidation = "unavailable",
                    swapchainFormat = gpuProbe.Swapchain?.Format ?? "unavailable",
                    clearColor = triangle is null ? DesktopClearRenderer.ClearColor : TrianglePixels.Background,
                    renderer.FrameLimit,
                    renderer.Attempts,
                    renderer.Presented,
                    renderer.Skipped,
                    renderer.SkippedMinimized,
                    renderer.SkippedZeroSize,
                    renderer.SkippedSuspended,
                    renderer.SkippedNoDrawable,
                    renderer.ResizeEvents,
                    renderer.MinimizeEvents,
                    renderer.RestoreEvents,
                    renderer.RestoredPresentations,
                    renderer.SurfaceRefreshes,
                    renderer.RefreshedSize,
                    renderer.PresentedSize,
                    renderer.ReuseWaits,
                    renderer.DrainWaits,
                    renderer.IdleWaits,
                    renderer.WaitMilliseconds,
                    renderer.ResourceCounts,
                    outstandingOwnedResources = renderer.Outstanding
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

            void DestroyGpu()
            {
                var generation = renderer?.DeviceGeneration ?? 0;
                gpuProbe!.DestroyDevice();
                renderer?.Retire(FrameResourceKind.WindowClaim);
                renderer?.DeviceDestroyed(generation);
            }

            void InspectRecoveryDevice()
            {
                gpuProbe!.InspectSwapchain();
                var required = gpuProbe.Request.ShaderFormats.HasFlag(GpuShaderFormats.Dxil) ? "DXIL" : "MSL";
                var supported = gpuProbe.DeviceInfo!.ShaderFormats.Split(',', StringSplitOptions.TrimEntries);
                if (!supported.Contains(required, StringComparer.OrdinalIgnoreCase) ||
                    gpuProbe.Swapchain!.Format is not ("B8G8R8A8Unorm" or "R8G8B8A8Unorm"))
                    throw new WindowPlatformException("checkRecoveryFormats",
                        $"The {gpuProbe.Request.Driver} device must support {required} and a linear UNORM swapchain.");
                recovery!.RecordDevice(renderer!.DeviceGeneration, gpuProbe);
            }

            void RecoverGpu()
            {
                try
                {
                    var lossStarted = timeProvider.GetTimestamp();
                    try
                    {
                        try
                        {
                            renderer!.Drain(error => RecordFailure("discardLostFrames", error), deviceLost: true);
                        }
                        finally
                        {
                            try
                            {
                                material!.Release();
                            }
                            finally
                            {
                                // SDL releases the remaining swapchain claim during destruction.
                                renderer!.DeferClaimToDeviceTeardown();
                                DestroyGpu();
                            }
                        }
                    }
                    finally
                    {
                        recovery!.LossTeardownMilliseconds = timeProvider.GetElapsedTime(lossStarted).TotalMilliseconds;
                    }

                    if (cancellation.IsCancellationRequested)
                        return;
                    recovery!.BeginRecreation();
                    gpuProbe!.CreateDevice();
                    renderer!.Register(FrameResourceKind.Device);
                    if (recovery.Exercise == RecoveryExercise.FailRecreation)
                        throw new WindowPlatformException("injectRecreationFailure", "Injected failure after creating the replacement device.");
                    gpuProbe.ClaimWindow(cancellation);
                    if (!gpuProbe.OwnsClaim)
                        return;
                    renderer.Register(FrameResourceKind.WindowClaim);
                    InspectRecoveryDevice();
                    material!.Rebuild();
                    renderer.Start();
                    host.Clock.RebaseWallTime();
                }
                catch (Exception exception)
                {
                    recovery!.RequireRestart();
                    var detail = exception is WindowPlatformException native ? native.Message : exception.GetType().Name;
                    throw new WindowPlatformException("restartRequired",
                        $"GPU recovery failed on {gpuProbe!.Request.Driver}. Restart Alpine Desktop. {detail}");
                }
            }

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
                graphicsFailure ??= triangle is null && cube is null && material is null ? null : $"{native?.Operation ?? stage}: {message}";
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
        bool inputDiagnostics, Action<DesktopAction>? consumeAction, DesktopClearRenderer? renderer,
        Action? refreshFormat, Action<Exception> finishFailed, Action? recoverGpu, Action? afterRender)
    {
        var started = timeProvider.GetTimestamp();
        var transform = new WindowPointerTransform(initial);
        var input = new DesktopInputState(platform, inputDiagnostics);
        var cube = renderer?.Cube;
        var acceptingInput = false;
        var focused = initial.Focused;
        var minimized = initial.Minimized;
        var suspended = false;
        IDisposable? focusPause = null;
        IDisposable? minimizePause = null;
        IDisposable? suspendPause = null;
        var previousSleepBias = readSleepBias?.Invoke();
        Func<WindowState> readSurface = platform.ReadWindowState;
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
                if (renderer is not null && !suspended && DesktopClearRenderer.HasSurface(transform.Surface))
                    waitMilliseconds = renderer.BackOff ? DrawableRetryMilliseconds : 0;
                if (smokeMilliseconds is int lifetime)
                {
                    var remaining = lifetime - timeProvider.GetElapsedTime(started).TotalMilliseconds;
                    if (remaining <= 0)
                        return WindowExitReason.TimedOut;
                    waitMilliseconds = (int)Math.Ceiling(Math.Min(remaining, MaxWaitMilliseconds));
                }

                var item = waitMilliseconds > 0 ? platform.WaitForEvent(waitMilliseconds) : null;
                if (cancellation.IsCancellationRequested)
                    break;

                if (readSleepBias?.Invoke() is { } sleepBias)
                {
                    if (previousSleepBias is { } prior && sleepBias - prior >= SleepDetectionThreshold)
                    {
                        detectedSleeps++;
                        host.Clock.RebaseWallTime();
                        cube?.CancelInput();
                        Deliver(input.SetAcceptingInput(false, default));
                        UpdateInput(default);
                    }
                    previousSleepBias = sleepBias;
                }

                if (HandleEvent(item) is { } exit)
                    return exit;

                if (renderer is not null)
                {
                    for (var index = 0; index < MaxPolledEvents && !cancellation.IsCancellationRequested &&
                        platform.TryPollEvent(out item); index++)
                    {
                        if (cancellation.IsCancellationRequested)
                            break;
                        if (HandleEvent(item) is { } pollExit)
                            return pollExit;
                    }
                }

                if (cancellation.IsCancellationRequested)
                    break;

                host.AdvanceFrame(static _ => { });
                if (host.ExitCode != 0)
                    return WindowExitReason.Failed;
                if (inputDiagnostics && sampleCount < MaxInputSamples &&
                    timeProvider.GetElapsedTime(lastSample) >= InputSampleInterval)
                    Sample("inputSnapshot");

                if (renderer is not null)
                {
                    if (renderer.Material is { } materialSession)
                        materialSession.AdvanceSimulation(host.CompletedTicks);
                    renderer.Render(transform.Surface, suspended, readSurface, refreshFormat!, cancellation, finishFailed);
                    afterRender?.Invoke();
                    if (renderer.Material?.Recovery?.LossRequested == true)
                        recoverGpu!();
                    if (cancellation.IsCancellationRequested)
                        break;
                    if (renderer.FrameLimit == renderer.Attempts || renderer.Material?.CaptureSequenceSubmitted == true)
                    {
                        if (renderer.Presented == 0 && renderer.Triangle is null && cube is null && renderer.Material is null)
                            throw new WindowPlatformException("presentClearFrame", "The bounded render loop did not present a frame.");
                        return WindowExitReason.FrameLimitReached;
                    }
                }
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

        WindowExitReason? HandleEvent(DesktopEvent? item)
        {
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
                        cube?.CancelInput();
                        Deliver(input.SetAcceptingInput(false, change.Stamp));
                        suspended = false;
                        host.Clock.RebaseWallTime();
                        SetPause(ref suspendPause, false);
                        break;
                }

                transform = new WindowPointerTransform(observe(change));
                renderer?.WindowChanged(change.Change);
                UpdateInput(change.Stamp);
            }
            else if (item is DesktopInput inputEvent)
            {
                var action = input.Handle(inputEvent, transform);
                if (acceptingInput && cube?.HandleInput(inputEvent, input.HasCapture, action) is { } pick)
                    WriteDiagnostic(new { severity = "information", subsystem = "graphics", @event = "cubePick", pick });
                Deliver(action);
            }
            return null;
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

        void UpdateInput(InputStamp stamp)
        {
            acceptingInput = focused && !minimized && !suspended && transform.HasSurface;
            if (!acceptingInput)
                cube?.CancelInput();
            Deliver(input.SetAcceptingInput(acceptingInput, stamp));
        }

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

internal enum WindowExitReason { TimedOut, WindowClosed, QuitRequested, Cancelled, Failed, ProbeCompleted, FrameLimitReached }

internal sealed record OwnedWindowHandles(int Windows, int VideoSubsystemReferences);

internal sealed record WindowRunReport(
    string Build, int RequestedCycles, int? SmokeMillisecondsPerCycle, WindowExitReason ExitReason,
    int Opened, int Closed, double ElapsedMilliseconds, string? VideoDriver, WindowState? LastWindow,
    OwnedWindowHandles OutstandingOwnedHandles)
{
    public int ExitCode => ExitReason == WindowExitReason.Failed ? 1 : 0;
}
