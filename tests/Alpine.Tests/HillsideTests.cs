using System.Numerics;
using System.Runtime.InteropServices;
using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

[TestClass]
public sealed class HillsideTests
{
    [TestMethod]
    public void SeededTerrainHasRepeatableIndexedGeometryInMeters()
    {
        var terrain = HillsideTerrain.Build();
        var repeated = HillsideTerrain.Build(HillsideTerrain.Seed);
        var otherSeed = HillsideTerrain.Build(HillsideTerrain.Seed + 1);
        Assert.HasCount(1640, terrain.Vertices);
        Assert.HasCount(9360, terrain.Indices);
        CollectionAssert.AreEqual(terrain.Vertices, repeated.Vertices);
        CollectionAssert.AreEqual(terrain.Indices, repeated.Indices);
        Assert.AreNotEqual(terrain.Vertices[0].Position.Y, otherSeed.Vertices[0].Position.Y);
        Assert.AreEqual(-12, terrain.Min.X, 0.0001);
        Assert.AreEqual(-10.2, terrain.Min.Z, 0.0001);
        Assert.AreEqual(12, terrain.Max.X, 0.0001);
        Assert.AreEqual(13.2, terrain.Max.Z, 0.0001);
        Assert.AreEqual(terrain.Vertices.Min(v => v.Position.Y), terrain.Min.Y);
        Assert.AreEqual(terrain.Vertices.Max(v => v.Position.Y), terrain.Max.Y);
        Assert.AreEqual(Vector2.Zero, terrain.Vertices[0].Uv);
        Assert.AreEqual(12, terrain.Vertices[^1].Uv.X, 0.0001);
        Assert.AreEqual(11.7, terrain.Vertices[^1].Uv.Y, 0.0001);
        foreach (var vertex in terrain.Vertices)
        {
            Assert.AreEqual(1, vertex.Normal.Length(), 0.00001);
            Assert.AreEqual(0, Vector3.Dot(vertex.Normal, new(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z)), 0.00001);
            Assert.IsGreaterThan(0, vertex.Normal.Y);
        }

        for (var index = 0; index < terrain.Indices.Length; index += 3)
        {
            var a = terrain.Vertices[terrain.Indices[index]].Position;
            var b = terrain.Vertices[terrain.Indices[index + 1]].Position;
            var c = terrain.Vertices[terrain.Indices[index + 2]].Position;
            Assert.IsGreaterThan(0, Vector3.Cross(b - a, c - a).Y);
        }
    }

    [TestMethod]
    public void MovingInstancesRetainIdentityWhenTheStreamIsReordered()
    {
        var first = HillsideScene.SmallProps(0);
        var moved = HillsideScene.SmallProps(16);
        var matrix = HillsideScene.Front.Matrix(HillsideScene.Target);
        var forward = HillsideStream.Pack(moved, matrix, false, 4);
        var backward = HillsideStream.Pack(moved, matrix, true, 4);
        CollectionAssert.AreEqual(Enumerable.Range(0, 9).ToArray(), forward.Visible.Select(p => p.Id).ToArray());
        CollectionAssert.AreEqual(forward.Visible.Reverse().ToArray(), backward.Visible);
        CollectionAssert.AreEqual(new[] { 4, 4, 1 }, backward.Batches.Select(batch => batch.Count).ToArray());
        CollectionAssert.AreEqual(new[] { 32, 160, 288 }, backward.Batches.Select(batch => batch.OffsetBytes).ToArray());
        Assert.AreEqual(32, Marshal.SizeOf<GpuMaterialInstance>());
        for (var index = 0; index < backward.Visible.Length; index++)
        {
            var prop = backward.Visible[index];
            Assert.AreNotEqual(first[prop.Id].Center, prop.Center);
            Assert.AreEqual(first[prop.Id].Tint, prop.Tint);
            Assert.AreEqual(prop.Gpu, backward.Records[index + 1]);
        }
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 1)]
    [DataRow(255, 1)]
    [DataRow(256, 1)]
    [DataRow(257, 2)]
    [DataRow(512, 2)]
    [DataRow(513, 3)]
    [DataRow(10000, 40)]
    public void InstanceBatchesHonorEmptyAndBoundarySizes(int count, int batches)
    {
        var props = HillsideScene.StressProps()[..count];
        var matrix = HillsideScene.Overhead.Matrix(HillsideScene.StressTarget);
        var stream = HillsideStream.Pack(props, matrix, false, 256);
        Assert.HasCount(count, stream.Visible);
        Assert.HasCount(count == 0 ? 0 : count + 1, stream.Records);
        Assert.HasCount(batches, stream.Batches);
        Assert.AreEqual(count, stream.Batches.Sum(batch => batch.Count));
        for (var index = 0; index < batches; index++)
        {
            var batch = stream.Batches[index];
            Assert.AreEqual((1 + index * 256) * 32, batch.OffsetBytes);
            Assert.IsTrue(batch.Count is >= 1 and <= 256);
            Assert.AreEqual(index * 256, batch.FirstId);
            Assert.AreEqual(batch.FirstId + batch.Count - 1, batch.LastId);
            Assert.AreEqual(props[batch.FirstId].Gpu, stream.Records[batch.OffsetBytes / 32]);
        }
    }

    [TestMethod]
    public void FullyCulledGroupHasNoStreamOrDrawRanges()
    {
        var outside = new HillsideProp(42, new(80, 0, 0), .4f, Vector4.One);
        var matrix = HillsideScene.Front.Matrix(HillsideScene.Target);
        var stream = HillsideStream.Pack([outside], matrix, true, 4);
        Assert.IsEmpty(stream.Visible);
        Assert.IsEmpty(stream.Records);
        Assert.IsEmpty(stream.Batches);
    }
}
