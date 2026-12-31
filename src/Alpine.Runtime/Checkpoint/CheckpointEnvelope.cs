using Alpine.Core;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Runtime;

internal static class CheckpointEnvelope
{
    private const int HeaderSize = 64;
    private const int EntrySize = 64;
    private const ushort ContainerVersion = 1;
    private const ushort CheckpointKind = 2;
    private const byte Required = 1;
    private static ReadOnlySpan<byte> Magic => "ALPINE01"u8;

    internal enum Section : uint { Manifest = 1, Session, Entities, Domain }
    internal sealed record Chunk(Section Type, ushort Version, byte[] Data);
    private sealed record Entry(Section Type, ushort Version, int Offset, int Size, uint Crc, bool Required);

    internal static void Write(string path, IReadOnlyList<Chunk> chunks, Action<string> validate)
    {
        var directory = HeaderSize + chunks.Sum(chunk => (long)chunk.Data.Length);
        var length = directory + chunks.Count * EntrySize;
        Require(length <= MaxFileBytes, "Checkpoint exceeds the v1 byte limit.");

        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".alpine-checkpoint-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
                writer.Write(Magic);
                writer.Write(ContainerVersion);
                writer.Write(CheckpointKind);
                writer.Write(0u);
                writer.Write((ulong)directory);
                writer.Write((uint)chunks.Count);
                writer.Write((uint)EntrySize);
                WriteGuid(writer, Guid.NewGuid());
                writer.Write((ulong)length);
                writer.Write(0ul);
                foreach (var chunk in chunks)
                    writer.Write(chunk.Data);

                var offset = HeaderSize;
                foreach (var chunk in chunks)
                {
                    WriteGuid(writer, new Guid((int)chunk.Type, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
                    writer.Write((uint)chunk.Type);
                    writer.Write(chunk.Version);
                    writer.Write((byte)0);
                    writer.Write(Required);
                    writer.Write((ulong)offset);
                    writer.Write((ulong)chunk.Data.Length);
                    writer.Write((ulong)chunk.Data.Length);
                    writer.Write(~Crc32.Update(uint.MaxValue, chunk.Data));
                    writer.Write(0ul);
                    writer.Write(0u);
                    offset += chunk.Data.Length;
                }
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            validate(temporary);
            File.Move(temporary, destination, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
                File.Delete(temporary);
        }
    }

    internal static Dictionary<Section, Chunk> Read(string path, ushort domainVersion)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var reader = new BinaryReader(stream);
        var length = stream.Length;
        Require(length is >= HeaderSize and <= MaxFileBytes, "Invalid checkpoint file length.");
        Require(reader.ReadBytes(8).AsSpan().SequenceEqual(Magic), "Invalid checkpoint magic.");
        var version = reader.ReadUInt16();
        if (version != ContainerVersion)
            throw new NotSupportedException($"Checkpoint container version {version} requires a compatible engine.");
        Require(reader.ReadUInt16() == CheckpointKind, "The file is not a checkpoint.");
        var flags = reader.ReadUInt32();
        if (flags != 0)
            throw new NotSupportedException($"Unsupported required checkpoint flags {flags}.");
        var directory = reader.ReadUInt64();
        var count = reader.ReadUInt32();
        Require(reader.ReadUInt32() == EntrySize && ReadGuid(reader) != Guid.Empty &&
            reader.ReadUInt64() == (ulong)length && reader.ReadUInt64() == 0 &&
            count is >= 4 and <= 16 && directory >= HeaderSize &&
            directory <= (ulong)length && (ulong)length - directory == count * EntrySize,
            "Invalid checkpoint directory bounds.");

        stream.Position = (long)directory;
        var ids = new HashSet<Guid>();
        var types = new HashSet<Section>();
        var entries = new List<Entry>();
        for (var index = 0; index < count; index++)
        {
            var id = ReadGuid(reader);
            var type = (Section)reader.ReadUInt32();
            var schema = reader.ReadUInt16();
            var codec = reader.ReadByte();
            var entryFlags = reader.ReadByte();
            var offset = reader.ReadUInt64();
            var stored = reader.ReadUInt64();
            var expanded = reader.ReadUInt64();
            var crc = reader.ReadUInt32();
            Require(reader.ReadUInt64() == 0 && reader.ReadUInt32() == 0 && id != Guid.Empty &&
                ids.Add(id) && types.Add(type) && (uint)type != 0 && entryFlags <= Required && schema != 0 &&
                offset >= HeaderSize && offset <= directory && stored <= directory - offset,
                "Invalid or duplicate checkpoint directory entry.");
            if (codec != 0)
                throw new NotSupportedException($"Unsupported checkpoint codec {codec}.");
            Require(stored == expanded, "Invalid uncompressed checkpoint chunk size.");
            var known = Enum.IsDefined(type);
            var required = entryFlags == Required;
            if (required && (!known || schema > (type == Section.Domain ? domainVersion : 1)))
                throw new NotSupportedException($"Required checkpoint chunk {(uint)type} v{schema} requires a compatible engine or game.");
            Require(!known || required, $"Checkpoint chunk {type} must be required.");
            entries.Add(new(type, schema, (int)offset, (int)stored, crc, required));
        }

        long end = HeaderSize;
        foreach (var entry in entries.OrderBy(entry => entry.Offset).ThenBy(entry => entry.Size))
        {
            Require(entry.Offset >= end, "Overlapping checkpoint chunks.");
            end = (long)entry.Offset + entry.Size;
        }

        foreach (var section in Enum.GetValues<Section>())
            Require(types.Contains(section), $"Missing required checkpoint chunk {section}.");

        var chunks = new Dictionary<Section, Chunk>();
        foreach (var entry in entries)
        {
            stream.Position = entry.Offset;
            var bytes = reader.ReadBytes(entry.Size);
            Require(bytes.Length == entry.Size && ~Crc32.Update(uint.MaxValue, bytes) == entry.Crc,
                $"Checkpoint chunk {entry.Type} failed its integrity check.");
            if (entry.Required)
                chunks.Add(entry.Type, new(entry.Type, entry.Version, bytes));
        }
        return chunks;
    }
}
