using System.Collections.Immutable;
using Alpine.Core;
using Alpine.Ecs;
using Alpine.Scenes;

namespace Alpine.Runtime;

internal sealed class LiveScene(object gate, long revision, World world, SceneStage.Data data)
{
    private readonly CancellationTokenSource stop = new();
    private readonly HashSet<Task> jobs = [];
    private readonly WorldViewRing<SceneView> views = new(gate);
    private readonly Dictionary<SceneNodeAddress, LiveEntity> entities = [];

    internal long Revision => revision;
    internal SceneHierarchy Hierarchy => data.Hierarchy;

    internal static LiveScene Build(object gate, long revision, int chunkBudget, SceneStage.Data data,
        CancellationToken stop)
    {
        var world = new World(seed: 0, chunkBudget);
        var scene = new LiveScene(gate, revision, world, data);
        try
        {
            // Reserve every ECS entity before binding any link to its world-qualified handle.
            var creates = world.CreateCommandBuffer(new StructuralWorkKey(0, 0));
            foreach (var node in data.Nodes)
            {
                stop.ThrowIfCancellationRequested();
                creates.Create(node.Id);
            }
            creates.Submit();
            RequireApplied(world.Playback("scene.allocate"));

            var handles = new Dictionary<SceneNodeAddress, EntityReference>();
            foreach (var node in data.Nodes)
            {
                if (!world.TryResolve(node.Id, out var entity))
                    throw new InvalidOperationException($"Scene allocation lost persistent ID {node.Id}.");
                handles.Add(node.Source.Address, entity);
            }

            foreach (var node in data.Nodes)
            {
                stop.ThrowIfCancellationRequested();
                var components = node.Components.ToBuilder();
                foreach (var component in node.Components)
                {
                    var fields = component.Value.Fields.RemoveRange(component.Value.Fields
                        .Where(field => field.Value is SceneCpuAssetKey asset && !data.Assets.ContainsKey(asset))
                        .Select(field => field.Key));
                    components[component.Key] = component.Value with { Fields = fields };
                }
                foreach (var link in node.Source.Links)
                {
                    var component = components[link.Component];
                    components[link.Component] = component with
                    {
                        Fields = component.Fields.Add(link.Field, new SceneEntityLink(handles[link.Target], link.TargetSlot))
                    };
                }
                scene.entities.Add(node.Source.Address,
                    new LiveEntity(node.Id, handles[node.Source.Address], components.ToImmutable()));
            }
            RequireApplied(world.Playback("scene.activate"));
            return scene;
        }
        catch
        {
            scene.ReleaseWorld();
            throw;
        }
    }

    internal SceneViewLease? AcquireView() => views.Acquire() is { } lease ? new(lease, data.Assets) : null;

    internal Task StartJob(Func<SceneViewLease, CancellationToken, Task> work)
    {
        var view = AcquireView()!;
        Task job = null!;
        job = Task.Run(async () =>
        {
            try
            {
                using (view)
                {
                    stop.Token.ThrowIfCancellationRequested();
                    await work(view, stop.Token).ConfigureAwait(false);
                }
            }
            finally
            {
                lock (gate)
                    jobs.Remove(job);
            }
        });
        jobs.Add(job);
        return job;
    }

    internal bool PublishChanges()
    {
        if (!Hierarchy.Changed || !views.CanWrite)
            return false;
        RequireApplied(world.Playback("scene.update"));
        PublishView();
        return true;
    }

    internal void PublishView()
    {
        var nodes = Hierarchy.ParentFirst().Select(node =>
        {
            var entity = entities[node.Address];
            var components = entity.Components;
            foreach (var (slot, component) in entity.Components)
            {
                var fields = component.TypeKey switch
                {
                    SceneStage.TransformKey => TransformFields(component.Fields, node.Local.Transform),
                    SceneStage.FlagsKey => FlagFields(component.Fields, node.Flags),
                    _ => component.Fields
                };
                if (fields != component.Fields)
                    components = components.SetItem(slot, component with { Fields = fields });
            }
            return new SceneViewEntity(node.Address, node.Parent?.Address, entity.Id, entity.Handle,
                node.Local.Transform, node.World, node.Flags, node.Active, components);
        }).ToImmutableArray();
        views.Publish(new SceneView(Revision, nodes, Hierarchy.TransformUpdates));
        Hierarchy.Published();
    }

    internal void CloseViews() => views.Close();

    internal SceneRetirement Retire()
    {
        var failures = new List<Exception>();
        try
        {
            try { stop.Cancel(); }
            catch (Exception exception) { failures.Add(exception); }

            Task joined;
            lock (gate)
                joined = Task.WhenAll(jobs);
            try { joined.GetAwaiter().GetResult(); }
            catch (Exception) when (joined.IsCanceled || joined.IsFaulted)
            {
                // A job's own task reports its outcome to its caller.
            }
            views.WaitForDrain();

            var destroys = world.CreateCommandBuffer(new StructuralWorkKey(0, 0));
            foreach (var entity in entities.Values)
                destroys.Destroy(entity.Handle);
            entities.Clear();
            try { SceneStage.ReleaseAssets(data.Assets); }
            catch (Exception exception) { failures.Add(exception); }
            destroys.Submit();
            RequireApplied(world.Playback("scene.retire"));

            if (failures.Count != 0)
                throw new AggregateException($"Scene revision {Revision} retired with cleanup errors.", failures);
            var storage = world.GetStorageStats();
            lock (gate)
                return new SceneRetirement(Revision, storage.LiveEntities, storage.LiveChunks,
                    entities.Values.Sum(entity => entity.Components.Values.Sum(component =>
                        component.Fields.Values.Count(value => value is SceneEntityLink))),
                    data.Assets.Count, jobs.Count, views.LeaseCount);
        }
        finally
        {
            ReleaseWorld();
        }
    }

    internal void ReleaseWorld()
    {
        try { world.Dispose(); }
        finally { stop.Dispose(); }
    }

    private static void RequireApplied(StructuralPlayback playback)
    {
        foreach (var result in playback.Commands)
            if (result.Outcome != StructuralOutcome.Applied)
                throw new InvalidOperationException($"Scene barrier '{playback.Barrier}' rejected {result.Kind}: {result.Outcome}.");
    }

    private static ImmutableDictionary<int, object> TransformFields(ImmutableDictionary<int, object> fields,
        SceneTransform transform) => fields
        .SetItem(1, transform.Position).SetItem(2, transform.Rotation)
        .SetItem(3, new WorldPosition(transform.Scale.X, transform.Scale.Y, transform.Scale.Z));

    private static ImmutableDictionary<int, object> FlagFields(ImmutableDictionary<int, object> fields,
        SceneFlags flags) => fields.SetItem(1, flags.RuntimeActive).SetItem(2, flags.Visible)
        .SetItem(3, flags.Selectable).SetItem(4, flags.Collidable).SetItem(5, flags.Exportable);

    private sealed record LiveEntity(PersistentEntityId Id, EntityReference Handle,
        ImmutableDictionary<ComponentSlotId, SceneViewComponent> Components);
}
