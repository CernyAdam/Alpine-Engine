using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Alpine.Core;
using Alpine.Ecs;
using Alpine.Scenes;

namespace Alpine.Runtime;

/// <summary>Owns validated scene data and CPU reservations until a publication attempt consumes it.</summary>
public sealed class SceneStage : IDisposable
{
    internal const string TransformKey = "alpine.transform";
    internal const string FlagsKey = "alpine.scene-flags";

    public static SceneComponentSchema TransformSchema { get; } = new(TransformKey, 1,
        [new(1, SceneFieldKind.Vector3), new(2, SceneFieldKind.Quaternion), new(3, SceneFieldKind.Vector3)]);

    public static SceneComponentSchema FlagsSchema { get; } = new(FlagsKey, 1,
        Enumerable.Range(1, 5).Select(id => new SceneField(id, SceneFieldKind.Boolean, Required: false)));

    private Data? data;

    private SceneStage(Data data) => this.data = data;

    /// <summary>Validates sources, assigns persistent IDs through the caller's authority and reserves CPU assets on a worker.</summary>
    public static Task<SceneStage> PrepareAsync(SceneFormat format, SceneDocument source,
        IEnumerable<SceneDocument> dependencies, Func<SceneNodeAddress, PersistentEntityId> identify,
        SceneCpuAssetResolver? assets = null, CancellationToken stop = default)
    {
        var documents = dependencies.ToArray();
        return PrepareAsync(format, _ => (source, documents), identify, assets, stop);
    }

    /// <summary>Reads source documents through a worker callback before validation and CPU asset acquisition.</summary>
    public static Task<SceneStage> PrepareAsync(SceneFormat format,
        Func<CancellationToken, (SceneDocument Source, SceneDocument[] Dependencies)> load,
        Func<SceneNodeAddress, PersistentEntityId> identify, SceneCpuAssetResolver? assets = null,
        CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(identify);
        return Task.Run(() =>
        {
            var (source, dependencies) = load(stop);
            stop.ThrowIfCancellationRequested();
            return Prepare(format, source, dependencies, identify, assets, stop);
        }, stop);
    }

    private static SceneStage Prepare(SceneFormat format, SceneDocument source, SceneDocument[] dependencies,
        Func<SceneNodeAddress, PersistentEntityId> identify, SceneCpuAssetResolver? resolve, CancellationToken stop)
    {
        var plan = SceneActivationPlan.Prepare(format, source, dependencies);
        var ids = new HashSet<PersistentEntityId>();
        var requests = new Dictionary<SceneCpuAssetKey, bool>();
        var nodes = ImmutableArray.CreateBuilder<StagedNode>(plan.Nodes.Length);
        foreach (var node in plan.Nodes)
        {
            stop.ThrowIfCancellationRequested();
            var id = identify(node.Address);
            if (!id.IsValid || !ids.Add(id))
                throw new InvalidOperationException($"Empty or duplicate persistent scene ID for {node.Address}.");
            nodes.Add(ReadNode(node, id, requests));
        }
        var stagedNodes = nodes.MoveToImmutable();
        var hierarchy = new SceneHierarchy(stagedNodes.Select(node => (node.Source, node.Local, node.Flags)));

        var reservations = new Dictionary<SceneCpuAssetKey, ISceneCpuAssetLease>();
        try
        {
            foreach (var (asset, required) in requests)
            {
                stop.ThrowIfCancellationRequested();
                if (resolve?.Invoke(asset, stop) is { } reservation)
                    reservations.Add(asset, reservation);
                else if (required)
                    throw new InvalidOperationException($"Missing required CPU asset {asset.Asset.Value:D} of type '{asset.TypeKey}'.");
            }
            stop.ThrowIfCancellationRequested();
            return new SceneStage(new Data(stagedNodes, hierarchy, reservations));
        }
        catch (Exception failure)
        {
            try { ReleaseAssets(reservations); }
            catch (Exception cleanup) { throw new AggregateException("Scene staging and cleanup failed.", failure, cleanup); }
            throw;
        }
    }

    private static StagedNode ReadNode(SceneActivationNode node, PersistentEntityId id,
        Dictionary<SceneCpuAssetKey, bool> requests)
    {
        var components = ImmutableDictionary.CreateBuilder<ComponentSlotId, SceneViewComponent>();
        var local = SceneTransform.Identity;
        var flags = SceneFlags.Default;
        var builtIns = new HashSet<string>();
        foreach (var component in node.Components)
        {
            var fields = ImmutableDictionary.CreateBuilder<int, object>();
            foreach (var field in component.Schema!.Fields)
            {
                if (field.Kind == SceneFieldKind.SourceReference ||
                    !component.Fields.TryGetProperty(field.Id.ToString(CultureInfo.InvariantCulture), out var value) ||
                    value.ValueKind == JsonValueKind.Null)
                    continue;

                object typed = field.Kind switch
                {
                    SceneFieldKind.Boolean => value.GetBoolean(),
                    SceneFieldKind.Integer => value.GetInt64(),
                    SceneFieldKind.Number => value.GetDouble(),
                    SceneFieldKind.String => value.GetString()!,
                    SceneFieldKind.Vector3 => new WorldPosition(value[0].GetDouble(), value[1].GetDouble(), value[2].GetDouble()),
                    SceneFieldKind.Quaternion => new Quaternion(value[0].GetSingle(), value[1].GetSingle(),
                        value[2].GetSingle(), value[3].GetSingle()),
                    SceneFieldKind.AssetReference => new SceneCpuAssetKey(new AssetId(value.GetGuid()), field.TargetType!),
                    _ => throw new InvalidOperationException($"Unsupported scene field kind {field.Kind}.")
                };
                if (typed is SceneCpuAssetKey key)
                    requests[key] = field.Required || requests.GetValueOrDefault(key);
                fields.Add(field.Id, typed);
            }
            if (component.TypeKey is TransformKey or FlagsKey &&
                (component.Version != 1 || !builtIns.Add(component.TypeKey)))
                throw new InvalidOperationException($"Expected one version 1 '{component.TypeKey}' at {node.Address}.");

            if (component.TypeKey == TransformKey)
            {
                var scale = (WorldPosition)fields[3];
                local = new SceneTransform((WorldPosition)fields[1], (Quaternion)fields[2],
                    new Vector3((float)scale.X, (float)scale.Y, (float)scale.Z));
            }
            else if (component.TypeKey == FlagsKey)
                flags = new SceneFlags(Flag(1), Flag(2), Flag(3), Flag(4), Flag(5));

            components.Add(component.Slot, new SceneViewComponent(component.TypeKey, component.Version, fields.ToImmutable()));

            bool Flag(int field) => !fields.TryGetValue(field, out var value) || (bool)value;
        }
        return new StagedNode(node, id, local, flags, components.ToImmutable());
    }

    public void Dispose()
    {
        var staged = Interlocked.Exchange(ref data, null);
        if (staged is not null)
            ReleaseAssets(staged.Assets);
    }

    internal Data Take() => Interlocked.Exchange(ref data, null) ??
        throw new ObjectDisposedException(nameof(SceneStage));

    internal static void ReleaseAssets(Dictionary<SceneCpuAssetKey, ISceneCpuAssetLease> assets)
    {
        var failures = new List<Exception>();
        foreach (var asset in assets.Values.Reverse())
        {
            try { asset.Dispose(); }
            catch (Exception exception) { failures.Add(exception); }
        }
        assets.Clear();
        if (failures.Count != 0)
            throw new AggregateException("Scene CPU asset release failed.", failures);
    }

    internal sealed record StagedNode(SceneActivationNode Source, PersistentEntityId Id, SceneTransform Local,
        SceneFlags Flags, ImmutableDictionary<ComponentSlotId, SceneViewComponent> Components);

    internal sealed record Data(ImmutableArray<StagedNode> Nodes, SceneHierarchy Hierarchy,
        Dictionary<SceneCpuAssetKey, ISceneCpuAssetLease> Assets);
}
