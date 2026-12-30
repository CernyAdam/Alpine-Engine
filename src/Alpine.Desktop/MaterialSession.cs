using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal interface IMaterialReport { bool Passed { get; } }

// Shared fenced upload, indexed draw and readback path for the material fixtures.
internal abstract class MaterialSession(IDesktopMaterialPlatform platform, string shaderDirectory)
{
    internal const int FrameLimit = 120;
    private readonly Stack<Action> releases = new();
    private readonly Dictionary<GpuTriangleTarget, (nint Color, nint Depth)> targets = [];
    private readonly Dictionary<GpuTextureSampler, nint> samplers = [];
    private readonly Dictionary<(bool DoubleSided, bool Mirrored, bool Instanced), nint> pipelines = [];
    private readonly List<(MaterialTextureSlot Slot, GpuTextureData Source)> sources = [];
    private DesktopClearRenderer renderer = null!;
    private nint vertices, indices;
    private bool staged, meshReady;
    protected TriangleShaderSet? Shaders { get; private set; }
    protected GpuMaterialVertex[] VertexData { get; set; } = [];
    protected ushort[] IndexData { get; set; } = [];
    protected MaterialTextureSlot[] Neutrals { get; private set; } = [];
    protected int PublishedAtClose { get; private set; }
    protected bool PendingAtClose { get; private set; }
    protected bool UploadPending => sources.Any(source => source.Slot.Pending);
    protected string[] TextureNames => sources.Select(source => source.Slot.Name).ToArray();
    protected int UploadBytes { get; private set; }
    protected int PipelineCount => pipelines.Count;
    protected FrameResourceCounts[] Resources => renderer.ResourceCounts;
    protected int MeshUploadBytes { get; private set; }
    protected virtual bool UsesInstanceStream => false;
    public virtual bool CaptureSequenceSubmitted => false;
    public bool TimedOut { get; private set; }
    public long SimulationTick { get; set; }
    public virtual string SummaryEvent => "materialSummary";

    protected abstract void InitializeScene();
    protected abstract GpuTriangleTarget NextTarget { get; }
    protected abstract Pass Prepare(
        DesktopClearRenderer.FrameContext context, TriangleFrameId frame, GpuTriangleTarget target);
    public abstract IMaterialReport Finish(Guid operationId, DesktopGpuProbe device, DesktopClearRenderer owner,
        WindowExitReason exit, string? failure, JsonSerializerOptions options);

    public void Start(string target, DesktopClearRenderer owner)
    {
        renderer = owner;
        Shaders = TriangleShaderSet.LoadMaterial(shaderDirectory, target, UsesInstanceStream);
        try
        {
            vertexShader = Own(platform.CreateTriangleShader(Shaders.Vertex.Shader), FrameResourceKind.VertexShader,
                platform.ReleaseTriangleShader);
            fragmentShader = Own(platform.CreateTriangleShader(Shaders.Fragment.Shader), FrameResourceKind.FragmentShader,
                platform.ReleaseTriangleShader);
            if (Shaders.InstanceVertex is { } instance)
                instanceShader = Own(platform.CreateTriangleShader(instance.Shader), FrameResourceKind.VertexShader,
                    platform.ReleaseTriangleShader);
            Neutrals = [
                Texture("NeutralBaseWhiteSrgb", Pixel(GpuTextureEncoding.Srgb, 255, 255, 255)),
                Texture("NeutralNormalPositiveZ", Pixel(GpuTextureEncoding.Linear, 128, 128, 255)),
                Texture("NeutralMetalRoughWhite", Pixel(GpuTextureEncoding.Linear, 255, 255, 255)),
                Texture("NeutralOcclusionWhite", Pixel(GpuTextureEncoding.Linear, 255, 255, 255)),
                Texture("NeutralEmissionWhiteSrgb", Pixel(GpuTextureEncoding.Srgb, 255, 255, 255))
            ];
            InitializeScene();
            foreach (var sampler in Enum.GetValues<GpuTextureSampler>())
                samplers.Add(sampler, Own(platform.CreateMaterialSampler(sampler), FrameResourceKind.Sampler, platform.ReleaseMaterialSampler));
            vertices = Own(platform.CreateCubeBuffer(MemoryMarshal.AsBytes(VertexData.AsSpan()).Length, index: false),
                FrameResourceKind.VertexBuffer, platform.ReleaseCubeBuffer);
            indices = Own(platform.CreateCubeBuffer(IndexData.Length * sizeof(ushort), index: true),
                FrameResourceKind.IndexBuffer, platform.ReleaseCubeBuffer);
        }
        catch
        {
            Release();
            throw;
        }
    }

    private nint vertexShader, fragmentShader, instanceShader;
    protected void Prewarm(bool doubleSided, bool mirrored, bool instanced = false)
    {
        var key = (doubleSided, mirrored, instanced);
        if (!pipelines.ContainsKey(key))
            pipelines.Add(key, Own(platform.CreateMaterialPipeline(instanced ? instanceShader : vertexShader, fragmentShader,
                doubleSided, mirrored, instanced), FrameResourceKind.Pipeline, platform.ReleaseTrianglePipeline));
    }

    protected void AddTarget(GpuTriangleTarget target)
    {
        var color = Own(platform.CreateTriangleTarget(target), FrameResourceKind.ColorTarget, platform.ReleaseTriangleTarget);
        var depth = Own(platform.CreateCubeDepth(target), FrameResourceKind.DepthTarget, platform.ReleaseTriangleTarget);
        targets.Add(target, (color, depth));
    }

    public void Record(DesktopClearRenderer.FrameContext context, GpuCommands commands, TriangleFrameId frame,
        out GpuDrawable? acquired) => platform.RecordMaterial(commands, () => PrepareFrame(context, frame), out acquired);

    private GpuMaterialFrame PrepareFrame(DesktopClearRenderer.FrameContext context, TriangleFrameId frame)
    {
        var target = NextTarget;
        var buffers = targets[target];
        var vertexData = MemoryMarshal.AsBytes(VertexData.AsSpan());
        var indexData = MemoryMarshal.AsBytes(IndexData.AsSpan());
        nint meshUpload = 0, download = 0;
        GpuMaterialTextureUpload[] uploads = [];
        GpuMaterialDraw[] draws = [];
        GpuMaterialLight light = default;
        GpuMaterialInstanceUpload instances = default;
        Action<GpuMaterialWork>? recorded = null;
        if (!staged)
        {
            MeshUploadBytes = vertexData.Length + indexData.Length;
            var bytes = new byte[MeshUploadBytes];
            vertexData.CopyTo(bytes);
            indexData.CopyTo(bytes.AsSpan(vertexData.Length));
            var buffer = platform.CreateMaterialUpload(bytes);
            context.TrackTransient(() => platform.ReleaseTriangleDownload(buffer), FrameResourceKind.UploadBuffer);
            context.TrackCompletion(completed => meshReady = completed);
            meshUpload = buffer;
            uploads = sources.Select(source => source.Slot.Stage(context, source.Source)).ToArray();
            UploadBytes = uploads.Sum(upload => upload.Data.ByteCount);
            staged = true;
        }
        else if (meshReady && sources.All(source => source.Slot.ActiveRevision.HasValue))
        {
            var pass = Prepare(context, frame, target);
            light = pass.Light;
            draws = pass.Draws.Select(draw => new GpuMaterialDraw(
                pipelines[(draw.Pipeline.DoubleSided, draw.Pipeline.Mirrored, draw.InstanceCount != 0)],
                draw.Transform, draw.Constants, draw.Textures.Bind(context, samplers), draw.First, draw.Count,
                draw.InstanceOffset, draw.InstanceCount)).ToArray();
            if (pass.Instances is { Length: > 0 } stream)
            {
                var bytes = MemoryMarshal.AsBytes(stream.AsSpan()).ToArray();
                var instanceBuffer = platform.CreateCubeBuffer(bytes.Length, index: false);
                context.TrackTransient(() => platform.ReleaseCubeBuffer(instanceBuffer), FrameResourceKind.InstanceBuffer);
                var stagingBuffer = platform.CreateMaterialUpload(bytes);
                context.TrackTransient(() => platform.ReleaseTriangleDownload(stagingBuffer), FrameResourceKind.UploadBuffer);
                instances = new(instanceBuffer, stagingBuffer, (uint)bytes.Length);
            }
            recorded = pass.Recorded;
            if (pass.Capture is { } capture)
            {
                var readback = platform.CreateTriangleDownload(target.DownloadBytes);
                context.TrackTransient(() => platform.ReleaseTriangleDownload(readback), FrameResourceKind.DownloadBuffer);
                context.TrackReadback(valid =>
                {
                    if (valid)
                        capture(TrianglePixels.Normalize(target, platform.ReadTriangleDownload(readback, target.DownloadBytes)));
                });
                download = readback;
            }
        }
        return new(vertices, indices, meshUpload, (uint)vertexData.Length, (uint)indexData.Length, uploads,
            buffers.Color, buffers.Depth, target, download, light, draws, instances, recorded);
    }

    protected void QueueClose() => platform.QueueTriangleWindowClose();
    public virtual void AfterSubmit() { }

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
        PendingAtClose = UploadPending;
        PublishedAtClose = sources.Count(source => source.Slot.ActiveRevision.HasValue);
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

    protected MaterialTextureSlot Texture(string name, GpuTextureData source)
    {
        var slot = new MaterialTextureSlot(platform, renderer.Ledger, name, source.Encoding);
        sources.Add((slot, source));
        return slot;
    }

    protected static GpuTextureData Pixel(GpuTextureEncoding encoding, byte red, byte green, byte blue) =>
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

    protected ChairAsset LoadChair(string bundle, Dictionary<string, MaterialTextures> bindings)
    {
        ChairAsset asset;
        try
        {
            asset = ChairAsset.Load(bundle);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            var detail = error is InvalidDataException ? error.Message : error.GetType().Name;
            throw new WindowPlatformException("loadChairBundle", $"Could not load the E2-08 chair bundle ({detail}).");
        }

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
        return asset;
    }

    protected sealed record Draw((bool DoubleSided, bool Mirrored) Pipeline, GpuMaterialTransform Transform,
        GpuMaterialConstants Constants, MaterialTextures Textures, uint First, uint Count,
        uint InstanceOffset = 0, uint InstanceCount = 0);
    protected readonly record struct Pass(GpuMaterialLight Light, Draw[] Draws, Action<byte[]>? Capture = null,
        GpuMaterialInstance[]? Instances = null, Action<GpuMaterialWork>? Recorded = null);
}
