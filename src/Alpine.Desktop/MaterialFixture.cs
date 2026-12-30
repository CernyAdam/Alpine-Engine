using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal enum MaterialView { Unlit, SunRight, SunLeft }
internal enum MaterialExercise { None, FlippedTexture, WrongGamma, CloseDuringUpload }

internal static class MaterialFixture
{
    internal static readonly GpuTriangleTarget Target = CubeFixture.Target(512, 352);
    internal static readonly GpuTriangleTarget CalibrationTarget = CubeFixture.Target(64, 64);
    internal static readonly GpuClearColor Background = new(8f / 255, 16f / 255, 24f / 255, 1);
    internal const int Longitude = 48;
    internal const int Latitude = 24;
    internal const uint QuadIndices = 6;
    internal const uint QuadFront = 0;
    internal const uint QuadBack = 6;
    internal const uint SphereFirst = 12;
    internal static readonly MaterialValues Tinted = MaterialValues.Default with { BaseFactor = new(0.25f, 0.5f, 0.75f, 1) };
    internal static readonly MaterialValues Packed = MaterialValues.Default with
    {
        BaseFactor = new(0.28f, 0.38f, 0.48f, 1), Metallic = 0.8f, Roughness = 0.75f,
        NormalStrength = 0.85f, OcclusionStrength = 0.65f, Emission = new(0.3f, 0.2f, 0.5f)
    };
    internal static readonly GpuMaterialVertex[] Vertices;
    internal static readonly ushort[] Indices;
    private static readonly Matrix4x4 ViewProjection = Matrix4x4.CreateTranslation(0, 0, -250) *
        Matrix4x4.CreateOrthographicOffCenter(0, Target.Width, -Target.Height, 0, 0.1f, 500);

    static MaterialFixture()
    {
        var (vertices, indices) = Sphere(Longitude, Latitude);
        Vertices =
        [
            new(new(-1, 1, 0), Vector3.UnitZ, new(1, 0, 0, -1), new(0, 0)),
            new(new(-1, -1, 0), Vector3.UnitZ, new(1, 0, 0, -1), new(0, 1)),
            new(new(1, -1, 0), Vector3.UnitZ, new(1, 0, 0, -1), new(1, 1)),
            new(new(1, 1, 0), Vector3.UnitZ, new(1, 0, 0, -1), new(1, 0)),
            .. vertices
        ];
        Indices = [0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2, .. indices.Select(index => (ushort)(index + 4))];
    }

    public static (GpuMaterialVertex[] Vertices, ushort[] Indices) Sphere(int longitude, int latitude)
    {
        if (longitude < 3 || latitude < 2 || ((long)longitude + 1) * ((long)latitude + 1) > ushort.MaxValue - 3)
            throw new ArgumentOutOfRangeException(nameof(longitude), "Sphere subdivisions exceed the supported 16-bit layout.");
        var stride = longitude + 1;
        var vertices = new GpuMaterialVertex[stride * (latitude + 1)];
        var indices = new List<ushort>(longitude * (latitude - 1) * 6);
        for (var y = 0; y <= latitude; y++)
        {
            var v = (float)y / latitude;
            var (radius, height) = y == 0 ? (0f, 1f) : y == latitude ? (0f, -1f) : MathF.SinCos(v * MathF.PI);
            for (var x = 0; x <= longitude; x++)
            {
                var u = (float)x / longitude;
                // Both copies of the back seam have exactly the same normal and tangent.
                var (sin, cos) = x == 0 || x == longitude ? (0f, -1f) : MathF.SinCos((u - 0.5f) * MathF.Tau);
                var normal = new Vector3(radius * sin, height, radius * cos);
                var i = y * stride + x;
                vertices[i] = new(normal, normal, new(cos, 0, -sin, -1), new(u, v));
                if (y == latitude || x == longitude)
                    continue;
                if (y != latitude - 1)
                    Add(i, i + stride, i + stride + 1);
                if (y != 0)
                    Add(i, i + stride + 1, i + 1);
            }
        }
        return (vertices, [.. indices]);

        void Add(int first, int second, int third)
        {
            indices.Add((ushort)first);
            indices.Add((ushort)second);
            indices.Add((ushort)third);
        }
    }

    public static GpuMaterialLight Light(MaterialView view)
    {
        var sun = Vector3.Normalize(new Vector3(view == MaterialView.SunLeft ? -3 : 3, 2, 4));
        return new(new(sun, 0.82f), new(0.13f, 0.16f, 0.2f, view == MaterialView.Unlit ? 1 : 0), new(0, 0, 1, 0));
    }

    public static byte[] Calibration(bool flipped)
    {
        const int size = 64;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                ReadOnlySpan<byte> color = (x < size / 2, y < size / 2) switch
                {
                    (true, true) => [194, 55, 100, 255],
                    (false, true) => [24, 179, 128, 255],
                    (true, false) => [75, 103, 219, 255],
                    _ => [210, 155, 38, 64]
                };
                if (x is >= 25 and < 39 && y is >= 25 and < 39)
                    color = [128, 96, 160, 255];
                if (x is >= 46 and < 52 && y is >= 46 and < 53)
                    color = [56, 140, 196, 160];
                if (x is >= 54 and < 62 && y is >= 50 and < 58)
                    color = [210, 155, 38, 0];
                color.CopyTo(pixels.AsSpan((y * size + x) * 4, 4));
            }
        }

        Letter(3, 3, 'T'); Letter(11, 3, 'L');
        Letter(35, 3, 'T'); Letter(43, 3, 'R');
        Letter(3, 35, 'B'); Letter(11, 35, 'L');
        Letter(35, 35, 'B'); Letter(43, 35, 'R');
        if (flipped)
        {
            var rowBytes = size * 4;
            Span<byte> row = stackalloc byte[rowBytes];
            for (var y = 0; y < size / 2; y++)
            {
                var top = pixels.AsSpan(y * rowBytes, rowBytes);
                var bottom = pixels.AsSpan((size - y - 1) * rowBytes, rowBytes);
                top.CopyTo(row);
                bottom.CopyTo(top);
                row.CopyTo(bottom);
            }
        }

        return pixels;

        void Letter(int left, int top, char glyph)
        {
            ReadOnlySpan<byte> rows = glyph switch
            {
                'T' => [7, 2, 2, 2, 2],
                'L' => [4, 4, 4, 4, 7],
                'B' => [6, 5, 6, 5, 6],
                'R' => [6, 5, 6, 5, 5],
                _ => throw new ArgumentOutOfRangeException(nameof(glyph))
            };
            for (var y = 0; y < rows.Length; y++)
                for (var x = 0; x < 3; x++)
                    if ((rows[y] & (4 >> x)) != 0)
                        for (var dy = 0; dy < 2; dy++)
                            for (var dx = 0; dx < 2; dx++)
                                pixels.AsSpan(((top + 2 * y + dy) * size + left + 2 * x + dx) * 4, 4).Fill(255);
        }
    }

    public static GpuTextureData CalibrationTexture(byte[] pixels)
    {
        // The authored second level has a distinctive color so using mip 0 cannot pass its witness.
        var lower = new byte[32 * 32 * 4];
        ReadOnlySpan<byte> mipColor = [35, 206, 151, 255];
        for (var i = 0; i < lower.Length; i += 4)
            mipColor.CopyTo(lower.AsSpan(i));
        return new(64, 64, GpuTextureEncoding.Srgb, new(0, 64, 64, 256, pixels), new(1, 32, 32, 128, lower));
    }

    public static Matrix4x4 Quad(int x, int y, int width, int height) =>
        Matrix4x4.CreateScale(width * 0.5f, height * 0.5f, 1) *
        Matrix4x4.CreateTranslation(x + width * 0.5f, -y - height * 0.5f, 0);

    public static Matrix4x4 SphereWorld => Matrix4x4.CreateScale(94) * Matrix4x4.CreateTranslation(356, -130, 0);

    public static GpuMaterialTransform Transform(Matrix4x4 world) => Transform(world, ViewProjection);

    public static GpuMaterialTransform Transform(Matrix4x4 world, Matrix4x4 viewProjection)
    {
        if (!Matrix4x4.Invert(world, out var inverse))
            throw new ArgumentException("The material transform must be invertible.", nameof(world));
        var n = Matrix4x4.Transpose(inverse);
        var c = CubeFixture.UploadMatrix(world * viewProjection, Vector3.One);
        return new(c.Column0, c.Column1, c.Column2, c.Column3,
            new(n.M11, n.M12, n.M13, 0), new(n.M21, n.M22, n.M23, 0), new(n.M31, n.M32, n.M33, 0),
            new(world.M11, world.M12, world.M13, world.GetDeterminant() < 0 ? -1 : 1),
            new(world.M21, world.M22, world.M23, 0), new(world.M31, world.M32, world.M33, 0));
    }
}
