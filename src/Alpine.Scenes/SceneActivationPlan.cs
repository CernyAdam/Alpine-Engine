using System.Collections.Immutable;

namespace Alpine.Scenes;

public readonly record struct SceneNodeAddress(SourceObjectId Source, SceneInstanceId? Instance = null);

public sealed record SceneCookLink(ComponentSlotId Component, int Field, SceneNodeAddress Target,
    ComponentSlotId? TargetSlot);

public sealed record SceneActivationNode(SceneNodeAddress Address, SceneNodeAddress? Parent,
    ImmutableArray<SceneComponent> Components, ImmutableArray<SceneCookLink> Links);

public sealed record SceneActivationPlan(ImmutableArray<SceneActivationNode> Nodes)
{
    public static SceneActivationPlan Prepare(SceneFormat format, SceneDocument source,
        params SceneDocument[] dependencies)
    {
        var catalog = format.Validate(source, dependencies);
        var documents = dependencies.ToDictionary(document => document.Asset);
        var prefabs = source.Instances.Select(instance => instance.Source).Distinct()
            .ToDictionary(asset => asset, asset => documents[asset]);
        SceneFormat.ValidateCookComponents(catalog, prefabs.Values.Prepend(source));
        var copies = source.Instances.ToLookup(instance => instance.Source);
        var nodes = ImmutableArray.CreateBuilder<SceneActivationNode>();

        AddObjects(source, null);
        foreach (var instance in source.Instances.OrderBy(instance => instance.Id.Value))
            AddObjects(prefabs[instance.Source], instance);

        var result = nodes.ToImmutable();
        ValidateHierarchy(result);
        return new SceneActivationPlan(result);

        void AddObjects(SceneDocument document, SceneInstance? instance)
        {
            foreach (var obj in SceneFormat.CookObjects(document))
            {
                if (nodes.Count == SceneFormat.MaxObjects)
                    throw new SceneFormatException("scene", $"Expanded scene exceeds {SceneFormat.MaxObjects} objects.");
                SceneNodeAddress? parent = obj.Parent is { } local
                    ? new SceneNodeAddress(new SourceObjectId(document.Asset, local), instance?.Id)
                    : instance?.Parent is { } attachment
                        ? new SceneNodeAddress(new SourceObjectId(source.Asset, attachment))
                        : null;
                var links = ImmutableArray.CreateBuilder<SceneCookLink>();
                foreach (var component in obj.Components)
                    foreach (var link in component.Links)
                    {
                        var target = link.Target;
                        if (!catalog.TryResolve(document.Asset, target, out var resolved) ||
                            resolved.Component is { IsReadOnly: true })
                            continue; // Required missing and opaque targets have already failed validation.

                        SceneInstanceId? targetInstance = target.Instance;
                        if (targetInstance is null && target.Source.Asset == document.Asset)
                            targetInstance = instance?.Id;
                        else if (targetInstance is null && target.Source.Asset != source.Asset)
                        {
                            var candidates = copies[target.Source.Asset];
                            if (candidates.Count() != 1)
                            {
                                if (link.Required)
                                    throw new SceneFormatException(
                                        $"{SceneJson.ComponentLocation(obj.Id, component.Slot)}.fields.{link.FieldId}",
                                        "Required target needs exactly one activated copy or an explicit instance ID.");
                                continue;
                            }
                            targetInstance = candidates.Single().Id;
                        }
                        links.Add(new SceneCookLink(component.Slot, link.FieldId,
                            new SceneNodeAddress(target.Source, targetInstance), target.Slot));
                    }

                nodes.Add(new SceneActivationNode(new SceneNodeAddress(new SourceObjectId(document.Asset, obj.Id),
                    instance?.Id), parent, obj.Components, links.ToImmutable()));
            }
        }
    }

    private static void ValidateHierarchy(ImmutableArray<SceneActivationNode> nodes)
    {
        // Count reachable nodes from the roots, without using the call stack for deep source trees.
        var children = nodes.ToLookup(node => node.Parent);
        var pending = new Queue<SceneActivationNode>(children[null]);
        int visited = 0;
        while (pending.TryDequeue(out var node))
        {
            visited++;
            foreach (var child in children[node.Address])
                pending.Enqueue(child);
        }
        if (visited != nodes.Length)
            throw new SceneFormatException("objects", "The activated hierarchy contains a parent cycle.");
    }
}
