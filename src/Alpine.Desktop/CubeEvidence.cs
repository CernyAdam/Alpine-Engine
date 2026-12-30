using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal static class CubeEvidence
{
    internal const double CpuTolerancePixels = 0.001;
    internal const double GpuTolerancePixels = 0.72;
    internal const double RayToleranceMeters = 0.00005;
    internal const int ColorTolerance = 2;

    private static readonly int[] Clear = [8, 16, 24, 255];
    private static readonly int[] Red = [223, 32, 64, 255];
    private static readonly int[] Green = [32, 223, 64, 255];
    private static readonly int[] Purple = [191, 64, 223, 255];
    private static readonly int[] Blue = [32, 96, 255, 255];
    private static readonly int[] Orange = [255, 128, 32, 255];
    private static readonly int[][] MarkerColors = [[255, 0, 255, 255], [255, 255, 255, 255], [0, 255, 255, 255]];

    // Scalar, double-precision reference for Eye (4,3,7), target origin and tan(fov/2) = 1/2.
    // These camera basis vectors are derived directly from the fixed eye, without System.Numerics matrices.
    internal static InputPoint Reference(Vector3 point, GpuTriangleTarget target)
    {
        var x = (7d * point.X - 4d * point.Z) / Math.Sqrt(65);
        var y = (-12d * point.X + 65d * point.Y - 21d * point.Z) / Math.Sqrt(4810);
        var depth = (74d - 4d * point.X - 3d * point.Y - 7d * point.Z) / Math.Sqrt(74);
        return new(target.Width / 2d + target.Height * x / depth, target.Height / 2d - target.Height * y / depth);
    }

    internal static double ReferenceRayMiss(PickRay pick, GpuTriangleTarget target, PixelViewport display, InputPoint source)
    {
        // The inverse reference ray passes through the center of the selected source texel.
        var column = SourceIndex(source.X, target.Width, display.Width);
        var row = SourceIndex(source.Y, target.Height, display.Height);
        var x = (column + 0.5 - target.Width / 2d) / target.Height;
        var y = (target.Height / 2d - row - 0.5) / target.Height;
        var right = new Vector3(7, 0, -4) / MathF.Sqrt(65);
        var up = new Vector3(-12, 65, -21) / MathF.Sqrt(4810);
        var forward = -new Vector3(4, 3, 7) / MathF.Sqrt(74);
        var expected = forward + (float)x * right + (float)y * up;
        var expectedNear = OrbitPose.Fixed.Eye + OrbitPose.Near * expected;
        var expectedPoint = OrbitPose.Fixed.Eye + 8 * expected;
        var viewRate = Vector3.Dot(pick.Direction, forward);
        if (!(viewRate > 0))
            return double.PositiveInfinity;
        var measuredPoint = pick.Origin + pick.Direction * ((8 - OrbitPose.Near) / viewRate);
        return Math.Max(Vector3.Distance(expectedNear, pick.Origin), Vector3.Distance(expectedPoint, measuredPoint));

        static int SourceIndex(double coordinate, int texels, int displayPixels)
        {
            var destinationPixel = (int)(coordinate / texels * displayPixels);
            return (int)((2L * destinationPixel + 1) * texels / (2L * displayPixels));
        }
    }

    internal static CubePassEvidence Compare(CubeCase phase, CubeViewport viewport, byte[] rgba)
    {
        var target = viewport.Target;
        var checks = new List<CubeSwatch>();
        var markers = new List<CubePointEvidence>();
        if (phase != CubeCase.Control)
        {
            Check("+Z", Vector3.UnitZ, Red);
            Check("+X", Vector3.UnitX, phase == CubeCase.Mirrored ? Purple : Green);
            Check("+Y", Vector3.UnitY, Blue);
        }
        Check("overlap", Vector3.Zero, phase == CubeCase.Control ? [112, 16, 32, 255] : Red);
        Check("back-face-witness", CubeFixture.BackWitness, phase == CubeCase.Control ? Orange : Clear);

        for (var index = 0; index < CubeFixture.Points.Length; index++)
        {
            var point = CubeFixture.Points[index];
            var expected = Reference(point, target);
            var cpu = viewport.Project(point);
            var gpu = Marker(expected, MarkerColors[index]);
            var logical = viewport.ToLogical(expected);
            var pick = viewport.Pick(logical, viewport.Revision);
            var staleRejected = viewport.Pick(logical, viewport.Revision - 1) is null;
            var cpuError = Distance(expected, cpu);
            var gpuError = Distance(expected, gpu);
            var rayError = pick is { } ray ? ReferenceRayMiss(ray, target, viewport.Display, expected) : (double?)null;
            if (rayError is { } error && !double.IsFinite(error))
                rayError = null;
            markers.Add(new(index + 1, expected, cpu, gpu, logical, cpuError, gpuError, rayError, staleRejected,
                cpuError <= CpuTolerancePixels && gpuError <= GpuTolerancePixels &&
                rayError <= RayToleranceMeters && staleRejected));
        }

        return new(target.Width, target.Height, viewport.Display, viewport.Revision, checks.ToArray(), markers.ToArray(),
            checks.All(check => check.Passed) && markers.All(marker => marker.Passed));

        void Check(string name, Vector3 point, int[] expected)
        {
            var reference = Reference(point, target);
            var x = (int)Math.Floor(reference.X);
            var y = (int)Math.Floor(reference.Y);
            var actual = x >= 0 && x < target.Width && y >= 0 && y < target.Height
                ? Array.ConvertAll(rgba.AsSpan((y * target.Width + x) * 4, 4).ToArray(), value => (int)value) : [];
            checks.Add(new(name, x, y, expected, actual,
                actual.Length == 4 && expected.Zip(actual, (a, b) => Math.Abs(a - b)).Max() <= ColorTolerance));
        }

        InputPoint? Marker(InputPoint center, int[] expected)
        {
            var totalX = 0d;
            var totalY = 0d;
            var count = 0;
            var centerX = (int)Math.Floor(center.X);
            var centerY = (int)Math.Floor(center.Y);
            for (var y = Math.Max(0, centerY - 5); y <= Math.Min(target.Height - 1, centerY + 5); y++)
            for (var x = Math.Max(0, centerX - 5); x <= Math.Min(target.Width - 1, centerX + 5); x++)
            {
                var offset = (y * target.Width + x) * 4;
                if (Math.Abs(rgba[offset] - expected[0]) > ColorTolerance ||
                    Math.Abs(rgba[offset + 1] - expected[1]) > ColorTolerance ||
                    Math.Abs(rgba[offset + 2] - expected[2]) > ColorTolerance ||
                    Math.Abs(rgba[offset + 3] - expected[3]) > ColorTolerance)
                    continue;
                totalX += x + 0.5;
                totalY += y + 0.5;
                count++;
            }
            return count == 0 ? null : new(totalX / count, totalY / count);
        }
    }

    private static double? Distance(InputPoint reference, InputPoint? observed) =>
        observed is { } point ? double.Hypot(point.X - reference.X, point.Y - reference.Y) : null;
}

internal sealed record CubeSwatch(string Name, int X, int Y, int[] Expected, int[] Actual, bool Passed);
internal sealed record CubePointEvidence(int Point, InputPoint Reference, InputPoint? Cpu, InputPoint? Gpu,
    InputPoint LogicalPick, double? CpuErrorPixels, double? GpuErrorPixels, double? RayErrorMeters, bool StaleRejected, bool Passed);
internal sealed record CubePassEvidence(int Width, int Height, PixelViewport Display, long Revision,
    CubeSwatch[] Swatches, CubePointEvidence[] Points, bool Passed);
