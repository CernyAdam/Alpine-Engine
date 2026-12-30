using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class HillsideProbe(IDesktopMaterialPlatform platform, string shaders, string bundle,
    HillsideMode mode, RecoveryExercise exercise = RecoveryExercise.None) : MaterialSession(platform, shaders)
{
    private readonly Dictionary<string, MaterialTextures> bindings = [];
    private readonly List<Capture> captures = [];
    private ChairAsset? chair;
    private HillsideTerrain? terrain;
    private MaterialTextures neutral = null!;
    private HillsideProp[] stressProps = [];
    private uint snowFirst, cubeCap, cubeSides;
    private bool Stress => mode == HillsideMode.Stress;
    private bool Capturing => mode != HillsideMode.Preview;
    private int MarkerCount => Stress ? 1 : HillsideScene.Markers.Length;
    private int Limit => Stress ? HillsideScene.StressBatchLimit : HillsideScene.SmallBatchLimit;
    protected override bool UsesInstanceStream => true;
    protected override GpuTriangleTarget NextTarget => Stress ? HillsideScene.StressTarget : HillsideScene.Target;
    public override UploadRecovery? Recovery { get; } = exercise == RecoveryExercise.None ? null : new(exercise);
    public override bool CaptureSequenceSubmitted => Recovery is { } recovery
        ? captures.Count == 2 && recovery.LateWorkRejected
        : Capturing && captures.Count == MarkerCount;
    public override string SummaryEvent => Recovery is not null ? "uploadRecoverySummary" :
        Stress ? "hillsideStressSummary" : "hillsideSummary";

    protected override void InitializeScene()
    {
        var vertices = new List<GpuMaterialVertex>();
        var indices = new List<ushort>();
        if (Stress)
            stressProps = HillsideScene.StressProps();
        else
        {
            chair = LoadChair(bundle, bindings);
            vertices.AddRange(chair.Vertices);
            indices.AddRange(chair.Indices);
            terrain = HillsideTerrain.Build();
            snowFirst = Append(terrain.Vertices, terrain.Indices);
            Prewarm(false, false);
            if (chair.Materials.Values.Any(material => material.Values.DoubleSided))
                Prewarm(true, false);
        }

        // Reuse the indexed cube fixture. Give the cap and sides distinct material ranges.
        var cube = new GpuMaterialVertex[24];
        ReadOnlySpan<Vector2> uv = [new(0, 1), new(1, 1), new(1, 0), new(0, 0)];
        for (var face = 0; face < 6; face++)
        {
            var first = face * 4;
            var a = CubeFixture.Vertices[first].Position;
            var b = CubeFixture.Vertices[first + 1].Position;
            var c = CubeFixture.Vertices[first + 2].Position;
            var tangent = Vector3.Normalize(b - a);
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            for (var i = 0; i < 4; i++)
                cube[first + i] = new(CubeFixture.Vertices[first + i].Position, normal, new(tangent, -1), uv[i]);
        }

        const int capIndex = 3 * (int)CubeFixture.FaceIndexCount;
        const int afterCap = capIndex + (int)CubeFixture.FaceIndexCount;
        cubeCap = Append(cube, [.. CubeFixture.Indices.AsSpan(capIndex, afterCap - capIndex),
            .. CubeFixture.Indices.AsSpan(0, capIndex),
            .. CubeFixture.Indices.AsSpan(afterCap, (int)CubeFixture.CubeIndexCount - afterCap)]);
        cubeSides = cubeCap + CubeFixture.FaceIndexCount;
        VertexData = [.. vertices];
        IndexData = [.. indices];
        neutral = new(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>());
        Prewarm(false, false, instanced: true);
        AddTarget(NextTarget);

        uint Append(GpuMaterialVertex[] meshVertices, ushort[] meshIndices)
        {
            var first = (uint)indices.Count;
            var offset = vertices.Count;
            vertices.AddRange(meshVertices);
            foreach (var index in meshIndices)
                indices.Add(checked((ushort)(offset + index)));
            return first;
        }
    }

    protected override Pass Prepare(DesktopClearRenderer.FrameContext context, TriangleFrameId frame, GpuTriangleTarget target)
    {
        if (Recovery is not null && (captures.Count == 2 ||
            (captures.Count == 1 && captures[0].Frame.DeviceGeneration == frame.DeviceGeneration)))
            return new(default, []);

        var marker = Recovery is not null ? HillsideScene.Markers[^1] : Stress ? HillsideScene.StressMarker :
            Capturing ? HillsideScene.Markers[captures.Count] : new("preview", SimulationTick, HillsideScene.Orbit(SimulationTick));
        var camera = marker.Camera;
        var matrix = camera.Matrix(target);
        var props = Stress ? stressProps : HillsideScene.SmallProps(marker.Tick);
        var stream = HillsideStream.Pack(props, matrix, marker.Reverse, Limit);
        var draws = new List<Draw>();
        if (!Stress)
        {
            draws.Add(Flat(Matrix4x4.Identity, HillsideScene.Snow, snowFirst, (uint)terrain!.Indices.Length));
            var transform = MaterialFixture.Transform(HillsideScene.ChairWorld(chair!, marker.Tick), matrix);
            foreach (var part in chair!.Parts)
            {
                var material = part.Resolve(chair.Materials).Values;
                draws.Add(new((material.DoubleSided, false), transform, material.ToGpu(), part.Resolve(bindings),
                    part.FirstIndex, part.IndexCount));
            }
            draws.Add(Box(HillsideScene.Foreground, HillsideScene.ForegroundHalfSize, HillsideScene.ForegroundTint));
        }

        var viewTransform = MaterialFixture.Transform(Matrix4x4.Identity, matrix);
        AddBatches(cubeCap, CubeFixture.FaceIndexCount, HillsideScene.Cap);
        AddBatches(cubeSides, CubeFixture.CubeIndexCount - CubeFixture.FaceIndexCount, Vector4.One);
        if (!Stress)
            draws.Add(Box(HillsideScene.Witness(marker), HillsideScene.HiddenHalfSize, HillsideScene.HiddenTint));

        var light = ChairPose.Light with { View = new(camera.TowardEye, 0) };
        if (!Capturing)
            return new(light, [.. draws], Instances: stream.Records);

        var capture = new Capture(marker, frame, props.Length, stream.Visible.Length, stream.Batches);
        captures.Add(capture);
        var originalRecoveryFrame = Recovery is not null && captures.Count == 1;
        return new(light, [.. draws], pixels =>
        {
            capture.Pixels = pixels;
            if (originalRecoveryFrame)
                Recovery!.QueueUpload();
            capture.FenceWaitCpuMilliseconds = context.FenceWaitMilliseconds;
            capture.RecordToReadbackCpuMilliseconds = Stopwatch.GetElapsedTime(capture.RecordedAt).TotalMilliseconds;
            capture.ResourcePeaks = Resources.Where(resource => resource.Peak > 0)
                .Select(resource => new HillsideResourcePeak(resource.Kind, resource.Peak)).ToArray();
        }, stream.Records, work =>
        {
            capture.Work = work;
            capture.RecordedAt = Stopwatch.GetTimestamp();
        });

        Draw Flat(Matrix4x4 world, Vector4 tint, uint first, uint count) =>
            new((false, false), MaterialFixture.Transform(world, matrix), FlatValues(tint), neutral, first, count);

        Draw Box(Vector3 center, float halfSize, Vector4 tint) =>
            Flat(Matrix4x4.CreateScale(halfSize) * Matrix4x4.CreateTranslation(center), tint, cubeCap, CubeFixture.CubeIndexCount);

        void AddBatches(uint first, uint count, Vector4 tint)
        {
            var values = FlatValues(tint);
            foreach (var batch in stream.Batches)
                draws.Add(new((false, false), viewTransform, values, neutral, first, count,
                    (uint)batch.OffsetBytes, (uint)batch.Count));
        }
    }

    private static GpuMaterialConstants FlatValues(Vector4 tint) =>
        (MaterialValues.Default with { BaseFactor = tint, NormalStrength = 0 }).ToGpu();

    public override IMaterialReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
        WindowExitReason exit, string? failure, JsonSerializerOptions options)
    {
        var root = Recovery is null
            ? Path.Combine("artifacts", "e2-10", Stress ? "stress" : "hillside", device.Target, operationId.ToString("N"))
            : Path.Combine("artifacts", "e2-11", device.Target, operationId.ToString("N"));
        var results = new List<HillsideMeasurement>();
        if (Capturing)
        {
            Directory.CreateDirectory(root);
            foreach (var capture in captures)
            {
                if (capture.Pixels is not { } pixels || capture.Work is not { } work)
                    continue;
                var file = Recovery is null ? capture.Marker.Name + ".png" :
                    results.Count == 0 ? "original.png" : "recreated.png";
                using (var output = File.Create(Path.Combine(root, file)))
                    TrianglePixels.WritePng(output, NextTarget, pixels, srgb: true);
                var samples = HillsideEvidence.Measure(capture.Marker, NextTarget, pixels, terrain);
                var expected = ExpectedWork();
                var workloadPassed = VerifyWork(capture, work, expected);
                var passed = workloadPassed && samples.All(sample => sample.MaxError <= sample.Tolerance);
                if (!passed)
                {
                    var mismatch = samples.FirstOrDefault(sample => sample.MaxError > sample.Tolerance);
                    failure ??= $"Hillside marker {capture.Marker.Name}: {(mismatch is null ? "workload mismatch" : $"sample {mismatch.Name} exceeds tolerance")}.";
                }
                results.Add(new(capture.Marker.Name, capture.Marker.Tick, capture.Frame, Pose(capture.Marker.Camera),
                    capture.Marker.Reverse, capture.Marker.DepthControl, file, Digest(pixels), capture.Candidates,
                    capture.Visible, capture.Batches, expected, work, capture.FenceWaitCpuMilliseconds,
                    capture.RecordToReadbackCpuMilliseconds, capture.ResourcePeaks, samples, passed));
            }
            if (Recovery is null)
            {
                if (exit != WindowExitReason.FrameLimitReached || results.Count != MarkerCount)
                    failure ??= $"Completed {results.Count} of {MarkerCount} required hillside captures; exit {exit}.";
                if (!Stress && results.Count == MarkerCount && results[0].RgbaSha256 != results[1].RgbaSha256)
                    failure ??= "Reordering the instance stream changed the fixed-view pixels.";
            }
        }

        if (Recovery is { } recovery)
        {
            var matched = results.Count == 2 && results[0].Camera == results[1].Camera &&
                results[0].Tick == results[1].Tick && results[0].RgbaSha256 == results[1].RgbaSha256 &&
                results[0].Frame.DeviceGeneration != results[1].Frame.DeviceGeneration;
            if (owner.Outstanding.Length > 0 || owner.InvalidSubmissions != 0)
                failure ??= "Outstanding GPU owners or invalid submissions.";
            if (recovery.Injection?.OverlapObserved != true)
                failure ??= "The submitted upload did not have an observed unsignaled fence at injection.";
            if (recovery.Exercise == RecoveryExercise.CloseDuringUpload)
            {
                if (exit != WindowExitReason.WindowClosed || results.Count != 1 || recovery.RecreationAttempts != 0 ||
                    recovery.FenceAtRetirement != "signaled")
                    failure ??= "Close did not settle the submitted upload and exit without recreation.";
            }
            else if (exit != WindowExitReason.FrameLimitReached || !matched || recovery.RecreationAttempts != 1 ||
                recovery.FenceAtRetirement != "discardedAfterLoss" || !recovery.LateWorkRejected)
                failure ??= "Recovery did not reject stale work and reproduce the original fenced frame.";

            var recoveryReport = new UploadRecoveryReport(operationId, failure is null, failure, recovery.Exercise, device.Target,
                device.Request.DebugMode, "unavailable", Shaders?.Key, chair?.BundleHash, exit, recovery.Injection,
                recovery.FenceAtRetirement, recovery.RecreationAttempts, recovery.RestartRequired, matched,
                recovery.ShutdownMilliseconds, recovery.LossTeardownMilliseconds, owner.Submissions,
                owner.InvalidSubmissions, owner.RejectedStaleSubmissions, owner.RejectedStaleCompletions,
                [.. recovery.Devices], owner.Ledger.ByDevice, owner.Outstanding, [.. results]);
            File.WriteAllText(Path.Combine(root, "summary.json"), JsonSerializer.Serialize(recoveryReport, options));
            return recoveryReport;
        }

        if ((Capturing && PublishedAtClose != TextureNames.Length) || owner.Outstanding.Length > 0)
            failure ??= "Incomplete scene upload or outstanding owner.";
        var report = new HillsideReport(operationId, failure is null, failure, mode.ToString(), device.Target,
            device.DeviceInfo, device.Swapchain, device.Request.DebugMode, "unavailable", Shaders?.Key,
            Shaders?.ManifestSha256, chair?.BundleHash, Stress ? null : HillsideTerrain.Seed,
            terrain is null ? null : new(Snapshot(terrain.Min), Snapshot(terrain.Max), terrain.Vertices.Length, terrain.Indices.Length),
            NextTarget.Width, NextTarget.Height, Limit, GpuMaterialInstance.Stride, MeshUploadBytes, UploadBytes,
            PipelineCount, owner.Presented, owner.ReuseWaits, owner.DrainWaits, owner.IdleWaits, owner.WaitMilliseconds,
            null, "GPU timestamp queries are unavailable through the pinned SDL GPU binding.",
            owner.ResourceCounts, owner.Outstanding, [.. results]);
        if (Capturing)
            File.WriteAllText(Path.Combine(root, "summary.json"), JsonSerializer.Serialize(report, options));
        return report;
    }

    private HillsideExpectedWork ExpectedWork()
    {
        var visible = Stress ? HillsideScene.StressCount : HillsideScene.SmallVisible;
        var draws = 2 * ((visible + Limit - 1) / Limit);
        var triangles = visible * 12L;
        var extraDraws = Stress ? 0 : 3 + chair!.Parts.Length;
        var extraTriangles = Stress ? 0 : 24 + terrain!.Indices.Length / 3 + chair!.Indices.Length / 3;
        return new(Stress ? visible : visible + 1, visible, draws + extraDraws, draws, triangles + extraTriangles,
            Stress ? 1 : 3, (visible + 1) * GpuMaterialInstance.Stride);
    }

    private bool VerifyWork(Capture capture, GpuMaterialWork actual, HillsideExpectedWork expected)
    {
        if (capture.Candidates != expected.Candidates || capture.Visible != expected.Visible ||
            actual.Draws != expected.Draws || actual.InstancedDraws != expected.InstancedDraws ||
            actual.Triangles != expected.Triangles || actual.PipelineBinds != expected.PipelineBinds ||
            actual.UploadBytes != expected.UploadBytes || capture.Batches.Length * 2 != actual.InstancedDraws)
            return false;

        var cursor = 0;
        foreach (var batch in capture.Batches)
        {
            var count = Math.Min(Limit, expected.Visible - cursor);
            if (count < 1 || batch.OffsetBytes != (cursor + 1) * GpuMaterialInstance.Stride ||
                batch.Count != count || batch.FirstId != ExpectedId(cursor) || batch.LastId != ExpectedId(cursor + count - 1))
                return false;
            cursor += count;
        }
        return cursor == expected.Visible;

        int ExpectedId(int index) => capture.Marker.Reverse ? expected.Visible - 1 - index : index;
    }

    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static ChairPoint Snapshot(Vector3 v) => new(v.X, v.Y, v.Z);
    private static HillsidePose Pose(HillsideCamera c) => new(Snapshot(c.Eye), Snapshot(c.Center), Snapshot(c.Up), c.Span);

    private sealed record Capture(HillsideMarker Marker, TriangleFrameId Frame, int Candidates, int Visible, HillsideBatch[] Batches)
    {
        public byte[]? Pixels { get; set; }
        public GpuMaterialWork? Work { get; set; }
        public long RecordedAt { get; set; }
        public double FenceWaitCpuMilliseconds { get; set; }
        public double RecordToReadbackCpuMilliseconds { get; set; }
        public HillsideResourcePeak[] ResourcePeaks { get; set; } = [];
    }
}

internal sealed record HillsideExpectedWork(int Candidates, int Visible, int Draws, int InstancedDraws, long Triangles,
    int PipelineBinds, int UploadBytes)
{
    public int PipelineChanges => Math.Max(0, PipelineBinds - 1);
}
internal sealed record HillsidePose(ChairPoint Eye, ChairPoint Center, ChairPoint Up, float VerticalSpanMeters);
internal sealed record HillsideBounds(ChairPoint Min, ChairPoint Max, int Vertices, int Indices);
internal sealed record HillsideResourcePeak(FrameResourceKind Kind, int Peak);
internal sealed record HillsideMeasurement(string Marker, long Tick, TriangleFrameId Frame, HillsidePose Camera,
    bool Reversed, bool DepthControl, string Image, string RgbaSha256, int Candidates, int Visible, HillsideBatch[] Batches,
    HillsideExpectedWork Expected, GpuMaterialWork Actual, double FenceWaitCpuMilliseconds, double RecordToReadbackCpuMilliseconds,
    HillsideResourcePeak[] ResourcePeaksAtFence, MaterialSample[] Samples, bool Passed);
internal sealed record HillsideReport(Guid OperationId, bool Passed, string? Failure, string Mode, string Target, GpuDeviceInfo? Device,
    GpuSwapchainInfo? Swapchain, bool DebugMode, string NativeValidation, string? ShaderKey, string? ManifestSha256,
    string? BundleSha256, uint? Seed, HillsideBounds? Terrain, int Width, int Height, int BatchLimit, int InstanceStride,
    int MeshUploadBytes, int TextureUploadBytes, int Pipelines, long Presented, int ReuseWaits, int DrainWaits, int IdleWaits,
    double WaitCpuMilliseconds, double? GpuMilliseconds, string GpuTimingStatus, FrameResourceCounts[] Resources,
    FrameResourceLabel[] OutstandingOwnedResources, HillsideMeasurement[] Captures) : IMaterialReport;

internal sealed record UploadRecoveryReport(Guid OperationId, bool Passed, string? Failure, RecoveryExercise Exercise,
    string Target, bool SdlDebugMode, string NativeValidation, string? ShaderKey, string? BundleSha256, WindowExitReason Exit,
    UploadInjection? Injection, string? FenceAtRetirement, int RecreationAttempts, bool RestartRequired, bool RecreatedFrameMatched,
    double ShutdownMilliseconds, double LossTeardownMilliseconds, int Submissions, int InvalidSubmissions,
    int RejectedStaleSubmissions, int RejectedStaleCompletions, RecoveryDevice[] Devices, DeviceResourceCounts[] Resources,
    FrameResourceLabel[] OutstandingOwnedResources, HillsideMeasurement[] Captures) : IMaterialReport;
