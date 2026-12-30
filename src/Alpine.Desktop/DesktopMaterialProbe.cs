using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Numerics;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class DesktopMaterialProbe(IDesktopMaterialPlatform platform, string shaderDirectory,
    MaterialExercise exercise, string evidenceRoot) : MaterialSession(platform, shaderDirectory)
{
    private static readonly MaterialView[] Views = Enum.GetValues<MaterialView>();
    private static readonly GpuTriangleTarget Target = MaterialFixture.Target;
    private readonly List<Capture> captures = [];
    private Draw[] scene = [];
    private MaterialTextureSlot calibration = null!;
    private byte[]? calibrationPixels;
    private bool closeQueued;
    private long? replacementRevision;
    private string? replacementRejection;

    protected override GpuTriangleTarget NextTarget => Target;

    protected override void InitializeScene()
    {
        VertexData = MaterialFixture.Vertices;
        IndexData = MaterialFixture.Indices;
        scene = BuildScene();
        foreach (var key in scene.Select(draw => draw.Pipeline).Distinct())
            Prewarm(key.DoubleSided, key.Mirrored);
        AddTarget(Target);
    }

    public override void AfterSubmit()
    {
        if (exercise != MaterialExercise.CloseDuringUpload || closeQueued || !UploadPending)
            return;
        closeQueued = true;
        QueueClose();
    }

    public override MaterialReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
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
            if (exit != WindowExitReason.WindowClosed || !closeQueued || !PendingAtClose || PublishedAtClose != 0 ||
                captures.Count != 0 || UploadPending)
                failure ??= "Close did not discard a queued, unpublished texture upload.";
        }
        else if (exit != WindowExitReason.FrameLimitReached || results.Count != Views.Length ||
            replacementRejection is null || PublishedAtClose != TextureNames.Length)
        {
            failure ??= "Missing fixed-view material captures or failed replacement evidence.";
        }

        if (owner.Outstanding.Length > 0)
            failure ??= "The material session retained owned resources.";

        var report = new MaterialReport(operationId, failure is null, failure, exercise, device.Target, device.DeviceInfo,
            device.Swapchain, device.Request.DebugMode, "unavailable", Shaders?.Key, Shaders?.ManifestSha256, Target,
            "B8G8R8A8Unorm", "D32Float", Shaders is null ? 0 : 1, PipelineCount, owner.Presented, scene.Length,
            UploadBytes, PublishedAtClose, PendingAtClose, replacementRevision, replacementRejection,
            TextureNames, owner.ResourceCounts, owner.Outstanding, results.ToArray());
        File.WriteAllText(Path.Combine(directory, "summary.json"), JsonSerializer.Serialize(report, options));
        return report;
    }

    protected override (GpuMaterialLight, Draw[], Action<byte[]>?) Prepare(
        DesktopClearRenderer.FrameContext context, TriangleFrameId frame, GpuTriangleTarget target)
    {
        if (replacementRevision is null)
            ExerciseRejectedReplacement(context);
        if (captures.Count == Views.Length)
            return (MaterialFixture.Light(MaterialView.SunRight), scene, null);
        var view = Views[captures.Count];
        var capture = new Capture(view, frame);
        captures.Add(capture);
        return (MaterialFixture.Light(view), scene, pixels => capture.Pixels = pixels);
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
        calibrationPixels = MaterialFixture.Calibration(exercise == MaterialExercise.FlippedTexture);
        calibration = Texture("AsymmetricCalibration", MaterialFixture.CalibrationTexture(calibrationPixels));
        var none = new MaterialTextures(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>());
        var chart = new MaterialTextures(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>
        {
            [MaterialMapKind.Base] = new(calibration, GpuTextureSampler.NearestClamp)
        });
        var sphere = new MaterialTextures(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>
        {
            [MaterialMapKind.Base] = new(calibration, GpuTextureSampler.LinearRepeat)
        });
        var packed = new MaterialTextures(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>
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

        static Draw Quad(int x, int y, int w, int h, MaterialTextures textures, MaterialValues values,
            uint indices = MaterialFixture.QuadFront) =>
            MakeDraw(MaterialFixture.Quad(x, y, w, h), textures, values, indices, MaterialFixture.QuadIndices);

        static Draw MakeDraw(Matrix4x4 world, MaterialTextures textures, MaterialValues values, uint first, uint count) =>
            new((values.DoubleSided, world.GetDeterminant() < 0), MaterialFixture.Transform(world), values.ToGpu(), textures, first, count);
    }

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
    FrameResourceLabel[] OutstandingOwnedResources, MaterialCapture[] Captures) : IMaterialReport
{
    public string VertexSha256 => Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(MaterialFixture.Vertices.AsSpan())));
    public string IndexSha256 => Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(MaterialFixture.Indices.AsSpan())));
}
