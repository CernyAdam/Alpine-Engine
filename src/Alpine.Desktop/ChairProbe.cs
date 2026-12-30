using System.Numerics;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class ChairProbe(IDesktopMaterialPlatform platform, string shaderDirectory, string bundle,
    bool fixedPoses, bool wrongAnchor, string evidenceRoot) : MaterialSession(platform, shaderDirectory)
{
    private ChairAsset? asset;
    private readonly Dictionary<string, MaterialTextures> bindings = [];
    private readonly List<Capture> captures = [];
    private MaterialTextures marker = null!;
    private uint markerIndex;
    private int PoseCount => ChairPose.Ticks.Length * ChairPose.Targets.Length;
    private int Case => fixedPoses && captures.Count < PoseCount ? captures.Count : 0;
    protected override GpuTriangleTarget NextTarget => ChairPose.Targets[Case % ChairPose.Targets.Length];
    public override string SummaryEvent => "chairSummary";

    protected override void InitializeScene()
    {
        try
        {
            asset = ChairAsset.Load(bundle);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Diagnostics may be shared. Keep machine-specific filesystem paths out of reports.
            var detail = error is InvalidDataException ? error.Message : error.GetType().Name;
            throw new WindowPlatformException("loadChairBundle", $"Could not load the E2-08 chair bundle ({detail}).");
        }
        // Append one camera-facing diagnostic quad; both chairs use only the original cooked ranges.
        VertexData = [.. asset.Vertices, .. MaterialFixture.Vertices.AsSpan(0, 4)];
        markerIndex = (uint)asset.Indices.Length;
        var offset = asset.Vertices.Length;
        IndexData = [.. asset.Indices, .. MaterialFixture.Indices.Take(6).Select(i => checked((ushort)(i + offset)))];
        var images = new Dictionary<(string, GpuTextureEncoding), MaterialTextureSlot>();
        foreach (var (slotId, material) in asset.Materials)
        {
            var maps = new Dictionary<MaterialMapKind, MaterialMap>();
            foreach (var (kind, map) in material.Maps)
            {
                var key = (map.Payload, map.Data.Encoding);
                if (!images.TryGetValue(key, out var texture))
                    images.Add(key, texture = Texture(map.Payload, map.Data));
                maps.Add(kind, new(texture, map.Sampler));
            }
            bindings.Add(slotId, new(Neutrals, maps));
        }
        marker = new(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>());
        Prewarm(false, false);
        Prewarm(false, true);
        AddTarget(ChairPose.Targets[0]);
        if (fixedPoses)
            AddTarget(ChairPose.Targets[1]);
    }

    protected override (GpuMaterialLight, Draw[], Action<byte[]>?) Prepare(
        DesktopClearRenderer.FrameContext context, TriangleFrameId frame, GpuTriangleTarget target)
    {
        var chair = asset!;
        var tick = fixedPoses ? ChairPose.Ticks[Case / ChairPose.Targets.Length] : SimulationTick;
        var camera = ChairPose.Camera(target);
        var draws = new List<Draw>();
        foreach (var mirror in new[] { false, true })
        {
            var pose = ChairPose.At(chair, tick, mirror);
            var transform = MaterialFixture.Transform(pose.Body, camera);
            foreach (var part in chair.Parts)
                draws.Add(new((false, pose.Body.GetDeterminant() < 0), transform, part.Resolve(chair.Materials).Values.ToGpu(),
                    part.Resolve(bindings), part.FirstIndex, part.IndexCount));
            if (fixedPoses)
            {
                // Both anchor labels project to the anchor itself but sit in front of the model.
                Marker(pose.Grip.Translation + ChairPose.TowardEye * 2, new(1, 0, 1));
                Marker(pose.Body.Translation + ChairPose.TowardEye * 2, new(0, 1, 1));
                var fabric = Vector3.Transform(new Vector3(.36f, .64f, .25f), pose.Body);
                Marker(fabric - ChairPose.TowardEye * .8f, new(0, 1, 0));
            }
        }
        if (!fixedPoses || captures.Count >= PoseCount)
            return (ChairPose.Light, draws.ToArray(), null);
        var capture = new Capture(tick, target, frame);
        captures.Add(capture);
        return (ChairPose.Light, draws.ToArray(), pixels => capture.Pixels = pixels);

        void Marker(Vector3 position, Vector3 emission)
        {
            var world = Matrix4x4.CreateScale(3f * 2.9f / target.Height) *
                Matrix4x4.CreateWorld(position, -ChairPose.TowardEye, Vector3.UnitY);
            var values = MaterialValues.Default with { BaseFactor = new(0, 0, 0, 1), Metallic = 1, Emission = emission };
            draws.Add(new((false, false), MaterialFixture.Transform(world, camera), values.ToGpu(), marker, markerIndex, 6));
        }
    }

    public override ChairReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
        WindowExitReason exit, string? failure, JsonSerializerOptions options)
    {
        var directory = Path.Combine(evidenceRoot, operationId.ToString("N"));
        var results = new List<ChairMeasurement>();
        if (fixedPoses)
        {
            Directory.CreateDirectory(directory);
            foreach (var capture in captures)
            {
                if (capture.Pixels is not { } pixels)
                    continue;
                var file = $"tick-{capture.Tick}-{capture.Target.Width}x{capture.Target.Height}.png";
                using (var output = File.Create(Path.Combine(directory, file)))
                    TrianglePixels.WritePng(output, capture.Target, pixels, srgb: true);
                results.Add(ChairEvidence.Measure(asset!, capture.Tick, capture.Target, pixels, file, wrongAnchor, capture.Frame));
            }
            if (exit != WindowExitReason.FrameLimitReached || results.Count != PoseCount)
                failure ??= $"Completed {results.Count} of {PoseCount} required chair captures; exit {exit}.";
            else if (results.FirstOrDefault(r => !r.Passed) is { } mismatch)
            {
                var anchor = mismatch.Anchors.FirstOrDefault(a => !a.Passed);
                var sample = mismatch.Swatches.FirstOrDefault(s => s.MaxError > s.Tolerance);
                var witness = anchor is null ? sample!.Name : $"{anchor.Instance}/{anchor.Name}";
                failure ??= $"Chair reference mismatch at {witness}, tick {mismatch.Tick}, {mismatch.Width} × {mismatch.Height}.";
            }
        }
        if (asset is null || (fixedPoses && PublishedAtClose != TextureNames.Length) || owner.Outstanding.Length > 0)
            failure ??= "Incomplete chair upload or outstanding owner.";
        var report = new ChairReport(operationId, failure is null, failure, device.Target, device.DeviceInfo,
            device.Swapchain, device.Request.DebugMode, "unavailable", Shaders?.Key, Shaders?.ManifestSha256,
            asset?.BundleHash, asset?.Dependencies, wrongAnchor, TextureNames, PublishedAtClose, UploadBytes,
            owner.Presented, SimulationTick, owner.ResourceCounts, owner.Outstanding, results.ToArray());
        if (fixedPoses)
            File.WriteAllText(Path.Combine(directory, "summary.json"), JsonSerializer.Serialize(report, options));
        return report;
    }

    private sealed record Capture(long Tick, GpuTriangleTarget Target, TriangleFrameId Frame)
    {
        public byte[]? Pixels { get; set; }
    }
}

internal sealed record ChairReport(Guid OperationId, bool Passed, string? Failure, string Target, GpuDeviceInfo? Device,
    GpuSwapchainInfo? Swapchain, bool DebugMode, string NativeValidation, string? ShaderKey, string? ManifestSha256,
    string? BundleSha256, IReadOnlyDictionary<string, string>? Dependencies, bool WrongAnchor, string[] TextureNames,
    int PublishedTextures, int TextureUploadBytes, long Presented, long HostTickAtClose, FrameResourceCounts[] Resources, FrameResourceLabel[] OutstandingOwnedResources,
    ChairMeasurement[] Captures) : IMaterialReport;
