namespace Alpine.Runtime;

public sealed class FixedStepClock
{
    private readonly TimeProvider timeSource;
    private readonly Int128 unitsPerTick;
    private readonly Int128 unitsPerTimestamp;
    private readonly int maxTicksPerFrame;
    private long? lastTimestamp;
    private Int128 pendingUnits;
    private int pauseCount;

    public FixedStepClock(
        int ticksPerSecond,
        int maxTicksPerFrame,
        TimeProvider? timeSource = null,
        int scaleNumerator = 1,
        int scaleDenominator = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTicksPerFrame);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scaleNumerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scaleDenominator);

        this.timeSource = timeSource ?? TimeProvider.System;
        var frequency = this.timeSource.TimestampFrequency;
        if (frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeSource), "Timestamp frequency must be positive.");

        this.maxTicksPerFrame = maxTicksPerFrame;
        unitsPerTick = (Int128)frequency * scaleDenominator;
        unitsPerTimestamp = (Int128)ticksPerSecond * scaleNumerator;
    }

    public Int128 OutstandingTicks => pendingUnits / unitsPerTick;
    public bool IsPaused => pauseCount > 0;

    public void RebaseWallTime() => lastTimestamp = timeSource.GetTimestamp();

    public IDisposable Pause()
    {
        if (!IsPaused)
            AccumulateElapsed();

        pauseCount = checked(pauseCount + 1);
        return new PauseLease(this);
    }

    internal int BeginFrame()
    {
        if (IsPaused)
            return 0;

        AccumulateElapsed();
        return (int)Int128.Min(OutstandingTicks, maxTicksPerFrame);
    }

    internal void CompleteTick() => pendingUnits -= unitsPerTick;

    private void AccumulateElapsed()
    {
        var now = timeSource.GetTimestamp();
        if (lastTimestamp is long previous)
        {
            var elapsed = (Int128)now - previous;
            if (elapsed < 0)
                throw new InvalidOperationException("The monotonic timestamp moved backwards.");

            pendingUnits = checked(pendingUnits + elapsed * unitsPerTimestamp);
        }

        lastTimestamp = now;
    }

    private void ReleasePause()
    {
        if (pauseCount == 1)
            RebaseWallTime();

        pauseCount--;
    }

    private sealed class PauseLease(FixedStepClock clock) : IDisposable
    {
        private FixedStepClock? owner = clock;

        public void Dispose()
        {
            owner?.ReleasePause();
            owner = null;
        }
    }
}
