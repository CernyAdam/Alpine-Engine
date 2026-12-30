using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed record HillsideTerrain(GpuMaterialVertex[] Vertices, ushort[] Indices, Vector3 Min, Vector3 Max)
{
    internal const uint Seed = 0xA17E10;
    internal const int Columns = 41, Rows = 40;
    internal const float Spacing = .6f, X0 = -12, Z0 = -10.2f;

    internal static float Height(float x, float z, uint seed = Seed)
    {
        var phase = (seed % 1024) * (MathF.Tau / 1024);
        var dx = x - 5;
        var dz = z - 7;
        return .16f * (z + 2) + .88f * MathF.Sin(.30f * x + phase) * MathF.Sin(.31f * (z + 3)) +
            .43f * MathF.Cos(.48f * z - .25f * x + phase) + 1.15f * MathF.Exp(-dx * dx / 26 - dz * dz / 32);
    }

    internal static HillsideTerrain Build(uint seed = Seed)
    {
        var vertices = new GpuMaterialVertex[Columns * Rows];
        var indices = new ushort[(Columns - 1) * (Rows - 1) * 6];
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        var next = 0;
        for (var row = 0; row < Rows; row++)
        for (var column = 0; column < Columns; column++)
        {
            var x = X0 + column * Spacing;
            var z = Z0 + row * Spacing;
            var position = new Vector3(x, Height(x, z, seed), z);
            const float step = .01f;
            var dx = (Height(x + step, z, seed) - Height(x - step, z, seed)) / (2 * step);
            var dz = (Height(x, z + step, seed) - Height(x, z - step, seed)) / (2 * step);
            var index = row * Columns + column;
            vertices[index] = new(position, Vector3.Normalize(new(-dx, 1, -dz)),
                new(Vector3.Normalize(new(1, dx, 0)), -1), new((x - X0) / 2, (z - Z0) / 2));
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
            if (column < Columns - 1 && row < Rows - 1)
            {
                indices[next++] = (ushort)index;
                indices[next++] = (ushort)(index + Columns);
                indices[next++] = (ushort)(index + 1);
                indices[next++] = (ushort)(index + 1);
                indices[next++] = (ushort)(index + Columns);
                indices[next++] = (ushort)(index + Columns + 1);
            }
        }
        return new(vertices, indices, min, max);
    }
}

internal readonly record struct HillsideCamera(Vector3 Eye, Vector3 Center, float Span, Vector3 Up)
{
    internal Matrix4x4 Matrix(GpuTriangleTarget target) => Matrix4x4.CreateLookAt(Eye, Center, Up) *
        Matrix4x4.CreateOrthographic(Span * target.Width / target.Height, Span, OrbitPose.Near, OrbitPose.Far);

    internal Vector3 TowardEye => Vector3.Normalize(Eye - Center);
}

internal enum HillsideMode { Preview, Capture, Stress }

internal readonly record struct HillsideMarker(string Name, long Tick, HillsideCamera Camera, bool Reverse = false, bool DepthControl = false);
internal readonly record struct HillsideProp(int Id, Vector3 Center, float HalfSize, Vector4 Tint)
{
    internal GpuMaterialInstance Gpu => new(new(Center, HalfSize), Tint);
}

internal readonly record struct HillsideBatch(int OffsetBytes, int Count, int FirstId, int LastId);

internal sealed record HillsideStream(HillsideProp[] Visible, GpuMaterialInstance[] Records, HillsideBatch[] Batches)
{
    internal static HillsideStream Pack(HillsideProp[] candidates, Matrix4x4 viewProjection, bool reverse, int limit)
    {
        if (limit is < 1 or > HillsideScene.StressBatchLimit)
            throw new ArgumentOutOfRangeException(nameof(limit));
        var visible = candidates.Where(prop => InView(prop, viewProjection)).ToArray();
        if (reverse)
            Array.Reverse(visible);
        if (visible.Length == 0)
            return new([], [], []);

        // Keep a poison record at index zero to prove the first byte offset is honored.
        var records = new GpuMaterialInstance[visible.Length + 1];
        records[0] = new(new(256, 256, 256, 1), new(1, 0, 1, 1));
        for (var index = 0; index < visible.Length; index++)
            records[index + 1] = visible[index].Gpu;
        var batches = new HillsideBatch[(visible.Length + limit - 1) / limit];
        for (var batch = 0; batch < batches.Length; batch++)
        {
            var first = batch * limit;
            var count = Math.Min(limit, visible.Length - first);
            batches[batch] = new((first + 1) * GpuMaterialInstance.Stride, count,
                visible[first].Id, visible[first + count - 1].Id);
        }

        return new(visible, records, batches);
    }

    private static bool InView(HillsideProp prop, Matrix4x4 m)
    {
        // Orthographic scene cameras let us conservatively clip the whole cube bounds.
        var point = Vector3.Transform(prop.Center, m);
        var extents = prop.HalfSize * new Vector3(
            MathF.Abs(m.M11) + MathF.Abs(m.M21) + MathF.Abs(m.M31),
            MathF.Abs(m.M12) + MathF.Abs(m.M22) + MathF.Abs(m.M32),
            MathF.Abs(m.M13) + MathF.Abs(m.M23) + MathF.Abs(m.M33));
        return MathF.Abs(point.X) <= 1 + extents.X && MathF.Abs(point.Y) <= 1 + extents.Y &&
            point.Z >= -extents.Z && point.Z <= 1 + extents.Z;
    }
}

internal static class HillsideScene
{
    internal const int SmallBatchLimit = 4, StressBatchLimit = 256, StressCount = 10_000;
    internal const int SmallVisible = 9;
    internal static readonly GpuTriangleTarget Target = CubeFixture.Target(960, 544);
    internal static readonly GpuTriangleTarget StressTarget = CubeFixture.Target(1024, 1024);
    internal static readonly HillsideCamera Front = new(new(.25f, 7.1f, -11), new(.25f, 2.45f, 3), 9.5f, Vector3.UnitY);
    internal static readonly HillsideCamera High = new(new(-1.6f, 8.6f, -11), Front.Center, 10.1f, Vector3.UnitY);
    internal static readonly HillsideCamera Overhead = new(new(0, 26, 0), Vector3.Zero, 21, Vector3.UnitZ);
    internal static readonly HillsideMarker[] Markers =
    [
        new("fixed-front", 0, Front),
        new("fixed-reordered", 0, Front, Reverse: true),
        new("fixed-moving", 16, Front, Reverse: true),
        new("fixed-high", 0, High),
        new("fixed-depth-control", 0, Front, DepthControl: true),
        new("orbit-east", 16, Orbit(16)),
        new("orbit-center", 32, Orbit(32), Reverse: true),
        new("orbit-west", 48, Orbit(48))
    ];
    internal static readonly HillsideMarker StressMarker = new("stress-grid", 0, Overhead);
    internal static readonly int[] StressWitnessIds = [0, 1, 255, 256, 257, 511, 512, 8191, 8192, 9984, 9999];
    internal static readonly Vector3 ChairSite = new(-2.6f, HillsideTerrain.Height(-2.6f, 1.1f) + .12f, 1.1f);
    internal static readonly Vector3 Foreground = new(1.7f, HillsideTerrain.Height(1.7f, -3.2f) + .52f, -3.2f);
    internal const float ForegroundHalfSize = .56f;
    internal const float HiddenHalfSize = .22f;
    internal static readonly Vector4 Snow = new(.54f, .69f, .8f, 1);
    internal static readonly Vector4 ForegroundTint = new(.94f, .33f, .055f, 1);
    internal static readonly Vector4 HiddenTint = new(.02f, .95f, .95f, 1);
    internal static readonly Vector4 Cap = new(.72f, .82f, .91f, 1);
    private static readonly float[] SmallX = [-6.7f, -5.15f, -.65f, .78f, 2.12f, 3.48f, 4.82f, 6.15f, 7.35f];
    private static readonly Vector4[] Tints =
    [
        new(.9f,.06f,.06f,1), new(.04f,.68f,.89f,1), new(.3f,.04f,.98f,1),
        new(.9f,.8f,.035f,1), new(.06f,.85f,.08f,1), new(.86f,.05f,.52f,1),
        new(.055f,.24f,.95f,1), new(.95f,.48f,.05f,1), new(.08f,.75f,.49f,1)
    ];

    internal static HillsideCamera Orbit(long tick)
    {
        var phase = (tick % 64) * (MathF.Tau / 64);
        var yaw = .17f * MathF.Sin(phase);
        var eye = Front.Center + new Vector3(14 * MathF.Sin(yaw), 4.65f + .45f * MathF.Sin(phase * 2),
            -14 * MathF.Cos(yaw));
        return Front with { Eye = eye };
    }

    internal static HillsideProp[] SmallProps(long tick)
    {
        var props = new HillsideProp[SmallVisible + 1];
        var phase = (tick % 96) * (MathF.Tau / 96);
        for (var id = 0; id < SmallVisible; id++)
        {
            var x = SmallX[id] + .24f * MathF.Sin(phase + id * .8f);
            var z = 2.7f + (id % 3) * .78f + .32f * MathF.Cos(phase + id);
            var half = .37f + (id % 3) * .04f;
            var y = HillsideTerrain.Height(x, z) + half + .12f + .10f * MathF.Sin(phase + id * .9f);
            props[id] = new(id, new(x, y, z), half, Tints[id]);
        }
        props[^1] = new(SmallVisible, new(80, 0, 0), .4f, Vector4.One);
        return props;
    }

    internal static HillsideProp[] StressProps()
    {
        var result = new HillsideProp[StressCount];
        for (var id = 0; id < result.Length; id++)
        {
            var x = (id % 100 - 49.5f) * .2f;
            var z = (id / 100 - 49.5f) * .2f;
            result[id] = new(id, new(x, 0, z), .066f, StressTint(id));
        }
        return result;
    }

    internal static Vector4 StressTint(int id)
    {
        var witness = Array.IndexOf(StressWitnessIds, id);
        return witness < 0 ? new(.12f, .19f, .26f, 1) : Tints[witness % Tints.Length];
    }

    internal static Vector3 Witness(HillsideMarker marker) =>
        Foreground + marker.Camera.TowardEye * (marker.DepthControl ? 2.2f : -2.2f);

    internal static Matrix4x4 ChairWorld(ChairAsset chair, long tick) => ChairPose.At(chair, tick, mirror: false).Body *
        Matrix4x4.CreateTranslation(-1.13f, 0, 0) * Matrix4x4.CreateScale(1.4f) * Matrix4x4.CreateTranslation(ChairSite);
}
