using System.Text.Json;
using Alpine.Desktop;
using Alpine.Platform.Sdl;
using Alpine.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    [Timeout(5000)]
    [DataRow("initialize", "initialize", 0)]
    [DataRow("create", "initialize,driver,create,quit", 0)]
    [DataRow("observe", "initialize,driver,create,observe,destroy,quit", 1)]
    public void PartialStartupReleasesOnlyAcquiredResources(string failingCall, string calls, int windows)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { FailingCall = failingCall };
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(100, 2, default);

        Assert.AreEqual(1, result.ExitCode);
        Assert.AreEqual(WindowExitReason.Failed, result.ExitReason);
        Assert.AreEqual(windows, result.Opened);
        Assert.AreEqual(windows, result.Closed);
        Assert.AreEqual(new OwnedWindowHandles(0, 0), result.OutstandingOwnedHandles);
        CollectionAssert.AreEqual(calls.Split(','), platform.Calls);
        var errors = ReadEvents(log, "windowPlatformFailed");
        Assert.HasCount(1, errors);
        Assert.AreEqual(failingCall, errors[0].GetProperty("operation").GetString());
        Assert.AreEqual($"Injected {failingCall} failure.", errors[0].GetProperty("message").GetString());
    }

    [TestMethod]
    [Timeout(5000)]
    public void CleanupFailureKeepsTheOriginalFailureAndReportsOutstandingOwnership()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { FailingCall = "observe", FailQuit = true };
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(100, 2, default);

        Assert.AreEqual(1, result.ExitCode);
        Assert.AreEqual(new OwnedWindowHandles(0, 1), result.OutstandingOwnedHandles);
        CollectionAssert.AreEqual(new[] { "initialize", "driver", "create", "observe", "destroy", "quit" },
            platform.Calls);
        var errors = ReadEvents(log, "windowPlatformFailed");
        CollectionAssert.AreEqual(new[] { "Injected observe failure.", "Injected quit failure." },
            errors.Select(error => error.GetProperty("message").GetString()).ToArray());
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow("osx-arm64", "metal", GpuShaderFormats.Msl | GpuShaderFormats.MetalLib)]
    [DataRow("win-x64", "direct3d12", GpuShaderFormats.Dxil)]
    public void GpuProbeUsesTargetDeviceAndReleasesClaimBeforeDeviceAndWindow(
        string target, string driver, GpuShaderFormats formats)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { GpuDriver = driver };
        var request = DesktopGpuProbe.RequestForTarget(target)!;
        var probe = new DesktopGpuProbe(platform, target, request);
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).RunGpuProbe(probe, default);
        probe.ReleaseWindow();
        probe.DestroyDevice();

        Assert.AreEqual(new GpuDeviceRequest(driver, formats, DebugMode: true), platform.GpuRequest);
        Assert.AreEqual(0, result.ExitCode);
        Assert.AreEqual(WindowExitReason.ProbeCompleted, result.ExitReason);
        CollectionAssert.AreEqual("initialize,driver,create,createGpu,readGpu,claimGpu,observe,swapchain,releaseGpu,destroyGpu,destroy,quit"
            .Split(','), platform.Calls);
        var summary = ReadEvents(log, "gpuProbe").Single();
        Assert.AreEqual(driver, summary.GetProperty("actualDriver").GetString());
        Assert.AreEqual("unavailable", summary.GetProperty("adapter").GetString());
        Assert.AreEqual("enabled", summary.GetProperty("sdlDebugMode").GetString());
        Assert.AreEqual("B8G8R8A8Unorm", summary.GetProperty("swapchainFormat").GetString());
        Assert.AreEqual(1920, summary.GetProperty("pixelSize").GetProperty("width").GetInt32());
        AssertNoGpuProbeOwnership(summary);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow("createGpu", "metal", true, "createGpu", "createGpu,destroy,quit")]
    [DataRow(null, "vulkan", true, "SDL_GetGPUDeviceDriver", "createGpu,readGpu,destroyGpu,destroy,quit")]
    [DataRow("claimGpu", "metal", true, "claimGpu", "createGpu,readGpu,claimGpu,destroyGpu,destroy,quit")]
    [DataRow(null, "metal", false, "SDL_GetGPUSwapchainTextureFormat",
        "createGpu,readGpu,claimGpu,observe,swapchain,releaseGpu,destroyGpu,destroy,quit")]
    public void GpuProbeFailureOnlyReleasesAcquiredResources(string? failingCall, string actualDriver,
        bool usableFormat, string operation, string callsAfterWindow)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time)
        {
            FailingCall = failingCall,
            GpuDriver = actualDriver,
            ColorTargetSupported = usableFormat
        };
        var probe = new DesktopGpuProbe(platform, "osx-arm64", DesktopGpuProbe.RequestForTarget("osx-arm64")!);
        using var log = new StringWriter();
        var result = new DesktopWindowHost(platform, log, time).RunGpuProbe(probe, default);
        probe.ReleaseWindow();
        probe.DestroyDevice();

        Assert.AreEqual(1, result.ExitCode);
        CollectionAssert.AreEqual(("initialize,driver,create," + callsAfterWindow).Split(','), platform.Calls);
        var failure = ReadEvents(log, "windowPlatformFailed").Single();
        Assert.AreEqual(operation, failure.GetProperty("operation").GetString());
        var summary = ReadEvents(log, "gpuProbe").Single();
        Assert.AreEqual(failingCall == "createGpu" ? "unavailable" : actualDriver,
            summary.GetProperty("actualDriver").GetString());
        AssertNoGpuProbeOwnership(summary);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow("createGpu", "createGpu,destroyGpu,destroy,quit")]
    [DataRow("readGpu", "createGpu,readGpu,destroyGpu,destroy,quit")]
    [DataRow("claimGpu", "createGpu,readGpu,claimGpu,releaseGpu,destroyGpu,destroy,quit")]
    [DataRow("swapchain", "createGpu,readGpu,claimGpu,observe,swapchain,releaseGpu,destroyGpu,destroy,quit")]
    public void GpuProbeCancellationUnwindsOnTheWindowThread(string cancelOn, string callsAfterWindow)
    {
        var time = new WindowTime();
        using var cancellation = new CancellationTokenSource();
        var platform = new FakePlatform(time);
        platform.OnCall = call =>
        {
            if (call == cancelOn)
                cancellation.Cancel();
        };
        var probe = new DesktopGpuProbe(platform, "osx-arm64", DesktopGpuProbe.RequestForTarget("osx-arm64")!);
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).RunGpuProbe(probe, cancellation.Token);

        Assert.AreEqual(0, result.ExitCode);
        Assert.AreEqual(WindowExitReason.Cancelled, result.ExitReason);
        CollectionAssert.AreEqual(("initialize,driver,create," + callsAfterWindow).Split(','), platform.Calls);
        AssertNoGpuProbeOwnership(ReadEvents(log, "gpuProbe").Single());
    }

    private static void AssertNoGpuProbeOwnership(JsonElement summary)
    {
        var outstanding = summary.GetProperty("outstandingOwnedHandles");
        Assert.AreEqual(0, outstanding.GetProperty("windows").GetInt32());
        Assert.AreEqual(0, outstanding.GetProperty("videoSubsystemReferences").GetInt32());
        Assert.AreEqual(0, outstanding.GetProperty("gpuDevices").GetInt32());
        Assert.AreEqual(0, outstanding.GetProperty("gpuWindowClaims").GetInt32());
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow(WindowEvent.CloseRequested, "WindowClosed")]
    [DataRow(WindowEvent.Quit, "QuitRequested")]
    public void InteractiveWindowObservesChangesAndQuitsWithOrderedCleanup(WindowEvent quit, string reason)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        WindowState resized = new(800, 450, 1600, 900, Focused: true, Minimized: false);
        platform.QueueChange(WindowEvent.Resized, resized);
        platform.QueueChange(WindowEvent.PixelSizeChanged, resized with { DrawableWidth = 1200 });
        platform.QueueChange(WindowEvent.Minimized, resized with { Focused = false, Minimized = true });
        platform.QueueChange(WindowEvent.None, platform.State);
        platform.QueueChange(WindowEvent.Restored, resized with { Focused = false });
        platform.QueueChange(WindowEvent.FocusGained, resized);
        platform.QueueChange(quit, resized);
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(null, 1, default);

        Assert.AreEqual(0, result.ExitCode);
        Assert.AreEqual(reason, result.ExitReason.ToString());
        Assert.AreEqual(resized, result.LastWindow);
        Assert.AreEqual(new OwnedWindowHandles(0, 0), result.OutstandingOwnedHandles);
        Assert.AreEqual($"Alpine Engine — {RuntimeInfo.InformationalVersion}", platform.Title);
        CollectionAssert.AreEqual(new[] { "destroy", "quit" }, platform.Calls.TakeLast(2).ToArray());
        CollectionAssert.AreEqual(Enumerable.Repeat(100, 7).ToArray(), platform.Waits);
        var changes = ReadEvents(log, "windowChanged");
        CollectionAssert.AreEqual(new[] { "resized", "pixelSizeChanged", "minimized", "restored", "focusGained" },
            changes.Select(change => change.GetProperty("change").GetString()).ToArray());
        Assert.AreEqual(1200, changes[1].GetProperty("window").GetProperty("drawableWidth").GetInt32());
        Assert.IsTrue(changes[2].GetProperty("window").GetProperty("minimized").GetBoolean());
        Assert.IsFalse(changes[3].GetProperty("window").GetProperty("minimized").GetBoolean());
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow("initialize", "initialize,quit", 0)]
    [DataRow("create", "initialize,driver,create,destroy,quit", 1)]
    [DataRow("wait", "initialize,driver,create,observe,wait,destroy,quit", 1)]
    [DataRow("quit", "initialize,driver,create,observe,wait,destroy,quit", 1)]
    public void CancellationStopsFurtherCyclesAndOnlyReleasesOnce(string cancelOn, string calls, int windows)
    {
        var time = new WindowTime();
        using var cancellation = new CancellationTokenSource();
        var platform = new FakePlatform(time);
        platform.OnCall = call =>
        {
            if (call == cancelOn)
                cancellation.Cancel();
        };

        var result = new DesktopWindowHost(platform, TextWriter.Null, time).Run(100, 2, cancellation.Token);

        Assert.AreEqual(0, result.ExitCode);
        Assert.AreEqual(WindowExitReason.Cancelled, result.ExitReason);
        Assert.AreEqual(windows, result.Opened);
        Assert.AreEqual(windows, result.Closed);
        Assert.AreEqual(new OwnedWindowHandles(0, 0), result.OutstandingOwnedHandles);
        CollectionAssert.AreEqual(calls.Split(','), platform.Calls);
    }

    [TestMethod]
    [Timeout(5000)]
    public void TimedSmokeRetiresEveryWindowAndCapsWaitsAtTheRemainingBudget()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);

        var result = new DesktopWindowHost(platform, TextWriter.Null, time).Run(225, 3, default);

        Assert.AreEqual(0, result.ExitCode);
        Assert.AreEqual(WindowExitReason.TimedOut, result.ExitReason);
        Assert.AreEqual(3, result.Opened);
        Assert.AreEqual(3, result.Closed);
        Assert.AreEqual(675d, result.ElapsedMilliseconds);
        Assert.AreEqual("fake", result.VideoDriver);
        Assert.AreEqual(platform.State, result.LastWindow);
        Assert.AreEqual(new OwnedWindowHandles(0, 0), result.OutstandingOwnedHandles);
        CollectionAssert.AreEqual(new[] { 100, 100, 25, 100, 100, 25, 100, 100, 25 }, platform.Waits);
        var cycle = new[] { "initialize", "driver", "create", "observe", "wait", "wait", "wait", "destroy", "quit" };
        CollectionAssert.AreEqual(cycle.Concat(cycle).Concat(cycle).ToArray(), platform.Calls);
    }

    [TestMethod]
    [Timeout(5000)]
    public void TimedSmokeStillExpiresWhileEventsKeepArriving()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        for (var index = 0; index < 10; index++)
            platform.QueueChange(WindowEvent.Resized, platform.State);

        var result = new DesktopWindowHost(platform, TextWriter.Null, time).Run(3, 1, default);

        Assert.AreEqual(WindowExitReason.TimedOut, result.ExitReason);
        Assert.AreEqual(3d, result.ElapsedMilliseconds);
        Assert.AreEqual(7, platform.Events.Count);
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, platform.Waits);
    }

    [TestMethod]
    [Timeout(5000)]
    public void FocusLossCancelsHeldShortcutAndDragAndEachNewClickEmitsOneAction()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        var stamp = new InputStamp(5, 1, 7);
        var point = new InputPoint(40, 30);
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.Space, Down: true, Repeat: false));
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.Space, Down: true, Repeat: true));
        platform.QueueInput(new PointerButton(stamp, point, PointerButton.Primary, Down: true));
        platform.QueueInput(new PointerMotion(stamp, new(80, 60), new(40, 30), HeldButtons: 1));
        platform.QueueChange(WindowEvent.FocusLost, platform.State with { Focused = false }, milliseconds: 250);
        platform.QueueChange(WindowEvent.FocusGained, platform.State);
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.Space, Down: true, Repeat: true));
        platform.QueueInput(new PointerButton(stamp, point, PointerButton.Primary, Down: false));
        platform.QueueInput(new PointerButton(stamp, point, PointerButton.Primary, Down: true));
        platform.QueueInput(new PointerButton(stamp, point, PointerButton.Primary, Down: true));
        platform.QueueInput(new PointerButton(stamp with { DeviceId = 8 }, point, PointerButton.Primary, Down: false));
        var clickStamp = stamp with { TimestampNanoseconds = 6, Modifiers = InputModifiers.LeftShift };
        platform.QueueInput(new PointerButton(clickStamp, point, PointerButton.Primary, Down: false));
        platform.QueueInput(new PointerButton(stamp, point, PointerButton.Primary, Down: false));
        platform.QueueChange(WindowEvent.CloseRequested, platform.State);
        var actions = new List<DesktopAction>();
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(null, 1, default, true, actions.Add);

        Assert.AreEqual(0, result.ExitCode);
        CollectionAssert.AreEqual(new[] { DesktopActionKind.Shortcut, DesktopActionKind.Click },
            actions.Select(action => action.Kind).ToArray());
        Assert.AreEqual(clickStamp, actions[1].Stamp);
        Assert.AreEqual(new InputPoint(80, 60), actions[1].Position?.Framebuffer);
        CollectionAssert.AreEqual(new[] { true, false, true, false }, platform.PointerCapture);
        var focusLost = ReadEvents(log, "inputSnapshot")[1];
        Assert.IsFalse(focusLost.GetProperty("focused").GetBoolean());
        Assert.IsFalse(focusLost.GetProperty("hasCapture").GetBoolean());
        Assert.AreEqual(0, focusLost.GetProperty("heldShortcuts").GetInt32());
        var summary = ReadEvents(log, "inputSummary").Single();
        Assert.AreEqual(1, summary.GetProperty("captureCancellations").GetInt32());
        Assert.AreEqual(3, summary.GetProperty("ignoredPointerUps").GetInt32());
        Assert.AreEqual(2, summary.GetProperty("keyRepeats").GetInt32());
    }

    [TestMethod]
    [Timeout(5000)]
    public void TextFocusGetsCompositionAndCommittedTextBeforeShortcutAndDiagnosticsOmitPayloads()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        var stamp = new InputStamp(30, 1, 2);
        const string composing = "compose-入力";
        const string committed = "commit-空 白";
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.F2, Down: true, Repeat: false));
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.F2, Down: false, Repeat: false));
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.Space, Down: true, Repeat: false));
        platform.QueueInput(new TextComposition(stamp, composing, 2, 1));
        platform.QueueInput(new TextCommit(stamp, committed));
        platform.QueueInput(new TextComposition(stamp, composing, -1, -1));
        platform.QueueChange(WindowEvent.FocusLost, platform.State with { Focused = false });
        platform.QueueInput(new TextCommit(stamp, "stale"));
        platform.QueueChange(WindowEvent.FocusGained, platform.State);
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.F2, Down: true, Repeat: false));
        platform.QueueInput(new TextCommit(stamp, "unfocused text"));
        platform.QueueInput(new KeyInput(stamp with { Modifiers = InputModifiers.LeftShift },
            PhysicalKey.Space, Down: true, Repeat: false));
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.Space, Down: false, Repeat: false));
        platform.QueueInput(new KeyInput(stamp, PhysicalKey.Space, Down: true, Repeat: false));
        platform.QueueChange(WindowEvent.Quit, platform.State);
        var actions = new List<DesktopAction>();
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(null, 1, default, true, actions.Add);

        Assert.AreEqual(0, result.ExitCode);
        CollectionAssert.AreEqual(new[] { DesktopActionKind.ComposeText, DesktopActionKind.CommitText,
            DesktopActionKind.ComposeText, DesktopActionKind.CancelComposition, DesktopActionKind.Shortcut },
            actions.Select(action => action.Kind).ToArray());
        Assert.AreEqual(new TextComposition(stamp, composing, 2, 1), actions[0].Input);
        Assert.AreEqual(new TextCommit(stamp, committed), actions[1].Input);
        CollectionAssert.AreEqual(new[] { true, false, true, false }, platform.TextInput);
        var summary = ReadEvents(log, "inputSummary").Single();
        Assert.AreEqual(2, summary.GetProperty("compositions").GetInt32());
        Assert.AreEqual(1, summary.GetProperty("textCommits").GetInt32());
        Assert.AreEqual(1, summary.GetProperty("compositionCancellations").GetInt32());
        Assert.IsFalse(log.ToString().Contains("compose-", StringComparison.Ordinal));
        Assert.IsFalse(log.ToString().Contains("commit-", StringComparison.Ordinal));
    }

    [TestMethod]
    [Timeout(5000)]
    public void RapidResizeRemapsClicksAndScrollAndCancelsInputOnZeroSizeOrMinimize()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        var stamp = new InputStamp(20, 1, 2, InputModifiers.RightAlt);
        var point = new InputPoint(80, 64);
        var down = new PointerButton(stamp, point, PointerButton.Primary, Down: true);
        var up = down with { Down = false };
        var resized = new WindowState(800, 400, 1000, 600, Focused: true, Minimized: false, 1.25f, 2f);
        platform.QueueChange(WindowEvent.Resized, resized with { DrawableWidth = 800 });
        platform.QueueChange(WindowEvent.PixelSizeChanged, resized);
        platform.QueueInput(down, resized);
        platform.QueueInput(up, resized);
        platform.QueueInput(down, resized);
        platform.QueueChange(WindowEvent.PixelSizeChanged, resized with { DrawableWidth = 0 });
        platform.QueueInput(up, resized with { DrawableWidth = 0 });
        platform.QueueChange(WindowEvent.DisplayChanged, resized);
        platform.QueueInput(down, resized);
        platform.QueueChange(WindowEvent.Minimized, resized with { Minimized = true });
        platform.QueueInput(up, resized with { Minimized = true });
        platform.QueueChange(WindowEvent.Restored, resized);
        resized = resized with { DisplayScale = 1.5f };
        platform.QueueChange(WindowEvent.DisplayScaleChanged, resized);
        platform.QueueInput(down, resized);
        platform.QueueInput(up, resized);
        platform.QueueInput(new PointerScroll(stamp, point, new(0.125, -0.75)), resized);
        platform.QueueInput(new PointerPinch(stamp with { WindowId = 0 }, PinchPhase.Began, 0), resized);
        platform.QueueInput(new PointerPinch(stamp with { WindowId = 0 }, PinchPhase.Changed, 1.1f), resized);
        platform.QueueChange(WindowEvent.FocusLost, resized with { Focused = false });
        platform.QueueChange(WindowEvent.FocusGained, resized);
        platform.QueueInput(new PointerPinch(stamp with { WindowId = 0 }, PinchPhase.Changed, 1.1f), resized);
        platform.QueueInput(new PointerPinch(stamp with { WindowId = 0 }, PinchPhase.Ended, 0), resized);
        platform.QueueChange(WindowEvent.CloseRequested, resized);
        var actions = new List<DesktopAction>();
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(null, 1, default, true, actions.Add);

        Assert.AreEqual(0, result.ExitCode);
        CollectionAssert.AreEqual(new[] { DesktopActionKind.Click, DesktopActionKind.Click,
            DesktopActionKind.Scroll, DesktopActionKind.Zoom }, actions.Select(action => action.Kind).ToArray());
        foreach (var action in actions.Take(3))
            Assert.AreEqual(new InputPoint(100, 96), action.Position?.Framebuffer);
        Assert.AreEqual(new PointerScroll(stamp, point, new(0.125, -0.75)), actions[2].Input);
        Assert.AreEqual(0u, actions[3].Stamp.WindowId);
        Assert.AreEqual(1.5f, result.LastWindow?.DisplayScale);
        var summary = ReadEvents(log, "inputSummary").Single();
        Assert.AreEqual(2, summary.GetProperty("captureCancellations").GetInt32());
        Assert.AreEqual(2, summary.GetProperty("ignoredPointerUps").GetInt32());
    }

    [TestMethod]
    [Timeout(5000)]
    public void ExplicitSuspendGapPreservesFractionAndOtherPauseReasons()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        var restored = platform.State;
        var inactive = restored with { Focused = false };
        var minimized = inactive with { Minimized = true };
        platform.QueueChange(WindowEvent.None, restored, 25);
        platform.QueueChange(WindowEvent.Suspended, restored, 0);
        platform.QueueChange(WindowEvent.Suspended, restored, 0);
        platform.QueueChange(WindowEvent.Minimized, minimized, 600_000);
        platform.QueueChange(WindowEvent.FocusLost, minimized, 0);
        platform.QueueChange(WindowEvent.Resumed, minimized, 1000);
        platform.QueueChange(WindowEvent.Restored, inactive, 1000);
        platform.QueueChange(WindowEvent.FocusGained, restored, 1000);
        platform.QueueChange(WindowEvent.None, restored, 9);
        platform.QueueChange(WindowEvent.CloseRequested, restored, 0);
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(null, 1, default, true);

        Assert.AreEqual(0, result.ExitCode);
        var snapshots = ReadEvents(log, "inputSnapshot");
        Assert.AreEqual(1, snapshots[1].GetProperty("completedTicks").GetInt64());
        Assert.IsTrue(snapshots[2].GetProperty("paused").GetBoolean());
        Assert.IsTrue(snapshots[3].GetProperty("paused").GetBoolean());
        var summary = ReadEvents(log, "inputSummary").Single();
        Assert.AreEqual(1, summary.GetProperty("suspendEvents").GetInt32());
        Assert.AreEqual(1, summary.GetProperty("resumeEvents").GetInt32());
        Assert.AreEqual(2, summary.GetProperty("completedTicks").GetInt64());
        Assert.AreEqual(0, summary.GetProperty("outstandingTicks").GetInt64());
    }

    [TestMethod]
    [Timeout(5000)]
    public void SleepBiasCancelsCaptureWhileAnAwakeStallKeepsTickDebt()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        var point = new InputPoint(20, 20);
        var down = new PointerButton(new InputStamp(5, 1, 2), point, PointerButton.Primary, Down: true);
        platform.QueueInput(down, milliseconds: 25);
        platform.QueueInput(down with { Down = false }, milliseconds: 600_000);
        platform.QueueChange(WindowEvent.None, platform.State, 2_000);
        platform.QueueChange(WindowEvent.CloseRequested, platform.State, 0);
        using var log = new StringWriter();
        var host = new DesktopWindowHost(platform, log, time,
            readSleepBias: () => time.Milliseconds < 600_000 ? TimeSpan.Zero : TimeSpan.FromMinutes(10));

        var result = host.Run(null, 1, default, true);

        Assert.AreEqual(0, result.ExitCode);
        var summary = ReadEvents(log, "inputSummary").Single();
        Assert.AreEqual(1, summary.GetProperty("detectedSleeps").GetInt32());
        Assert.AreEqual(1, summary.GetProperty("captureCancellations").GetInt32());
        Assert.AreEqual(1, summary.GetProperty("ignoredPointerUps").GetInt32());
        Assert.AreEqual(0, summary.GetProperty("clicks").GetInt32());
        Assert.AreEqual(9, summary.GetProperty("completedTicks").GetInt64());
        Assert.AreEqual(112, summary.GetProperty("outstandingTicks").GetInt64());
    }

    [TestMethod]
    [Timeout(5000)]
    public void InputDiagnosticsCapPeriodicSamplesAndStillPublishSummary()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { CallBudget = 300 };
        for (var sample = 0; sample < 245; sample++)
            platform.QueueChange(WindowEvent.None, platform.State, 250);
        platform.QueueChange(WindowEvent.Quit, platform.State);
        using var log = new StringWriter();

        var result = new DesktopWindowHost(platform, log, time).Run(null, 1, default, true);

        Assert.AreEqual(0, result.ExitCode);
        Assert.HasCount(240, ReadEvents(log, "inputSnapshot"));
        Assert.HasCount(1, ReadEvents(log, "inputSummary"));
    }

    private static JsonElement[] ReadEvents(StringWriter log, string name) =>
        log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .Select(line =>
            {
                using var record = JsonDocument.Parse(line);
                return record.RootElement.Clone();
            })
            .Where(record => record.GetProperty("event").GetString() == name)
            .ToArray();

    private sealed class WindowTime : TimeProvider
    {
        public long Milliseconds { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Milliseconds;
    }

    private sealed partial class FakePlatform(WindowTime time) : IDesktopWindowPlatform, IDesktopGpuPlatform, IDesktopFramePlatform
    {
        private readonly int ownerThread = Environment.CurrentManagedThreadId;
        private bool video;
        private bool window;
        private bool gpuDevice;
        private bool gpuClaim;
        public string? FailingCall { get; init; }
        public bool FailQuit { get; init; }
        public int CallBudget { get; init; } = 80;
        public Action<string>? OnCall { get; set; }
        public string? Title { get; private set; }
        public string GpuDriver { get; init; } = "metal";
        public bool ColorTargetSupported { get; init; } = true;
        public bool AllowClaimTeardown { get; init; }
        public string ShaderFormats { get; init; } = "fake shader formats";
        public GpuDeviceRequest? GpuRequest { get; private set; }
        public List<string> Calls { get; } = [];
        public List<int> Waits { get; } = [];
        public Queue<(DesktopEvent? Event, WindowState State, int? Milliseconds)> Events { get; } = new();
        public List<bool> TextInput { get; } = [];
        public List<bool> PointerCapture { get; } = [];
        public WindowState State { get; private set; } = new(960, 540, 1920, 1080, Focused: true, Minimized: false);

        public void InitializeVideo(string appName, string build)
        {
            Assert.IsFalse(video);
            Assert.AreEqual("Alpine Engine", appName);
            Assert.AreEqual(RuntimeInfo.InformationalVersion, build);
            Record("initialize");
            video = true;
        }

        public string GetVideoDriver()
        {
            Assert.IsTrue(video);
            Record("driver");
            return "fake";
        }

        public void QuitVideo()
        {
            Assert.IsTrue(video);
            Assert.IsFalse(window);
            Record("quit");
            video = false;
        }

        public void CreateWindow(string title, int width, int height)
        {
            Assert.IsTrue(video);
            Assert.IsFalse(window);
            Record("create");
            Title = title;
            window = true;
        }

        public void DestroyWindow()
        {
            Assert.IsTrue(video);
            Assert.IsTrue(window);
            Assert.IsFalse(gpuDevice);
            Record("destroy");
            window = false;
        }

        public WindowState ReadWindowState()
        {
            Assert.IsTrue(window);
            Record("observe");
            return State;
        }

        public void CreateGpuDevice(GpuDeviceRequest request)
        {
            Assert.IsTrue(window);
            Assert.IsFalse(gpuDevice);
            Record("createGpu");
            GpuRequest = request;
            gpuDevice = true;
        }

        public GpuDeviceInfo ReadGpuDeviceInfo()
        {
            Assert.IsTrue(gpuDevice);
            Record("readGpu");
            return new GpuDeviceInfo(GpuDriver, null, ShaderFormats);
        }

        public void ClaimWindowForGpu()
        {
            Assert.IsTrue(gpuDevice);
            Assert.IsTrue(window);
            Assert.IsFalse(gpuClaim);
            Record("claimGpu");
            gpuClaim = true;
        }

        public GpuSwapchainInfo ReadGpuSwapchainInfo()
        {
            Assert.IsTrue(gpuClaim);
            Record("swapchain");
            return new GpuSwapchainInfo(ColorTargetSupported ? FormatForState?.Invoke(State) ?? "B8G8R8A8Unorm" : "Invalid",
                ColorTargetSupported);
        }

        public void ReleaseWindowFromGpu()
        {
            Assert.IsTrue(gpuClaim);
            Assert.IsTrue(window);
            Record("releaseGpu");
            gpuClaim = false;
        }

        public void DestroyGpuDevice()
        {
            Assert.IsTrue(gpuDevice);
            Assert.IsTrue(!gpuClaim || AllowClaimTeardown);
            Record("destroyGpu");
            gpuClaim = false;
            gpuDevice = false;
        }

        public void QueueChange(WindowEvent change, WindowState state, int? milliseconds = null) =>
            Events.Enqueue((change == WindowEvent.None ? null : new WindowChanged(new(20, 1), change),
                state, milliseconds));

        public void QueueInput(DesktopInput input, WindowState? state = null, int? milliseconds = null) =>
            Events.Enqueue((input, state ?? State, milliseconds));

        public void SetTextInput(bool enabled)
        {
            Assert.IsTrue(window);
            TextInput.Add(enabled);
        }

        public void SetPointerCapture(bool enabled)
        {
            Assert.IsTrue(window);
            PointerCapture.Add(enabled);
        }

        public DesktopEvent? WaitForEvent(int timeoutMilliseconds)
        {
            Assert.IsTrue(window);
            Assert.IsTrue(timeoutMilliseconds is > 0 and <= 100);
            Record("wait");
            Waits.Add(timeoutMilliseconds);
            if (Events.TryDequeue(out var next))
            {
                time.Milliseconds += next.Milliseconds ?? (next.Event is null ? timeoutMilliseconds : 1);
                State = next.State;
                return next.Event;
            }

            time.Milliseconds += timeoutMilliseconds;
            return null;
        }

        public bool TryPollEvent(out DesktopEvent? item)
        {
            Assert.IsTrue(window);
            Record("poll");
            if (Events.TryDequeue(out var next))
            {
                time.Milliseconds += next.Milliseconds ?? 0;
                State = next.State;
                if (next.Event is WindowChanged { Change: WindowEvent.None })
                {
                    item = null;
                    return true;
                }
                item = next.Event;
                return item is not null;
            }

            item = null;
            return false;
        }

        private void Record(string call)
        {
            Assert.AreEqual(ownerThread, Environment.CurrentManagedThreadId);
            Assert.IsLessThan(CallBudget, Calls.Count, "The fake exceeded its call budget.");
            Calls.Add(call);
            if (call == FailingCall || (call == "quit" && FailQuit))
                throw new WindowPlatformException(call, $"Injected {call} failure.");
            OnCall?.Invoke(call);
        }
    }
}
