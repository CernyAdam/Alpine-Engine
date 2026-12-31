using System.Collections.Immutable;
using System.Numerics;
using Alpine.Core;
using Alpine.Ecs;
using Alpine.Scenes;

namespace Alpine.Runtime;

public readonly record struct SceneTransform(WorldPosition Position, Quaternion Rotation, Vector3 Scale)
{
    public static SceneTransform Identity { get; } = new(default, Quaternion.Identity, Vector3.One);
}

public readonly record struct SceneFlags(bool RuntimeActive, bool Visible, bool Selectable, bool Collidable, bool Exportable)
{
    public static SceneFlags Default { get; } = new(true, true, true, true, true);
}

public enum SceneReparentResult { Applied, NoChange, Cycle, Unrepresentable }

public readonly record struct SceneCpuAssetKey(AssetId Asset, string TypeKey);

public interface ISceneCpuAssetLease : IDisposable
{
    object Value { get; }
}

/// <summary>Returns null for an unavailable CPU asset. Acquired values remain usable until disposed.</summary>
public delegate ISceneCpuAssetLease? SceneCpuAssetResolver(SceneCpuAssetKey key, CancellationToken stop);

public readonly record struct SceneEntityLink(EntityReference Entity, ComponentSlotId? Slot);

public sealed record SceneViewComponent(string TypeKey, int Version, ImmutableDictionary<int, object> Fields)
{
    public T Get<T>(int field) => (T)Fields[field];
}

public sealed record SceneViewEntity(SceneNodeAddress Address, SceneNodeAddress? Parent, PersistentEntityId PersistentId,
    EntityReference Entity, SceneTransform Local, WorldPose World, SceneFlags Flags, bool RuntimeActive,
    ImmutableDictionary<ComponentSlotId, SceneViewComponent> Components);

public sealed class SceneView
{
    private readonly ImmutableDictionary<SceneNodeAddress, SceneViewEntity> byAddress;
    private readonly ImmutableDictionary<SceneInstanceId, AssetId> instanceSources;

    internal SceneView(long revision, ImmutableArray<SceneViewEntity> entities, int transformUpdates)
    {
        Revision = revision;
        Entities = entities;
        TransformUpdates = transformUpdates;
        byAddress = entities.ToImmutableDictionary(entity => entity.Address);
        instanceSources = entities.Where(entity => entity.Address.Instance.HasValue)
            .Select(entity => (Instance: entity.Address.Instance!.Value, entity.Address.Source.Asset))
            .Distinct().ToImmutableDictionary(pair => pair.Instance, pair => pair.Asset);
    }

    public long Revision { get; }
    public ImmutableArray<SceneViewEntity> Entities { get; }
    public int TransformUpdates { get; }

    public SceneViewEntity this[SceneNodeAddress address] => byAddress[address];

    public SceneViewEntity Resolve(SceneInstanceAddress address)
    {
        var entity = this[new SceneNodeAddress(new SourceObjectId(instanceSources[address.Instance], address.SourceObject),
            address.Instance)];
        if (address.Slot is { } slot && !entity.Components.ContainsKey(slot))
            throw new KeyNotFoundException($"Component slot {slot.Value:D} is absent from the instance.");
        return entity;
    }
}

public sealed class SceneViewLease : IDisposable
{
    private readonly WorldViewRing<SceneView>.Lease lease;
    private readonly IReadOnlyDictionary<SceneCpuAssetKey, ISceneCpuAssetLease> assets;

    internal SceneViewLease(WorldViewRing<SceneView>.Lease lease,
        IReadOnlyDictionary<SceneCpuAssetKey, ISceneCpuAssetLease> assets)
    {
        this.lease = lease;
        this.assets = assets;
    }

    public SceneView View => lease.Latest;

    /// <summary>Reads an asset for use while holding this lease. Dispose after all asset use finishes.</summary>
    public T GetAsset<T>(SceneCpuAssetKey key)
    {
        _ = View;
        return (T)assets[key].Value;
    }

    public void Dispose() => lease.Dispose();
}
