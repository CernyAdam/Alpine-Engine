using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    [Timeout(5000)]
    public void RenderRetiresDelayedFencesAndFrameResourcesBeforeReuse()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { CallBudget = 200 };
        var readbacks = new List<int>();
        var released = new List<int>();
        var renderer = new DesktopClearRenderer(platform, time, 8, (context, commands) =>
        {
            var frame = (int)commands.Handle;
            Assert.AreEqual(Math.Max(0, frame - 3), released.Count);
            context.TrackReadback(complete =>
            {
                Assert.IsTrue(complete);
                Assert.IsTrue(platform.CompletedFences.Contains(frame));
                readbacks.Add(frame);
            });
            context.TrackTransient(() =>
            {
                Assert.IsTrue(readbacks.Contains(frame));
                released.Add(frame);
            });
        });
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(WindowExitReason.FrameLimitReached, run.ExitReason);
        Assert.AreEqual(8L, renderer.Presented);
        Assert.AreEqual(0L, renderer.Skipped);
        Assert.AreEqual(5, renderer.ReuseWaits);
        Assert.AreEqual(3, renderer.DrainWaits);
        Assert.AreEqual(32, renderer.WaitMilliseconds);
        Assert.HasCount(0, platform.Waits);
        CollectionAssert.AreEqual(Enumerable.Range(1, 8).ToArray(), released);
        CollectionAssert.AreEqual(released, platform.ReleasedFences);
        foreach (var kind in new[] { FrameResourceKind.Fence, FrameResourceKind.Transient, FrameResourceKind.Readback })
            Assert.AreEqual(new FrameResourceCounts(kind, 8, 8, 3, 0), renderer.ResourceCounts.Single(c => c.Kind == kind));
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow(false)]
    [DataRow(true)]
    public void RenderFinishesEmptyOrRecordedWorkOnSuccessfulNullDrawable(bool recordWork)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { DrawableAt = frame => frame > 1 };
        var completed = 0;
        var renderer = new DesktopClearRenderer(platform, time, 3,
            recordWork ? (context, _) => context.TrackReadback(valid =>
            {
                Assert.IsTrue(valid);
                completed++;
            }) : null);
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(WindowExitReason.FrameLimitReached, run.ExitReason);
        Assert.AreEqual(2L, renderer.Presented);
        Assert.AreEqual(1L, renderer.SkippedNoDrawable);
        Assert.AreEqual(!recordWork, platform.Calls.Contains("cancel:1"));
        Assert.AreEqual(recordWork, platform.Calls.Contains("submit:1"));
        Assert.AreEqual(recordWork ? 3 : 0, completed);
        CollectionAssert.AreEqual(new[] { 16 }, platform.Waits);
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    public void RenderRefreshesSizeAndFormatAfterResizeStormAndRestore()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time)
        {
            CallBudget = 200,
            FormatForState = state => state.DrawableWidth > 2000 ? "R8G8B8A8Unorm" : "B8G8R8A8Unorm"
        };
        var zero = platform.State with { DrawableWidth = 0, DrawableHeight = 0 };
        var minimized = zero with { Minimized = true };
        var restored = platform.State with { DrawableWidth = 2250, DrawableHeight = 1200 };
        platform.OnCall = call =>
        {
            if (call != "submit:1")
                return;
            platform.QueueChange(WindowEvent.Resized, platform.State with { DrawableWidth = 1600 });
            platform.QueueChange(WindowEvent.PixelSizeChanged, zero);
            platform.QueueChange(WindowEvent.None, zero);
            platform.QueueChange(WindowEvent.Minimized, minimized);
            platform.QueueChange(WindowEvent.None, minimized);
            platform.QueueChange(WindowEvent.None, minimized);
            platform.QueueChange(WindowEvent.None, minimized);
            platform.QueueChange(WindowEvent.Restored, restored with { DrawableWidth = 2000 });
            platform.QueueChange(WindowEvent.DisplayScaleChanged, restored);
            platform.QueueChange(WindowEvent.PixelSizeChanged, restored);
        };
        var renderer = new DesktopClearRenderer(platform, time, 6);
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(WindowExitReason.FrameLimitReached, run.ExitReason);
        Assert.AreEqual(3L, renderer.Presented);
        Assert.AreEqual(1L, renderer.SkippedZeroSize);
        Assert.AreEqual(2L, renderer.SkippedMinimized);
        Assert.AreEqual(4L, renderer.ResizeEvents);
        Assert.AreEqual(1L, renderer.MinimizeEvents);
        Assert.AreEqual(1L, renderer.RestoreEvents);
        Assert.AreEqual(1L, renderer.RestoredPresentations);
        Assert.AreEqual(2L, renderer.SurfaceRefreshes);
        Assert.AreEqual(new GpuDrawable(2250, 1200), renderer.RefreshedSize);
        Assert.AreEqual(renderer.RefreshedSize, renderer.PresentedSize);
        CollectionAssert.AreEqual(new[] { 100, 100, 100 }, platform.Waits);
        var summary = ReadEvents(log, "renderSummary").Single();
        Assert.AreEqual("R8G8B8A8Unorm", summary.GetProperty("swapchainFormat").GetString());
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    public void RenderWithNoPresentedFramesCannotPassBoundedRun()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { DrawableAt = _ => false };
        var renderer = new DesktopClearRenderer(platform, time, 2);
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(WindowExitReason.Failed, run.ExitReason);
        Assert.AreEqual(0L, renderer.Presented);
        Assert.AreEqual(2L, renderer.Skipped);
        Assert.AreEqual("presentClearFrame", ReadEvents(log, "windowPlatformFailed").Single().GetProperty("operation").GetString());
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow("acquire:2", "acquire:2", false)]
    [DataRow("drawable:2", "cancel:2", false)]
    [DataRow("clear:2", "submit:2", true)]
    [DataRow("submit:2", "idle", false)]
    public void RenderFinishesCommandOnceAndPreservesFailureDuringCleanup(string failingCall, string finishCall, bool secondFence)
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { FailingCall = failingCall, FailQuit = true };
        var renderer = new DesktopClearRenderer(platform, time, 4);
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(WindowExitReason.Failed, run.ExitReason);
        Assert.AreEqual(1L, renderer.Presented);
        Assert.AreEqual(1, platform.Calls.Count(call => call == finishCall));
        CollectionAssert.AreEqual(secondFence ? new[] { 1, 2 } : new[] { 1 }, platform.ReleasedFences);
        Assert.IsLessThan(platform.Calls.IndexOf("releaseGpu"), platform.Calls.IndexOf("releaseFence:1"));
        CollectionAssert.AreEqual(new[] { failingCall, "quit" }, ReadEvents(log, "windowPlatformFailed")
            .Select(error => error.GetProperty("operation").GetString()).ToArray());
        var outstanding = renderer.Outstanding.Single();
        Assert.AreEqual(FrameResourceKind.VideoReference, outstanding.Kind);
        Assert.AreEqual(1L, outstanding.Generation);
        Assert.AreEqual("desktop", outstanding.Owner);
    }

    [TestMethod]
    [Timeout(5000)]
    public void RenderDrainsRemainingFencesAfterFenceWaitFailure()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { FailingCall = "waitFence:1" };
        var renderer = new DesktopClearRenderer(platform, time, 3);
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(WindowExitReason.Failed, run.ExitReason);
        Assert.AreEqual(1, renderer.DrainWaits);
        Assert.AreEqual(1, renderer.IdleWaits);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, platform.ReleasedFences);
        Assert.AreEqual("waitFence:1", ReadEvents(log, "windowPlatformFailed").Single().GetProperty("operation").GetString());
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow(false)]
    [DataRow(true)]
    public void RenderDrainsBeforeWindowCloseOrCancellation(bool cancelDuringAcquisition)
    {
        var time = new WindowTime();
        using var cancellation = new CancellationTokenSource();
        var platform = new FakePlatform(time);
        platform.OnCall = call =>
        {
            if (cancelDuringAcquisition && call == "drawable:2")
                cancellation.Cancel();
            if (!cancelDuringAcquisition && call == "submit:2")
            {
                // An untranslated native event must not hide a close queued behind it.
                platform.Events.Enqueue((new WindowChanged(default, WindowEvent.None), platform.State, null));
                platform.QueueChange(WindowEvent.CloseRequested, platform.State);
            }
        };
        var renderer = new DesktopClearRenderer(platform, time, frameLimit: null);
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log, cancellation.Token);

        Assert.AreEqual(cancelDuringAcquisition ? WindowExitReason.Cancelled : WindowExitReason.WindowClosed, run.ExitReason);
        Assert.AreEqual(2L, renderer.Presented);
        CollectionAssert.AreEqual(new[] { 1, 2 }, platform.ReleasedFences);
        AssertRenderRetired(renderer, platform, log);
    }

    private static WindowRunReport RunRender(WindowTime time, FakePlatform platform, DesktopClearRenderer renderer,
        StringWriter log, CancellationToken cancellation = default) =>
        new DesktopWindowHost(platform, log, time).RunRender(
            new DesktopGpuProbe(platform, "osx-arm64", DesktopGpuProbe.RequestForTarget("osx-arm64")!), renderer, cancellation);

    private static void AssertRenderRetired(DesktopClearRenderer renderer, FakePlatform platform, StringWriter log)
    {
        Assert.HasCount(0, renderer.Outstanding);
        Assert.IsTrue(renderer.ResourceCounts.All(counts => counts.Created == counts.Retired && counts.Outstanding == 0));
        Assert.HasCount(0, platform.PendingFences);
        CollectionAssert.AreEqual(new[] { "releaseGpu", "destroyGpu", "destroy", "quit" }, platform.Calls.TakeLast(4).ToArray());
        var summary = ReadEvents(log, "renderSummary").Single();
        Assert.AreEqual(0, summary.GetProperty("outstandingOwnedResources").GetArrayLength());
        Assert.AreEqual(renderer.Presented, summary.GetProperty("presented").GetInt64());
    }

    private sealed partial class FakePlatform
    {
        private int lastCommand;
        private int activeCommand;
        private bool hasTexture;
        public Func<WindowState, string>? FormatForState { get; init; }
        public Func<int, bool> DrawableAt { get; init; } = _ => true;
        public HashSet<int> PendingFences { get; } = [];
        public HashSet<int> CompletedFences { get; } = [];
        public List<int> ReleasedFences { get; } = [];

        public void SetFramesInFlight(int count)
        {
            Assert.IsTrue(gpuClaim);
            Assert.AreEqual(3, count);
            Record("framesInFlight");
        }

        public GpuCommands AcquireCommands()
        {
            Assert.IsTrue(gpuClaim);
            Assert.AreEqual(0, activeCommand);
            Assert.IsLessThan(3, PendingFences.Count);
            Record($"acquire:{++lastCommand}");
            activeCommand = lastCommand;
            hasTexture = false;
            return new(activeCommand);
        }

        public void RecordSwapchainClear(GpuCommands commands, GpuClearColor color, out GpuDrawable? acquired)
        {
            Assert.AreEqual(activeCommand, (int)commands.Handle);
            acquired = null;
            Record($"drawable:{activeCommand}");
            if (!DrawableAt(activeCommand))
                return;
            Assert.IsTrue(DesktopClearRenderer.HasSurface(State));
            hasTexture = true;
            acquired = new GpuDrawable((uint)State.DrawableWidth, (uint)State.DrawableHeight);
            Assert.AreEqual(DesktopClearRenderer.ClearColor, color);
            Record($"clear:{activeCommand}");
        }

        public GpuFence Submit(GpuCommands commands)
        {
            var frame = (int)commands.Handle;
            Assert.AreEqual(frame, activeCommand);
            activeCommand = 0;
            Record($"submit:{frame}");
            Assert.IsTrue(PendingFences.Add(frame));
            return new(frame);
        }

        public void Cancel(GpuCommands commands)
        {
            Assert.IsFalse(hasTexture);
            var frame = (int)commands.Handle;
            Assert.AreEqual(frame, activeCommand);
            activeCommand = 0;
            Record($"cancel:{frame}");
        }

        public bool IsComplete(GpuFence fence)
        {
            var frame = (int)fence.Handle;
            Assert.IsTrue(PendingFences.Contains(frame));
            Record($"pollFence:{frame}");
            return CompletedFences.Contains(frame);
        }

        public void WaitForFence(GpuFence fence)
        {
            var frame = (int)fence.Handle;
            Assert.IsTrue(PendingFences.Contains(frame));
            Record($"waitFence:{frame}");
            time.Milliseconds += 4;
            CompletedFences.Add(frame);
        }

        public void WaitForIdle()
        {
            Record("idle");
            CompletedFences.UnionWith(PendingFences);
        }

        public void ReleaseFence(GpuFence fence)
        {
            var frame = (int)fence.Handle;
            Assert.IsTrue(CompletedFences.Contains(frame) || AllowUnsignaledTriangleFenceRelease);
            Assert.IsTrue(PendingFences.Remove(frame));
            Record($"releaseFence:{frame}");
            ReleasedFences.Add(frame);
        }
    }
}
