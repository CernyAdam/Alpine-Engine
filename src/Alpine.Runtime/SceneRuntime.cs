using Alpine.Ecs;
using Alpine.Scenes;

namespace Alpine.Runtime;

public readonly record struct SceneRetirement(long Revision, int LiveEntities, long LiveChunks,
    int RuntimeLinks, int Assets, int Jobs, int Leases);

/// <summary>Publishes presentation worlds independently of the authoritative simulation session.</summary>
public sealed class SceneRuntime : IDisposable
{
    private readonly object gate = new();
    private readonly object barriers = new();
    private readonly int chunkBudget;
    private LiveScene? current;
    private SceneRetirement? lastRetirement;
    private long revision;
    private bool disposed;

    public SceneRuntime(int chunkBudget = World.DefaultChunkBudget) => this.chunkBudget = chunkBudget;

    public long? CurrentRevision
    {
        get { lock (gate) return current?.Revision; }
    }

    public SceneRetirement? LastRetirement
    {
        get { lock (gate) return lastRetirement; }
    }

    /// <summary>Consumes the stage and commits a fully constructed scene. Drains any displaced scene before returning.</summary>
    public long PublishAtBarrier(SceneStage stage, CancellationToken stop = default)
    {
        lock (barriers)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var data = stage.Take();
            LiveScene? candidate = null;
            LiveScene? prior;
            try
            {
                stop.ThrowIfCancellationRequested();
                candidate = LiveScene.Build(gate, checked(revision + 1), chunkBudget, data, stop);
                lock (gate)
                {
                    stop.ThrowIfCancellationRequested();
                    candidate.PublishView();
                    prior = Replace(candidate);
                    revision = candidate.Revision;
                }
            }
            catch (Exception failure)
            {
                try
                {
                    try { candidate?.ReleaseWorld(); }
                    finally { SceneStage.ReleaseAssets(data.Assets); }
                }
                catch (Exception cleanup)
                {
                    throw new AggregateException("Scene publication and cleanup failed.", failure, cleanup);
                }
                throw;
            }

            Retire(prior);
            return revision;
        }
    }

    public SceneViewLease? AcquireView()
    {
        lock (gate)
            return current?.AcquireView();
    }

    /// <summary>Admits work only for the current revision. The callback owns its view for the duration of the job.</summary>
    public Task? TryStartJob(long sceneRevision, Func<SceneViewLease, CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (gate)
            return current?.Revision == sceneRevision ? current.StartJob(work) : null;
    }

    public bool SetLocal(long sceneRevision, SceneNodeAddress entity, SceneTransform transform)
    {
        lock (gate)
            return Require(sceneRevision).Hierarchy.SetLocal(entity, transform);
    }

    public void SetFlags(long sceneRevision, SceneNodeAddress entity, SceneFlags flags)
    {
        lock (gate)
            Require(sceneRevision).Hierarchy.SetFlags(entity, flags);
    }

    public SceneReparentResult ReparentPreserveLocal(long sceneRevision, SceneNodeAddress entity, SceneNodeAddress? parent)
    {
        lock (gate)
            return Require(sceneRevision).Hierarchy.Reparent(entity, parent, preserveWorld: false);
    }

    public SceneReparentResult ReparentPreserveWorld(long sceneRevision, SceneNodeAddress entity, SceneNodeAddress? parent)
    {
        lock (gate)
            return Require(sceneRevision).Hierarchy.Reparent(entity, parent, preserveWorld: true);
    }

    /// <summary>Publishes pending edits when a completed-view slot is available.</summary>
    public bool PublishChangesAtBarrier(long sceneRevision)
    {
        lock (barriers)
        lock (gate)
            return Require(sceneRevision).PublishChanges();
    }

    /// <summary>Closes admission for the current revision, then joins jobs and waits for view leases.</summary>
    public void UnloadAtBarrier()
    {
        lock (barriers)
        {
            LiveScene? prior;
            lock (gate)
                prior = Replace(null);
            Retire(prior);
        }
    }

    public void Dispose()
    {
        lock (barriers)
        {
            if (disposed)
                return;
            disposed = true;
            UnloadAtBarrier();
        }
    }

    // Call under the shared gate so view and job admission change together.
    private LiveScene? Replace(LiveScene? next)
    {
        var prior = current;
        prior?.CloseViews();
        current = next;
        return prior;
    }

    private LiveScene Require(long sceneRevision) =>
        current?.Revision == sceneRevision ? current :
            throw new InvalidOperationException($"Scene revision {sceneRevision} is no longer active.");

    private void Retire(LiveScene? prior)
    {
        if (prior is null)
            return;
        var receipt = prior.Retire();
        lock (gate)
            lastRetirement = receipt;
    }
}
