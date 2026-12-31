using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class EcsStorageTests
{
    private const int Seed = 41002;
    private const int Small = 16 * 1024;
    private const int Medium = 32 * 1024;
    private const int Large = 64 * 1024;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(Small)]
    [DataRow(Medium)]
    [DataRow(Large)]
    public void A06RecycledSlotRejectsStaleHandleAndPreservesBothEntities(int budget)
    {
        using var world = new World(Seed, budget);
        RegisterFixture(world);
        var expired = world.Writer.Create(Id(1));
        var neighbor = world.Writer.Create(Id(2));
        SetFixture(world, expired, 10, neighbor);
        SetFixture(world, neighbor, 20, neighbor);
        var expectedNeighbor = Capture(world, neighbor);

        // These are the only two rows in their archetype. Removing the first
        // puts the neighbor into its row. The next create must use its index.
        world.Writer.Destroy(expired);
        Assert.IsFalse(world.TryResolve(Id(1), out _));
        Assert.AreEqual(expectedNeighbor, Capture(world, neighbor));

        var replacement = world.Writer.Create(Id(3));
        Assert.AreEqual(expired.Local.Index, replacement.Local.Index);
        Assert.AreEqual(1u, expired.Local.Generation);
        Assert.AreEqual(2u, replacement.Local.Generation);
        Assert.IsFalse(world.TryCopyColdData(replacement, [], out var oldLength));
        Assert.AreEqual(0, oldLength);
        SetFixture(world, replacement, 30, replacement);
        var expectedReplacement = Capture(world, replacement);
        var expectedStorage = world.GetStorageStats();

        AssertRejected(expired, world);
        Assert.AreEqual(expectedReplacement, Capture(world, replacement));
        Assert.AreEqual(expectedNeighbor, Capture(world, neighbor));
        Assert.AreEqual(expectedStorage, world.GetStorageStats());
        TestContext.WriteLine($"A06 budget={budget} seed={Seed} index={expired.Local.Index} " +
            $"expiredGeneration={expired.Local.Generation} replacementGeneration={replacement.Local.Generation} " +
            $"movedNeighborIndex={neighbor.Local.Index} live={expectedStorage.LiveEntities}");
    }

    [TestMethod]
    public void ForeignWorldAndRepeatedDestructionCannotChangeLiveEntities()
    {
        using var world = new World(Seed);
        using var other = new World(Seed);
        RegisterFixture(world);
        RegisterFixture(other);
        var entity = world.Writer.Create(Id(1));
        var foreign = other.Writer.Create(Id(1));
        SetFixture(world, entity, 10, entity);
        SetFixture(other, foreign, 20, foreign);
        var expected = Capture(world, entity);
        var expectedForeign = Capture(other, foreign);

        Assert.AreEqual(entity.Local, foreign.Local);
        AssertRejected(foreign, world);
        Assert.AreEqual(expected, Capture(world, entity));
        world.Writer.Destroy(entity);
        var afterDestroy = world.GetStorageStats();
        AssertRejected(entity, world);
        Assert.AreEqual(afterDestroy, world.GetStorageStats());
        Assert.AreEqual(expectedForeign, Capture(other, foreign));
        var recycled = world.Writer.Create(Id(2));
        Assert.AreEqual(new LocalEntityHandle(entity.Local.Index, entity.Local.Generation + 1), recycled.Local);
        Assert.AreNotEqual(recycled.Local.Index, world.Writer.Create(Id(3)).Local.Index);
    }

    [TestMethod]
    public void FinalGenerationRetiresIndexBeforeWraparound()
    {
        using var world = new World(Seed, Small, uint.MaxValue - 1);
        RegisterFixture(world);
        var penultimate = world.Writer.Create(Id(1));
        Assert.AreEqual(new LocalEntityHandle(0, uint.MaxValue - 1), penultimate.Local);
        world.Writer.Destroy(penultimate);
        var last = world.Writer.Create(Id(2));
        Assert.AreEqual(new LocalEntityHandle(0, uint.MaxValue), last.Local);
        AssertRejected(penultimate, world);

        world.Writer.Destroy(last);
        var next = world.Writer.Create(Id(3));
        Assert.AreEqual(new LocalEntityHandle(1, uint.MaxValue - 1), next.Local);
        Assert.AreEqual(1, world.GetStorageStats().RetiredSlots);
        AssertRejected(last, world);
        AssertRejected(new(world.Id, new(0, 0)), world);
        AssertRejected(new(world.Id, new(0, 1)), world);
        Assert.AreEqual(Id(3), world.GetPersistentId(next));
    }

    [TestMethod]
    [DataRow(Small)]
    [DataRow(Medium)]
    [DataRow(Large)]
    public void LayoutFitsMaximalContiguousAlignedColumns(int budget)
    {
        var schemas = new ComponentSchema[] { Schema<byte>("byte", 1), Schema<long>("long", 8) };
        var layout = new ChunkLayout(schemas, budget);
        // Four bytes of slot indices, one byte of component and then
        // an aligned eight-byte component column for each row.
        static int End(int rows) => (5 * rows + 7) / 8 * 8 + 8 * rows;
        Assert.IsLessThanOrEqualTo(budget, End(layout.Capacity));
        Assert.IsGreaterThan(budget, End(layout.Capacity + 1));
        Assert.AreEqual(13, layout.RowBytes);
        Assert.AreEqual(4 * layout.Capacity, layout.Offset(1, 0));
        Assert.AreEqual(End(layout.Capacity) - 8 * layout.Capacity, layout.Offset(2, 0));
        Assert.AreEqual(4, layout.Offset(0, 1) - layout.Offset(0, 0));
        Assert.AreEqual(1, layout.Offset(1, 1) - layout.Offset(1, 0));
        Assert.AreEqual(8, layout.Offset(2, 1) - layout.Offset(2, 0));

        using var chunk = new Chunk(layout);
        var address = (long)chunk.DangerousGetHandle();
        Assert.AreEqual(0L, (address + layout.Offset(0, 0)) % 4);
        Assert.AreEqual(0L, (address + layout.Offset(2, layout.Capacity - 1)) % 8);
        chunk.Write(1, layout.Capacity - 1, (byte)43);
        chunk.Write(2, layout.Capacity - 1, 12345678901234L);
        Assert.AreEqual((byte)43, chunk.Read<byte>(1, layout.Capacity - 1));
        Assert.AreEqual(12345678901234L, chunk.Read<long>(2, layout.Capacity - 1));
    }

    [TestMethod]
    [DataRow(Small)]
    [DataRow(Medium)]
    [DataRow(Large)]
    public void ChunkBoundariesFillHolesAcrossChunksAndReleaseEmptyStorage(int budget)
    {
        using var world = new World(Seed, budget);
        world.Components.Register(Schema<Block>("block", 8));
        Assert.AreEqual(0L, world.GetStorageStats().LiveChunks);
        var capacity = budget / sizeof(int);
        var entities = Enumerable.Range(1, capacity + 1).Select(value => world.Writer.Create(Id(value))).ToArray();
        var emptySignature = world.GetStorageStats();
        Assert.AreEqual(2L, emptySignature.LiveChunks);
        Assert.AreEqual(2L * capacity, emptySignature.RowCapacity);
        Assert.AreEqual((long)entities.Length * sizeof(int), emptySignature.OccupiedBytes);

        var first = entities[0];
        var last = entities[^1];
        world.Writer.Destroy(first);
        Assert.AreEqual(Id(entities.Length), world.GetPersistentId(last));
        Assert.AreEqual(1L, world.GetStorageStats().LiveChunks);
        var recycled = world.Writer.Create(Id(entities.Length + 1));
        Assert.AreEqual(new LocalEntityHandle(first.Local.Index, first.Local.Generation + 1), recycled.Local);

        // Spill an archetype with a typed column too. Moving its first entity
        // back to the empty signature repairs the row of its last entity.
        var blockCapacity = Enumerable.Range(1, budget / 1024)
            .Last(rows => (sizeof(int) * rows + 7) / 8 * 8 + rows * 1024 <= budget);
        for (var i = 1; i <= blockCapacity + 1; i++)
            world.Writer.SetComponent(entities[i], new Block(i));
        var before = world.GetStorageStats();
        Assert.AreEqual(3L, before.LiveChunks);
        Assert.AreEqual((long)capacity + 2L * blockCapacity, before.RowCapacity);
        Assert.AreEqual((long)entities.Length * sizeof(int) + (blockCapacity + 1) * 1024, before.OccupiedBytes);
        Assert.IsTrue(world.Writer.RemoveComponent<Block>(entities[1]));
        Assert.AreEqual(2L, world.GetStorageStats().LiveChunks);
        Assert.AreEqual(before.ChunkReleases + 1, world.GetStorageStats().ChunkReleases);
        Assert.IsFalse(world.TryGetComponent(entities[1], out Block _));
        Assert.IsTrue(world.TryGetComponent(entities[blockCapacity + 1], out Block moved));
        Assert.AreEqual(new Block(blockCapacity + 1), moved);
        Assert.AreEqual(Id(blockCapacity + 2), world.GetPersistentId(entities[blockCapacity + 1]));
        TestContext.WriteLine($"budget={budget} emptyCapacity={capacity} blockCapacity={blockCapacity} " +
            $"live={before.LiveEntities} reservedBytes={before.ReservedChunkBytes}");
    }

    [TestMethod]
    [DataRow(Small)]
    [DataRow(Medium)]
    [DataRow(Large)]
    public void FailedMovesAndInvalidOperationsLeaveValuesAndAllocationsIntact(int budget)
    {
        using var world = new World(Seed, budget);
        RegisterFixture(world);
        world.Components.Register(Schema<Oversized>("oversized", 1));
        var entity = world.Writer.Create(Id(1));
        var neighbor = world.Writer.Create(Id(2));
        SetFixture(world, entity, 10, neighbor);
        SetFixture(world, neighbor, 20, entity);
        var expected = Capture(world, entity);
        var expectedNeighbor = Capture(world, neighbor);
        var stats = world.GetStorageStats();

        Assert.ThrowsExactly<InvalidOperationException>(() => world.Writer.SetComponent(entity, new Oversized()));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Writer.SetComponent(entity, new Oversized()));
        Assert.ThrowsExactly<KeyNotFoundException>(() => world.Writer.SetComponent(entity, 5u));
        Assert.ThrowsExactly<KeyNotFoundException>(() => world.Writer.RemoveComponent<uint>(entity));
        Assert.ThrowsExactly<ArgumentException>(() => world.Writer.Create(Id(1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            world.Writer.SetColdData(entity, new byte[World.MaxColdBytesPerEntity + 1]));
        Assert.IsFalse(world.Writer.RemoveComponent<Oversized>(entity));
        Assert.AreEqual(expected, Capture(world, entity));
        Assert.AreEqual(expectedNeighbor, Capture(world, neighbor));
        Assert.AreEqual(stats, world.GetStorageStats());
    }

    [TestMethod]
    public void ExactComponentSetsShareChunksAndMovesRetainSharedValues()
    {
        using var world = new World(Seed);
        RegisterFixture(world);
        var first = world.Writer.Create(Id(1));
        var second = world.Writer.Create(Id(2));
        world.Writer.SetComponent(first, new Motion(1, 2));
        world.Writer.SetComponent(first, new Marker(true));
        world.Writer.SetComponent(second, new Marker(false));
        world.Writer.SetComponent(second, new Motion(3, 4));
        var stats = world.GetStorageStats();
        Assert.AreEqual(4, stats.Archetypes);
        Assert.AreEqual(1L, stats.LiveChunks);
        Assert.AreEqual(2L * (sizeof(int) + Unsafe.SizeOf<Motion>() + Unsafe.SizeOf<Marker>()), stats.OccupiedBytes);

        world.Writer.SetComponent(second, new Motion(5, 6));
        Assert.AreEqual(stats, world.GetStorageStats());
        Assert.IsTrue(world.Writer.RemoveComponent<Marker>(first));
        Assert.IsTrue(world.TryGetComponent(first, out Motion firstMotion));
        Assert.AreEqual(new Motion(1, 2), firstMotion);
        Assert.IsFalse(world.TryGetComponent(first, out Marker _));
        Assert.IsTrue(world.TryGetComponent(second, out Motion secondMotion));
        Assert.AreEqual(new Motion(5, 6), secondMotion);
        Assert.IsTrue(world.TryGetComponent(second, out Marker marker));
        Assert.AreEqual(new Marker(false), marker);

        Assert.IsTrue(world.Writer.RemoveComponent<Motion>(first));
        Assert.IsFalse(world.TryGetComponent(first, out Motion _));
        Assert.IsTrue(world.TryResolve(Id(1), out var resolved));
        Assert.AreEqual(first, resolved);
    }

    [TestMethod]
    public void ColdDataHasIndependentOwnershipAndBoundedLifetime()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new World(Seed, 1024));
        using var world = new World(Seed);
        using var other = new World(Seed);
        var owned = world.Writer.Create(Id(1));
        var independent = other.Writer.Create(Id(1));
        var source = new byte[] { 1, 2, 3 };
        world.Writer.SetColdData(owned, source);
        other.Writer.SetColdData(independent, source);
        source[0] = 4;
        byte[] destination = [9, 9];
        Assert.IsFalse(world.TryCopyColdData(owned, destination, out var length));
        Assert.AreEqual(3, length);
        CollectionAssert.AreEqual(new byte[] { 9, 9 }, destination);
        Assert.AreEqual("010203", ReadCold(world, owned));

        var maxSized = new byte[World.MaxColdBytesPerEntity];
        world.Writer.SetColdData(owned, maxSized);
        var count = World.MaxColdBytesPerWorld / World.MaxColdBytesPerEntity;
        for (var i = 2; i <= count; i++)
            world.Writer.SetColdData(world.Writer.Create(Id(i)), maxSized);

        var extra = world.Writer.Create(Id(count + 1));
        var full = world.GetStorageStats();
        Assert.AreEqual(World.MaxColdBytesPerWorld, full.ColdBytes);
        Assert.AreEqual(count, full.ColdBuffers);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => world.Writer.SetColdData(extra, [5]));
        Assert.AreEqual(full, world.GetStorageStats());
        world.Writer.SetColdData(owned, []);
        world.Writer.SetColdData(extra, [5]);
        Assert.AreEqual("05", ReadCold(world, extra));
        Assert.IsNull(ReadCold(world, owned));
        world.Writer.Destroy(extra);
        Assert.AreEqual(count - 1, world.GetStorageStats().ColdBuffers);

        var beforeDispose = world.GetStorageStats();
        world.Dispose();
        world.Dispose();
        var afterDispose = world.GetStorageStats();
        Assert.AreEqual(new WorldStorageStats(0, 0, 0, 0, 0, 0,
            beforeDispose.ChunkAllocations, beforeDispose.ChunkAllocations, 0, 0, 0,
            beforeDispose.ColdBufferAllocations, beforeDispose.ColdBufferAllocations), afterDispose);
        Assert.ThrowsExactly<ObjectDisposedException>(() => world.Writer.Destroy(owned));
        Assert.ThrowsExactly<ObjectDisposedException>(() => world.Writer.SetColdData(owned, [7]));
        Assert.ThrowsExactly<ObjectDisposedException>(() => world.TryCopyColdData(owned, [], out _));
        Assert.AreEqual("010203", ReadCold(other, independent));
    }

    [TestMethod]
    [DataRow(Small)]
    [DataRow(Medium)]
    [DataRow(Large)]
    public void SeededChurnMatchesMapAfterEveryOperation(int budget)
    {
        const int operations = 2500;
        var random = new Random(Seed);
        using var world = new World(Seed, budget);
        RegisterFixture(world);
        var live = new Dictionary<PersistentEntityId, Snapshot>();
        var stale = new List<EntityReference>();
        var nextId = 1;
        var peakLive = 0;
        var reused = 0;
        var recycledIndices = new HashSet<int>();
        for (var operation = 0; operation < operations; operation++)
        {
            var action = "select action";
            try
            {
                var choice = live.Count == 0 ? 0 : random.Next(12);
                if (choice <= 1 && live.Count < 80)
                {
                    var id = Id(nextId++);
                    action = $"create {id}";
                    var entity = world.Writer.Create(id);
                    live.Add(id, new(id, entity, null, null, null, null));
                    if (recycledIndices.Contains(entity.Local.Index))
                        reused++;
                }
                else
                {
                    var (id, model) = live.ElementAt(random.Next(live.Count));
                    var entity = model.Entity;
                    action = $"choice {choice} for persistent ID {id} and handle {entity.Local}";
                    switch (choice)
                    {
                        case 0:
                        case 2:
                            world.Writer.Destroy(entity);
                            stale.Add(entity);
                            recycledIndices.Add(entity.Local.Index);
                            live.Remove(id);
                            Assert.IsFalse(world.TryResolve(id, out _));
                            break;
                        case 3:
                        case 4:
                            var motion = new Motion(random.Next(), random.Next());
                            world.Writer.SetComponent(entity, motion);
                            live[id] = model with { Motion = motion };
                            break;
                        case 5:
                            var marker = new Marker(random.Next(2) == 1);
                            world.Writer.SetComponent(entity, marker);
                            live[id] = model with { Marker = marker };
                            break;
                        case 6:
                            var target = live.ElementAt(random.Next(live.Count)).Value;
                            var link = new Link(target.Id, target.Entity);
                            world.Writer.SetComponent(entity, link);
                            live[id] = model with { Link = link };
                            break;
                        case 7:
                            Assert.AreEqual(model.Motion.HasValue, world.Writer.RemoveComponent<Motion>(entity));
                            live[id] = model with { Motion = null };
                            break;
                        case 8:
                            Assert.AreEqual(model.Marker.HasValue, world.Writer.RemoveComponent<Marker>(entity));
                            live[id] = model with { Marker = null };
                            break;
                        case 9:
                            Assert.AreEqual(model.Link.HasValue, world.Writer.RemoveComponent<Link>(entity));
                            live[id] = model with { Link = null };
                            break;
                        case 10:
                            var bytes = new byte[random.Next(5)];
                            random.NextBytes(bytes);
                            world.Writer.SetColdData(entity, bytes);
                            live[id] = model with { Cold = bytes.Length == 0 ? null : Convert.ToHexString(bytes) };
                            break;
                        default:
                            if (stale.Count > 0)
                                AssertRejected(stale[random.Next(stale.Count)], world);
                            break;
                    }
                }

                var stats = world.GetStorageStats();
                Assert.AreEqual(live.Count, stats.LiveEntities);
                Assert.AreEqual(stats.LiveChunks, stats.ChunkAllocations - stats.ChunkReleases);
                Assert.AreEqual((long)budget * stats.LiveChunks, stats.ReservedChunkBytes);
                Assert.AreEqual(live.Values.Count(model => model.Cold is not null), stats.ColdBuffers);
                Assert.AreEqual(live.Values.Sum(model => (model.Cold?.Length ?? 0) / 2), stats.ColdBytes);
                foreach (var model in live.Values)
                    Assert.AreEqual(model, Capture(world, model.Entity));

                peakLive = Math.Max(peakLive, live.Count);
            }
            catch (Exception exception)
            {
                Assert.Fail($"Seed {Seed}, budget {budget}, first differing operation {operation + 1} ({action}). {exception}");
            }
        }

        Assert.IsPositive(reused);
        TestContext.WriteLine($"churn seed={Seed} budget={budget} operations={operations} " +
            $"created={nextId - 1} destroyed={stale.Count} reused={reused} peakLive={peakLive} finalLive={live.Count}");
    }

    private static void AssertRejected(EntityReference invalid, World world)
    {
        Assert.ThrowsExactly<ArgumentException>(() => world.GetPersistentId(invalid));
        Assert.ThrowsExactly<ArgumentException>(() => world.TryGetComponent(invalid, out Motion _));
        Assert.ThrowsExactly<ArgumentException>(() => world.Writer.SetComponent(invalid, new Motion(-1, -2)));
        Assert.ThrowsExactly<ArgumentException>(() => world.Writer.RemoveComponent<Link>(invalid));
        Assert.ThrowsExactly<ArgumentException>(() => world.TryCopyColdData(invalid, [], out _));
        Assert.ThrowsExactly<ArgumentException>(() => world.Writer.SetColdData(invalid, [255]));
        Assert.ThrowsExactly<ArgumentException>(() => world.Writer.Destroy(invalid));
    }

    private static Snapshot Capture(World world, EntityReference entity)
    {
        var id = world.GetPersistentId(entity);
        Assert.IsTrue(world.TryResolve(id, out var resolved));
        Assert.AreEqual(entity, resolved);
        return new(id, entity,
            world.TryGetComponent(entity, out Motion motion) ? motion : null,
            world.TryGetComponent(entity, out Marker marker) ? marker : null,
            world.TryGetComponent(entity, out Link link) ? link : null,
            ReadCold(world, entity));
    }

    private static string? ReadCold(World world, EntityReference entity)
    {
        if (world.TryCopyColdData(entity, [], out var length) || length == 0)
            return null;

        var bytes = new byte[length];
        Assert.IsTrue(world.TryCopyColdData(entity, bytes, out var copied));
        Assert.AreEqual(length, copied);
        return Convert.ToHexString(bytes);
    }

    private static PersistentEntityId Id(int value) => new(new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));

    private static void SetFixture(World world, EntityReference entity, int value, EntityReference target)
    {
        var motion = new Motion(value, -value);
        var marker = new Marker(value == 20);
        var link = new Link(world.GetPersistentId(target), target);
        byte[] bytes = [(byte)value, (byte)(value + 1)];
        world.Writer.SetComponent(entity, motion);
        world.Writer.SetComponent(entity, marker);
        world.Writer.SetComponent(entity, link);
        world.Writer.SetColdData(entity, bytes);
        Assert.AreEqual(new Snapshot(world.GetPersistentId(entity), entity, motion, marker, link,
            Convert.ToHexString(bytes)), Capture(world, entity));
    }

    private static void RegisterFixture(World world)
    {
        world.Components.Register(Schema<Motion>("motion", 4));
        world.Components.Register(Schema<Marker>("marker", 1));
        world.Components.Register(Schema<Link>("link", 4));
    }

    private static ComponentSchema<T> Schema<T>(string key, int alignment) where T : unmanaged =>
        new($"storage.{key}", 1, "storage fixture", Unsafe.SizeOf<T>(), alignment, [],
            static payload => payload.Deserialize<T>(),
            static (writer, value) => JsonSerializer.Serialize(writer, value));

    private readonly record struct Motion(int X, int Y);
    private readonly record struct Marker(bool Visible);
    private readonly record struct Link(PersistentEntityId Target, EntityReference RuntimeTarget);

    [StructLayout(LayoutKind.Sequential, Size = 1024)]
    private readonly record struct Block(long Value);

    [StructLayout(LayoutKind.Sequential, Size = Large)]
    private readonly record struct Oversized(byte Value);

    private sealed record Snapshot(PersistentEntityId Id, EntityReference Entity, Motion? Motion,
        Marker? Marker, Link? Link, string? Cold);
}
