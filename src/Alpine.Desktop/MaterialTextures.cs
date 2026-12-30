using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

// One slot owns the published revision and at most one candidate. A native handle can
// remain in use after replacement because each drawn frame holds its own reference.
internal sealed class MaterialTextureSlot(
    IDesktopMaterialPlatform platform, FrameResourceLedger ledger, string name, GpuTextureEncoding encoding, long deviceGeneration = 0)
{
    private Revision? active;
    private bool closed;
    private long nextRevision;

    public string Name => name;
    public GpuTextureEncoding Encoding => encoding;
    public bool Pending { get; private set; }
    public long? ActiveRevision => active?.Number;

    public GpuMaterialTextureUpload Stage(DesktopClearRenderer.FrameContext frame, GpuTextureData data)
    {
        RequireGeneration(frame);
        if (closed || Pending)
            throw new InvalidOperationException($"Texture {name} is closed or already uploading.");
        if (data.Encoding != encoding)
            throw new ArgumentException($"Texture {name} requires {encoding} RGBA8 data.", nameof(data));

        var texture = platform.CreateMaterialTexture(data);
        var label = ledger.Create(FrameResourceKind.SampledTexture, deviceGeneration, name);
        var candidate = new Revision(++nextRevision, texture, defer =>
            ledger.Release(label, () => platform.ReleaseTriangleTarget(texture), gpuMayStillUse: defer));
        nint upload;
        try
        {
            upload = platform.CreateMaterialUpload(data.CopyStaging());
        }
        catch
        {
            candidate.Release();
            throw;
        }

        Pending = true;
        frame.TrackTransient(() => platform.ReleaseTriangleDownload(upload), FrameResourceKind.UploadBuffer);
        frame.TrackCompletion(completed =>
        {
            Pending = false;
            if (completed && !closed)
            {
                var old = active;
                active = candidate;
                old?.Release();
            }
            else
                candidate.Release(defer: !completed);
        });
        return new(texture, upload, data);
    }

    public nint Reference(DesktopClearRenderer.FrameContext frame)
    {
        RequireGeneration(frame);
        return (active ?? throw new InvalidOperationException($"Texture {name} has no completed upload.")).Reference(frame);
    }

    private void RequireGeneration(DesktopClearRenderer.FrameContext frame)
    {
        if (frame.Generation != deviceGeneration || !ledger.CanUse(frame.Label))
            throw new InvalidOperationException($"Texture {name} used an invalid device generation.");
    }

    public void Reopen(long generation)
    {
        if (!closed || Pending || generation == deviceGeneration)
            throw new InvalidOperationException($"Texture {name} cannot be reopened.");
        deviceGeneration = generation;
        closed = false;
    }

    public void Close()
    {
        closed = true;
        active?.Release();
        active = null;
    }

    private sealed class Revision(long number, nint handle, Action<bool> release)
    {
        private int references = 1;
        public long Number => number;

        public nint Reference(DesktopClearRenderer.FrameContext frame)
        {
            references++;
            frame.TrackTransient(() => Release(), FrameResourceKind.TextureReference);
            return handle;
        }

        public void Release(bool defer = false)
        {
            if (--references == 0)
                release(defer);
        }
    }
}

internal enum MaterialMapKind { Base, Normal, Surface, Occlusion, Emission }
internal enum MaterialAlpha { Opaque, Mask, Blend }
internal readonly record struct MaterialMap(MaterialTextureSlot Texture, GpuTextureSampler Sampler, int TexCoord = 0);
internal readonly record struct MaterialValues(Vector4 BaseFactor, float Metallic, float Roughness, float NormalStrength,
    float OcclusionStrength, Vector3 Emission, MaterialAlpha Alpha, float Cutoff, bool DoubleSided)
{
    public static MaterialValues Default => new(Vector4.One, 0, 1, 1, 1, Vector3.Zero, MaterialAlpha.Opaque, 0.5f, false);

    public GpuMaterialConstants ToGpu()
    {
        if (Alpha is not (MaterialAlpha.Opaque or MaterialAlpha.Mask))
            throw new NotSupportedException($"Material alpha mode {Alpha} is unsupported.");
        if (!Unit(BaseFactor.X) || !Unit(BaseFactor.Y) || !Unit(BaseFactor.Z) || !Unit(BaseFactor.W) ||
            !Unit(Metallic) || !Unit(Roughness) || !float.IsFinite(NormalStrength) || NormalStrength < 0 ||
            !Unit(OcclusionStrength) || !Unit(Emission.X) || !Unit(Emission.Y) || !Unit(Emission.Z) || !Unit(Cutoff))
            throw new ArgumentException("Material factors lie outside the supported finite ranges.");
        return new(BaseFactor, new(Metallic, Roughness, NormalStrength, OcclusionStrength), new(Emission, Cutoff),
            new(Alpha == MaterialAlpha.Mask ? 1 : 0, 0, 0, 0));

        static bool Unit(float value) => value is >= 0 and <= 1;
    }
}

internal sealed class MaterialTextures
{
    private readonly MaterialMap[] maps;

    public MaterialTextures(MaterialTextureSlot[] neutrals, IReadOnlyDictionary<MaterialMapKind, MaterialMap> supplied,
        IReadOnlyList<string>? requiredFeatures = null)
    {
        if (requiredFeatures is { Count: > 0 })
            throw new NotSupportedException($"Unsupported required material input: {string.Join(", ", requiredFeatures)}.");
        var kinds = Enum.GetValues<MaterialMapKind>();
        if (neutrals.Length != kinds.Length || supplied.Keys.Any(kind => !Enum.IsDefined(kind)))
            throw new ArgumentException("Invalid material texture slots.");
        maps = new MaterialMap[kinds.Length];
        foreach (var kind in kinds)
        {
            var map = supplied.TryGetValue(kind, out var provided) ? provided : new(neutrals[(int)kind], GpuTextureSampler.NearestClamp);
            if (map.TexCoord != 0 || !Enum.IsDefined(map.Sampler) || map.Texture is null || map.Texture.Encoding != Encoding(kind))
                throw new NotSupportedException($"The {kind} map requires UV0, {Encoding(kind)} RGBA8 and a supported sampler.");
            maps[(int)kind] = map;
        }
    }

    public MaterialMap this[MaterialMapKind kind] => maps[(int)kind];

    public GpuMaterialBinding[] Bind(DesktopClearRenderer.FrameContext frame, IReadOnlyDictionary<GpuTextureSampler, nint> samplers)
    {
        foreach (var map in maps)
        {
            if (!samplers.TryGetValue(map.Sampler, out var sampler) || sampler == 0)
                throw new InvalidOperationException($"Texture {map.Texture.Name} has no live {map.Sampler} sampler.");
        }
        return maps.Select(map => new GpuMaterialBinding(map.Texture.Reference(frame), samplers[map.Sampler])).ToArray();
    }

    public static GpuTextureEncoding Encoding(MaterialMapKind kind) =>
        kind is MaterialMapKind.Base or MaterialMapKind.Emission ? GpuTextureEncoding.Srgb : GpuTextureEncoding.Linear;
}
