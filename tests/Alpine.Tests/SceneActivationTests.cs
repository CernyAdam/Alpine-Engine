using System.Collections.Immutable;
using System.Numerics;
using Alpine.Core;
using Alpine.Ecs;
using Alpine.Runtime;
using Alpine.Scenes;

namespace Alpine.Tests;

[TestClass]
public sealed class SceneActivationTests
{
    private const double Origin = 1_000_000_000_000.125;
    private const double PointToleranceMeters = 0.001;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly SceneNodeAddress Hall = Address(1, 10);
    private static readonly SceneNodeAddress Witness = Address(1, 5);
    private static readonly SceneNodeAddress StaticChild = Address(1, 6);
    private static readonly SceneNodeAddress Alternate = Address(1, 20);
    private static readonly SceneCpuAssetKey DoorMesh = Mesh(2);

    private readonly SceneFormat format = new([
        SceneStage.TransformSchema, SceneStage.FlagsSchema,
        new("fixture.socket", 1, [new(1, SceneFieldKind.Integer)]),
        new("fixture.hall-links", 1, [
            new(1, SceneFieldKind.SourceReference, TargetType: "fixture.socket"),
            new(2, SceneFieldKind.SourceReference, TargetType: "fixture.socket"),
            new(3, SceneFieldKind.SourceReference, Required: false, TargetType: "fixture.socket")]),
        new("fixture.door-links", 1, [new(1, SceneFieldKind.SourceReference, TargetType: "fixture.socket"),
            new(2, SceneFieldKind.SourceReference, TargetType: "fixture.socket")]),
        new("fixture.mesh", 1, [new(1, SceneFieldKind.AssetReference, TargetType: "fixture.mesh"),
            new(2, SceneFieldKind.AssetReference, Required: false, TargetType: "fixture.mesh")])
    ]);

    [TestMethod]
    [DataRow(16)]
    [DataRow(32)]
    [DataRow(64)]
    public async Task InstancesResolveByAddressAndExactSlotRegardlessOfRowOrder(int kib)
    {
        var fixture = Load();
        var reversed = fixture.Reverse();
        var expectedBytes = format.Normalize(fixture.Source, fixture.Dependencies);
        CollectionAssert.AreEqual(expectedBytes, format.Normalize(reversed.Source, reversed.Dependencies));
        using var normalized = new MemoryStream(expectedBytes);
        var reloaded = fixture with { Source = format.Read(normalized) };
        var tracker = new AssetTracker();
        using var runtime = new SceneRuntime(kib * 1024);
        using var first = await Stage(reloaded, tracker.Resolve);
        long revision = runtime.PublishAtBarrier(first);
        var baseline = View(runtime);
        AssertLinks(baseline);
        Assert.AreEqual(12, baseline.Entities.Length);
        Assert.AreEqual(12, baseline.TransformUpdates);
        Assert.AreEqual(2, tracker.Live);
        Assert.IsLessThan(baseline[Hall].Entity.Local.Index, baseline[Witness].Entity.Local.Index,
            "The child's ECS index precedes its parent's.");
        CollectionAssert.AreEqual(baseline.Entities.Select(entity => entity.Address).ToArray(),
            baseline.Entities.OrderBy(entity => Depth(baseline, entity)).Select(entity => entity.Address).ToArray());

        using var reversedStage = await Stage(reversed, tracker.Resolve);
        Assert.AreEqual(revision + 1, runtime.PublishAtBarrier(reversedStage));
        var again = View(runtime);
        AssertLinks(again);
        foreach (var before in baseline.Entities)
        {
            var after = again[before.Address];
            Assert.AreEqual(before.PersistentId, after.PersistentId);
            Assert.AreEqual(before.World, after.World);
            Assert.AreEqual(before.Parent, after.Parent);
            Assert.AreNotEqual(before.Entity.World, after.Entity.World);
        }
        AssertRetired(runtime, revision);
        runtime.UnloadAtBarrier();
        AssertRetired(runtime, revision + 1);
        Assert.AreEqual(0, tracker.Live);
        Assert.AreEqual(4, tracker.Peak, "Two reservations per revision during a swap.");
        Console.WriteLine($"Activation v1, {kib} KiB chunks, 12 entities, 6 exact links, 2 CPU leases per revision.");
    }

    [TestMethod]
    public void CopyRemapsInstanceDeclarationsAndOwnedReferencesTogether()
    {
        var fixture = Load();
        var copy = format.Copy(fixture.Source, fixture.Dependencies);
        var original = SceneActivationPlan.Prepare(format, fixture.Source, fixture.Dependencies);
        var copied = SceneActivationPlan.Prepare(format, copy, fixture.Dependencies);
        Assert.IsFalse(original.Nodes.Select(node => node.Address).Intersect(
            copied.Nodes.Select(node => node.Address)).Any());
        foreach (var instance in copy.Instances)
        {
            Assert.IsFalse(fixture.Source.Instances.Any(owned => owned.Id == instance.Id));
            var root = copied.Nodes.Single(node => node.Address.Instance == instance.Id &&
                node.Parent?.Instance is null);
            Assert.AreEqual(instance.Source, root.Address.Source.Asset);
            Assert.AreEqual(new SourceObjectId(copy.Asset, instance.Parent!.Value), root.Parent!.Value.Source);
        }
        var originalOwners = original.Nodes.Single(node => node.Address == Hall);
        var copyOwners = copied.Nodes.Single(node => node.Address.Instance is null && node.Links.Length == 2);
        foreach (var link in copyOwners.Links)
        {
            var before = originalOwners.Links.Single(candidate => candidate.Field == link.Field);
            Assert.AreEqual(before.Target.Source, link.Target.Source);
            Assert.AreEqual(before.TargetSlot, link.TargetSlot);
            Assert.AreNotEqual(before.Target.Instance, link.Target.Instance);
        }
    }

    [TestMethod]
    public async Task DirtyTransformsAndRuntimeActivityPropagateThroughOnlyTheirSubtree()
    {
        var tracker = new AssetTracker();
        using var runtime = new SceneRuntime();
        using var stage = await SceneStage.PrepareAsync(format, _ =>
        {
            var fixture = Load();
            return (fixture.Source, fixture.Dependencies);
        }, PersistentId, tracker.Resolve);
        long revision = runtime.PublishAtBarrier(stage);
        var start = View(runtime);
        Assert.IsFalse(start[Hall].RuntimeActive);
        Assert.IsFalse(start[Witness].RuntimeActive);
        Assert.IsTrue(start[Witness].Flags.RuntimeActive);
        Assert.IsTrue(start[Witness].Flags.Visible);
        Assert.IsTrue(start[Witness].Flags.Collidable);
        Assert.IsTrue(start[Witness].Flags.Exportable);
        Assert.IsTrue(start[Witness].Flags.Selectable);
        Assert.IsFalse(start[Address(2, 1, 1)].RuntimeActive);
        Assert.IsTrue(start[Address(2, 1, 2)].RuntimeActive);
        Assert.IsFalse(runtime.PublishChangesAtBarrier(revision));
        Assert.AreSame(start, View(runtime));

        runtime.SetFlags(revision, Hall, start[Hall].Flags with { RuntimeActive = true, Visible = false });
        Assert.IsTrue(runtime.PublishChangesAtBarrier(revision));
        var enabled = View(runtime);
        Assert.IsFalse(enabled[Hall].Flags.Visible);
        Assert.IsFalse(enabled[Hall].Flags.Selectable);
        Assert.IsTrue(enabled[Hall].Flags.Collidable);
        Assert.IsTrue(enabled[Hall].Flags.Exportable);
        Assert.IsTrue(enabled[Witness].RuntimeActive);
        Assert.IsTrue(enabled[Address(2, 1, 1)].RuntimeActive);
        Assert.AreEqual(0, enabled.TransformUpdates);

        var moved = enabled[Hall].Local with { Position = new(Origin + 8, 24, 35) };
        Assert.IsTrue(runtime.SetLocal(revision, Hall, moved));
        Assert.AreSame(enabled, View(runtime));
        Assert.IsTrue(runtime.PublishChangesAtBarrier(revision));
        var after = View(runtime);
        Assert.AreEqual(4, after.TransformUpdates);
        Assert.IsLessThan(PointToleranceMeters, Distance(new WorldPosition(Origin + 9, 21, 37), after[Witness].World.Position));
        Assert.AreEqual(start[StaticChild].World, after[StaticChild].World);
        Assert.AreEqual(start[Address(2, 1, 2)].World, after[Address(2, 1, 2)].World);
        Assert.IsFalse(runtime.PublishChangesAtBarrier(revision));
    }

    [TestMethod]
    public async Task ReparentUsesIndependentWorldPointExpectationsAndRejectsInvalidEditsAtomically()
    {
        var tracker = new AssetTracker();
        using var runtime = new SceneRuntime();
        using var stage = await Stage(Load(), tracker.Resolve);
        long revision = runtime.PublishAtBarrier(stage);
        var start = View(runtime);
        WorldPosition[] points = [new(0, 0, 0), new(1, 2, 3), new(-2, 1, -1)];
        WorldPosition[] expected = [new(Origin + 1, 17, 32), new(Origin + 13, 19, 38), new(Origin - 3, 13, 35)];
        AssertPoints(start[Witness].World, points, expected);

        Assert.AreEqual(SceneReparentResult.Cycle, runtime.ReparentPreserveLocal(revision, Hall, Witness));
        Assert.AreEqual(SceneReparentResult.Unrepresentable,
            runtime.ReparentPreserveWorld(revision, Witness, Address(1, 30)));
        Assert.AreEqual(SceneReparentResult.Unrepresentable,
            runtime.ReparentPreserveWorld(revision, Witness, Address(1, 40)));
        Assert.IsFalse(runtime.PublishChangesAtBarrier(revision));
        Assert.AreSame(start, View(runtime));

        Assert.AreEqual(SceneReparentResult.Applied, runtime.ReparentPreserveWorld(revision, Witness, Alternate));
        Assert.IsTrue(runtime.PublishChangesAtBarrier(revision));
        var preserved = View(runtime)[Witness];
        Assert.AreEqual(Alternate, preserved.Parent);
        Assert.AreNotEqual(start[Witness].Local, preserved.Local);
        AssertPoints(preserved.World, points, expected);
        Assert.IsTrue(preserved.RuntimeActive);

        Assert.AreEqual(SceneReparentResult.Applied, runtime.ReparentPreserveWorld(revision, Witness, null));
        Assert.IsTrue(runtime.PublishChangesAtBarrier(revision));
        AssertPoints(View(runtime)[Witness].World, points, expected);
        Assert.AreEqual(SceneReparentResult.Unrepresentable,
            runtime.ReparentPreserveLocal(revision, Witness, Hall), "A precise world root cannot become an unbounded local offset.");

        Assert.IsTrue(runtime.SetLocal(revision, Witness, start[Witness].Local));
        Assert.AreEqual(SceneReparentResult.Applied, runtime.ReparentPreserveLocal(revision, Witness, Alternate));
        Assert.IsTrue(runtime.PublishChangesAtBarrier(revision));
        var local = View(runtime)[Witness];
        Assert.AreEqual(start[Witness].Local, local.Local);
        WorldPosition[] moved = [new(Origin + 12, 26, 38), new(Origin + 36, 38, 34), new(Origin + 4, 32, 46)];
        AssertPoints(local.World, points, moved);
        Console.WriteLine("Three independent world points matched before reparenting, after preserve-world, and after preserve-local.");
    }

    [TestMethod]
    public async Task InvalidGraphsAndRequiredSocketsFailBeforeAssetAcquisition()
    {
        var fixture = Load();
        var tracker = new AssetTracker();
        var cyclicObjects = fixture.Source.Objects.Select(obj => obj.Id == Hall.Source.Object
            ? obj with { Parent = Witness.Source.Object } : obj).ToImmutableArray();
        var cycle = fixture with { Source = fixture.Source with { Objects = cyclicObjects } };
        await Assert.ThrowsExactlyAsync<SceneFormatException>(async () => await Stage(cycle, tracker.Resolve));
        var self = fixture.Source.Instances[0] with { Source = fixture.Source.Asset };
        var recursive = fixture with { Source = fixture.Source with { Instances = [self, .. fixture.Source.Instances.Skip(1)] } };
        await Assert.ThrowsExactlyAsync<SceneFormatException>(async () => await Stage(recursive, tracker.Resolve));

        var door = fixture.Dependencies[0];
        var badDoor = door with
        {
            Objects = door.Objects.Select(obj => obj with
            {
                Components = obj.Components.Where(component => component.Slot != Slot(5)).ToImmutableArray()
            }).ToImmutableArray()
        };
        var missingSocket = fixture with { Dependencies = [badDoor, fixture.Dependencies[1]] };
        var error = await Assert.ThrowsExactlyAsync<SceneFormatException>(async () =>
            await Stage(missingSocket, tracker.Resolve));
        StringAssert.Contains(error.Message, Slot(5).Value.ToString("D"));

        var extraStop = fixture.Source.Instances[0] with { Id = Instance(4) };
        var ambiguous = fixture with { Source = fixture.Source with { Instances = [.. fixture.Source.Instances, extraStop] } };
        var ambiguousError = await Assert.ThrowsExactlyAsync<SceneFormatException>(async () =>
            await Stage(ambiguous, tracker.Resolve));
        StringAssert.Contains(ambiguousError.Message, "exactly one activated copy");
        Assert.AreEqual(0, tracker.Acquired);
    }

    [TestMethod]
    public async Task InterruptedLoadAndMissingRequiredAssetPreservePreviousScene()
    {
        var fixture = Load();
        var tracker = new AssetTracker();
        using var runtime = new SceneRuntime();
        using var first = await Stage(fixture, tracker.Resolve);
        long revision = runtime.PublishAtBarrier(first);
        var original = View(runtime);
        using var cancel = new CancellationTokenSource();
        var acquired = Signal();
        var continueLoad = Signal();
        var interrupted = Stage(fixture, (key, stop) =>
        {
            var lease = tracker.Resolve(key, stop);
            acquired.TrySetResult();
            continueLoad.Task.GetAwaiter().GetResult();
            return lease;
        }, cancel.Token);
        try
        {
            await acquired.Task.WaitAsync(Timeout);
            Assert.AreEqual(3, tracker.Live);
            Assert.AreSame(original, View(runtime));
            cancel.Cancel();
        }
        finally
        {
            continueLoad.TrySetResult();
        }
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await interrupted.WaitAsync(Timeout));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await Stage(fixture,
            (key, stop) => key == Mesh(1) ? null : tracker.Resolve(key, stop)));
        Assert.AreEqual(2, tracker.Live);
        Assert.AreEqual(revision, runtime.CurrentRevision);
        Assert.AreSame(original, View(runtime));

        using var ready = await Stage(fixture, tracker.Resolve);
        Assert.ThrowsExactly<OperationCanceledException>(() => runtime.PublishAtBarrier(ready, cancel.Token));
        Assert.AreEqual(2, tracker.Live);
        Assert.AreSame(original, View(runtime));
        AssertRetiredAfterUnload(runtime, tracker, revision);
    }

    [TestMethod]
    public async Task UnloadClosesAdmissionCancelsJobsAndWaitsForOutstandingLease()
    {
        var tracker = new AssetTracker();
        var fixture = Load();
        using var runtime = new SceneRuntime();
        using var stage = await Stage(fixture, tracker.Resolve);
        long revision = runtime.PublishAtBarrier(stage);
        using var external = runtime.AcquireView()!;
        var started = Signal();
        var canceled = Signal();
        var allowExit = Signal();
        var job = runtime.TryStartJob(revision, async (view, stop) =>
        {
            using var registration = stop.Register(() => canceled.TrySetResult());
            started.SetResult();
            await allowExit.Task;
            Assert.AreEqual(revision, view.View.Revision);
            Assert.AreEqual(DoorMesh, view.GetAsset<SceneCpuAssetKey>(DoorMesh));
            stop.ThrowIfCancellationRequested();
        })!;

        Task? unload = null;
        try
        {
            await started.Task.WaitAsync(Timeout);
            unload = Task.Run(runtime.UnloadAtBarrier);
            await canceled.Task.WaitAsync(Timeout);
            Assert.IsNull(runtime.AcquireView());
            Assert.IsNull(runtime.TryStartJob(revision, (_, _) => throw new AssertFailedException("Retired callback ran.")));
            Assert.IsFalse(unload.IsCompleted);
            Assert.AreEqual(2, tracker.Live);
            allowExit.TrySetResult();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await job.WaitAsync(Timeout));
            Assert.IsFalse(unload.IsCompleted);
            Assert.AreEqual(DoorMesh, external.GetAsset<SceneCpuAssetKey>(DoorMesh));
        }
        finally
        {
            allowExit.TrySetResult();
            external.Dispose();
            if (unload is not null)
                await unload.WaitAsync(Timeout);
        }

        AssertRetired(runtime, revision);
        Assert.AreEqual(0, tracker.Live);
        using var next = await Stage(fixture, tracker.Resolve);
        long replacement = runtime.PublishAtBarrier(next);
        Assert.AreNotEqual(revision, replacement);
        var rejected = await Task.Run(() => runtime.TryStartJob(revision,
            (_, _) => throw new AssertFailedException("Delayed callback reached the replacement.")) is null);
        Assert.IsTrue(rejected);
        AssertRetiredAfterUnload(runtime, tracker, replacement);
    }

    [TestMethod]
    public async Task PinnedViewBackpressureKeepsEditsPendingUntilTheBarrierCanPublish()
    {
        var tracker = new AssetTracker();
        using var runtime = new SceneRuntime();
        using var stage = await Stage(Load(), tracker.Resolve);
        long revision = runtime.PublishAtBarrier(stage);
        using var pinned = runtime.AcquireView()!;
        var original = pinned.View[Hall].Local;
        for (int step = 1; step <= 3; step++)
        {
            var transform = original with { Position = new(Origin + step, 20, 30) };
            Assert.IsTrue(runtime.SetLocal(revision, Hall, transform));
            Assert.AreEqual(step < 3, runtime.PublishChangesAtBarrier(revision));
        }
        Assert.AreEqual(original, pinned.View[Hall].Local);
        Assert.AreEqual(Origin + 2, View(runtime)[Hall].World.Position.X);
        pinned.Dispose();
        Assert.IsTrue(runtime.PublishChangesAtBarrier(revision));
        Assert.AreEqual(Origin + 3, View(runtime)[Hall].World.Position.X);
    }

    [TestMethod]
    public void RepeatedPresentationSwapsLeaveSimulationWorldAndTicksAlive()
    {
        var fixture = Load();
        var tracker = new AssetTracker();
        using var runtime = new SceneRuntime();
        var world = new World(seed: 41009);
        var persistent = new PersistentEntityId(Id(0x96000000, 1));
        var handle = world.Create(persistent);
        using var session = new WorldSession(world, new TickCounter(), new RuntimeDiagnostics(RuntimeHostKind.Headless));
        Assert.IsTrue(session.Start());
        const int swaps = 25;
        for (int i = 1; i <= swaps; i++)
        {
            using var stage = Stage(i % 2 == 0 ? fixture : fixture.Reverse(), tracker.Resolve).GetAwaiter().GetResult();
            Assert.AreEqual((long)i, runtime.PublishAtBarrier(stage));
            if (i > 1)
                AssertRetired(runtime, i - 1);
            Assert.AreEqual(2, tracker.Live);
            Assert.AreEqual(1, session.Step(1).TicksAdvanced);
            Assert.IsTrue(world.TryResolve(persistent, out var actual));
            Assert.AreEqual(handle, actual);
        }

        AssertRetiredAfterUnload(runtime, tracker, swaps);
        Assert.AreEqual(1, session.Step(1).TicksAdvanced);
        Assert.AreEqual(26L, session.CompletedTick);
        Assert.IsTrue(world.TryGetResource<long>(out var tick));
        Assert.AreEqual(26L, tick);
        Assert.AreEqual(50, tracker.Acquired);
        Console.WriteLine("25 published revisions, 26 independent simulation ticks, 50 CPU leases acquired and released.");
    }

    private static void AssertLinks(SceneView view)
    {
        var firstAddress = new SceneInstanceAddress(Instance(1), ObjectId(1), Slot(5));
        var secondAddress = firstAddress with { Instance = Instance(2) };
        var first = view.Resolve(firstAddress);
        var second = view.Resolve(secondAddress);
        Assert.AreEqual(first.Address.Source, second.Address.Source);
        Assert.AreNotEqual(first.PersistentId, second.PersistentId);
        Assert.AreNotEqual(first.Entity, second.Entity);
        var hallFields = view[Hall].Components[Slot(3)];
        Assert.AreEqual(new SceneEntityLink(second.Entity, Slot(5)), hallFields.Get<SceneEntityLink>(1));
        Assert.AreEqual(new SceneEntityLink(first.Entity, Slot(4)), hallFields.Get<SceneEntityLink>(2));
        Assert.IsFalse(hallFields.Fields.ContainsKey(3));
        Assert.AreEqual(11L, first.Components[Slot(4)].Get<long>(1));
        Assert.AreEqual(22L, second.Components[Slot(5)].Get<long>(1));

        var stop = view[Address(3, 1, 3)];
        foreach (var socket in new[] { first, second })
        {
            var parent = view[socket.Parent!.Value];
            Assert.IsLessThan(parent.Entity.Local.Index, socket.Entity.Local.Index);
            var fields = parent.Components[Slot(3)];
            Assert.AreEqual(new SceneEntityLink(socket.Entity, Slot(5)), fields.Get<SceneEntityLink>(1));
            Assert.AreEqual(new SceneEntityLink(stop.Entity, Slot(5)), fields.Get<SceneEntityLink>(2));
            Assert.AreEqual(DoorMesh, parent.Components[Slot(7)].Get<SceneCpuAssetKey>(1));
            Assert.IsFalse(parent.Components[Slot(7)].Fields.ContainsKey(2));
        }
    }

    private static double Distance(WorldPosition a, WorldPosition b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    private static void AssertPoints(WorldPose pose, WorldPosition[] points, WorldPosition[] expected)
    {
        for (int i = 0; i < points.Length; i++)
            Assert.IsLessThan(PointToleranceMeters, Distance(expected[i], pose.TransformPoint(points[i])), $"Point {i}.");
    }

    private static int Depth(SceneView view, SceneViewEntity entity) =>
        entity.Parent is { } parent ? 1 + Depth(view, view[parent]) : 0;

    private static SceneView View(SceneRuntime runtime)
    {
        using var lease = runtime.AcquireView();
        return lease!.View;
    }

    private static void AssertRetired(SceneRuntime runtime, long revision) =>
        Assert.AreEqual(new SceneRetirement(revision, 0, 0, 0, 0, 0, 0), runtime.LastRetirement);

    private static void AssertRetiredAfterUnload(SceneRuntime runtime, AssetTracker tracker, long revision)
    {
        runtime.UnloadAtBarrier();
        AssertRetired(runtime, revision);
        Assert.AreEqual(0, tracker.Live);
    }

    internal SceneRuntime OpenCheckpointFixture(int chunkBudget, out Guid project, out Guid[] assets)
    {
        var fixture = Load();
        project = fixture.Source.Project.Value;
        assets = [fixture.Source.Asset.Value, .. fixture.Dependencies.Select(dependency => dependency.Asset.Value)];
        var tracker = new AssetTracker();
        using var stage = Stage(fixture, tracker.Resolve).GetAwaiter().GetResult();
        var runtime = new SceneRuntime(chunkBudget);
        try
        {
            runtime.PublishAtBarrier(stage);
            return runtime;
        }
        catch
        {
            runtime.Dispose();
            throw;
        }
    }

    private Task<SceneStage> Stage(Fixture fixture, SceneCpuAssetResolver resolver, CancellationToken stop = default) =>
        SceneStage.PrepareAsync(format, fixture.Source, fixture.Dependencies, PersistentId, resolver, stop);

    private Fixture Load() => new(Read("hall"), [Read("door"), Read("stop")]);

    private SceneDocument Read(string name)
    {
        using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "scenes", $"activation-{name}.json"));
        return format.Read(input);
    }

    private static PersistentEntityId PersistentId(SceneNodeAddress address)
    {
        // Fixture IDs encode the instance and source object numerically; production IDs come from the game authority.
        int instance = address.Instance is { } copy ? int.Parse(copy.Value.ToString("D").AsSpan(24)) : 0;
        int local = int.Parse(address.Source.Object.Value.ToString("D").AsSpan(24));
        return new PersistentEntityId(Id(0x97000000, 100 * instance + local));
    }

    private static Guid Id(uint group, int number) => Guid.Parse(FormattableString.Invariant(
        $"{group:x8}-0000-4000-8000-{number:D12}"));

    private static SceneNodeAddress Address(int asset, int obj, int instance = 0) =>
        new(new SourceObjectId(Asset(asset), ObjectId(obj)), instance == 0 ? null : Instance(instance));
    private static AssetId Asset(int index) => new(Id(0x91000000, index));
    private static SceneObjectId ObjectId(int index) => new(Id(0x92000000, index));
    private static ComponentSlotId Slot(int index) => new(Id(0x93000000, index));
    private static SceneInstanceId Instance(int index) => new(Id(0x94000000, index));
    private static SceneCpuAssetKey Mesh(int index) => new(new AssetId(Id(0x95000000, index)), "fixture.mesh");
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed record Fixture(SceneDocument Source, SceneDocument[] Dependencies)
    {
        public Fixture Reverse() => new(ReverseRows(Source), Dependencies.Select(ReverseRows).Reverse().ToArray());

        private static SceneDocument ReverseRows(SceneDocument scene) => scene with
        {
            Objects = scene.Objects.Reverse().Select(obj => obj with
            {
                Components = obj.Components.Reverse().ToImmutableArray()
            }).ToImmutableArray(),
            Instances = scene.Instances.Reverse().ToImmutableArray()
        };
    }

    private sealed class AssetTracker
    {
        private int acquired;
        private int live;
        private int peak;
        public int Acquired => Volatile.Read(ref acquired);
        public int Live => Volatile.Read(ref live);
        public int Peak => Volatile.Read(ref peak);

        public ISceneCpuAssetLease? Resolve(SceneCpuAssetKey key, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (key == Mesh(3))
                return null;
            Interlocked.Increment(ref acquired);
            int total = Interlocked.Increment(ref live);
            Volatile.Write(ref peak, Math.Max(total, Peak));
            return new Reservation(this, key);
        }

        private sealed class Reservation(AssetTracker owner, SceneCpuAssetKey key) : ISceneCpuAssetLease
        {
            private int disposed;
            public object Value => disposed == 0 ? key : throw new ObjectDisposedException(nameof(Reservation));

            public void Dispose()
            {
                Assert.AreEqual(0, Interlocked.Exchange(ref disposed, 1));
                Interlocked.Decrement(ref owner.live);
            }
        }
    }

    private sealed class TickCounter : IWorldSimulation
    {
        public long GetRevision(World world) => 0;
        public bool ValidatePayload(in CommandEnvelope command) => false;
        public bool ApplyCommand(World world, in CommandEnvelope command) => false;
        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent) { }
        public void AdvanceTick(World world, in WorldTick tick) => world.SetResource(tick.Number);
    }
}
