using System.Numerics;
using System.Text.Json;
using Alpine.CarrierSample;
using Alpine.Headless;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class CarrierSampleTests
{
    [TestMethod]
    public void ReloadAndSkippedPublicationMatchEveryUninterruptedMarker()
    {
        var checkpoint = Path.Combine(Path.GetTempPath(), $"alpine-carriers-{Guid.NewGuid():N}.alpine");
        try
        {
            var baseline = Run("--carriers");
            var resumed = Run("--carriers", "--checkpoint", checkpoint);

            Assert.AreEqual(13, baseline.Markers.Length);
            CollectionAssert.AreEqual(baseline.Markers.Select(CommittedJson).ToArray(),
                resumed.Markers.Select(CommittedJson).ToArray());
            Assert.AreEqual(29L, resumed.Markers[^1].Committed.Tick);
            Assert.AreEqual(new CarrierLedger(4, 4, 1, 3, 0, 56, 28), resumed.Markers[^1].Committed.Ledger);
            Assert.AreEqual(1, baseline.LargestTickAdvance);
            Assert.IsGreaterThan(1, resumed.LargestTickAdvance);
            Assert.AreEqual(3L, resumed.SkippedViews);
            Assert.AreEqual(6L, resumed.PausedTick);
            Assert.IsTrue(resumed.HeldViewSurvivedStall);
            Assert.AreEqual(21L, resumed.DispatchWithoutViewTick);
            Assert.AreEqual(18L, resumed.Markers.Single(marker => marker.Marker == "third-dispatch").PreviousViewTick);
            Assert.IsTrue(resumed.HeldViewSurvivedReload);
            Assert.IsNull(resumed.Markers.Single(marker => marker.Marker == "after-reload").PreviousViewTick);
            Assert.AreEqual(16 * 1024, resumed.InitialLayout.ChunkBudget);
            Assert.AreEqual(64 * 1024, resumed.ReloadedLayout!.ChunkBudget);
            CollectionAssert.AreEqual(new[] { 2, 1, 0 }, resumed.ReloadedLayout.Slots);
            Assert.AreEqual(0, resumed.ReloadLeasesAfter);
            Assert.AreEqual(1, resumed.ShutdownLeasesAtClose);
            Assert.AreEqual(0, resumed.ShutdownLeasesAfter);
            Assert.IsTrue(resumed.HeldViewSurvivedShutdown);

            var frozen = resumed.Markers.Where(marker => marker.Committed.Tick is 5 or 6 or 9).ToArray();
            CollectionAssert.AreEqual(frozen[0].Poses, frozen[1].Poses);
            CollectionAssert.AreEqual(frozen[0].Poses, frozen[2].Poses);
        }
        finally
        {
            File.Delete(checkpoint);
        }

        static string CommittedJson(CarrierMarkerResult marker) => JsonSerializer.Serialize(marker.Committed);
    }

    [TestMethod]
    public void PresentationPairsByIdentityAndComposesOccupiedSocketsFromTheirCarrier()
    {
        var a = CarrierSimulation.Id(1).Value;
        var b = CarrierSimulation.Id(2).Value;
        var removed = CarrierSimulation.Id(3).Value;
        var born = CarrierSimulation.Id(4).Value;
        var rider = CarrierSimulation.RiderId(101);
        var replacement = CarrierSimulation.RiderId(102);
        var prior = new CarrierSampleView(5, 1,
            [new(removed, new(-10, 0, 0), rider), new(a, Vector3.Zero, rider), new(b, new(5, 0, 0), replacement)]);
        var current = new CarrierSampleView(6, 1,
            [new(b, new(7, 0, 0), null), new(born, new(100, 0, 0), rider), new(a, new(2, 0, 0), replacement)]);

        var poses = Extract(current, prior);
        CollectionAssert.AreEqual(new[] { b, born, a }, poses.Select(pose => pose.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 6f, 100f, 1f }, poses.Select(pose => pose.Origin.X).ToArray());
        Assert.IsNull(poses[0].Attachment);
        Assert.AreEqual(replacement, poses[2].Rider);
        Assert.AreEqual(new Vector3(1, 3, 0), poses[2].Attachment!.Value.Translation);
        Assert.AreEqual(new Vector3(100, 3, 0), poses[1].Attachment!.Value.Translation);

        foreach (var changed in new[] { current with { Revision = 2 }, current with { Tick = 7 } })
        {
            var snapped = Extract(changed, prior);
            Assert.AreEqual(new Vector3(2, 0, 0), snapped[2].Origin);
            Assert.AreEqual(new Vector3(2, 3, 0), snapped[2].Attachment!.Value.Translation);
        }

        static CarrierPose[] Extract(CarrierSampleView latest, CarrierSampleView previous) =>
            CarrierPresentation.Extract(latest, previous, .5f, Matrix4x4.CreateTranslation(0, 1, 0),
                Matrix4x4.CreateTranslation(0, 2, 0), 1);
    }

    private static CarrierRunEvidence Run(params string[] args)
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        Assert.AreEqual(0, CarriersCli.Run(args, output, errors), errors.ToString());
        return JsonSerializer.Deserialize<CarrierRunEvidence>(output.ToString(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}
