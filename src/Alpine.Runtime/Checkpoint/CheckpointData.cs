using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;

namespace Alpine.Runtime;

internal static class CheckpointData
{
    internal const int MaxFileBytes = 32 * 1024 * 1024;
    internal const int MaxRecords = 200_000;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static byte[] Encode(Action<BinaryWriter> encode)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Utf8);
        encode(writer);
        if (buffer.Length > MaxFileBytes)
            throw new InvalidDataException("Checkpoint section exceeds the v1 byte limit.");
        return buffer.ToArray();
    }

    internal static T Decode<T>(byte[] bytes, Func<BinaryReader, T> decode)
    {
        using var reader = new BinaryReader(new MemoryStream(bytes, writable: false), Utf8);
        var value = decode(reader);
        Require(reader.BaseStream.Position == reader.BaseStream.Length, "Trailing checkpoint section bytes.");
        return value;
    }

    internal static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }

    internal static int Count(BinaryReader reader, int maximum, int minimumRecordBytes)
    {
        var count = reader.ReadInt32();
        Require(count >= 0 && count <= maximum &&
            (long)count * minimumRecordBytes <= reader.BaseStream.Length - reader.BaseStream.Position,
            "Checkpoint record count exceeds the section bounds.");
        return count;
    }

    internal static byte[] ReadBytes(BinaryReader reader, int maximum)
    {
        var length = Count(reader, maximum, 1);
        return reader.ReadBytes(length);
    }

    internal static void WriteBytes(BinaryWriter writer, ReadOnlySpan<byte> bytes)
    {
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    internal static void WriteText(BinaryWriter writer, string text)
    {
        var bytes = Utf8.GetBytes(text);
        Require(bytes.Length <= 4096, "Checkpoint text exceeds the v1 byte limit.");
        WriteBytes(writer, bytes);
    }

    internal static string ReadText(BinaryReader reader) => Utf8.GetString(ReadBytes(reader, 4096));

    internal static void WriteGuid(BinaryWriter writer, Guid value)
    {
        Span<byte> bytes = stackalloc byte[16];
        value.TryWriteBytes(bytes, bigEndian: true, out _);
        writer.Write(bytes);
    }

    internal static Guid ReadGuid(BinaryReader reader)
    {
        Span<byte> bytes = stackalloc byte[16];
        reader.BaseStream.ReadExactly(bytes);
        return new Guid(bytes, bigEndian: true);
    }

    internal static void WriteInt128(BinaryWriter writer, Int128 value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteInt128LittleEndian(bytes, value);
        writer.Write(bytes);
    }

    internal static Int128 ReadInt128(BinaryReader reader)
    {
        Span<byte> bytes = stackalloc byte[16];
        reader.BaseStream.ReadExactly(bytes);
        return BinaryPrimitives.ReadInt128LittleEndian(bytes);
    }

    internal static bool ReadFlag(BinaryReader reader)
    {
        var value = reader.ReadByte();
        Require(value <= 1, "Invalid checkpoint Boolean.");
        return value == 1;
    }

    internal static ImmutableArray<T> ReadList<T>(BinaryReader reader, int maximum, int minimumRecordBytes,
        Func<BinaryReader, T> read)
    {
        var count = Count(reader, maximum, minimumRecordBytes);
        var values = ImmutableArray.CreateBuilder<T>(count);
        for (var index = 0; index < count; index++)
            values.Add(read(reader));
        return values.MoveToImmutable();
    }

    internal static void WriteList<T>(BinaryWriter writer, ImmutableArray<T> values, Action<BinaryWriter, T> write)
    {
        writer.Write(values.Length);
        foreach (var value in values)
            write(writer, value);
    }
}
