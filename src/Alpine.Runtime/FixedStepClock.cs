namespace Alpine.Runtime;

public readonly record struct TimeScale(int Numerator, int Denominator);

public readonly record struct FixedStepBackpressure(int ThrottleAtTicks, int StopAtTicks);

public readonly record struct FixedStepState(
    Int128 OutstandingTicks, Int128 FractionNumerator, Int128 FractionDenominator, bool Throttled);

public sealed class FixedStepClock
{
    private readonly TimeProvider timeSource;
    private readonly long frequency;
    private Int128 unitsPerTick;
    private Int128 wallUnitMultiplier = 1;
    private readonly int ticksPerSecond;
    private readonly TimeScale scale;
    private readonly int maxTicksPerFrame;
    private readonly FixedStepBackpressure? backpressure;
    private long? lastTimestamp;
    private Int128 pendingUnits;
    private int pauseCount;
    private bool throttled;

    public FixedStepClock(
        int ticksPerSecond,
        int maxTicksPerFrame,
        TimeProvider? timeSource = null,
        int scaleNumerator = 1,
        int scaleDenominator = 1,
        FixedStepBackpressure? backpressure = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerSecond);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxTicksPerFrame);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scaleNumerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scaleDenominator);
        if (backpressure is { } limits &&
            (limits.ThrottleAtTicks < maxTicksPerFrame || limits.StopAtTicks <= limits.ThrottleAtTicks))
            throw new ArgumentOutOfRangeException(nameof(backpressure),
                "The throttle threshold must cover a full frame, and the stop threshold must be higher.");

        this.timeSource = timeSource ?? TimeProvider.System;
        frequency = this.timeSource.TimestampFrequency;
        if (frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeSource), "Timestamp frequency must be positive.");

        this.ticksPerSecond = ticksPerSecond;
        this.maxTicksPerFrame = maxTicksPerFrame;
        this.backpressure = backpressure;
        scale = new(scaleNumerator, scaleDenominator);
        unitsPerTick = (Int128)frequency * scaleDenominator;
    }

    public Int128 OutstandingTicks => pendingUnits / unitsPerTick;
    public bool IsPaused => pauseCount > 0;
    public TimeScale EffectiveScale => new(IsPaused ? 0 : AccrualNumerator, scale.Denominator);
    internal bool BacklogLimitReached => backpressure is { } limits && OutstandingTicks >= limits.StopAtTicks;
    private int AccrualNumerator => throttled ? scale.Denominator : scale.Numerator;

    public FixedStepState CaptureState()
    {
        var remainder = pendingUnits % unitsPerTick;
        var divisor = unitsPerTick;
        for (var value = remainder; value != 0;)
            (divisor, value) = (value, divisor % value);

        return new(OutstandingTicks, remainder / divisor, unitsPerTick / divisor, throttled);
    }

    internal void RestoreState(FixedStepState state)
    {
        if (state.OutstandingTicks < 0 || state.FractionDenominator <= 0 ||
            state.FractionNumerator < 0 || state.FractionNumerator >= state.FractionDenominator ||
            (state.Throttled && (backpressure is null || scale.Numerator <= scale.Denominator)))
            throw new InvalidDataException("Invalid checkpoint clock state.");

        var nativeUnits = (Int128)frequency * scale.Denominator;
        var denominator = (System.Numerics.BigInteger)state.FractionDenominator;
        var common = System.Numerics.BigInteger.GreatestCommonDivisor(nativeUnits, denominator);
        wallUnitMultiplier = checked((Int128)(denominator / common));
        unitsPerTick = checked(nativeUnits * wallUnitMultiplier);
        pendingUnits = checked(state.OutstandingTicks * unitsPerTick +
            state.FractionNumerator * (unitsPerTick / state.FractionDenominator));
        throttled = state.Throttled;
    }

    internal IDisposable RestorePause()
    {
        pauseCount = checked(pauseCount + 1);
        return new PauseLease(this);
    }

    public void RebaseWallTime() => lastTimestamp = timeSource.GetTimestamp();

    public IDisposable Pause()
    {
        if (!IsPaused)
            AccumulateElapsed();

        pauseCount = checked(pauseCount + 1);
        return new PauseLease(this);
    }

    internal int BeginFrame(out double wallSeconds)
    {
        wallSeconds = 0;
        if (IsPaused)
            return 0;

        wallSeconds = (double)AccumulateElapsed() / frequency;
        return (int)Int128.Min(OutstandingTicks, maxTicksPerFrame);
    }

    internal void CompleteTick()
    {
        pendingUnits -= unitsPerTick;
        if (backpressure is { } limits && OutstandingTicks <= limits.ThrottleAtTicks / 2)
            throttled = false;
    }

    private Int128 AccumulateElapsed()
    {
        var now = timeSource.GetTimestamp();
        var elapsed = lastTimestamp is long previous ? (Int128)now - previous : 0;
        if (elapsed < 0)
            throw new InvalidOperationException("The monotonic timestamp moved backwards.");

        pendingUnits = checked(pendingUnits + elapsed * ticksPerSecond * AccrualNumerator * wallUnitMultiplier);
        if (backpressure is { } limits && scale.Numerator > scale.Denominator &&
            OutstandingTicks >= limits.ThrottleAtTicks)
            throttled = true;

        lastTimestamp = now;
        return elapsed;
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
