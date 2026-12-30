using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal static class MaterialEvidence
{
    internal const int FlatTolerance = 2;
    internal const int LitTolerance = 4;
    private static readonly int[] Clear = [8, 16, 24, 255];
    private static readonly int[] Mid = [128, 96, 160, 255];

    public static MaterialSample[] Compare(MaterialView view, byte[] rgba, bool wrongGamma)
    {
        if (rgba.Length != MaterialFixture.Target.Width * MaterialFixture.Target.Height * 4)
            throw new ArgumentException("Expected a complete RGBA8 material capture.", nameof(rgba));

        if (view == MaterialView.Unlit)
        {
            return
            [
                Sample("topLeft", 81, 81, [194, 55, 100, 255]),
                Sample("topRight", 184, 81, [24, 179, 128, 255]),
                Sample("bottomLeft", 81, 184, [75, 103, 219, 255]),
                Sample("bottomRightCutout", 183, 183, Clear),
                Sample("transparentTexel", 195, 188, Clear),
                Sample("linearAlphaAboveCutoff", 170, 170, [56, 140, 196, 255]),
                Sample("cornerLabel", 34, 34, [255, 255, 255, 255]),
                Sample("midtone", 120, 120, wrongGamma ? [55, 30, 90, 255] : Mid),
                Sample("opaqueIgnoresAlpha", 76, 294, [210, 155, 38, 255]),
                Sample("factorBelowCutoff", 109, 263, Clear),
                Sample("culledBack", 190, 275, Clear),
                Sample("twoSidedBack", 250, 275, [137, 188, 225, 255]),
                Sample("linearBaseFactor", 308, 275, [137, 188, 225, 255]),
                Sample("authoredMip1", 431, 273, [35, 206, 151, 255]),
                Sample("sphereMidtone", 320, 121, Mid)
            ];
        }

        return
        [
            Sphere("sphereLeftEdge", 273, 121, [194, 55, 100, 255]),
            Sphere("sphereLeftMidtone", 320, 121, Mid),
            Sphere("sphereRightMidtone", 390, 121, Mid),
            Sphere("sphereRightEdge", 438, 121, [24, 179, 128, 255]),
            Sample("frontLight", 308, 275, Lit(view, (0, 0, 1), [0.25, 0.5, 0.75]), LitTolerance),
            Sample("backAmbient", 250, 275, Lit(view, (0, 0, -1), [0.25, 0.5, 0.75]), LitTolerance),
            Sample("linearMapsAndEmission", 370, 275, Lit(view, Unit((0.85 * (2 * 200 / 255.0 - 1),
                -0.85 * (2 * 80 / 255.0 - 1), 2 * 235 / 255.0 - 1)), [0.28, 0.38, 0.48],
                metal: 0.8 * 177 / 255, rough: 0.75 * 92 / 255, ao: 0.35 + 0.65 * 109 / 255,
                emission: [0.3 * Decode(120), 0.2 * Decode(56), 0.5 * Decode(146)]), LitTolerance),
            Sample("culledBack", 190, 275, Clear)
        ];

        MaterialSample Sphere(string name, int x, int y, int[] baseColor)
        {
            // Orthographic ray through the pixel center intersected analytically with the unit sphere.
            var nx = (x + 0.5 - 356) / 94;
            var ny = (130 - y - 0.5) / 94;
            var normal = (nx, ny, Math.Sqrt(1 - nx * nx - ny * ny));
            return Sample(name, x, y, Lit(view, normal, baseColor.Take(3).Select(Decode).ToArray()), LitTolerance);
        }

        MaterialSample Sample(string name, int x, int y, int[] expected, int tolerance = FlatTolerance)
        {
            var actual = rgba.AsSpan((y * MaterialFixture.Target.Width + x) * 4, 4)
                .ToArray().Select(value => (int)value).ToArray();
            return new(name, x, y, expected, actual, tolerance, actual.Zip(expected, (a, b) => Math.Abs(a - b)).Max());
        }
    }

    private static int[] Lit(MaterialView view, (double X, double Y, double Z) normal, double[] color,
        double metal = 0, double rough = 1, double ao = 1, double[]? emission = null)
    {
        // Independent double precision reference in linear RGB. Inputs are the authored swatches
        // and analytic geometry, never read from the upload data, draw structs or shader output.
        var sun = Unit((view == MaterialView.SunRight ? 3 : -3, 2, 4));
        return LitReference(normal, color, metal, rough, ao, emission, sun, (0, 0, 1));
    }

    internal static int[] LitReference((double X, double Y, double Z) normal, double[] color,
        double metal, double rough, double ao, double[]? emission,
        (double X, double Y, double Z) sun, (double X, double Y, double Z) view)
    {
        var halfway = Unit((sun.X + view.X, sun.Y + view.Y, sun.Z + view.Z));
        var irradiance = 0.82 * Math.Max(0, Dot(normal, sun));
        var highlight = Math.Pow(Math.Max(0, Dot(normal, halfway)), 96 - 92 * rough);
        double[] ambient = [0.13, 0.16, 0.2];
        int[] result = [0, 0, 0, 255];
        for (var i = 0; i < 3; i++)
        {
            var diffuse = (1 - metal) * color[i];
            var specular = (1 - metal) * 0.04 + metal * color[i];
            result[i] = Encode(ambient[i] * ao * diffuse + irradiance * (diffuse + highlight * specular) + (emission?[i] ?? 0));
        }

        return result;
    }

    private static (double X, double Y, double Z) Unit((double X, double Y, double Z) vector)
    {
        var length = Math.Sqrt(Dot(vector, vector));
        return (vector.X / length, vector.Y / length, vector.Z / length);
    }

    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    internal static double Decode(int byteValue)
    {
        var code = byteValue / 255.0;
        return code <= 0.04045 ? code / 12.92 : Math.Pow((code + 0.055) / 1.055, 2.4);
    }

    private static int Encode(double linear)
    {
        linear = Math.Clamp(linear, 0, 1);
        var code = linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
        return (int)Math.Round(255 * code);
    }
}

internal sealed record MaterialSample(string Name, int X, int Y, int[] Expected, int[] Actual, int Tolerance, int MaxError);
