using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Alpine.CarrierSample;
using Alpine.Platform.Sdl;
using Alpine.Runtime;

namespace Alpine.Desktop;

internal sealed class CarrierHillside(SdlDesktopWindow window, string shaders, string bundle,
    bool capture, string evidenceRoot) : MaterialSession(window, shaders)
{
    private const int ResizedWidth = 800, ResizedHeight = 450;
    private readonly Dictionary<string, MaterialTextures> bindings = [];
    private readonly List<Capture> captures = [];
    private readonly CarrierTime previewClock = new();
    private readonly Guid evidenceId = Guid.NewGuid();
    private CarrierRun? run;
    private WorldSession? preview;
    private ChairAsset? chair;
    private HillsideTerrain? terrain;
    private MaterialTextures neutral = null!;
    private Matrix4x4 bodyLocal;
    private uint snowFirst, glyphFirst;
    private CarrierPose[] poses = [];
    private bool pendingCapture, resizeRequested;
    private GpuDrawable? resizedDrawable;
    private FrameResourceCounts[] gpuOwnersAtClose = [];
    private string Root => Path.Combine(evidenceRoot, "carriers", evidenceId.ToString("N"));
    protected override bool UsesInstanceStream => true;
    protected override GpuTriangleTarget NextTarget => HillsideScene.Target;
    public override string SummaryEvent => "carrierSummary";
    public override bool CaptureSequenceSubmitted => capture && captures.Count == CarrierReference.Markers.Count &&
        resizedDrawable.HasValue;

    protected override void InitializeScene()
    {
        chair = LoadChair(bundle, bindings);
        terrain = HillsideTerrain.Build();
        bodyLocal = chair.Body * chair.Carrier;

        // Bake the common E2 authored body transform once for the translation/scale instance stream.
        if (!Matrix4x4.Invert(bodyLocal, out var inverse))
            throw new InvalidDataException("The cooked chair body transform is singular.");
        var normalMatrix = Matrix4x4.Transpose(inverse);
        var baked = chair.Vertices.Select(vertex =>
        {
            var tangent = Vector3.Normalize(Vector3.TransformNormal(
                new(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z), bodyLocal));
            return vertex with
            {
                Position = Vector3.Transform(vertex.Position, bodyLocal),
                Normal = Vector3.Normalize(Vector3.TransformNormal(vertex.Normal, normalMatrix)),
                Tangent = new(tangent, vertex.Tangent.W)
            };
        });
        VertexData = [.. baked, .. terrain.Vertices, .. MaterialFixture.Vertices.AsSpan(0, 4)];
        snowFirst = (uint)chair.Indices.Length;
        glyphFirst = snowFirst + (uint)terrain.Indices.Length;
        IndexData = [.. chair.Indices,
            .. terrain.Indices.Select(index => checked((ushort)(index + chair.Vertices.Length))),
            .. MaterialFixture.Indices.Take(6).Select(index => checked((ushort)(index + chair.Vertices.Length + terrain.Vertices.Length)))];
        neutral = new(Neutrals, new Dictionary<MaterialMapKind, MaterialMap>());
        Prewarm(false, false);
        Prewarm(false, false, instanced: true);
        Prewarm(true, false, instanced: true);
        AddTarget(NextTarget);

        if (capture)
        {
            Directory.CreateDirectory(Root);
            run = new(RuntimeHostKind.Desktop, irregularFrames: true);
        }
        else
            preview = CarrierSimulation.Start(RuntimeHostKind.Desktop, previewClock, out _);
    }

    public override void AdvanceSimulation(long tick)
    {
        if (run is not null && !pendingCapture && captures.Count < CarrierReference.Markers.Count)
        {
            var marker = CarrierReference.Markers[captures.Count];
            if (marker.Name == "after-reload" && !resizedDrawable.HasValue)
                return;
            poses = run.Reach(marker, bodyLocal, chair!.Grip, Path.Combine(Root, "mid-ride.alpine"),
                () => Thread.Sleep(CarrierRun.NativeStallMilliseconds));
            pendingCapture = true;
        }

        if (preview is not null)
        {
            // Use the focused window clock, even on iterations where SDL has no drawable.
            previewClock.Milliseconds = tick * 1000 / 60;
            preview.AdvanceFrame();
            if (preview.ExitCode != 0)
                throw new InvalidOperationException("The live carrier sample failed to advance.");
            using var lease = preview.AcquireLastView();
            if (lease is not null)
            {
                var clock = preview.CaptureState().Clock;
                poses = CarrierPresentation.Extract(CarrierSampleView.Read(lease.Latest, 1),
                    lease.Previous is { } prior ? CarrierSampleView.Read(prior, 1) : null,
                    (float)clock.FractionNumerator / (float)clock.FractionDenominator,
                    bodyLocal, chair!.Grip, CarrierReference.Scale);
            }
        }
    }

    protected override Pass Prepare(DesktopClearRenderer.FrameContext context, TriangleFrameId frame, GpuTriangleTarget target)
    {
        var camera = pendingCapture && CarrierReference.Markers[captures.Count].HighCamera
            ? HillsideScene.High : HillsideScene.Front;
        var transform = MaterialFixture.Transform(Matrix4x4.Identity, camera.Matrix(target));
        var snow = MaterialValues.Default with { BaseFactor = HillsideScene.Snow, NormalStrength = 0 };
        var draws = new List<Draw> { new((false, false), transform, snow.ToGpu(), neutral, snowFirst, (uint)terrain!.Indices.Length) };
        var stream = new List<GpuMaterialInstance>();
        foreach (var pose in poses)
        {
            var tint = pose.Id == CarrierSimulation.Id(2).Value ? new Vector4(.66f, .82f, 1, 1)
                : pose.Id == CarrierSimulation.Id(3).Value ? new Vector4(1, .78f, .62f, 1) : Vector4.One;
            stream.Add(new(new(pose.Instance.Translation, pose.Instance.M11), tint));
        }

        if (poses.Length != 0)
        {
            foreach (var part in chair!.Parts)
            {
                var material = part.Resolve(chair.Materials).Values;
                draws.Add(new((material.DoubleSided, false), transform, material.ToGpu(), part.Resolve(bindings),
                    part.FirstIndex, part.IndexCount, 0, (uint)poses.Length));
            }

            var offset = (uint)(stream.Count * GpuMaterialInstance.Stride);
            foreach (var pose in poses)
                if (pose.Attachment is { } grip)
                    stream.Add(new(new(grip.Translation + camera.TowardEye * .3f, .075f), Vector4.One));
            var occupied = stream.Count - poses.Length;
            if (occupied > 0)
            {
                var ink = MaterialValues.Default with { BaseFactor = new(0, 0, 0, 1),
                    Metallic = 1, NormalStrength = 0, Emission = new(1, 0, 1) };
                draws.Add(new((true, false), transform, ink.ToGpu(), neutral, glyphFirst, 6, offset, (uint)occupied));
            }
        }

        var light = ChairPose.Light with { View = new(camera.TowardEye, 0) };
        if (!pendingCapture)
            return new(light, [.. draws], Instances: [.. stream]);

        var image = new Capture(run!.LastMarker, camera, frame);
        captures.Add(image);
        pendingCapture = false;
        return new(light, [.. draws], pixels => image.Pixels = pixels, [.. stream], work => image.Work = work);
    }

    internal void ObserveResize(DesktopClearRenderer owner)
    {
        if (!capture || !captures.Any(item => item.Marker.Marker == "save-mid-ride"))
            return;
        if (!resizeRequested)
        {
            resizeRequested = true;
            window.ResizeWindow(ResizedWidth, ResizedHeight);
            return;
        }

        var state = window.ReadWindowState();
        if (owner.ResizeEvents > 0 && state.LogicalWidth == ResizedWidth && state.LogicalHeight == ResizedHeight &&
            owner.PresentedSize is { } drawable && drawable.Width == state.DrawableWidth && drawable.Height == state.DrawableHeight)
            resizedDrawable = drawable;
    }

    public override void BeginClose()
    {
        gpuOwnersAtClose = Resources.Where(resource => resource.Outstanding > 0).ToArray();
        try
        {
            run?.Dispose();
            preview?.Dispose();
        }
        finally
        {
            base.BeginClose();
        }
    }

    public override IMaterialReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
        WindowExitReason exit, string? failure, JsonSerializerOptions options)
    {
        run?.Dispose();
        preview?.Dispose();
        var results = new List<CarrierCapture>();
        if (capture && run is not null)
        {
            foreach (var item in captures)
            {
                if (item.Pixels is not { } pixels || item.Work is not { } work)
                {
                    failure ??= $"Missing fenced carrier capture at {item.Marker.Marker}.";
                    continue;
                }

                var file = item.Marker.Marker + ".png";
                using (var output = File.Create(Path.Combine(Root, file)))
                    TrianglePixels.WritePng(output, NextTarget, pixels, srgb: true);

                var (sockets, fabric, inkPixels) = CarrierImageEvidence.Measure(item.Marker, item.Camera, NextTarget, pixels);
                var hash = Convert.ToHexStringLower(SHA256.HashData(pixels));
                var occupied = item.Marker.Committed.Ledger.Occupied;
                var expectedTriangles = (terrain!.Indices.Length + chair!.Indices.Length * CarrierSimulation.Count) / 3 + 2 * occupied;
                if (sockets.Length != occupied || sockets.Any(socket => !socket.Passed) ||
                    sockets.Sum(socket => socket.Pixels) != inkPixels ||
                    fabric.Any(sample => sample.MaxError > sample.Tolerance) ||
                    work.Draws != 4 || work.InstancedDraws != 3 || work.Triangles != expectedTriangles ||
                    work.PipelineBinds != 3 || work.UploadBytes != (CarrierSimulation.Count + occupied) * GpuMaterialInstance.Stride)
                    failure ??= $"Carrier image or submission differs at {item.Marker.Marker}.";
                results.Add(new(item.Marker.Marker, item.Marker.Committed.Tick, file, hash, item.Frame,
                    new(CarrierPoint.From(item.Camera.Eye), CarrierPoint.From(item.Camera.Center), item.Camera.Span),
                    work, expectedTriangles, sockets, fabric));
            }

            var stopped = results.Where(item => item.Marker is "midpoint" or "stop-start" or "stop-hold").ToArray();
            if (stopped.Length != 3 || stopped.Select(item => item.RgbaSha256).Distinct().Count() != 1)
                failure ??= "A stopped carrier or attachment changed pixels.";
            if (results.Count != CarrierReference.Markers.Count || !resizedDrawable.HasValue ||
                exit != WindowExitReason.FrameLimitReached || PublishedAtClose != TextureNames.Length)
                failure ??= "The carrier capture sequence or resize did not complete.";

            var evidence = run.Evidence();
            if (evidence.ShutdownLeasesBefore != 1 || evidence.ShutdownLeasesAtClose != 1 ||
                evidence.ShutdownLeasesAfter != 0 || !evidence.HeldViewSurvivedShutdown ||
                !gpuOwnersAtClose.Any(resource => resource.Kind == FrameResourceKind.Readback))
                failure ??= "The shutdown did not retire the outstanding view and readback leases.";
        }
        if (owner.Outstanding.Length != 0 || owner.InvalidSubmissions != 0)
            failure ??= "Outstanding GPU owners or invalid submissions.";

        var report = new CarrierDesktopReport(operationId, evidenceId, failure is null, failure, device.Target,
            device.DeviceInfo, Shaders?.Key, Shaders?.ManifestSha256, chair?.BundleHash, HillsideTerrain.Seed,
            owner.ResizeEvents, resizedDrawable, MeshUploadBytes, UploadBytes, gpuOwnersAtClose, owner.ResourceCounts,
            owner.Outstanding, run?.Evidence(), [.. results]);
        if (capture && run is not null)
            File.WriteAllText(Path.Combine(Root, "summary.json"), JsonSerializer.Serialize(report, options));
        return report;
    }

    private sealed record Capture(CarrierMarkerResult Marker, HillsideCamera Camera, TriangleFrameId Frame)
    {
        internal byte[]? Pixels { get; set; }
        internal GpuMaterialWork? Work { get; set; }
    }
}

internal sealed record CarrierCamera(CarrierPoint Eye, CarrierPoint Center, float VerticalSpanMeters);
internal sealed record CarrierCapture(string Marker, long Tick, string Image, string RgbaSha256, TriangleFrameId Frame,
    CarrierCamera Camera, GpuMaterialWork Work, int ExpectedTriangles, CarrierSocketImage[] Sockets, MaterialSample[] Fabric);
internal sealed record CarrierDesktopReport(Guid OperationId, Guid EvidenceId, bool Passed, string? Failure, string Target,
    GpuDeviceInfo? Device, string? ShaderKey, string? ShaderManifestSha256, string? ChairBundleSha256, uint HillsideSeed,
    long ResizeEvents, GpuDrawable? ResizedDrawable, int MeshUploadBytes, int TextureUploadBytes,
    FrameResourceCounts[] GpuOwnersAtClose, FrameResourceCounts[] Resources, FrameResourceLabel[] OutstandingOwnedResources, CarrierRunEvidence? Simulation,
    CarrierCapture[] Captures) : IMaterialReport;
