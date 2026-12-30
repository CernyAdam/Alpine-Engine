using System.Numerics;

namespace Alpine.Platform.Sdl;

public interface IDesktopCubePlatform : IDesktopTrianglePlatform
{
    nint CreateCubePipeline(nint vertex, nint fragment, GpuCubeRaster raster);
    nint CreateCubeDepth(GpuTriangleTarget target);
    nint CreateCubeBuffer(int bytes, bool index);
    nint CreateCubeUpload(ReadOnlySpan<GpuCubeVertex> vertices, ReadOnlySpan<ushort> indices);
    void ReleaseCubeBuffer(nint buffer);
    void ReleaseCubeUpload(nint upload);
    void RecordCube(GpuCommands commands, Func<GpuDrawable, GpuCubeFrame> prepare, out GpuDrawable? acquired);
}

public enum GpuCubeRaster { Normal, Mirrored, Control }
public readonly record struct GpuCubeVertex(Vector3 Position, Vector3 Color);
public readonly record struct GpuCubeUniform(Vector4 Column0, Vector4 Column1, Vector4 Column2, Vector4 Column3, Vector4 Tint);
public readonly record struct GpuCubeDraw(nint Pipeline, GpuCubeUniform Uniform, uint FirstIndex, uint IndexCount);
public readonly record struct GpuCubePass(nint Color, nint Depth, GpuTriangleTarget Target, nint Download, GpuCubeDraw[] Draws);
public readonly record struct GpuCubeRectangle(uint X, uint Y, uint Width, uint Height);
public readonly record struct GpuCubeFrame(nint Vertices, nint Indices, nint Upload, uint VertexBytes, uint IndexBytes,
    GpuCubePass Main, GpuCubePass Inset, GpuCubeRectangle InsetRectangle);
