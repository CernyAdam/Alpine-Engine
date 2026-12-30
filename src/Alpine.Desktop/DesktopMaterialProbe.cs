using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class DesktopMaterialProbe(IDesktopMaterialPlatform platform, string shaderDirectory,
    MaterialExercise exercise, string evidenceRoot)
{
    internal const int FrameLimit = 120;
    private static readonly MaterialView[] Views = Enum.GetValues<MaterialView>();
    private static readonly GpuTriangleTarget Target = MaterialFixture.Target;
    private readonly Stack<Action> releases = new();
    private readonly List<(MaterialTextureSlot Slot, GpuTextureData Source)> sources = [];
    private readonly List<Capture> captures = [];
    private readonly Dictionary<GpuTextureSampler, nint> samplers = [];
    private readonly Dictionary<(bool DoubleSided, bool Mirrored), nint> pipelines = [];
    private DesktopClearRenderer renderer = null!;
    private TriangleShaderSet? shaders;
    private Draw[] scene = [];
    private MaterialTextureSlot calibration = null!;
    private byte[]? calibrationPixels;
    private nint color, depth, vertices, indices;
    private bool staged, meshReady, closeQueued;
    private bool pendingAtClose;
    private int publishedAtClose;
    private int uploadBytes;
    private long? replacementRevision;
    private string? replacementRejection;

    public bool TimedOut { get; private set; }

    public void Start(string target, DesktopClearRenderer owner)
    {
        renderer = owner;
        shaders = TriangleShaderSet.LoadMaterial(shaderDirectory, target);
        try
        {
            var vertex = Own(platform.CreateTriangleShader(shaders.Vertex.Shader), FrameResourceKind.VertexShader,
                platform.ReleaseTriangleShader);
            var fragment = Own(platform.CreateTriangleShader(shaders.Fragment.Shader), FrameResourceKind.FragmentShader,
                platform.ReleaseTriangleShader);
            scene = BuildScene();
            foreach (var key in scene.Select(draw => draw.Pipeline).Distinct())
            {
                pipelines.Add(key, Own(platform.CreateMaterialPipeline(vertex, fragment, key.DoubleSided, key.Mirrored),
                    FrameResourceKind.Pipeline, platform.ReleaseTrianglePipeline));
            }
            foreach (var sampler in Enum.GetValues<GpuTextureSampler>())
                samplers.Add(sampler, Own(platform.CreateMaterialSampler(sampler), FrameResourceKind.Sampler, platform.ReleaseMaterialSampler));

            vertices = Own(platform.CreateCubeBuffer(MemoryMarshal.AsBytes(MaterialFixture.Vertices.AsSpan()).Length, index: false),
                FrameResourceKind.VertexBuffer, platform.ReleaseCubeBuffer);
            indices = Own(platform.CreateCubeBuffer(MaterialFixture.Indices.Length * sizeof(ushort), index: true),
                FrameResourceKind.IndexBuffer, platform.ReleaseCubeBuffer);
            color = Own(platform.CreateTriangleTarget(Target), FrameResourceKind.ColorTarget, platform.ReleaseTriangleTarget);
            depth = Own(platform.CreateCubeDepth(Target), FrameResourceKind.DepthTarget, platform.ReleaseTriangleTarget);
        }
        catch
        {
            Release();
            throw;
        }
    }

    public void Record(DesktopClearRenderer.FrameContext context, GpuCommands commands, TriangleFrameId frame,
        out GpuDrawable? acquired) => platform.RecordMaterial(commands, () => PrepareFrame(context, frame), out acquired);

    public void AfterSubmit()
    {
        if (exercise != MaterialExercise.CloseDuringUpload || closeQueued || !sources.Any(source => source.Slot.Pending))
            return;
        closeQueued = true;
        platform.QueueTriangleWindowClose();
    }

    public void WaitForFence(IDesktopFramePlatform frames, GpuFence fence, TimeProvider time, long started)
    {
        while (!frames.IsComplete(fence))
        {
            if (time.GetElapsedTime(started) >= TimeSpan.FromSeconds(5))
            {
                TimedOut = true;
                throw new WindowPlatformException("waitMaterialFence", "Material frame fence timed out after five seconds.");
            }
            Thread.Sleep(1);
        }
    }

    public void BeginClose()
    {
        pendingAtClose = sources.Any(source => source.Slot.Pending);
        publishedAtClose = sources.Count(source => source.Slot.ActiveRevision.HasValue);
        foreach (var (slot, _) in sources)
            slot.Close();
    }

    public void Release()
    {
        foreach (var (slot, _) in sources)
            slot.Close();
        while (releases.TryPop(out var release))
            release();
    }

    public MaterialReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
        WindowExitReason exit, string? failure, JsonSerializerOptions options)
    {
        var directory = Path.Combine(evidenceRoot, operationId.ToString("N"));
        Directory.CreateDirectory(directory);
        if (calibrationPixels is not null)
        {
            using var output = File.Create(Path.Combine(directory, "calibration-source.png"));
            TrianglePixels.WritePng(output, MaterialFixture.CalibrationTarget, calibrationPixels, srgb: true);
        }
        var results = new List<MaterialCapture>();
        foreach (var capture in captures)
        {
            if (capture.Pixels is not { } pixels)
            {
                failure ??= $"No fenced {capture.View} material readback.";
                continue;
            }

            var file = $"{capture.View.ToString().ToLowerInvariant()}.png";
            using (var output = File.Create(Path.Combine(directory, file)))
                TrianglePixels.WritePng(output, Target, pixels, srgb: true);
            var samples = MaterialEvidence.Compare(capture.View, pixels, exercise == MaterialExercise.WrongGamma);
            if (samples.Any(sample => sample.MaxError > sample.Tolerance))
                failure ??= $"The {capture.View} material capture failed a swatch check.";
            results.Add(new(capture.View, capture.Frame, file, samples));
        }

        if (exercise == MaterialExercise.CloseDuringUpload)
        {
            if (exit != WindowExitReason.WindowClosed || !closeQueued || !pendingAtClose || publishedAtClose != 0 ||
                captures.Count != 0 || sources.Any(source => source.Slot.Pending || source.Slot.ActiveRevision.HasValue))
                failure ??= "Close did not discard a queued, unpublished texture upload.";
        }
        else if (exit != WindowExitReason.FrameLimitReached || results.Count != Views.Length ||
            replacementRejection is null || publishedAtClose != sources.Count)
        {
            failure ??= "Missing fixed-view material captures or failed replacement evidence.";
        }

        if (owner.Outstanding.Length > 0)
            failure ??= "The material session retained owned resources.";

        var report = new MaterialReport(operationId, failure is null, failure, exercise, device.Target, device.DeviceInfo,
            device.Swapchain, device.Request.DebugMode, "unavailable", shaders?.Key, shaders?.ManifestSha256, Target,
            "B8G8R8A8Unorm", "D32Float", shaders is null ? 0 : 1, pipelines.Count, owner.Presented, scene.Length,
            uploadBytes, publishedAtClose, pendingAtClose, replacementRevision, replacementRejection,
            sources.Select(source => source.Slot.Name).ToArray(), owner.ResourceCounts, owner.Outstanding, results.ToArray());
        File.WriteAllText(Path.Combine(directory, "summary.json"), JsonSerializer.Serialize(report, options));
        return report;
    }

    private GpuMaterialFrame PrepareFrame(DesktopClearRenderer.FrameContext context, TriangleFrameId frame)
    {
        var vertexData = MemoryMarshal.AsBytes(MaterialFixture.Vertices.AsSpan());
        var indexData = MemoryMarshal.AsBytes(MaterialFixture.Indices.AsSpan());
        nint meshUpload = 0, download = 0;
        GpuMaterialTextureUpload[] uploads = [];
        GpuMaterialDraw[] draws = [];
        var view = MaterialView.SunRight;
        if (!staged)
        {
            var bytes = new byte[vertexData.Length + indexData.Length];
            vertexData.CopyTo(bytes);
            indexData.CopyTo(bytes.AsSpan(vertexData.Length));
            var buffer = platform.CreateMaterialUpload(bytes);
            context.TrackTransient(() => platform.ReleaseTriangleDownload(buffer), FrameResourceKind.UploadBuffer);
            context.TrackCompletion(completed => meshReady = completed);
            meshUpload = buffer;
            uploads = sources.Select(source => source.Slot.Stage(context, source.Source)).ToArray();
            uploadBytes = uploads.Sum(upload => upload.Data.ByteCount);
            staged = true;
        }
        else if (meshReady && sources.All(source => source.Slot.ActiveRevision.HasValue))
        {
            if (replacementRevision is null)
                ExerciseRejectedReplacement(context);

            if (captures.Count < Views.Length)
            {
                view = Views[captures.Count];
                var capture = new Capture(view, frame);
                captures.Add(capture);
                var readback = platform.CreateTriangleDownload(Target.DownloadBytes);
                context.TrackTransient(() => platform.ReleaseTriangleDownload(readback), FrameResourceKind.DownloadBuffer);
                context.TrackReadback(valid =>
                {
                    if (valid)
                        capture.Pixels = TrianglePixels.Normalize(Target, platform.ReadTriangleDownload(readback, Target.DownloadBytes));
                });
                download = readback;
            }
            draws = scene.Select(draw => new GpuMaterialDraw(pipelines[draw.Pipeline], draw.Transform, draw.Constants,
                draw.Textures.Bind(context, samplers), draw.First, draw.Count)).ToArray();
        }

        return new(vertices, indices, meshUpload, (uint)vertexData.Length, (uint)indexData.Length, uploads,
            color, depth, Target, download, MaterialFixture.Light(view), draws);
    }

    private void ExerciseRejectedReplacement(DesktopClearRenderer.FrameContext context)
    {
        var revision = calibration.ActiveRevision;
        try
        {
            // A well-formed linear texture cannot replace the sRGB base-color revision.
            calibration.Stage(context, Pixel(GpuTextureEncoding.Linear, 1, 2, 3));
        }
        catch (ArgumentException error) when (error.ParamName == "data")
        {
            replacementRejection = error.Message;
        }
        if (replacementRejection is null || calibration.ActiveRevision != revision || calibration.Pending)
            throw new InvalidOperationException("The rejected texture replacement changed the active revision.");
        replacementRevision = revision;
    }

    private Draw[] BuildScene()
    {
        var neutrals = new[]
        {
            Texture("NeutralBaseWhiteSrgb", Pixel(GpuTextureEncoding.Srgb, 255, 255, 255)),
            Texture("NeutralNormalPositiveZ", Pixel(GpuTextureEncoding.Linear, 128, 128, 255)),
            Texture("NeutralMetalRoughWhite", Pixel(GpuTextureEncoding.Linear, 255, 255, 255)),
            Texture("NeutralOcclusionWhite", Pixel(GpuTextureEncoding.Linear, 255, 255, 255)),
            Texture("NeutralEmissionWhiteSrgb", Pixel(GpuTextureEncoding.Srgb, 255, 255, 255))
        };
        calibrationPixels = MaterialFixture.Calibration(exercise == MaterialExercise.FlippedTexture);
        calibration = Texture("AsymmetricCalibration", MaterialFixture.CalibrationTexture(calibrationPixels));
        var none = new MaterialTextures(neutrals, new Dictionary<MaterialMapKind, MaterialMap>());
        var chart = new MaterialTextures(neutrals, new Dictionary<MaterialMapKind, MaterialMap>
        {
            [MaterialMapKind.Base] = new(calibration, GpuTextureSampler.NearestClamp)
        });
        var sphere = new MaterialTextures(neutrals, new Dictionary<MaterialMapKind, MaterialMap>
        {
            [MaterialMapKind.Base] = new(calibration, GpuTextureSampler.LinearRepeat)
        });
        var packed = new MaterialTextures(neutrals, new Dictionary<MaterialMapKind, MaterialMap>
        {
            [MaterialMapKind.Normal] = new(Texture("TiltNormal", Pixel(GpuTextureEncoding.Linear, 200, 80, 235)), GpuTextureSampler.NearestClamp),
            [MaterialMapKind.Surface] = new(Texture("MetalRoughChannels", Pixel(GpuTextureEncoding.Linear, 19, 92, 177)), GpuTextureSampler.NearestClamp),
            [MaterialMapKind.Occlusion] = new(Texture("OcclusionR", Pixel(GpuTextureEncoding.Linear, 109, 12, 215)), GpuTextureSampler.NearestClamp),
            [MaterialMapKind.Emission] = new(Texture("EmissionSrgb", Pixel(GpuTextureEncoding.Srgb, 120, 56, 146)), GpuTextureSampler.NearestClamp)
        });

        var opaque = MaterialValues.Default;
        var mask = opaque with { Alpha = MaterialAlpha.Mask };
        var translucentFactor = mask with { BaseFactor = new(1, 1, 1, 0.4f) };
        return
        [
            Quad(24, 24, 192, 192, chart, mask),
            MakeDraw(MaterialFixture.SphereWorld, sphere, opaque, MaterialFixture.SphereFirst,
                (uint)MaterialFixture.Indices.Length - MaterialFixture.SphereFirst),
            Quad(20, 250, 64, 64, chart, opaque),
            Quad(96, 250, 64, 64, chart, translucentFactor),
            Quad(172, 250, 48, 64, none, MaterialFixture.Tinted, MaterialFixture.QuadBack),
            Quad(232, 250, 48, 64, none, MaterialFixture.Tinted with { DoubleSided = true }, MaterialFixture.QuadBack),
            Quad(292, 250, 48, 64, none, MaterialFixture.Tinted),
            Quad(352, 250, 48, 64, packed, MaterialFixture.Packed),
            Quad(424, 266, 16, 16, chart, opaque)
        ];

        MaterialTextureSlot Texture(string name, GpuTextureData source)
        {
            var slot = new MaterialTextureSlot(platform, renderer.Ledger, name, source.Encoding);
            sources.Add((slot, source));
            return slot;
        }

        static Draw Quad(int x, int y, int w, int h, MaterialTextures textures, MaterialValues values,
            uint indices = MaterialFixture.QuadFront) =>
            MakeDraw(MaterialFixture.Quad(x, y, w, h), textures, values, indices, MaterialFixture.QuadIndices);

        static Draw MakeDraw(Matrix4x4 world, MaterialTextures textures, MaterialValues values, uint first, uint count) =>
            new((values.DoubleSided, world.GetDeterminant() < 0), MaterialFixture.Transform(world), values.ToGpu(), textures, first, count);
    }

    private static GpuTextureData Pixel(GpuTextureEncoding encoding, byte red, byte green, byte blue) =>
        new(1, 1, encoding, new GpuTextureMip(0, 1, 1, 4, new byte[] { red, green, blue, 255 }));

    private nint Own(nint handle, FrameResourceKind kind, Action<nint> release)
    {
        var label = renderer.Ledger.Create(kind, renderer.DeviceGeneration, "material");
        releases.Push(() =>
        {
            release(handle);
            renderer.Ledger.Retire(label);
        });
        return handle;
    }

    private sealed record Draw((bool DoubleSided, bool Mirrored) Pipeline, GpuMaterialTransform Transform,
        GpuMaterialConstants Constants, MaterialTextures Textures, uint First, uint Count);
    private sealed record Capture(MaterialView View, TriangleFrameId Frame)
    {
        public byte[]? Pixels { get; set; }
    }
}

internal sealed record MaterialCapture(MaterialView View, TriangleFrameId Frame, string Image, MaterialSample[] Samples);
internal sealed record MaterialReport(Guid OperationId, bool Passed, string? Failure, MaterialExercise Exercise,
    string Target, GpuDeviceInfo? Device, GpuSwapchainInfo? Swapchain, bool DebugMode, string NativeValidation, string? ShaderKey,
    string? ManifestSha256, GpuTriangleTarget CaptureTarget, string ColorFormat, string DepthFormat, int ShaderVariants,
    int Pipelines, long Presented, int DrawsPerMaterialFrame, int TextureUploadBytes, int PublishedAtClose, bool PendingAtClose,
    long? ReplacementRevision, string? ReplacementRejection, string[] TextureNames, FrameResourceCounts[] Resources,
    FrameResourceLabel[] OutstandingOwnedResources, MaterialCapture[] Captures);
