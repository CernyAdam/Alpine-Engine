using System.Text.Json;
using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    [Timeout(5000)]
    [DataRow("CloseDuringUpload", false)]
    [DataRow("RecoverDuringUpload", false)]
    [DataRow("RecoverDuringUpload", true)]
    public void RecoverySettlesCloseAndDiscardsLossWithOneRecreation(string name, bool failRecreation)
    {
        var exercise = Enum.Parse<RecoveryExercise>(name);
        var close = exercise == RecoveryExercise.CloseDuringUpload;
        var time = new WindowTime();
        var platform = new FakePlatform(time)
        {
            AllowClaimTeardown = !close,
            AllowUnsignaledTriangleFenceRelease = !close,
            ShaderFormats = "MSL, MetalLib",
            CallBudget = 220
        };
        var creates = 0;
        var uploadPolls = 0;
        platform.OnCall = call =>
        {
            if (call == "createGpu" && ++creates == 2 && failRecreation)
                throw new WindowPlatformException("createGpu", "Fake replacement device failed.");
            if (!call.StartsWith("pollFence:", StringComparison.Ordinal))
                return;
            var command = int.Parse(call.AsSpan("pollFence:".Length));
            var isInjectedUpload = platform.RecoveryUploadCommand == command;
            if (!isInjectedUpload || (close && ++uploadPolls == 4))
                platform.CompletedFences.Add(command);
        };

        using var log = new StringWriter();
        var material = new RecoveryMaterial(platform, exercise);
        var renderer = new DesktopClearRenderer(platform, time, 30, material: material);
        var run = RunRender(time, platform, renderer, log);
        var recovery = material.Recovery;
        var injection = recovery.Injection!;
        var resources = renderer.Ledger.ByDevice;

        Assert.AreEqual(failRecreation ? 1 : 0, run.ExitCode, log.ToString());
        Assert.AreEqual(1, run.Opened);
        Assert.AreEqual(1, run.Closed);
        Assert.IsTrue(injection.OverlapObserved);
        Assert.AreEqual(0, injection.QueuedCpuUploads);
        Assert.AreEqual(1, injection.SubmittedGpuUploads);
        Assert.AreEqual(close ? 1 : 2, creates);
        Assert.AreEqual(close ? 0 : 1, recovery.RecreationAttempts);
        Assert.AreEqual(failRecreation, recovery.RestartRequired);
        Assert.AreEqual(close ? "signaled" : "discardedAfterLoss", recovery.FenceAtRetirement);
        Assert.AreEqual(0, renderer.InvalidSubmissions);
        Assert.AreEqual(run.ExitReason == WindowExitReason.FrameLimitReached ? 1 : 0, renderer.RejectedStaleSubmissions);
        Assert.AreEqual(renderer.RejectedStaleSubmissions, renderer.RejectedStaleCompletions);
        Assert.AreEqual(!close && !failRecreation ? 2 : 1, material.Readbacks.Count);
        Assert.HasCount(0, renderer.Outstanding);
        Assert.HasCount(0, platform.PendingFences);
        Assert.IsTrue(resources.All(resource => resource.Acquired == resource.Retired + resource.RetiredByDeviceTeardown));
        Assert.AreEqual(close, resources.All(resource => resource.Invalidated == 0));
        Assert.AreEqual(close ? 4 : 0, uploadPolls);
        if (!close)
        {
            var upload = platform.RecoveryUploadCommand;
            Assert.AreEqual(1, platform.Calls.Count(call => call == $"pollFence:{upload}"));
            Assert.IsFalse(platform.Calls.Contains("idle"));
            Assert.AreEqual(1L, resources.Single(resource =>
                resource.Generation == injection.Generation && resource.Kind == FrameResourceKind.UploadBuffer).RetiredByDeviceTeardown);
        }
        if (failRecreation)
            StringAssert.Contains(log.ToString(), "Restart Alpine Desktop");

        var calls = platform.Calls.Count;
        renderer.Drain(_ => Assert.Fail("Repeated drain failed."));
        material.Release();
        Assert.HasCount(calls, platform.Calls);
    }

    private sealed class RecoveryMaterial(FakePlatform platform, RecoveryExercise exercise) : MaterialSession(platform, "")
    {
        private FrameResourceLabel? originalContext;
        public override UploadRecovery Recovery { get; } = new(exercise);
        public List<byte[]> Readbacks { get; } = [];
        protected override GpuTriangleTarget NextTarget => new(1, 1, 4);
        public override bool CaptureSequenceSubmitted => Readbacks.Count == 2 && Recovery.LateWorkRejected;

        protected override TriangleShaderSet LoadShaders(string target) =>
            new("test", "test", Shader(false), Shader(true));

        private static TriangleShaderArtifact Shader(bool fragment) =>
            new("test", "test", new("test", GpuShaderFormats.Msl, fragment, 0, []));

        protected override void InitializeScene()
        {
            AddTarget(NextTarget);
            VertexData = [default];
            IndexData = [0];
        }

        protected override Pass Prepare(DesktopClearRenderer.FrameContext context, TriangleFrameId frame, GpuTriangleTarget target)
        {
            if (originalContext is { } original && (original.Generation == context.Generation || Readbacks.Count == 2))
                return new(default, []);
            originalContext ??= context.Label;
            return new(default, [], pixels =>
            {
                Readbacks.Add(pixels);
                if (Readbacks.Count == 1)
                    Recovery.QueueUpload();
            });
        }

        public override IMaterialReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
            WindowExitReason exit, string? failure, JsonSerializerOptions options) => new Result(failure is null);

        private sealed record Result(bool Passed) : IMaterialReport;
    }
}
