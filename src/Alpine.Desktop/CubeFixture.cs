using System.Numerics;
using Alpine.Core;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal enum CubeCase { NearFirst, FarFirst, Mirrored, Control }

internal static class CubeFixture
{
    internal static readonly Vector3[] Points = [new(-1.9f, 1.3f, 1.1f), new(1.6f, 1.5f, 0.9f), new(0.4f, -1.7f, 1.1f)];
    internal static readonly Vector3[] MarkerColors = [new(1, 0, 1), new(1, 1, 1), new(0, 1, 1)];
    internal static readonly Vector3 BackWitness = new(2.1f, -0.3f, -1.3f);
    internal static readonly Vector3 FarCenter = -Vector3.Normalize(OrbitPose.Fixed.Eye) * 3;
    internal const float FarScale = 1.3f;
    internal const uint FaceIndexCount = 6;
    internal const uint CubeIndexCount = 36;
    internal const uint BackIndex = 0;
    internal static readonly Vector3 FarTint = new(0.5f);
    internal static readonly GpuCubeVertex[] Vertices;
    internal static readonly ushort[] Indices;

    static CubeFixture()
    {
        var vertices = new List<GpuCubeVertex>();
        var indices = new List<ushort>();
        AddFace(-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY, new(1, 0.5f, 0.125f)); // −Z orange
        AddFace(Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY, new(0.125f, 0.875f, 0.25f)); // +X green
        AddFace(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, new(0.75f, 0.25f, 0.875f)); // −X purple
        AddFace(Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ, new(0.125f, 0.375f, 1)); // +Y blue
        AddFace(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, new(1, 0.875f, 0.125f)); // −Y yellow
        AddFace(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, new(0.875f, 0.125f, 0.25f)); // +Z red
        AddFace(Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.One); // marker
        Vertices = [.. vertices];
        Indices = [.. indices];

        void AddFace(Vector3 center, Vector3 right, Vector3 up, Vector3 color)
        {
            var first = (ushort)vertices.Count;
            vertices.AddRange([new(center - right - up, color), new(center + right - up, color),
                new(center + right + up, color), new(center - right + up, color)]);
            foreach (var corner in new ushort[] { 0, 1, 2, 0, 2, 3 })
                indices.Add((ushort)(first + corner));
        }
    }

    public static GpuTriangleTarget Target(int width, int height) =>
        new(width, height, checked((width * 4 + 255) / 256 * 256));

    public static PixelViewport Inset(int width, int height)
    {
        var insetWidth = Math.Clamp(Math.Min(width / 3, height / 2), 1, 384);
        var insetHeight = Math.Max(1, insetWidth * 3 / 4);
        var margin = Math.Min(16, Math.Min(width - insetWidth, height - insetHeight));
        return new(width - insetWidth - margin, margin, insetWidth, insetHeight);
    }

    public static GpuCubeDraw[] Draws(OrbitPose pose, GpuTriangleTarget target, CubeCase phase,
        nint normal, nint mirrored, nint control, bool diagnostics)
    {
        var view = pose.View;
        var viewProjection = pose.ViewProjection(target);
        var isControl = phase == CubeCase.Control;
        var mainPipeline = isControl ? control : normal;
        var nearWorld = Matrix4x4.CreateScale(phase == CubeCase.Mirrored ? -1 : 1, 1, 1);
        var near = Draw(nearWorld, Vector3.One, nearWorld.GetDeterminant() < 0 ? mirrored : mainPipeline, 0, CubeIndexCount);
        var far = Draw(WorldTransforms.Compose(new(FarScale), Quaternion.Identity, FarCenter, Matrix4x4.Identity),
            FarTint, mainPipeline, 0, CubeIndexCount);

        List<GpuCubeDraw> draws = phase == CubeCase.FarFirst ? [far, near] : [near, far];
        if (!diagnostics)
            return [.. draws];

        var witness = WorldTransforms.Compose(new(0.36f), Quaternion.Identity,
            BackWitness + Vector3.UnitZ * 0.36f, Matrix4x4.Identity);
        draws.Add(Draw(witness, Vector3.One, mainPipeline, BackIndex, FaceIndexCount));

        // Inverse view rotation places the marker square parallel to the image plane.
        var markerBasis = Matrix4x4.Transpose(view);
        markerBasis.M14 = markerBasis.M24 = markerBasis.M34 = 0;
        var focusDirection = Vector3.Normalize(pose.Eye - pose.Center);
        for (var index = 0; index < Points.Length; index++)
        {
            var depth = Vector3.Dot(pose.Eye - Points[index], focusDirection);
            var marker = Matrix4x4.CreateScale(3 * depth / target.Height) * markerBasis *
                Matrix4x4.CreateTranslation(Points[index]);
            draws.Add(Draw(marker, MarkerColors[index], mainPipeline, CubeIndexCount, FaceIndexCount));
        }
        return [.. draws];

        GpuCubeDraw Draw(Matrix4x4 world, Vector3 tint, nint pipeline, uint first, uint count) =>
            new(pipeline, UploadMatrix(world * viewProjection, tint), first, count);
    }

    // CPU row i is column i of the equivalent matrix acting on shader column vectors.
    internal static GpuCubeUniform UploadMatrix(Matrix4x4 matrix, Vector3 tint) =>
        new(new(matrix.M11, matrix.M12, matrix.M13, matrix.M14),
            new(matrix.M21, matrix.M22, matrix.M23, matrix.M24),
            new(matrix.M31, matrix.M32, matrix.M33, matrix.M34),
            new(matrix.M41, matrix.M42, matrix.M43, matrix.M44), new(tint, 1));
}
