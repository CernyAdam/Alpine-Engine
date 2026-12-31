namespace Alpine.Core;

/// <summary>Computes the standard reflected CRC-32 used by PNG and Alpine containers.</summary>
public static class Crc32
{
    public static uint Update(uint crc, ReadOnlySpan<byte> data)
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
