namespace Alpine.Platform.Sdl;

public interface IDesktopTrianglePlatform
{
    nint CreateTriangleShader(GpuTriangleShader shader);
    nint CreateTrianglePipeline(nint vertex, nint fragment);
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
    string Entry, GpuShaderFormats Format, bool Fragment, uint UniformBuffers, byte[] Code);

public readonly record struct GpuTriangleTarget(int Width, int Height, int RowPitchBytes)
{
    public int DownloadBytes => checked(RowPitchBytes * Height);
}
