using System.Runtime.ExceptionServices;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal enum TriangleExercise { None, WrongUniform, WrongExpectation, CloseAfterQueue }

internal sealed class DesktopTriangleProbe(IDesktopTrianglePlatform platform, string shaderDirectory,
    TriangleExercise exercise, string evidenceRoot, string? reloadDirectory = null)
{
    internal const int FrameLimit = 120;
    private static readonly TimeSpan FenceTimeout = TimeSpan.FromSeconds(5);
    private readonly Stack<Action> releases = new();
    private readonly byte[] uniform = TrianglePixels.UniformBytes(exercise == TriangleExercise.WrongUniform);
    private readonly Capture[] captures = reloadDirectory is null
        ? [new("triangle")]
        : [new("before"), new("rejected"), new("accepted")];
    private string? target;
    private TriangleShaderSet? shaders;
    private TriangleShaderSet? acceptedShaders;
    private TriangleCookRejection? cookRejection;
    private TrianglePipelineCache? cache;
    private TrianglePipelineSelection? pipelines;
    private nint texture;
    private int phase;
    private int readbacksPending;
    private bool closeQueued;
    public bool TimedOut { get; private set; }
    public bool ReadbackPending => readbacksPending > 0;

    public void Start(string target, DesktopClearRenderer renderer)
    {
        this.target = target;
        var baseline = reloadDirectory is null ? shaderDirectory : Path.Combine(reloadDirectory, "before", target);
        shaders = TriangleShaderSet.Load(baseline, target);
        if (reloadDirectory is not null)
            cookRejection = TriangleCookRejection.Load(reloadDirectory, target, shaders.Key);

        try
        {
            var generation = renderer.DeviceGeneration;
            var ledger = renderer.Ledger;
            cache = new(platform, ledger, generation);
            pipelines = new(cache, shaders);
            releases.Push(pipelines.Dispose);
            texture = Own(platform.CreateTriangleTarget(TrianglePixels.Target),
                FrameResourceKind.ColorTarget, "triangle", platform.ReleaseTriangleTarget);
            foreach (var capture in captures)
                capture.Download = Own(platform.CreateTriangleDownload(TrianglePixels.Target.DownloadBytes),
                    FrameResourceKind.DownloadBuffer, capture.Name, platform.ReleaseTriangleDownload);
        }
        catch
        {
            Release();
            throw;
        }

        nint Own(nint handle, FrameResourceKind kind, string owner, Action<nint> release)
        {
            var label = renderer.Ledger.Create(kind, renderer.DeviceGeneration, owner);
            releases.Push(() =>
            {
                release(handle);
                renderer.Ledger.Retire(label);
            });
            return handle;
        }
    }

    public void BeforeFrame()
    {
        var capture = captures[phase];
        if (phase == 0 || capture.Replacement is not null)
            return;

        var selection = pipelines!;
        capture.Replacement = phase == 1
            ? selection.Replace(cookRejection!.ReadRefusedCandidate)
            : selection.Replace(() => acceptedShaders = TriangleShaderSet.Load(
                Path.Combine(reloadDirectory!, "accepted", target!), target!));
        capture.CacheAtBoundary = cache!.Counts;
    }

    public void Record(DesktopClearRenderer.FrameContext context, GpuCommands commands, TriangleFrameId id,
        out GpuDrawable? acquired)
    {
        var active = pipelines!.Active;
        var capture = captures[phase];
        var requestDownload = capture.Frame is null;
        acquired = null;
        try
        {
            platform.RecordTriangle(commands, active.Handle, texture, TrianglePixels.Target, TrianglePixels.Background,
                uniform, requestDownload ? capture.Download : 0, out acquired);
        }
        finally
        {
            // SDL consumes a command buffer with an acquired drawable even when recording fails.
            if (acquired is { HasArea: true })
                cache!.TrackFrame(active, context, id);
        }
        if (!requestDownload || acquired is not { HasArea: true })
            return;

        capture.Frame = id;
        capture.Pipeline = active.Id;
        capture.CacheAtBoundary ??= cache!.Counts;
        readbacksPending++;
        context.TrackReadback(valid =>
        {
            readbacksPending--;
            if (!valid)
                return;
            CheckReadbackIdentity(capture.Frame, id);
            capture.Rgba = TrianglePixels.Normalize(TrianglePixels.Target,
                platform.ReadTriangleDownload(capture.Download, TrianglePixels.Target.DownloadBytes));
        });
    }

    internal static void CheckReadbackIdentity(TriangleFrameId? expected, TriangleFrameId observed)
    {
        if (expected != observed)
            throw new WindowPlatformException("readTrianglePixels",
                $"Stale triangle readback. Expected frame/device {expected}, observed {observed}.");
    }

    public void AfterSubmit()
    {
        if (captures[phase].Frame is null)
            return;
        if (phase < captures.Length - 1)
            phase++;
        if (exercise == TriangleExercise.CloseAfterQueue && !closeQueued)
        {
            platform.QueueTriangleWindowClose();
            closeQueued = true;
        }
    }

    public void WaitForFence(IDesktopFramePlatform frames, GpuFence fence, TimeProvider time, long started)
    {
        while (!frames.IsComplete(fence))
        {
            if (time.GetElapsedTime(started) >= FenceTimeout)
            {
                TimedOut = true;
                throw new WindowPlatformException("waitTriangleFence",
                    $"GPU fence timed out after {FenceTimeout.TotalSeconds} seconds in triangle phase {captures[phase].Name}.");
            }

            Thread.Sleep(1);
        }
    }

    public void Release()
    {
        ExceptionDispatchInfo? failure = null;
        while (releases.TryPop(out var release))
        {
            try
            {
                release();
            }
            catch (Exception error)
            {
                failure ??= ExceptionDispatchInfo.Capture(error);
            }
        }
        failure?.Throw();
    }

    public TriangleProbeReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer renderer,
        WindowExitReason pumpExit, bool readbackPendingAtStop, string? failure)
    {
        var directory = Path.Combine(evidenceRoot, operationId.ToString("N"));
        Directory.CreateDirectory(directory);
        var reports = new List<TriangleCaptureReport>();
        foreach (var capture in captures)
        {
            var samples = capture.Rgba is null ? [] : TrianglePixels.Compare(capture.Rgba,
                exercise == TriangleExercise.WrongExpectation, swapRedBlue: capture.Name == "accepted");
            var maxError = samples.Length == 0 ? (int?)null : samples.Max(sample => sample.MaxError);
            var mismatch = samples.FirstOrDefault(sample => sample.MaxError > TrianglePixels.ToleranceUnorm8);
            if (mismatch is not null)
            {
                failure ??= $"{capture.Name}: Pixel {mismatch.Name} ({mismatch.X}, {mismatch.Y}) expected RGBA [{string.Join(", ", mismatch.Expected)}], " +
                    $"observed [{string.Join(", ", mismatch.Actual)}], error {mismatch.MaxError} > {TrianglePixels.ToleranceUnorm8}. " +
                    "Check TrianglePS fragment uniform slot 0 (Tint/Bias) and the target channel order.";
            }

            string? captureName = null;
            if (capture.Rgba is { } pixels)
            {
                captureName = $"{capture.Name}.png";
                using var output = File.Create(Path.Combine(directory, captureName));
                TrianglePixels.WritePng(output, TrianglePixels.Target, pixels);
            }
            else
            {
                failure ??= $"Empty capture. No {capture.Name} pixels were read from a completed frame fence.";
            }

            reports.Add(new(capture.Name, capture.Frame, capture.Pipeline, capture.CacheAtBoundary,
                capture.Replacement, samples, maxError, captureName));
        }

        failure ??= pumpExit == WindowExitReason.Failed ? "The triangle window or GPU session failed." : null;
        if (exercise == TriangleExercise.CloseAfterQueue &&
            (!closeQueued || pumpExit != WindowExitReason.WindowClosed || !readbackPendingAtStop))
            failure ??= "The queued-readback close check did not reach the window close path with a pending readback.";
        if (renderer.Outstanding.Length > 0)
            failure ??= "The triangle session retained owned resources.";

        TriangleReloadReport? reload = null;
        if (reloadDirectory is not null)
        {
            var before = reports[0];
            var rejected = reports[1];
            var accepted = reports[2];
            if (rejected.Replacement is not { Accepted: false, Operation: "loadTriangleShaders" } ||
                rejected.Pipeline != before.Pipeline || rejected.Replacement.Active != before.Pipeline ||
                rejected.CacheAtBoundary?.Creations != before.CacheAtBoundary?.Creations ||
                captures[0].Rgba is not { } original || captures[1].Rgba is not { } retained ||
                !original.AsSpan().SequenceEqual(retained))
                failure ??= "The rejected shader attempt did not preserve the live pipeline and original capture.";
            if (accepted.Replacement is not { Accepted: true } || accepted.Pipeline is null ||
                accepted.Pipeline == before.Pipeline || accepted.Replacement.Active != accepted.Pipeline ||
                cache?.Retirements.Any(entry => entry.Pipeline == before.Pipeline) != true ||
                acceptedShaders?.Fragment.Sha256 == shaders?.Fragment.Sha256 ||
                acceptedShaders?.Vertex.Sha256 != shaders?.Vertex.Sha256)
                failure ??= accepted.Replacement?.Error ?? "The compatible replacement did not create a new live pipeline and retire the original.";
            reload = new(cookRejection, acceptedShaders?.Key, acceptedShaders?.ManifestSha256,
                acceptedShaders?.Fragment.Sha256, [.. reports], cache?.Counts, cache?.Retirements ?? []);
        }

        var first = reports[0];
        var path = Path.Combine(directory, "summary.json");
        var report = new TriangleProbeReport(operationId, failure is null, failure, exercise, pumpExit,
            device.Target, device.Request.Driver, device.DeviceInfo?.Driver, device.DeviceInfo?.Adapter,
            device.DeviceCreated ? device.Request.DebugMode ? "enabled" : "disabled" : "unavailable",
            shaders?.Key, shaders?.ManifestSha256, shaders?.Vertex.Sha256, shaders?.Fragment.Sha256,
            device.Swapchain?.Format, renderer.PresentedSize, renderer.Presented, TrianglePixels.Target,
            GpuTrianglePipelineState.Default.ColorFormat, "BGRA", "top-left", "linear RGB, straight alpha", "linear UNORM8 RGBA",
            TrianglePixels.ToleranceUnorm8, first.Frame, Convert.ToHexStringLower(uniform),
            first.Samples, first.MaximumError, first.File, readbackPendingAtStop,
            renderer.ResourceCounts, renderer.Outstanding, path, reload);
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions(DesktopWindowHost.JsonOptions)
        {
            WriteIndented = true
        }));
        return report;
    }

    private sealed class Capture(string name)
    {
        public string Name { get; } = name;
        public nint Download { get; set; }
        public TriangleFrameId? Frame { get; set; }
        public TrianglePipelineId? Pipeline { get; set; }
        public TrianglePipelineCacheCounts? CacheAtBoundary { get; set; }
        public TriangleReplacement? Replacement { get; set; }
        public byte[]? Rgba { get; set; }
    }
}

internal readonly record struct TriangleFrameId(long FrameId, long DeviceGeneration);

internal sealed record TriangleCaptureReport(string Phase, TriangleFrameId? Frame, TrianglePipelineId? Pipeline,
    TrianglePipelineCacheCounts? CacheAtBoundary, TriangleReplacement? Replacement, TriangleSample[] Samples,
    int? MaximumError, string? File);
internal sealed record TriangleReloadReport(TriangleCookRejection? BuildRejection, string? AcceptedShaderKey,
    string? AcceptedManifestSha256, string? AcceptedFragmentSha256, TriangleCaptureReport[] Captures,
    TrianglePipelineCacheCounts? Cache, TrianglePipelineRetirement[] Retirements);

internal sealed record TriangleProbeReport(Guid OperationId, bool Passed, string? Error, TriangleExercise Exercise,
    WindowExitReason PumpExit, string Target, string RequestedDriver, string? ActualDriver, string? Adapter,
    string SdlDebugMode, string? ShaderKey, string? ManifestSha256, string? VertexSha256, string? FragmentSha256,
    string? SwapchainFormat, GpuDrawable? PresentedSize, long Presented, GpuTriangleTarget Offscreen,
    string Format, string DownloadChannelOrder, string Orientation, string Encoding, string ComparisonSpace,
    int Tolerance, TriangleFrameId? Frame, string UniformHex, TriangleSample[] Samples, int? MaximumError,
    string? Capture, bool ReadbackPendingAtStop, FrameResourceCounts[] Resources,
    FrameResourceLabel[] OutstandingOwnedResources, string SummaryPath, TriangleReloadReport? Reload)
{
    public string NativeValidation => "unavailable";
}
