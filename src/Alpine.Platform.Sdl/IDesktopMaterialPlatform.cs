using System.Numerics;

namespace Alpine.Platform.Sdl;

public interface IDesktopMaterialPlatform : IDesktopTrianglePlatform
{
    nint CreateMaterialPipeline(nint vertex, nint fragment, bool doubleSided, bool mirrored, bool instanced = false);
    nint CreateCubeDepth(GpuTriangleTarget target);
    nint CreateCubeBuffer(int bytes, bool index);
    void ReleaseCubeBuffer(nint buffer);
    nint CreateMaterialTexture(GpuTextureData data);
    nint CreateMaterialSampler(GpuTextureSampler sampler);
    nint CreateMaterialUpload(byte[] bytes);
    void ReleaseMaterialSampler(nint sampler);
    void RecordMaterialTextureUpload(GpuCommands commands, GpuMaterialTextureUpload upload);
    void RecordMaterial(GpuCommands commands, Func<GpuMaterialFrame> prepare, out GpuDrawable? acquired);
}

public enum GpuTextureEncoding { Linear, Srgb }
public enum GpuTextureSampler { NearestClamp, LinearRepeat }
public readonly record struct GpuTextureMip(int Level, int Width, int Height, int RowPitch, ReadOnlyMemory<byte> Bytes);
public readonly record struct GpuTextureCopy(int Level, int Width, int Height, int RowPitch, int Offset);

public sealed class GpuTextureData
{
    private const int MaxDimension = 4096;
    private const int MaxUploadBytes = 96 * 1024 * 1024;
    private readonly GpuTextureCopy[] copies;
    private readonly byte[] staging;

    public int Width { get; }
    public int Height { get; }
    public GpuTextureEncoding Encoding { get; }
    public int Levels => copies.Length;
    public ReadOnlySpan<GpuTextureCopy> Copies => copies;
    public int ByteCount => staging.Length;

    public GpuTextureData(int width, int height, GpuTextureEncoding encoding, params GpuTextureMip[] levels)
    {
        if (width is < 1 or > MaxDimension || height is < 1 or > MaxDimension || !Enum.IsDefined(encoding))
            throw Invalid("Invalid RGBA8 dimensions or encoding.");
        var maximumLevels = BitOperations.Log2((uint)Math.Max(width, height)) + 1;
        if (levels.Length < 1 || levels.Length > maximumLevels)
            throw Invalid($"Expected 1–{maximumLevels} contiguous mip levels.");

        Width = width;
        Height = height;
        Encoding = encoding;
        copies = new GpuTextureCopy[levels.Length];
        var end = 0;
        for (var level = 0; level < levels.Length; level++)
        {
            var mip = levels[level];
            var w = Math.Max(1, width >> level);
            var h = Math.Max(1, height >> level);
            if (mip.Level != level || mip.Width != w || mip.Height != h)
                throw Invalid($"Mip {level} must cover exactly {w} × {h} texels.");
            if (mip.RowPitch < w * 4 || mip.RowPitch % 4 != 0 ||
                (long)mip.RowPitch * h != mip.Bytes.Length)
                throw Invalid($"Mip {level} has an invalid RGBA8 row pitch or byte count.");

            // Portable SDL upload rows are tight. Metal derives the pitch from the
            // copy width, and SDL handles any extra D3D12 row alignment internally.
            var pitch = w * 4;
            var offset = Align(end, 512);
            end = checked(offset + pitch * h);
            if (end > MaxUploadBytes)
                throw Invalid("Texture exceeds the staged upload budget.");
            copies[level] = new(level, w, h, pitch, offset);
        }

        staging = new byte[end];
        foreach (var copy in copies)
        {
            var mip = levels[copy.Level];
            for (var row = 0; row < copy.Height; row++)
                mip.Bytes.Span.Slice(row * mip.RowPitch, copy.Width * 4)
                    .CopyTo(staging.AsSpan(copy.Offset + row * copy.RowPitch));
        }
    }

    public byte[] CopyStaging() => (byte[])staging.Clone();

    private static int Align(int value, int alignment) => (value + alignment - 1) / alignment * alignment;
    private static ArgumentException Invalid(string message) => new(message, "levels");
}

public readonly record struct GpuMaterialVertex(Vector3 Position, Vector3 Normal, Vector4 Tangent, Vector2 Uv);
public readonly record struct GpuMaterialTransform(Vector4 Clip0, Vector4 Clip1, Vector4 Clip2, Vector4 Clip3,
    Vector4 Normal0, Vector4 Normal1, Vector4 Normal2, Vector4 World0, Vector4 World1, Vector4 World2);
public readonly record struct GpuMaterialLight(Vector4 Sun, Vector4 Ambient, Vector4 View);
public readonly record struct GpuMaterialConstants(Vector4 BaseFactor, Vector4 Surface, Vector4 EmissionCutoff, Vector4 Modes);
public readonly record struct GpuMaterialBinding(nint Texture, nint Sampler);
public readonly record struct GpuMaterialTextureUpload(nint Texture, nint Staging, GpuTextureData Data);
public readonly record struct GpuMaterialInstance(Vector4 TranslationScale, Vector4 Tint)
{
    public const int Stride = 32;
}

public readonly record struct GpuMaterialInstanceUpload(nint Buffer, nint Staging, uint Bytes);
public readonly record struct GpuMaterialWork(int Draws, int InstancedDraws, long Triangles, int PipelineBinds,
    uint UploadBytes, double RecordCpuMilliseconds)
{
    public int PipelineChanges => Math.Max(0, PipelineBinds - 1);
}

public readonly record struct GpuMaterialDraw(nint Pipeline, GpuMaterialTransform Transform, GpuMaterialConstants Constants,
    GpuMaterialBinding[] Bindings, uint FirstIndex, uint IndexCount, uint InstanceOffset = 0, uint InstanceCount = 0);
public readonly record struct GpuMaterialFrame(nint Vertices, nint Indices, nint MeshUpload, uint VertexBytes,
    uint IndexBytes, GpuMaterialTextureUpload[] TextureUploads, nint Color, nint Depth, GpuTriangleTarget Target,
    nint Download, GpuMaterialLight Light, GpuMaterialDraw[] Draws,
    GpuMaterialInstanceUpload Instances = default, Action<GpuMaterialWork>? Recorded = null);
