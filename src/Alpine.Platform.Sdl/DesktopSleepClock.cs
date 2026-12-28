using System.Runtime.InteropServices;

namespace Alpine.Platform.Sdl;

public sealed class DesktopSleepClock : TimeProvider
{
    private const int DarwinMonotonicRaw = 4;
    private const int DarwinUptimeRaw = 8;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        if (OperatingSystem.IsMacOS())
            return (long)(MacClockNanoseconds(DarwinUptimeRaw) / 100);

        QueryUnbiasedInterruptTimePrecise(out var awake);
        return awake;
    }

    public TimeSpan? ReadSleepBias()
    {
        var before = GetTimestamp();
        long continuous;
        if (OperatingSystem.IsMacOS())
            continuous = (long)(MacClockNanoseconds(DarwinMonotonicRaw) / 100);
        else
            QueryInterruptTimePrecise(out continuous);
        var after = GetTimestamp();

        // Discard a sample interrupted by scheduler latency. A frame stall between samples
        // advances both clocks and is not classified as sleep.
        if (after - before > TimeSpan.TicksPerMillisecond * 2)
            return null;
        return TimeSpan.FromTicks(continuous - (before + (after - before) / 2));
    }

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "clock_gettime_nsec_np")]
    private static extern ulong MacClockNanoseconds(int clock);

    [DllImport("kernel32.dll")]
    private static extern void QueryUnbiasedInterruptTimePrecise(out long time);

    [DllImport("kernel32.dll")]
    private static extern void QueryInterruptTimePrecise(out long time);
}
