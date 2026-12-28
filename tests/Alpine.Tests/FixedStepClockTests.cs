using Alpine.Runtime;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class FixedStepClockTests
{
    [TestMethod]
    public void FractionalScaleCarriesRemainderAcrossFrames()
    {
        var time = new FakeMonotonicTime();
        using var host = new RuntimeHost(new RuntimeDiagnostics(RuntimeHostKind.Desktop),
            new FixedStepClock(3, 8, time, scaleNumerator: 1, scaleDenominator: 2));
        Assert.IsTrue(host.Start());
        var ticks = new List<long>();

        time.Advance(6);
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));
        time.Advance(1);
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));
        time.Advance(6);
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));
        time.Advance(1);
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));

        CollectionAssert.AreEqual(new long[] { 1, 2 }, ticks);
        Assert.AreEqual((Int128)0, host.Clock.OutstandingTicks);
    }

    [TestMethod]
    public void LongOrdinaryFrameCapsCatchUpAndRetainsDebtAndRemainder()
    {
        var time = new FakeMonotonicTime();
        using var host = StartHost(time, maxTicksPerFrame: 3);
        var ticks = new List<long>();

        time.Advance(105);
        Assert.AreEqual(3, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual((Int128)7, host.Clock.OutstandingTicks);
        Assert.AreEqual(3, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual(3, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual((Int128)0, host.Clock.OutstandingTicks);
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));
        time.Advance(5);
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));

        CollectionAssert.AreEqual(Enumerable.Range(1, 11).Select(tick => (long)tick).ToArray(), ticks);
    }

    [TestMethod]
    public void ReleasingFocusPauseLeavesAnOverlappingPauseInEffect()
    {
        var time = new FakeMonotonicTime();
        using var host = StartHost(time);
        var ticks = new List<long>();

        time.Advance(5);
        using var focusPause = host.Clock.Pause();
        time.Advance(35);
        using var userPause = host.Clock.Pause();
        focusPause.Dispose();
        focusPause.Dispose();

        time.Advance(40);
        Assert.IsTrue(host.Clock.IsPaused);
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual(0, host.AdvanceTicks(5, ticks.Add));
        userPause.Dispose();
        Assert.IsFalse(host.Clock.IsPaused);
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));

        time.Advance(4);
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));
        time.Advance(1);
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));
        CollectionAssert.AreEqual(new long[] { 1 }, ticks);
    }

    [TestMethod]
    public void DeclaredSuspendGapIsExcludedAndEarnedTimeIsPreserved()
    {
        var time = new FakeMonotonicTime();
        using var host = StartHost(time, maxTicksPerFrame: 1);
        var ticks = new List<long>();
        time.Advance(25);
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual((Int128)1, host.Clock.OutstandingTicks);

        time.Advance(6000);
        host.Clock.RebaseWallTime();

        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));
        Assert.AreEqual(0, host.AdvanceFrame(ticks.Add));
        time.Advance(5);
        Assert.AreEqual(1, host.AdvanceFrame(ticks.Add));
        CollectionAssert.AreEqual(new long[] { 1, 2, 3 }, ticks);
    }

    private static RuntimeHost StartHost(FakeMonotonicTime time, int maxTicksPerFrame = 8)
    {
        var host = new RuntimeHost(new RuntimeDiagnostics(RuntimeHostKind.Desktop),
            new FixedStepClock(1, maxTicksPerFrame, time));
        Assert.IsTrue(host.Start());
        return host;
    }
}
