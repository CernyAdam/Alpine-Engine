using System.Text.Json;
using Alpine.Desktop;
using Alpine.Platform.Sdl;
using Alpine.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class DesktopWindowHostTests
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
    [DataRow(WindowEvent.CloseRequested, "WindowClosed")]
    [DataRow(WindowEvent.Quit, "QuitRequested")]
    public void InteractiveWindowObservesChangesAndQuitsWithOrderedCleanup(WindowEvent quit, string reason)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time);
        WindowState resized = new(800, 450, 1600, 900, Focused: true, Minimized: false);
        platform.Events.Enqueue((WindowEvent.Resized, resized));
        platform.Events.Enqueue((WindowEvent.PixelSizeChanged, resized with { DrawableWidth = 1200 }));
        platform.Events.Enqueue((WindowEvent.Minimized, resized with { Focused = false, Minimized = true }));
        platform.Events.Enqueue((WindowEvent.None, platform.State));
        platform.Events.Enqueue((WindowEvent.Restored, resized with { Focused = false }));
        platform.Events.Enqueue((WindowEvent.FocusGained, resized));
        platform.Events.Enqueue((quit, resized));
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
            platform.Events.Enqueue((WindowEvent.Resized, platform.State));

        var result = new DesktopWindowHost(platform, TextWriter.Null, time).Run(3, 1, default);

        Assert.AreEqual(WindowExitReason.TimedOut, result.ExitReason);
        Assert.AreEqual(3d, result.ElapsedMilliseconds);
        Assert.AreEqual(7, platform.Events.Count);
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, platform.Waits);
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

    private sealed class FakePlatform(WindowTime time) : IDesktopWindowPlatform
    {
        private readonly int ownerThread = Environment.CurrentManagedThreadId;
        private bool video;
        private bool window;
        public string? FailingCall { get; init; }
        public bool FailQuit { get; init; }
        public Action<string>? OnCall { get; set; }
        public string? Title { get; private set; }
        public List<string> Calls { get; } = [];
        public List<int> Waits { get; } = [];
        public Queue<(WindowEvent Event, WindowState State)> Events { get; } = new();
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
            Record("destroy");
            window = false;
        }

        public WindowState ReadWindowState()
        {
            Assert.IsTrue(window);
            Record("observe");
            return State;
        }

        public WindowEvent WaitForEvent(int timeoutMilliseconds)
        {
            Assert.IsTrue(window);
            Assert.IsTrue(timeoutMilliseconds is > 0 and <= 100);
            Record("wait");
            Waits.Add(timeoutMilliseconds);
            if (Events.TryDequeue(out var next))
            {
                time.Milliseconds += next.Event == WindowEvent.None ? timeoutMilliseconds : 1;
                State = next.State;
                return next.Event;
            }

            time.Milliseconds += timeoutMilliseconds;
            return WindowEvent.None;
        }

        private void Record(string call)
        {
            Assert.AreEqual(ownerThread, Environment.CurrentManagedThreadId);
            Assert.IsLessThan(80, Calls.Count, "The fake exceeded its call budget.");
            Calls.Add(call);
            if (call == FailingCall || (call == "quit" && FailQuit))
                throw new WindowPlatformException(call, $"Injected {call} failure.");
            OnCall?.Invoke(call);
        }
    }
}
