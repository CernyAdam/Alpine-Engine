using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class DesktopCubeProbe(IDesktopCubePlatform platform, string shaderDirectory, bool fixedPose, string evidenceRoot)
{
    internal const int FrameLimit = 120;
    private static readonly int CaptureCount = Enum.GetValues<CubeCase>().Length;
    private static readonly GpuTriangleTarget InsetTarget = CubeFixture.Target(320, 240);
    private static readonly int VertexBytes = Unsafe.SizeOf<GpuCubeVertex>() * CubeFixture.Vertices.Length;
    private static readonly int IndexBytes = sizeof(ushort) * CubeFixture.Indices.Length;
    private readonly OrbitCamera camera = new(fixedPose);
    private readonly Stack<Action> releases = new();
    private readonly List<CubeCapture> captures = [];
    private readonly nint[] pipelines = new nint[Enum.GetValues<GpuCubeRaster>().Length];
    private DesktopClearRenderer renderer = null!;
    private TriangleShaderSet? shaders;
    private Attachments? main;
    private Attachments? inset;
    private nint vertices;
    private nint indices;
    private bool uploaded;
    private long revision;
    private long attachmentGeneration;
    private WindowState? lastWindow;
    private CubeViewport? presentedMain;
    private CubeViewport? presentedInset;

    public bool TimedOut { get; private set; }

    public void Start(string target, DesktopClearRenderer owner)
    {
        renderer = owner;
        shaders = TriangleShaderSet.LoadCube(shaderDirectory, target);
        try
        {
            var vertex = OwnSession(platform.CreateTriangleShader(shaders.Vertex.Shader),
                FrameResourceKind.VertexShader, platform.ReleaseTriangleShader);
            var fragment = OwnSession(platform.CreateTriangleShader(shaders.Fragment.Shader),
                FrameResourceKind.FragmentShader, platform.ReleaseTriangleShader);
            foreach (var raster in Enum.GetValues<GpuCubeRaster>())
                pipelines[(int)raster] = OwnSession(platform.CreateCubePipeline(vertex, fragment, raster),
                    FrameResourceKind.Pipeline, platform.ReleaseTrianglePipeline);
            vertices = OwnSession(platform.CreateCubeBuffer(VertexBytes, index: false),
                FrameResourceKind.VertexBuffer, platform.ReleaseCubeBuffer);
            indices = OwnSession(platform.CreateCubeBuffer(IndexBytes, index: true),
                FrameResourceKind.IndexBuffer, platform.ReleaseCubeBuffer);
        }
        catch
        {
            Release();
            throw;
        }
    }

    public void InvalidateViewport()
    {
        revision++;
        presentedMain = presentedInset = null;
    }

    public void CancelInput() => camera.Cancel();

    public CubePick? HandleInput(DesktopInput input, bool captured, DesktopAction? action)
    {
        camera.Handle(input, captured, action);
        if (action is not { Kind: DesktopActionKind.Click, Input: PointerButton button })
            return null;
        return Pick(presentedInset, "inset") ?? Pick(presentedMain, "main");

        CubePick? Pick(CubeViewport? viewport, string name) =>
            viewport?.Pick(button.Position, revision) is { } ray
                ? new(name, revision, button.Position, new(ray.Origin.X, ray.Origin.Y, ray.Origin.Z),
                    new(ray.Direction.X, ray.Direction.Y, ray.Direction.Z))
                : null;
    }

    public void Record(DesktopClearRenderer.FrameContext context, GpuCommands commands, WindowState state,
        TriangleFrameId frame, out GpuDrawable? acquired) =>
        platform.RecordCube(commands, drawable => PrepareFrame(context, drawable, state, frame), out acquired);

    public void WaitForFence(IDesktopFramePlatform frames, GpuFence fence, TimeProvider time, long started)
    {
        while (!frames.IsComplete(fence))
        {
            if (time.GetElapsedTime(started) >= TimeSpan.FromSeconds(5))
            {
                TimedOut = true;
                throw new WindowPlatformException("waitCubeFence", "Cube frame fence timed out after five seconds.");
            }
            Thread.Sleep(1);
        }
    }

    public void Release()
    {
        main?.Release();
        inset?.Release();
        main = inset = null;
        while (releases.TryPop(out var release))
            release();
    }

    public CubeReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
        WindowExitReason exit, string? failure, JsonSerializerOptions options)
    {
        var reports = new List<CubeCaptureEvidence>();
        if (fixedPose)
        {
            var directory = Path.Combine(evidenceRoot, operationId.ToString("N"));
            Directory.CreateDirectory(directory);
            foreach (var capture in captures)
            {
                var passes = new List<CubeCapturedPass>();
                foreach (var (name, pixels) in capture.Passes)
                {
                    if (pixels.Rgba is not { } rgba)
                    {
                        failure ??= $"No fenced {capture.Phase} {name} readback.";
                        continue;
                    }
                    var filename = $"{capture.Phase.ToString().ToLowerInvariant()}-{name}.png";
                    using var output = File.Create(Path.Combine(directory, filename));
                    TrianglePixels.WritePng(output, pixels.Viewport.Target, rgba);
                    var evidence = CubeEvidence.Compare(capture.Phase, pixels.Viewport, rgba);
                    if (!evidence.Passed)
                        failure ??= $"The {capture.Phase} {name} capture failed its swatch or projection checks.";
                    passes.Add(new(name, filename, evidence));
                }
                reports.Add(new(capture.Phase, capture.Frame, passes.ToArray()));
            }
            if (reports.Count != CaptureCount || reports.Any(report => report.Passes.Length != 2))
                failure ??= "Missing fixed-pose captures.";
        }
        if (exit == WindowExitReason.Failed)
            failure ??= "The cube window or GPU session failed.";
        if (owner.Outstanding.Length > 0)
            failure ??= "The cube session retained owned resources.";

        var report = new CubeReport(operationId, failure is null, failure, device.Target, device.DeviceInfo,
            device.Swapchain, device.Request.DebugMode, "unavailable", shaders?.Key, shaders?.ManifestSha256, "B8G8R8A8Unorm",
            "D32Float", owner.Presented, owner.RestoredPresentations, attachmentGeneration,
            owner.ResourceCounts, owner.Outstanding, reports.ToArray());
        if (fixedPose)
            File.WriteAllText(Path.Combine(evidenceRoot, operationId.ToString("N"), "summary.json"),
                JsonSerializer.Serialize(report, options));
        return report;
    }

    private GpuCubeFrame PrepareFrame(DesktopClearRenderer.FrameContext context, GpuDrawable drawable, WindowState state,
        TriangleFrameId frame)
    {
        var width = checked((int)drawable.Width);
        var height = checked((int)drawable.Height);
        var window = state with { DrawableWidth = width, DrawableHeight = height };
        if (lastWindow != window)
        {
            InvalidateViewport();
            lastWindow = window;
        }
        var target = CubeFixture.Target(width, height);
        if (main?.Target != target)
        {
            var replacement = CreateAttachments(target, "main");
            main?.Release();
            main = replacement;
        }
        inset ??= CreateAttachments(InsetTarget, "inset");

        nint upload = 0;
        if (!uploaded)
        {
            var staging = platform.CreateCubeUpload(CubeFixture.Vertices, CubeFixture.Indices);
            context.TrackTransient(() => platform.ReleaseCubeUpload(staging), FrameResourceKind.UploadBuffer);
            upload = staging;
            uploaded = true;
        }

        var pose = camera.Pose;
        var rectangle = CubeFixture.Inset(width, height);
        var mainView = new CubeViewport(revision, window, new(0, 0, width, height), target, pose.ViewProjection(target));
        var insetView = new CubeViewport(revision, window, rectangle, InsetTarget, pose.ViewProjection(InsetTarget));
        presentedMain = mainView;
        presentedInset = insetView;
        var capture = fixedPose && captures.Count < CaptureCount
            ? new CubeCapture((CubeCase)captures.Count, frame) : null;
        if (capture is not null)
            captures.Add(capture);

        return new(vertices, indices, upload, (uint)VertexBytes, (uint)IndexBytes,
            MakePass("main", main!, mainView), MakePass("inset", inset, insetView),
            new((uint)rectangle.X, (uint)rectangle.Y, (uint)rectangle.Width, (uint)rectangle.Height));

        GpuCubePass MakePass(string name, Attachments attachments, CubeViewport view)
        {
            attachments.Reference(context);
            nint download = 0;
            if (capture is not null)
            {
                var readback = platform.CreateTriangleDownload(view.Target.DownloadBytes);
                context.TrackTransient(() => platform.ReleaseTriangleDownload(readback), FrameResourceKind.DownloadBuffer);
                var pixels = new CubeCapturePixels(view);
                capture.Passes.Add(name, pixels);
                context.TrackReadback(valid =>
                {
                    if (valid)
                        pixels.Rgba = TrianglePixels.Normalize(view.Target,
                            platform.ReadTriangleDownload(readback, view.Target.DownloadBytes));
                });
                download = readback;
            }
            var draws = CubeFixture.Draws(pose, view.Target, capture?.Phase ?? CubeCase.NearFirst,
                pipelines[(int)GpuCubeRaster.Normal], pipelines[(int)GpuCubeRaster.Mirrored],
                pipelines[(int)GpuCubeRaster.Control], fixedPose);
            return new(attachments.Color, attachments.Depth, view.Target, download, draws);
        }
    }

    private Attachments CreateAttachments(GpuTriangleTarget target, string owner)
    {
        var generation = ++attachmentGeneration;
        var color = platform.CreateTriangleTarget(target);
        var colorLabel = renderer.Ledger.Create(FrameResourceKind.ColorTarget, generation, owner);
        try
        {
            var depth = platform.CreateCubeDepth(target);
            var depthLabel = renderer.Ledger.Create(FrameResourceKind.DepthTarget, generation, owner);
            return new(target, color, depth, () =>
            {
                Retire(depth, depthLabel, platform.ReleaseTriangleTarget);
                Retire(color, colorLabel, platform.ReleaseTriangleTarget);
            });
        }
        catch
        {
            Retire(color, colorLabel, platform.ReleaseTriangleTarget);
            throw;
        }
    }

    private nint OwnSession(nint handle, FrameResourceKind kind, Action<nint> release)
    {
        var label = renderer.Ledger.Create(kind, renderer.DeviceGeneration, "cube");
        releases.Push(() => Retire(handle, label, release));
        return handle;
    }

    private void Retire(nint handle, FrameResourceLabel label, Action<nint> release)
    {
        release(handle);
        renderer.Ledger.Retire(label);
    }

    // The active generation owns one reference. Every recorded frame owns another until its fence retires.
    private sealed class Attachments(GpuTriangleTarget target, nint color, nint depth, Action release)
    {
        private int references = 1;
        public GpuTriangleTarget Target { get; } = target;
        public nint Color { get; } = color;
        public nint Depth { get; } = depth;

        public void Reference(DesktopClearRenderer.FrameContext frame)
        {
            references++;
            frame.TrackTransient(Release, FrameResourceKind.AttachmentReference);
        }

        public void Release()
        {
            if (--references == 0)
                release();
        }
    }

    private sealed record CubeCapture(CubeCase Phase, TriangleFrameId Frame)
    {
        public Dictionary<string, CubeCapturePixels> Passes { get; } = [];
    }

    private sealed record CubeCapturePixels(CubeViewport Viewport)
    {
        public byte[]? Rgba { get; set; }
    }
}

internal sealed record CubeCapturedPass(string Name, string Image, CubePassEvidence Evidence);
internal sealed record CubeCaptureEvidence(CubeCase Phase, TriangleFrameId Frame, CubeCapturedPass[] Passes);
internal sealed record CubeReport(Guid OperationId, bool Passed, string? Failure, string Target, GpuDeviceInfo? Device,
    GpuSwapchainInfo? Swapchain, bool DebugMode, string NativeValidation, string? ShaderKey, string? ManifestSha256, string ColorFormat,
    string DepthFormat, long Presented, long RestoredPresentations, long AttachmentGenerations,
    FrameResourceCounts[] Resources, FrameResourceLabel[] OutstandingOwnedResources, CubeCaptureEvidence[] Captures)
{
    public string VertexSha256 => Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(CubeFixture.Vertices.AsSpan())));
    public string IndexSha256 => Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(CubeFixture.Indices.AsSpan())));
}
internal readonly record struct CubeVector(float X, float Y, float Z);
internal sealed record CubePick(string Viewport, long Revision, InputPoint Logical, CubeVector Origin, CubeVector Direction);
