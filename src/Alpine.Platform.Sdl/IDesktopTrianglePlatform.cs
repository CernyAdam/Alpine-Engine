namespace Alpine.Platform.Sdl;

public interface IDesktopTrianglePlatform
{
    nint CreateTriangleShader(GpuTriangleShader shader);
    nint CreateTrianglePipeline(nint vertex, nint fragment, GpuTrianglePipelineState state);
    nint CreateTriangleTarget(GpuTriangleTarget target);
    nint CreateTriangleDownload(int byteCount);
    void RecordTriangle(GpuCommands commands, nint pipeline, nint texture, GpuTriangleTarget target,
        GpuClearColor background, ReadOnlySpan<byte> uniform, nint download, out GpuDrawable? acquired);
    byte[] ReadTriangleDownload(nint download, int byteCount);
    void ReleaseTriangleShader(nint shader);
    void ReleaseTrianglePipeline(nint pipeline);
    void ReleaseTriangleTarget(nint texture);
    void ReleaseTriangleDownload(nint download);
    void QueueTriangleWindowClose();
}

public sealed record GpuTriangleShader(
    string Entry, GpuShaderFormats Format, bool Fragment, uint UniformBuffers, byte[] Code, uint Samplers = 0);

public readonly record struct GpuTriangleTarget(int Width, int Height, int RowPitchBytes)
{
    public int DownloadBytes => checked(RowPitchBytes * Height);
}

// The procedural triangle currently exercises one graphics configuration. Keeping the full state in
// the descriptor prevents future permutations from aliasing that pipeline in the device cache.
public readonly record struct GpuTrianglePipelineState(ulong VariantBits, string VertexLayout, string Depth,
    string Blend, string Cull, int SampleCount, string ColorFormat, string? DepthFormat)
{
    public static GpuTrianglePipelineState Default =>
        new(0, "procedural", "disabled", "opaque", "none", 1, "B8G8R8A8Unorm", null);
}
