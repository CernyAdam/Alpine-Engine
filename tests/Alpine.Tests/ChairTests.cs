using System.IO.Compression;
using System.Numerics;
using Alpine.Desktop;

namespace Alpine.Tests;

[TestClass]
public sealed class ChairTests
{
    [TestMethod]
    public void ParentPoseUsesTickAndPreservesMirroredTangentFrame()
    {
        var chair = new ChairAsset([], [], [], [], Matrix4x4.CreateTranslation(0, .25f, 0),
            Matrix4x4.CreateTranslation(-.25f, .125f, .125f), Matrix4x4.CreateTranslation(-.125f, 1.875f, .3125f),
            "", new Dictionary<string, string>());
        foreach (var mirror in new[] { false, true })
        foreach (var tick in new[] { 0, 24, 90, 336 })
        {
            var pose = ChairPose.At(chair, tick, mirror);
            Assert.AreEqual(pose, ChairPose.At(chair, tick + 360, mirror));
            var expected = ChairEvidence.World(new(-.375, 2.25, .4375), tick, mirror);
            Assert.AreEqual(expected.X, pose.Grip.M41, ChairEvidence.WorldTolerance);
            Assert.AreEqual(expected.Y, pose.Grip.M42, ChairEvidence.WorldTolerance);
            Assert.AreEqual(expected.Z, pose.Grip.M43, ChairEvidence.WorldTolerance);
            var draw = MaterialFixture.Transform(pose.Body, Matrix4x4.Identity);
            Assert.AreEqual(mirror ? -1f : 1f, draw.World0.W);
            var normal = -new Vector3(draw.Normal2.X, draw.Normal2.Y, draw.Normal2.Z);
            var tangent = -new Vector3(draw.World0.X, draw.World0.Y, draw.World0.Z);
            Assert.AreEqual(0, Vector3.Dot(normal, tangent), 1e-6f);
            var bitangent = Vector3.Normalize(Vector3.Cross(normal, tangent)) * -draw.World0.W;
            Assert.AreEqual(-1f, bitangent.Y, 1e-6f);
        }
    }

    [TestMethod]
    public void PartsResolveRecordedSlotRegardlessOfMaterialOrder()
    {
        var materials = new Dictionary<string, int> { [ChairAsset.Alloy] = 17, [ChairAsset.Fabric] = 3 };
        var first = new ChairPart(ChairAsset.Fabric, 0, 72);
        var second = new ChairPart(ChairAsset.Alloy, 72, 108);
        Assert.AreEqual(3, first.Resolve(materials));
        Assert.AreEqual(17, second.Resolve(materials));
        materials.Remove(ChairAsset.Fabric);
        Assert.ThrowsExactly<InvalidDataException>(() => first.Resolve(materials));
    }

    [TestMethod]
    public void ReaderRejectsMissingContentAndIncompatibleSchema()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "chair.rigid");
            Assert.ThrowsExactly<FileNotFoundException>(() => ChairAsset.Load(path));
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
                zip.CreateEntry("wrong-member", CompressionLevel.NoCompression);
            Assert.ThrowsExactly<InvalidDataException>(() => ChairAsset.Load(path));
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            using (var stream = zip.CreateEntry("manifest.json", CompressionLevel.NoCompression).Open())
                stream.Write("""{"schema":2}"""u8);
            Assert.ThrowsExactly<InvalidDataException>(() => ChairAsset.Load(path));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
