using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal static class ChairEvidence
{
    internal const double WorldTolerance = .00001, ProjectionTolerance = .001, MarkerTolerance = .72;

    // Authored rest-world coordinates in meters, independently rotated, scaled and projected.
    // The oracle never reads vertex bytes, matrices, material bindings or pixels to select references.
    internal static ChairPoint World(ChairPoint rest, long tick, bool mirror)
    {
        var (s, c) = Math.SinCos(tick * Math.PI / 180);
        var x = c * rest.X + s * rest.Z;
        var z = -s * rest.X + c * rest.Z;
        return mirror ? new(-1.13 - 1.15 * x, .9 * rest.Y, .72 * z) : new(1.13 + x, rest.Y, z);
    }

    internal static InputPoint Project(ChairPoint p, GpuTriangleTarget target)
    {
        var pixels = target.Height / 2.9;
        var up = (p.Y - 1.2 + .2 * p.Z) / Math.Sqrt(1.04);
        return new(target.Width / 2d - pixels * p.X, target.Height / 2d - pixels * up);
    }

    public static ChairMeasurement Measure(ChairAsset asset, long tick, GpuTriangleTarget target, byte[] rgba,
        string file, bool wrongAnchor, TriangleFrameId frame)
    {
        var anchors = new List<ChairAnchor>();
        var swatches = new List<MaterialSample>();
        foreach (var mirror in new[] { false, true })
        {
            var instance = mirror ? "mirror" : "chair";
            var pose = ChairPose.At(asset, tick, mirror);
            Anchor("Body", new(-.25, .375, .125), pose.Body.Translation, [0, 255, 255, 255]);
            Anchor("Grip", new(wrongAnchor ? -.29 : -.375, 2.25, .4375), pose.Grip.Translation, [255, 0, 255, 255]);

            var normal = MappedNormal(tick, mirror);
            Fabric("topLeft-occludesGreen", .36, .64, [224, 86, 45]);
            Fabric("topRight", -.36, .64, [34, 144, 151]);
            Fabric("bottomLeft", .36, .34, [49, 62, 119]);
            Fabric("bottomRight", -.36, .34, [239, 191, 81]);
            Sample("alloyUpright", -.125, 1.45, [.375, .4375, .5], .75, .375);

            void Anchor(string name, ChairPoint rest, Vector3 observed, byte[] ink)
            {
                var world = World(rest, tick, mirror);
                var reference = Project(world, target);
                var clip = Vector4.Transform(new Vector4(observed, 1), ChairPose.Camera(target));
                var cpu = new InputPoint((1d + clip.X / clip.W) * target.Width / 2, (1d - clip.Y / clip.W) * target.Height / 2);
                // Find the whole glyph on this instance's half, including misplaced glyphs.
                var sx = 0d;
                var sy = 0d;
                var count = 0;
                for (var y = 0; y < target.Height; y++)
                for (var x = mirror ? target.Width / 2 : 0; x < (mirror ? target.Width : target.Width / 2); x++)
                {
                    if (!rgba.AsSpan((y * target.Width + x) * 4, 4).SequenceEqual(ink))
                        continue;
                    sx += x + .5;
                    sy += y + .5;
                    count++;
                }
                InputPoint? gpu = count == 0 ? null : new(sx / count, sy / count);
                var worldError = Math.Sqrt(Math.Pow(world.X - observed.X, 2) + Math.Pow(world.Y - observed.Y, 2) +
                    Math.Pow(world.Z - observed.Z, 2));
                var cpuError = Distance(reference, cpu);
                var gpuError = gpu is { } point ? Distance(reference, point) : (double?)null;
                anchors.Add(new(instance, name, world, new(observed.X, observed.Y, observed.Z), reference, cpu, gpu,
                    count, worldError, cpuError, gpuError, worldError <= WorldTolerance && cpuError <= ProjectionTolerance &&
                    count == 36 && gpuError <= MarkerTolerance));
            }

            void Fabric(string name, double x, double y, int[] color) =>
                Sample(name, x, y, color.Select(MaterialEvidence.Decode).ToArray(), 0, .875);

            void Sample(string name, double x, double y, double[] color, double metal, double rough)
            {
                var pixel = Project(World(new(x - .25, y + .375, .375), tick, mirror), target);
                var px = (int)Math.Floor(pixel.X);
                var py = (int)Math.Floor(pixel.Y);
                var expected = MaterialEvidence.LitReference(normal, color, metal, rough, 1, null,
                    (3 / Math.Sqrt(29), 2 / Math.Sqrt(29), -4 / Math.Sqrt(29)), (0, 1 / Math.Sqrt(26), -5 / Math.Sqrt(26)));
                var actual = Array.ConvertAll(rgba.AsSpan((py * target.Width + px) * 4, 4).ToArray(), value => (int)value);
                swatches.Add(new(instance + "/" + name, px, py, expected, actual, MaterialEvidence.LitTolerance,
                    expected.Zip(actual, (a, b) => Math.Abs(a - b)).Max()));
            }
        }

        return new(tick, target.Width, target.Height, file, frame, anchors.ToArray(), swatches.ToArray(),
            anchors.All(a => a.Passed) && swatches.All(s => s.MaxError <= s.Tolerance));
    }

    private static double Distance(InputPoint a, InputPoint b) => double.Hypot(a.X - b.X, a.Y - b.Y);

    internal static (double, double, double) MappedNormal(long tick, bool mirror)
    {
        var (s, c) = Math.SinCos(tick * Math.PI / 180);
        var sx = mirror ? -1.15 : 1;
        var sz = mirror ? .72 : 1;
        var nx = -s / sx;
        var nz = -c / sz;
        var tx = -c * sx;
        var tz = s * sz;
        var n = double.Hypot(nx, nz);
        var t = double.Hypot(tx, tz);
        // Authored T points left along the front face. Increasing V always points down.
        const double tilt = 1d / 255;
        var length = Math.Sqrt(1 + 2 * tilt * tilt);
        return ((nx / n + tilt * tx / t) / length, -tilt / length, (nz / n + tilt * tz / t) / length);
    }
}

internal sealed record ChairPoint(double X, double Y, double Z);
internal sealed record ChairAnchor(string Instance, string Name, ChairPoint ExpectedWorld, ChairPoint CpuWorld,
    InputPoint ReferencePixel, InputPoint CpuPixel, InputPoint? GpuCentroid, int MarkerPixels,
    double WorldErrorMeters, double CpuErrorPixels, double? GpuErrorPixels, bool Passed);
internal sealed record ChairMeasurement(long Tick, int Width, int Height, string Image, TriangleFrameId Frame,
    ChairAnchor[] Anchors, MaterialSample[] Swatches, bool Passed);
