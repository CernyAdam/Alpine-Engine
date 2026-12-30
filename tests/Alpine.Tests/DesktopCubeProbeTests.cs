using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    [Timeout(5000)]
    public void CubeKeepsResizedColorAndDepthUntilTheOldFrameFenceCompletes()
    {
        using var fixture = new TriangleFixture("osx-arm64", cube: true);
        fixture.Publish();
        var time = new WindowTime();
        var platform = new FakePlatform(time) { CallBudget = 220 };
        var zero = platform.State with { DrawableHeight = 0 };
        var minimized = zero with { Minimized = true };
        var restored = platform.State with { LogicalWidth = 800, LogicalHeight = 600, DrawableWidth = 1200, DrawableHeight = 1050 };
        platform.OnCall = call =>
        {
            if (call == "submit:1")
            {
                platform.QueueChange(WindowEvent.PixelSizeChanged, zero);
                platform.QueueChange(WindowEvent.None, zero);
                platform.QueueChange(WindowEvent.Minimized, minimized);
                platform.QueueChange(WindowEvent.None, minimized);
                platform.QueueChange(WindowEvent.Restored, restored);
                // The old displayed viewport is already invalid when these clicks arrive.
                platform.QueueInput(new PointerButton(new(1, 1, 1), new(50, 50), PointerButton.Primary, true), restored);
                platform.QueueInput(new PointerButton(new(2, 1, 1), new(50, 50), PointerButton.Primary, false), restored);
            }
            else if (call == "submit:2")
            {
                var old = platform.CubeFrames[0].Main;
                Assert.IsFalse(platform.Calls.Contains($"releaseCubeTexture:{old.Color}"));
                Assert.IsFalse(platform.Calls.Contains($"releaseCubeTexture:{old.Depth}"));
                platform.CompletedFences.Add(1);
                platform.CompletedFences.Add(2);
                // The displayed viewport has been replaced. This click should produce a ray.
                platform.QueueInput(new PointerButton(new(3, 1, 1), new(50, 50), PointerButton.Primary, true), restored);
                platform.QueueInput(new PointerButton(new(4, 1, 1), new(50, 50), PointerButton.Primary, false), restored);
            }
            else if (call == "submit:3")
            {
                platform.CompletedFences.Add(3);
            }
        };
        var renderer = new DesktopClearRenderer(platform, time, 5, cube:
            new DesktopCubeProbe(platform, fixture.DirectoryPath, false, fixture.DirectoryPath));
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(0, run.ExitCode);
        Assert.AreEqual(3L, renderer.Presented);
        Assert.AreEqual(1L, renderer.SkippedZeroSize);
        Assert.AreEqual(1L, renderer.SkippedMinimized);
        Assert.AreEqual(1L, renderer.RestoredPresentations);
        var before = platform.CubeFrames[0];
        var after = platform.CubeFrames[1];
        Assert.AreEqual(CubeFixture.Target(1920, 1080), before.Main.Target);
        Assert.AreEqual(CubeFixture.Target(1200, 1050), after.Main.Target);
        Assert.AreNotEqual(before.Main.Color, after.Main.Color);
        Assert.AreNotEqual(before.Main.Depth, after.Main.Depth);
        Assert.AreEqual(before.Inset.Color, after.Inset.Color);
        Assert.AreEqual(before.Inset.Depth, after.Inset.Depth);
        Assert.AreNotEqual(nint.Zero, before.Upload);
        Assert.AreEqual(nint.Zero, after.Upload);
        StringAssert.Contains(ReadEvents(log, "cubePick").Single().ToString(), "\"viewport\":\"main\"");
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    public void CubeReleasesPartialAttachmentAndReportsRenderFailure()
    {
        using var fixture = new TriangleFixture("osx-arm64", cube: true);
        fixture.Publish();
        var time = new WindowTime();
        var platform = new FakePlatform(time) { CallBudget = 120, FailingCall = "cubeDepth:1920x1080" };
        platform.OnCall = call =>
        {
            if (call == "submit:1")
                platform.CompletedFences.Add(1);
        };
        var renderer = new DesktopClearRenderer(platform, time, 1, cube:
            new DesktopCubeProbe(platform, fixture.DirectoryPath, false, fixture.DirectoryPath));
        using var log = new StringWriter();

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(1, run.ExitCode);
        var report = ReadEvents(log, "cubeSummary").Single().GetProperty("report");
        StringAssert.Contains(report.GetProperty("failure").GetString(), "cubeDepth:1920x1080");
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    public void CubeReportsDeviceFailureBeforeSceneInitialization()
    {
        var time = new WindowTime();
        var platform = new FakePlatform(time) { FailingCall = "createGpu" };
        var renderer = new DesktopClearRenderer(platform, time, 1, cube:
            new DesktopCubeProbe(platform, "unused", false, "unused"));
        using var log = new StringWriter();

        Assert.AreEqual(1, RunRender(time, platform, renderer, log).ExitCode);
        var report = ReadEvents(log, "cubeSummary").Single().GetProperty("report");
        StringAssert.Contains(report.GetProperty("failure").GetString(), "createGpu");
        Assert.HasCount(0, renderer.Outstanding);
    }

    private sealed partial class FakePlatform : IDesktopCubePlatform
    {
        private bool cubeMode;
        private nint cubeResource = 200;
        public List<GpuCubeFrame> CubeFrames { get; } = [];

        public nint CreateCubePipeline(nint vertex, nint fragment, GpuCubeRaster raster)
        {
            cubeMode = true;
            Record($"cubePipeline:{raster}");
            return ++cubeResource;
        }

        public nint CreateCubeDepth(GpuTriangleTarget target)
        {
            Record($"cubeDepth:{target.Width}x{target.Height}");
            return ++cubeResource;
        }

        public nint CreateCubeBuffer(int bytes, bool index)
        {
            Record("cubeBuffer");
            return ++cubeResource;
        }

        public nint CreateCubeUpload(ReadOnlySpan<GpuCubeVertex> vertices, ReadOnlySpan<ushort> indices)
        {
            Record("cubeUpload");
            return ++cubeResource;
        }

        public void ReleaseCubeBuffer(nint buffer) => Record($"releaseCubeBuffer:{buffer}");
        public void ReleaseCubeUpload(nint upload) => Record($"releaseCubeUpload:{upload}");

        public void RecordCube(GpuCommands commands, Func<GpuDrawable, GpuCubeFrame> prepare, out GpuDrawable? acquired)
        {
            Assert.AreEqual(activeCommand, (int)commands.Handle);
            hasTexture = true;
            acquired = new((uint)State.DrawableWidth, (uint)State.DrawableHeight);
            CubeFrames.Add(prepare(acquired.Value));
        }
    }
}
