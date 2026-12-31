using System.Numerics;
using Alpine.CarrierSample;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal static class CarrierImageEvidence
{
    internal const double SocketTolerancePixels = .85;
    private const int SocketSearchRadius = 9;

    internal static (CarrierSocketImage[] Sockets, MaterialSample[] Fabric, int InkPixels) Measure(
        CarrierMarkerResult marker, HillsideCamera camera, GpuTriangleTarget target, byte[] rgba)
    {
        var sockets = new List<CarrierSocketImage>();
        var fabric = new List<MaterialSample>();
        var inkPixels = 0;
        for (var index = 0; index < rgba.Length; index += 4)
            if (IsInk(rgba, index))
                inkPixels++;

        var back = Vector3.Normalize(camera.Eye - camera.Center);
        var right = Vector3.Normalize(Vector3.Cross(camera.Up, back));
        var up = Vector3.Cross(back, right);
        var pixelsPerMeter = target.Height / (double)camera.Span;
        var fabricColor = new[] { 224, 86, 45 }.Select(MaterialEvidence.Decode).ToArray();
        double[][] expectedTints = [[1, 1, 1], [.66, .82, 1], [1, .78, .62]];

        foreach (var pose in marker.Poses)
        {
            if (pose.ExpectedSocket is { } grip)
            {
                var expected = Project(grip);
                var sumX = 0d;
                var sumY = 0d;
                var count = 0;
                for (var y = Math.Max(0, (int)expected.Y - SocketSearchRadius);
                    y <= Math.Min(target.Height - 1, (int)expected.Y + SocketSearchRadius); y++)
                for (var x = Math.Max(0, (int)expected.X - SocketSearchRadius);
                    x <= Math.Min(target.Width - 1, (int)expected.X + SocketSearchRadius); x++)
                {
                    if (!IsInk(rgba, (y * target.Width + x) * 4))
                        continue;
                    sumX += x + .5;
                    sumY += y + .5;
                    count++;
                }
                InputPoint? observed = count == 0 ? null : new(sumX / count, sumY / count);
                double? error = observed is { } point ? double.Hypot(point.X - expected.X, point.Y - expected.Y) : null;
                sockets.Add(new(pose.Carrier, pose.Rider!.Value, expected, observed, count, error,
                    count >= 40 && error <= SocketTolerancePixels));
            }

            // Same top-left front fabric swatch and light reference as A03, scaled and translated.
            var tint = expectedTints[fabric.Count];
            var color = fabricColor.Zip(tint, (channel, factor) => channel * factor).ToArray();
            var lit = MaterialEvidence.LitReference(ChairEvidence.MappedNormal(0, false), color, 0, .875, 1, null,
                (3 / Math.Sqrt(29), 2 / Math.Sqrt(29), -4 / Math.Sqrt(29)), (back.X, back.Y, back.Z));
            var body = pose.ExpectedBody;
            var sample = Project(new(body.X + .36f * CarrierReference.Scale,
                body.Y + .64f * CarrierReference.Scale, body.Z + .25f * CarrierReference.Scale));
            var px = (int)Math.Floor(sample.X);
            var py = (int)Math.Floor(sample.Y);
            var actual = Array.ConvertAll(rgba.AsSpan((py * target.Width + px) * 4, 4).ToArray(), value => (int)value);
            fabric.Add(new(pose.Carrier.ToString(), px, py, lit, actual, MaterialEvidence.LitTolerance,
                lit.Zip(actual, (expected, observed) => Math.Abs(expected - observed)).Max()));
        }

        return ([.. sockets], [.. fabric], inkPixels);

        InputPoint Project(CarrierPoint point)
        {
            var relative = new Vector3(point.X, point.Y, point.Z) - camera.Center;
            return new(target.Width / 2d + Vector3.Dot(relative, right) * pixelsPerMeter,
                target.Height / 2d - Vector3.Dot(relative, up) * pixelsPerMeter);
        }
    }

    private static bool IsInk(byte[] rgba, int offset) =>
        rgba[offset] == 255 && rgba[offset + 1] <= 1 && rgba[offset + 2] == 255 && rgba[offset + 3] == 255;
}

internal sealed record CarrierSocketImage(Guid Carrier, Guid Rider, InputPoint Expected, InputPoint? Observed,
    int Pixels, double? ErrorPixels, bool Passed);
