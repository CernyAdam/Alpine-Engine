using System.Buffers.Binary;
using System.IO.Compression;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal static class TrianglePixels
{
    internal static readonly GpuTriangleTarget Target = new(300, 180, 1280);
    internal static readonly GpuClearColor Background = new(0.03125f, 0.0625f, 0.09375f, 1);
    internal const int ToleranceUnorm8 = 2;
    private static readonly (string Name, int X, int Y, bool Interior)[] Coordinates =
    [
        ("upper", 148, 48, true), ("lowerLeft", 77, 132, true), ("lowerRight", 222, 130, true),
        ("backgroundTop", 25, 30, false), ("backgroundBottom", 270, 166, false)
    ];

    public static byte[] UniformBytes(bool incorrect)
    {
        var bytes = new byte[32];
        ReadOnlySpan<float> values = [0.75f, 0.5f, 0.25f, 0.875f, 0.0625f, 0.125f, 0.1875f, 0f];
        for (var index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(index * sizeof(float)), values[index]);
        if (incorrect)
        {
            // Simulate writing the two float4 members in the wrong order. The binding is still 32 bytes.
            var tint = bytes.AsSpan(0, 16).ToArray();
            bytes.AsSpan(16, 16).CopyTo(bytes);
            tint.CopyTo(bytes, 16);
        }
        return bytes;
    }

    public static byte[] Normalize(GpuTriangleTarget target, ReadOnlySpan<byte> bgra)
    {
        if (target.Width <= 0 || target.Height <= 0 || target.RowPitchBytes < target.Width * 4 ||
            bgra.IsEmpty || bgra.Length != target.DownloadBytes)
        {
            throw new WindowPlatformException("decodeTriangleReadback",
                $"Empty or invalid capture: expected {target.DownloadBytes} bytes, got {bgra.Length}.");
        }

        var rowBytes = target.Width * 4;
        var rgba = new byte[rowBytes * target.Height];
        for (var row = 0; row < target.Height; row++)
        {
            var source = bgra.Slice(row * target.RowPitchBytes, rowBytes);
            var output = rgba.AsSpan(row * rowBytes, rowBytes);
            for (var x = 0; x < rowBytes; x += 4)
            {
                output[x] = source[x + 2];
                output[x + 1] = source[x + 1];
                output[x + 2] = source[x];
                output[x + 3] = source[x + 3];
            }
        }
        return rgba;
    }

    public static TriangleSample[] Compare(byte[] rgba, bool wrongExpectation, bool swapRedBlue = false) =>
        Coordinates.Select(point =>
        {
            var expected = Expected(point.X, point.Y, point.Interior);
            if (swapRedBlue && point.Interior)
                (expected[0], expected[2]) = (expected[2], expected[0]);
            if (wrongExpectation && point.Name == "upper")
                expected[0] = 255;

            var actual = rgba.AsSpan((point.Y * Target.Width + point.X) * 4, 4)
                .ToArray().Select(value => (int)value).ToArray();
            var maxError = expected.Zip(actual, (a, b) => Math.Abs(a - b)).Max();
            return new TriangleSample(point.Name, point.X, point.Y, expected, actual, maxError);
        }).ToArray();

    private static int[] Expected(int x, int y, bool interior)
    {
        if (!interior)
            return [8, 16, 24, 255];

        // Pixel centers to clip space. The vertices have w = 1, so color interpolation is affine.
        var clipX = 2 * (x + 0.5) / Target.Width - 1;
        var clipY = 1 - 2 * (y + 0.5) / Target.Height;
        var green = (clipY + 0.75) / 1.5;
        var red = (1 - green - clipX / 0.75) / 2;
        var blue = 1 - red - green;
        return [Unorm8(red * 0.75 + 0.0625), Unorm8(green * 0.5 + 0.125),
            Unorm8(blue * 0.25 + 0.1875), Unorm8(0.875)];

        static int Unorm8(double value) => (int)Math.Round(Math.Clamp(value, 0, 1) * 255);
    }

    public static void WritePng(Stream output, GpuTriangleTarget target, byte[] rgba, bool srgb = false)
    {
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, target.Width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], target.Height);
        header[8] = 8;
        header[9] = 6; // PNG RGBA.
        WriteChunk(output, "IHDR"u8, header);
        if (srgb)
            WriteChunk(output, "sRGB"u8, [0]);
        else
        {
            Span<byte> gamma = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(gamma, 100000);
            WriteChunk(output, "gAMA"u8, gamma); // Linear RGB.
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            var rowBytes = target.Width * 4;
            for (var row = 0; row < target.Height; row++)
            {
                zlib.WriteByte(0); // No row filter.
                zlib.Write(rgba.AsSpan(row * rowBytes, rowBytes));
            }
        }
        WriteChunk(output, "IDAT"u8, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        WriteChunk(output, "IEND"u8, []);
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        output.Write(word);
        output.Write(type);
        output.Write(data);
        var crc = UpdateCrc(UpdateCrc(uint.MaxValue, type), data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~crc);
        output.Write(word);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
                crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
        }
        return crc;
    }
}

internal sealed record TriangleSample(string Name, int X, int Y, int[] Expected, int[] Actual, int MaxError);
