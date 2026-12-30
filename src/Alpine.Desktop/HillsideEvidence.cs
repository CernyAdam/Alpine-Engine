using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal static class HillsideEvidence
{
    internal static MaterialSample[] Measure(HillsideMarker marker, GpuTriangleTarget target, byte[] rgba,
        HillsideTerrain? terrain)
    {
        var samples = new List<MaterialSample>();
        var camera = marker.Camera;
        var view = camera.Matrix(target);
        var towardEye = camera.TowardEye;
        var light = ChairPose.Light;
        var sun = ((double)light.Sun.X, (double)light.Sun.Y, (double)light.Sun.Z);

        if (terrain is null)
        {
            // Derive positions from the row-major grid IDs, without looking up packed stream offsets.
            foreach (var id in HillsideScene.StressWitnessIds)
            {
                var point = new Vector3((id % 100 - 49.5f) * .2f, .066f, (id / 100 - 49.5f) * .2f);
                Sample($"instance-{id:D5}-cap", point, Lit(Vector3.UnitY, HillsideScene.StressTint(id) * HillsideScene.Cap));
            }
        }
        else
        {
            Region("sky", 475, 10, [8, 16, 24, 255], 0);
            Ground("snow-lower", 8, 17);
            Ground("snow-upper", 24, 32);
            Ground("snow-ridge", 29, 28);

            foreach (var prop in HillsideScene.SmallProps(marker.Tick).Take(HillsideScene.SmallVisible))
                Sample($"instance-{prop.Id:D2}-cap", prop.Center + Vector3.UnitY * prop.HalfSize,
                    Lit(Vector3.UnitY, prop.Tint * HillsideScene.Cap));

            Fabric("chair-fabric-warm", .36, [224, 86, 45]);
            Fabric("chair-fabric-cool", -.36, [34, 144, 151]);

            var eyeSide = marker.DepthControl ? HillsideScene.Witness(marker) : HillsideScene.Foreground;
            var expectedTint = marker.DepthControl ? HillsideScene.HiddenTint : HillsideScene.ForegroundTint;
            // Each camera looks mostly along +Z. This ray enters either box through its -Z face.
            Sample(marker.DepthControl ? "cyan-witness-in-front" : "foreground-occludes-cyan",
                eyeSide, Lit(-Vector3.UnitZ, expectedTint));
        }

        return [.. samples];

        void Ground(string name, int column, int row)
        {
            var a = row * HillsideTerrain.Columns + column;
            var b = a + 1;
            var c = a + HillsideTerrain.Columns;
            var vertices = terrain!.Vertices;
            var point = (vertices[a].Position + vertices[b].Position + vertices[c].Position) / 3;
            var normal = Vector3.Normalize(vertices[a].Normal + vertices[b].Normal + vertices[c].Normal);
            Sample(name, point, Lit(normal, HillsideScene.Snow), 6);
        }

        void Fabric(string name, double x, int[] rgb)
        {
            var world = ChairEvidence.World(new(x - .25, 1.015, .375), marker.Tick, mirror: false);
            var position = HillsideScene.ChairSite + 1.4f * new Vector3((float)(world.X - 1.13), (float)world.Y, (float)world.Z);
            var expected = MaterialEvidence.LitReference(ChairEvidence.MappedNormal(marker.Tick, mirror: false),
                rgb.Select(MaterialEvidence.Decode).ToArray(), 0, .875, 1, null, sun, View());
            Sample(name, position, expected);
        }

        int[] Lit(Vector3 normal, Vector4 color) => MaterialEvidence.LitReference((normal.X, normal.Y, normal.Z),
            [color.X, color.Y, color.Z], 0, 1, 1, null, sun, View());

        (double, double, double) View() => (towardEye.X, towardEye.Y, towardEye.Z);

        void Sample(string name, Vector3 point, int[] expected, int tolerance = MaterialEvidence.LitTolerance)
        {
            var clip = Vector3.Transform(point, view);
            var x = (int)MathF.Floor((1 + clip.X) * target.Width / 2);
            var y = (int)MathF.Floor((1 - clip.Y) * target.Height / 2);
            Region(name, x, y, expected, tolerance);
        }

        void Region(string name, int x, int y, int[] expected, int tolerance)
        {
            if (x < 1 || y < 1 || x >= target.Width - 1 || y >= target.Height - 1)
            {
                samples.Add(new(name, x, y, expected, [], tolerance, 255));
                return;
            }

            var actual = Array.ConvertAll(rgba.AsSpan((y * target.Width + x) * 4, 4).ToArray(), value => (int)value);
            var error = 0;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
            for (var channel = 0; channel < 4; channel++)
                error = Math.Max(error, Math.Abs(expected[channel] - rgba[((y + dy) * target.Width + x + dx) * 4 + channel]));
            samples.Add(new(name, x, y, expected, actual, tolerance, error));
        }
    }
}
