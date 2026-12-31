using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Ecs;

namespace Alpine.Tests;

[TestClass]
public sealed class EcsQueryTests
{
    private const int Seed = 41003;
    private const int Small = 16 * 1024;
    private const int Medium = 32 * 1024;
    private const int Large = 64 * 1024;

    public TestContext TestContext { get; set; }

    [TestMethod]
    public void QuerySetsAreCanonicalAndWorldLocal()
    {
        using var world = Fixture();
        using var other = Fixture();
        Type[] required = [typeof(Position), typeof(State)];
        var plan = world.Query(required, [typeof(Block)], [typeof(Hidden)]);
        required[0] = typeof(Hidden);
        Assert.AreSame(plan, world.Query([typeof(State), typeof(Position), typeof(State)], [typeof(Block)], [typeof(Hidden)]));
        Assert.AreNotSame(plan, other.Query([typeof(Position), typeof(State)], [typeof(Block)], [typeof(Hidden)]));
        Assert.AreNotSame(plan, world.Query([typeof(Position), typeof(State)], excluded: [typeof(Hidden)]));
        Assert.ThrowsExactly<ArgumentException>(() => world.Query([typeof(Position)], [typeof(Position)]));
        Assert.ThrowsExactly<ArgumentException>(() => world.Query([typeof(Position)], excluded: [typeof(Position)]));
        Assert.ThrowsExactly<ArgumentException>(() => world.Query(optional: [typeof(Position)], excluded: [typeof(Position)]));
        Assert.ThrowsExactly<KeyNotFoundException>(() => world.Query(optional: [typeof(uint)]));

        var entity = world.Create(Id(1));
        world.SetComponent(entity, new Position(10));
        world.SetComponent(entity, new State(true));
        using var borrow = plan.BorrowRead();
        var chunk = borrow.Single();
        Assert.AreEqual(entity, chunk.GetEntity(0));
        Assert.IsFalse(chunk.TryGetColumn<Block>(out var absent));
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = absent[0]);
        Assert.ThrowsExactly<InvalidOperationException>(() => chunk.TryGetColumn<Hidden>(out _));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => chunk.GetEntity(-1));
        Assert.IsTrue(chunk.TryGetColumn<Position>(out var positions));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = positions[positions.Count]);
        using var independent = other.Query().BorrowWrite();
        Assert.IsFalse(independent.Any());
        Assert.AreEqual(new WorldQueryStats(2, 1), world.GetQueryStats());
    }

    [TestMethod]
    public void CacheTracksCatalogAndResolvesLiveChunksAtEachBorrow()
    {
        using var world = Fixture();
        var plan = SparseQuery(world);
        var first = world.Create(Id(1));
        world.SetComponent(first, new Position(10));
        var hidden = world.Create(Id(2));
        world.SetComponent(hidden, new Hidden());
        world.SetComponent(hidden, new Position(20));
        var second = world.Create(Id(3));
        Assert.AreEqual(new Row(Id(1), new(10), null, false, null), ReadRows(world, plan).Single());
        Assert.AreEqual(new WorldQueryStats(1, 1), world.GetQueryStats());

        var enter = world.CreateCommandBuffer(new(1, 0));
        enter.SetComponent(first, new State(false));
        enter.SetComponent(second, new Position(30));
        enter.Submit();
        Assert.AreEqual(1, ReadRows(world, plan).Length);
        Assert.AreEqual(0L, world.GetStructuralStats().Barriers);
        Assert.AreEqual("Settlement", world.Playback("Settlement").Barrier);
        CollectionAssert.AreEqual(new Row[]
        {
            new(Id(1), new(10), new(false), false, null),
            new(Id(3), new(30), null, false, null)
        }, ReadRows(world, plan));
        Assert.AreEqual(new WorldQueryStats(1, 2), world.GetQueryStats());

        var before = world.GetStructuralStats();
        using (var write = plan.BorrowWrite())
        {
            foreach (var chunk in write)
                if (chunk.TryGetColumn<State>(out var states))
                    states[0] = new State(true);
        }

        world.SetComponent(second, new Position(31));
        Assert.AreEqual(before, world.GetStructuralStats());
        Assert.AreEqual(new State(true), ReadRows(world, plan)[0].State);
        Assert.AreEqual(2L, world.GetQueryStats().CacheRefreshes);

        var lastChunkReleases = world.GetStorageStats().ChunkReleases;
        var leave = world.CreateCommandBuffer(new(1, 0));
        leave.RemoveComponent<State>(first);
        leave.Submit();
        world.Playback("Settlement");
        Assert.AreEqual(lastChunkReleases + 1, world.GetStorageStats().ChunkReleases);
        Assert.IsTrue(ReadRows(world, plan).All(row => row.State is null));
        Assert.AreEqual(2L, world.GetQueryStats().CacheRefreshes);

        var refill = world.CreateCommandBuffer(new(1, 0));
        refill.SetComponent(second, new State(true));
        refill.SetComponent(refill.Create(Id(4)), new Position(40));
        refill.Submit();
        world.Playback("Settlement");
        Assert.AreEqual(new State(true), ReadRows(world, plan)[1].State);
        Assert.AreEqual(3, ReadRows(world, plan).Length);
        Assert.AreEqual(new WorldQueryStats(1, 2), world.GetQueryStats());
        Assert.AreEqual(new WorldStructuralStats(4, 0, 7, 1, 3, 6, 0, 0, 0), world.GetStructuralStats());
    }

    [TestMethod]
    public void LeakedBorrowsBlockPlaybackAndStaleColumnsFailAfterPlayback()
    {
        using var world = Fixture();
        var entity = world.Create(Id(1));
        world.SetComponent(entity, new Position(1));
        var plan = SparseQuery(world);
        var buffer = world.CreateCommandBuffer(new(0, 0));
        buffer.Destroy(entity);
        buffer.Submit();

        using var read = plan.BorrowRead();
        using var cursor = read.GetEnumerator();
        Assert.IsTrue(cursor.MoveNext());
        var retainedChunk = cursor.Current;
        Assert.IsTrue(retainedChunk.TryGetColumn<Position>(out var retainedColumn));
        Assert.AreEqual(1, Task.Factory.StartNew(() =>
        {
            using var parallelRead = plan.BorrowRead();
            Assert.ThrowsExactly<InvalidOperationException>(() => _ = retainedColumn[0]);
            Assert.ThrowsExactly<InvalidOperationException>(() => read.Dispose());
            return parallelRead.Single().Count;
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).GetAwaiter().GetResult());

        Assert.IsTrue(world.TryGetComponent(entity, out Position copied));
        Assert.AreEqual(new Position(1), copied);
        Assert.ThrowsExactly<InvalidOperationException>(() => retainedColumn[0] = new(99));
        Assert.ThrowsExactly<InvalidOperationException>(() => plan.BorrowWrite());
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Create(Id(2)));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.SetComponent(entity, new State(true)));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Writer.SetComponent(entity, new Position(99)));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Writer.RemoveComponent<Position>(entity));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Writer.Destroy(entity));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Playback("Settlement"));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Dispose());
        Assert.AreEqual(new Position(1), retainedColumn[0]);
        read.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = retainedColumn[0]);

        using (var write = plan.BorrowWrite())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => plan.BorrowRead());
            Assert.ThrowsExactly<InvalidOperationException>(() => plan.BorrowWrite());
            Assert.ThrowsExactly<InvalidOperationException>(() => world.TryGetComponent(entity, out Position _));
            Assert.ThrowsExactly<InvalidOperationException>(() => world.Writer.Destroy(entity));
            Assert.ThrowsExactly<InvalidOperationException>(() => world.Playback("Settlement"));
        }

        Assert.AreEqual(StructuralOutcome.Applied, world.Playback("Settlement").Commands.Single().Outcome);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = retainedColumn[0]);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = retainedChunk.Count);
        Assert.ThrowsExactly<InvalidOperationException>(() => cursor.MoveNext());
        Assert.AreEqual(0, ReadRows(world, plan).Length);
    }

    [TestMethod]
    public void CancellationAndDisposalCloseBuffersAndIsolateTokenLifetimes()
    {
        using var world = Fixture();
        using var other = Fixture();
        var key = new StructuralWorkKey(0, 0);
        var cancelled = world.CreateCommandBuffer(key);
        var cancelledToken = cancelled.Create(Id(5));
        Assert.ThrowsExactly<ArgumentException>(() => world.CreateCommandBuffer(key));
        Assert.ThrowsExactly<ArgumentException>(() => world.Playback(" "));
        Assert.ThrowsExactly<InvalidOperationException>(() => world.Playback("Settlement"));
        cancelled.Submit();
        Assert.ThrowsExactly<InvalidOperationException>(() => cancelled.Submit());
        Assert.ThrowsExactly<InvalidOperationException>(() => cancelled.Create(Id(9)));
        Assert.IsTrue(cancelled.Cancel());
        Assert.IsFalse(cancelled.Cancel());

        var foreign = other.CreateCommandBuffer(key);
        var foreignToken = foreign.Create(Id(5));
        var buffer = world.CreateCommandBuffer(key);
        var token = buffer.Create(Id(6));
        buffer.SetComponent(cancelledToken, new Position(5));
        buffer.SetComponent(foreignToken, new Position(5));
        buffer.SetComponent(token, 5u);
        buffer.SetComponent(token, new Oversized());
        buffer.SetComponent(token, new Position(6));
        var invalid = buffer.Create(default);
        buffer.Destroy(invalid);
        buffer.Submit();
        Assert.IsFalse(cancelled.Cancel());
        CollectionAssert.AreEqual(new[]
        {
            StructuralOutcome.Applied, StructuralOutcome.ForeignBuffer, StructuralOutcome.ForeignWorld,
            StructuralOutcome.UnregisteredComponent, StructuralOutcome.ComponentSetTooLarge, StructuralOutcome.Applied,
            StructuralOutcome.InvalidPersistentId, StructuralOutcome.UnresolvedToken
        }, world.Playback("Settlement").Commands.Select(result => result.Outcome).ToArray());
        Assert.IsFalse(world.TryResolve(Id(5), out _));
        Assert.AreEqual(new Row(Id(6), new(6), null, false, null), ReadRows(world, SparseQuery(world)).Single());
        Assert.ThrowsExactly<InvalidOperationException>(() => buffer.Destroy(token));
        Assert.IsFalse(buffer.Cancel());

        var submitted = world.CreateCommandBuffer(key);
        submitted.Create(Id(7));
        submitted.Submit();
        var open = world.CreateCommandBuffer(new(0, 1));
        open.Create(Id(8));
        world.Dispose();
        world.Dispose();
        Assert.AreEqual(new WorldStructuralStats(1, 0, 1, 0, 1, 2, 0, 6, 3), world.GetStructuralStats());
        Assert.AreEqual(0, world.GetStorageStats().LiveEntities);
        Assert.AreEqual(0L, world.GetStorageStats().LiveChunks);
        Assert.AreEqual(0, world.GetQueryStats().CachedQueries);
        Assert.IsFalse(submitted.Cancel());
        Assert.ThrowsExactly<InvalidOperationException>(() => open.Create(Id(9)));
        Assert.ThrowsExactly<ObjectDisposedException>(() => open.Submit());
        Assert.ThrowsExactly<ObjectDisposedException>(() => world.Playback("Settlement"));
        Assert.ThrowsExactly<ObjectDisposedException>(() => world.CreateCommandBuffer(key));
        foreign.Submit();
        Assert.AreEqual(StructuralOutcome.Applied, other.Playback("Settlement").Commands.Single().Outcome);
        Assert.IsTrue(other.TryResolve(Id(5), out _));
    }

    [TestMethod]
    [DataRow(Small)]
    [DataRow(Medium)]
    [DataRow(Large)]
    public void ShuffledWorkersMatchSerialStateAndDiagnostics(int budget)
    {
        var random = new Random(Seed);
        var initial = Enumerable.Range(1, 96).Select(i => new Row(Id(i), new(random.Next(1000)),
            (i - 1) / 12 % 2 == 0 ? new State(false) : null, i % 12 != 1, new Block(i))).ToArray();
        Work[] work =
        [
            new(new(1, 9), [Destroy(1), Create(201), Set(-201, 201), Set(1, 900), Set(13, 130)]),
            new(new(2, 1), [Set(13, 180), Remove(13), Remove(13), Create(201), Destroy(-201)]),
            new(new(2, 2), [Set(13, 280), Destroy(25), Destroy(25), Create(25), Set(25, 999), Set(-25, 250)]),
            new(new(3, 0), [Remove(49), Set(37, 370), Set(13, 380)])
        ];
        var (expectedRows, diagnostics, stats) = SerialReference(initial, work);
        for (var workers = 1; workers <= 4; workers++)
        {
            var arrival = work.ToArray();
            random.Shuffle(arrival);
            using var world = Fixture(budget);
            var entities = new Dictionary<PersistentEntityId, EntityReference>();
            foreach (var row in initial)
            {
                var entity = world.Create(row.Id);
                entities.Add(row.Id, entity);
                world.SetComponent(entity, row.Position!.Value);
                world.SetComponent(entity, row.Block!.Value);
                if (row.State is { } state)
                    world.SetComponent(entity, state);
                if (row.Hidden)
                    world.SetComponent(entity, new Hidden());
            }

            var sparse = SparseQuery(world);
            var all = world.Query(optional: [typeof(Position), typeof(State), typeof(Block), typeof(Hidden)]);
            var original = world.GetStructuralStats();
            var before = ReadRows(world, sparse);
            Assert.AreEqual(8, before.Length);
            var chunkCapacity = budget / 1024 - 1;
            var expectedChunks = initial.GroupBy(row => (row.Hidden, HasState: row.State.HasValue))
                .Sum(rows => (rows.Count() + chunkCapacity - 1) / chunkCapacity);
            Assert.AreEqual((long)expectedChunks, world.GetStorageStats().LiveChunks);
            var buffers = arrival.Select(item => world.CreateCommandBuffer(item.Key)).ToArray();
            Parallel.For(0, arrival.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, index =>
                Record(arrival[index], buffers[index], entities));
            foreach (var buffer in buffers)
                buffer.Submit();

            var context = $"seed={Seed}, budget={budget}, workers={workers}";
            CollectionAssert.AreEqual(before, ReadRows(world, sparse), context);
            var actual = world.Playback("Settlement");
            for (var index = 0; index < diagnostics.Length; index++)
                Assert.AreEqual(diagnostics[index], actual.Commands[index], $"{context}, first differing command {index}");
            Assert.HasCount(diagnostics.Length, actual.Commands);
            CollectionAssert.AreEqual(expectedRows, ReadRows(world, all, includeAllColumns: true), context);
            CollectionAssert.AreEqual(expectedRows.Where(row => row.Position.HasValue && !row.Hidden)
                .Select(row => row with { Block = null }).ToArray(), ReadRows(world, sparse), context);
            Assert.AreEqual(stats with
            {
                Created = original.Created + stats.Created,
                ComponentAdds = original.ComponentAdds + stats.ComponentAdds
            }, world.GetStructuralStats(), context);
            Assert.IsTrue(world.TryResolve(Id(201), out var replacement));
            var expired = entities[Id(1)];
            Assert.AreEqual(new LocalEntityHandle(expired.Local.Index, expired.Local.Generation + 1), replacement.Local);
            Assert.ThrowsExactly<ArgumentException>(() => world.TryGetComponent(expired, out Position _));
            Assert.AreEqual(new WorldQueryStats(2, 3), world.GetQueryStats());
            TestContext.WriteLine($"{context}, arrival={string.Join(",", arrival.Select(item => item.Key))}, " +
                $"rows={expectedRows.Length}, commands={actual.Commands.Count}, stats={stats}, queryRefreshes=3");
        }
    }

    private static void Record(Work work, StructuralCommandBuffer buffer,
        IReadOnlyDictionary<PersistentEntityId, EntityReference> original)
    {
        var tokens = new Dictionary<int, DeferredEntity>();
        foreach (var command in work.Commands)
        {
            if (command.Kind == StructuralCommandKind.Create)
            {
                tokens.Add(command.Target, buffer.Create(Id(command.Target)));
                continue;
            }

            StructuralTarget target = command.Target < 0
                ? tokens[-command.Target] : original[Id(command.Target)];
            switch (command.Kind)
            {
                case StructuralCommandKind.SetComponent: buffer.SetComponent(target, new Position(command.Value)); break;
                case StructuralCommandKind.RemoveComponent: buffer.RemoveComponent<Position>(target); break;
                case StructuralCommandKind.Destroy: buffer.Destroy(target); break;
            }
        }
    }

    // The serial model keeps persistent rows in a map and represents lifetimes by object identity.
    private static (Row[] Rows, StructuralCommandResult[] Diagnostics, WorldStructuralStats Stats)
        SerialReference(Row[] initial, Work[] ordered)
    {
        var original = initial.ToDictionary(row => row.Id, row => new Lifetime(row));
        var live = new Dictionary<PersistentEntityId, Lifetime>(original);
        var diagnostics = new List<StructuralCommandResult>();
        var stats = new WorldStructuralStats(Barriers: 1, Created: 0, Destroyed: 0, ComponentAdds: 0,
            ComponentRemoves: 0, Applied: 0, NoChange: 0, Rejected: 0, Cancelled: 0);
        foreach (var work in ordered)
        {
            var tokens = new Dictionary<int, Lifetime>();
            for (var sequence = 0; sequence < work.Commands.Length; sequence++)
            {
                var command = work.Commands[sequence];
                var outcome = Apply(command, tokens);
                diagnostics.Add(new(work.Key, sequence, command.Kind, outcome));
                stats = outcome switch
                {
                    StructuralOutcome.Applied => stats with { Applied = stats.Applied + 1 },
                    StructuralOutcome.NoChange => stats with { NoChange = stats.NoChange + 1 },
                    _ => stats with { Rejected = stats.Rejected + 1 }
                };
            }
        }

        return (live.Values.Select(item => item.Row).OrderBy(row => row.Id.Value).ToArray(), diagnostics.ToArray(), stats);

        StructuralOutcome Apply(Command command, Dictionary<int, Lifetime> tokens)
        {
            if (command.Kind == StructuralCommandKind.Create)
            {
                var id = Id(command.Target);
                var created = new Lifetime(new(id, null, null, false, null));
                if (!live.TryAdd(id, created))
                    return StructuralOutcome.DuplicatePersistentId;

                tokens.Add(command.Target, created);
                stats = stats with { Created = stats.Created + 1 };
                return StructuralOutcome.Applied;
            }

            var item = command.Target < 0 ? tokens.GetValueOrDefault(-command.Target) : original[Id(command.Target)];
            if (item is null)
                return StructuralOutcome.UnresolvedToken;
            if (live.GetValueOrDefault(item.Row.Id) != item)
                return StructuralOutcome.StaleEntity;

            switch (command.Kind)
            {
                case StructuralCommandKind.Destroy:
                    live.Remove(item.Row.Id);
                    stats = stats with { Destroyed = stats.Destroyed + 1 };
                    break;
                case StructuralCommandKind.SetComponent:
                    if (item.Row.Position is null)
                        stats = stats with { ComponentAdds = stats.ComponentAdds + 1 };
                    item.Row = item.Row with { Position = new(command.Value) };
                    break;
                case StructuralCommandKind.RemoveComponent:
                    if (item.Row.Position is null)
                        return StructuralOutcome.NoChange;
                    item.Row = item.Row with { Position = null };
                    stats = stats with { ComponentRemoves = stats.ComponentRemoves + 1 };
                    break;
            }

            return StructuralOutcome.Applied;
        }
    }

    private static WorldQuery SparseQuery(World world) =>
        world.Query([typeof(Position)], [typeof(State)], [typeof(Hidden)]);

    private static Row[] ReadRows(World world, WorldQuery plan, bool includeAllColumns = false)
    {
        using var read = plan.BorrowRead();
        var rows = new List<Row>();
        foreach (var chunk in read)
        {
            var hasPosition = chunk.TryGetColumn<Position>(out var positions);
            var hasState = chunk.TryGetColumn<State>(out var states);
            QueryColumn<Block> blocks = default;
            var hasBlock = includeAllColumns && chunk.TryGetColumn(out blocks);
            var hidden = includeAllColumns && chunk.TryGetColumn<Hidden>(out _);
            for (var row = 0; row < chunk.Count; row++)
                rows.Add(new Row(world.GetPersistentId(chunk.GetEntity(row)), hasPosition ? positions[row] : null,
                    hasState ? states[row] : null, hidden, hasBlock ? blocks[row] : null));
        }

        return rows.OrderBy(row => row.Id.Value).ToArray();
    }

    private static World Fixture(int budget = Medium)
    {
        var world = new World(Seed, budget);
        world.Components.Register(Schema<Position>("position", 4));
        world.Components.Register(Schema<State>("state", 1));
        world.Components.Register(Schema<Hidden>("hidden", 1));
        world.Components.Register(Schema<Block>("block", 8));
        world.Components.Register(Schema<Oversized>("oversized", 1));
        return world;
    }

    private static ComponentSchema<T> Schema<T>(string key, int alignment) where T : unmanaged =>
        new($"queries.{key}", 1, "query fixture", Unsafe.SizeOf<T>(), alignment, [],
            static payload => payload.Deserialize<T>(), static (writer, value) => JsonSerializer.Serialize(writer, value));

    private static PersistentEntityId Id(int value) => new(new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));

    private static Command Create(int id) => new(StructuralCommandKind.Create, id);
    private static Command Destroy(int id) => new(StructuralCommandKind.Destroy, id);
    private static Command Remove(int id) => new(StructuralCommandKind.RemoveComponent, id);
    private static Command Set(int id, int value) => new(StructuralCommandKind.SetComponent, id, value);

    private readonly record struct Position(int Value);
    private readonly record struct State(bool Occupied);
    private readonly record struct Hidden;
    [StructLayout(LayoutKind.Sequential, Size = 1024)]
    private readonly record struct Block(long Value);
    [StructLayout(LayoutKind.Sequential, Size = Large)]
    private readonly record struct Oversized(byte Value);
    private readonly record struct Row(PersistentEntityId Id, Position? Position, State? State, bool Hidden, Block? Block);
    private readonly record struct Command(StructuralCommandKind Kind, int Target, int Value = 0);
    private sealed record Work(StructuralWorkKey Key, Command[] Commands);
    private sealed class Lifetime(Row row) { public Row Row { get; set; } = row; }
}
