using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal enum TriangleExercise { None, WrongUniform, WrongExpectation, CloseAfterQueue }

internal sealed class DesktopTriangleProbe(IDesktopTrianglePlatform platform, string shaderDirectory,
    TriangleExercise exercise, string evidenceRoot)
{
    internal const int FrameLimit = 120;
    private static readonly TimeSpan FenceTimeout = TimeSpan.FromSeconds(5);
    private readonly Stack<Action> releases = new();
    private readonly byte[] uniform = TrianglePixels.UniformBytes(exercise == TriangleExercise.WrongUniform);
    private TriangleShaderSet? shaders;
    private nint pipeline;
    private nint texture;
    private nint download;
    private TriangleFrameId? queued;
    private byte[]? rgba;
    private bool closeQueued;
    public bool TimedOut { get; private set; }
    public bool ReadbackPending { get; private set; }

    public void Start(string target, DesktopClearRenderer renderer)
    {
        shaders = TriangleShaderSet.Load(shaderDirectory, target);
        try
        {
            var vertex = Own(platform.CreateTriangleShader(shaders.Vertex.Shader),
                FrameResourceKind.VertexShader, platform.ReleaseTriangleShader);
            var fragment = Own(platform.CreateTriangleShader(shaders.Fragment.Shader),
                FrameResourceKind.FragmentShader, platform.ReleaseTriangleShader);
            texture = Own(platform.CreateTriangleTarget(TrianglePixels.Target),
                FrameResourceKind.ColorTarget, platform.ReleaseTriangleTarget);
            pipeline = Own(platform.CreateTrianglePipeline(vertex, fragment),
                FrameResourceKind.Pipeline, platform.ReleaseTrianglePipeline);
            download = Own(platform.CreateTriangleDownload(TrianglePixels.Target.DownloadBytes),
                FrameResourceKind.DownloadBuffer, platform.ReleaseTriangleDownload);
        }
        catch
        {
            Release();
            throw;
        }

        nint Own(nint handle, FrameResourceKind kind, Action<nint> release)
        {
            renderer.Register(kind);
            releases.Push(() =>
            {
                release(handle);
                renderer.Retire(kind);
            });
            return handle;
        }
    }

    public void Record(DesktopClearRenderer.FrameContext context, GpuCommands commands, TriangleFrameId id,
        out GpuDrawable? acquired)
    {
        var requestDownload = queued is null;
        platform.RecordTriangle(commands, pipeline, texture, TrianglePixels.Target, TrianglePixels.Background,
            uniform, requestDownload ? download : 0, out acquired);
        if (!requestDownload || acquired is not { HasArea: true })
            return;

        queued = id;
        ReadbackPending = true;
        context.TrackReadback(valid =>
        {
            ReadbackPending = false;
            if (!valid)
                return;
            CheckReadbackIdentity(queued, id);
            rgba = TrianglePixels.Normalize(TrianglePixels.Target,
                platform.ReadTriangleDownload(download, TrianglePixels.Target.DownloadBytes));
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
        if (exercise != TriangleExercise.CloseAfterQueue || closeQueued || queued is null)
            return;
        platform.QueueTriangleWindowClose();
        closeQueued = true;
    }

    public void WaitForFence(IDesktopFramePlatform frames, GpuFence fence, TimeProvider time, long started)
    {
        while (!frames.IsComplete(fence))
        {
            if (time.GetElapsedTime(started) >= FenceTimeout)
            {
                TimedOut = true;
                throw new WindowPlatformException("waitTriangleFence",
                    $"GPU fence timed out after {FenceTimeout.TotalSeconds} seconds. Queued triangle frame/device {queued}.");
            }

            Thread.Sleep(1);
        }
    }

    public void Release()
    {
        while (releases.TryPop(out var release))
            release();
    }

    public TriangleProbeReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer renderer,
        WindowExitReason pumpExit, bool readbackPendingAtStop, string? failure)
    {
        var samples = rgba is null ? [] : TrianglePixels.Compare(rgba, exercise == TriangleExercise.WrongExpectation);
        var maxError = samples.Length == 0 ? (int?)null : samples.Max(sample => sample.MaxError);
        var mismatch = samples.FirstOrDefault(sample => sample.MaxError > TrianglePixels.ToleranceUnorm8);
        if (mismatch is not null)
        {
            failure ??= $"Pixel {mismatch.Name} ({mismatch.X}, {mismatch.Y}) expected RGBA [{string.Join(", ", mismatch.Expected)}], " +
                $"observed [{string.Join(", ", mismatch.Actual)}], error {mismatch.MaxError} > {TrianglePixels.ToleranceUnorm8}. " +
                "Check TrianglePS fragment uniform slot 0 (Tint/Bias) and the target channel order.";
        }

        failure ??= pumpExit == WindowExitReason.Failed ? "The triangle window or GPU session failed." : null;
        if (rgba is null)
            failure ??= "Empty capture. No triangle pixels were read from a completed frame fence.";
        if (exercise == TriangleExercise.CloseAfterQueue &&
            (!closeQueued || pumpExit != WindowExitReason.WindowClosed || !readbackPendingAtStop))
            failure ??= "The queued-readback close check did not reach the window close path with a pending readback.";
        if (renderer.Outstanding.Length > 0)
            failure ??= "The triangle session retained owned resources.";

        var directory = Path.Combine(evidenceRoot, operationId.ToString("N"));
        Directory.CreateDirectory(directory);
        const string captureName = "triangle.png";
        if (rgba is not null)
        {
            using var capture = File.Create(Path.Combine(directory, captureName));
            TrianglePixels.WritePng(capture, TrianglePixels.Target, rgba);
        }

        var path = Path.Combine(directory, "summary.json");
        var report = new TriangleProbeReport(operationId, failure is null, failure, exercise, pumpExit,
            device.Target, device.Request.Driver, device.DeviceInfo?.Driver, device.DeviceInfo?.Adapter,
            device.DeviceCreated ? device.Request.DebugMode ? "enabled" : "disabled" : "unavailable",
            shaders?.Key, shaders?.ManifestSha256, shaders?.Vertex.Sha256, shaders?.Fragment.Sha256,
            device.Swapchain?.Format, renderer.PresentedSize, renderer.Presented, TrianglePixels.Target,
            "B8G8R8A8Unorm", "BGRA", "top-left", "linear RGB, straight alpha", "linear UNORM8 RGBA",
            TrianglePixels.ToleranceUnorm8, queued, Convert.ToHexStringLower(uniform),
            samples, maxError, rgba is null ? null : captureName, readbackPendingAtStop,
            renderer.ResourceCounts, renderer.Outstanding, path);
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions(DesktopWindowHost.JsonOptions)
        {
            WriteIndented = true
        }));
        return report;
    }
}

internal readonly record struct TriangleFrameId(long FrameId, long DeviceGeneration);

internal sealed record TriangleProbeReport(Guid OperationId, bool Passed, string? Error, TriangleExercise Exercise,
    WindowExitReason PumpExit, string Target, string RequestedDriver, string? ActualDriver, string? Adapter,
    string SdlDebugMode, string? ShaderKey, string? ManifestSha256, string? VertexSha256, string? FragmentSha256,
    string? SwapchainFormat, GpuDrawable? PresentedSize, long Presented, GpuTriangleTarget Offscreen,
    string Format, string DownloadChannelOrder, string Orientation, string Encoding, string ComparisonSpace,
    int Tolerance, TriangleFrameId? Frame, string UniformHex, TriangleSample[] Samples, int? MaximumError,
    string? Capture, bool ReadbackPendingAtStop, FrameResourceCounts[] Resources,
    FrameResourceLabel[] OutstandingOwnedResources, string SummaryPath)
{
    public string NativeValidation => "unavailable";
}
