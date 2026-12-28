namespace Alpine.Tests;

internal sealed class FakeMonotonicTime : TimeProvider
{
    private long timestamp;

    public override long TimestampFrequency => 10;
    public bool FailTimestampRead { get; set; }

    public void Advance(long units) => timestamp += units;

    public override long GetTimestamp() => FailTimestampRead
        ? throw new InvalidOperationException("Private provider detail.")
        : timestamp;

    public override DateTimeOffset GetUtcNow() =>
        throw new InvalidOperationException("The simulation clock must use the monotonic timestamp.");
}
