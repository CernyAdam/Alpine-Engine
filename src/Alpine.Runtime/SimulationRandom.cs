using System.Buffers.Binary;
using System.Text;
using Alpine.Ecs;

namespace Alpine.Runtime;

internal static class SimulationRandom
{
    internal const int Version = 1;

    // FNV-1a over the version, little-endian world seed, UTF-8 key, and RFC 4122 UUID bytes.
    internal static ulong StreamKey(int worldSeed, string systemKey, PersistentEntityId subject)
    {
        const ulong offset = 14695981039346656037;
        Span<byte> seed = stackalloc byte[sizeof(int)];
        Span<byte> id = stackalloc byte[16];
        BinaryPrimitives.WriteInt32LittleEndian(seed, worldSeed);
        subject.Value.TryWriteBytes(id, bigEndian: true, out _);
        return Hash(id, Hash(Encoding.UTF8.GetBytes(systemKey), Hash(seed, Hash([(byte)Version], offset))));
    }

    private static ulong Hash(ReadOnlySpan<byte> bytes, ulong hash)
    {
        foreach (byte value in bytes)
            hash = unchecked((hash ^ value) * 1099511628211);
        return hash;
    }

    // SplitMix64 with an explicit counter so a saved cursor identifies the next draw.
    internal static ulong Draw(ulong streamKey, ulong counter)
    {
        unchecked
        {
            var bits = streamKey + 0x9E3779B97F4A7C15UL * (counter + 1);
            bits = (bits ^ (bits >> 30)) * 0xBF58476D1CE4E5B9UL;
            bits = (bits ^ (bits >> 27)) * 0x94D049BB133111EBUL;
            return bits ^ (bits >> 31);
        }
    }
}
