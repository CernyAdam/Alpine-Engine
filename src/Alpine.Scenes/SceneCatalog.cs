using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Alpine.Scenes;

public sealed class SceneCatalog
{
    private readonly AssetId root;
    private readonly Dictionary<AssetId, SceneDocument> assets = [];
    private readonly Dictionary<(AssetId Owner, SceneInstanceId Instance), SceneInstance> instances = [];
    private readonly Dictionary<SourceObjectId, SceneObject> objects = [];

    internal SceneCatalog(SceneDocument source, IEnumerable<SceneDocument> dependencies, bool localOnly)
    {
        root = source.Asset;
        foreach (var document in dependencies.Prepend(source))
        {
            if (document.Project != source.Project || document.Project.Value == Guid.Empty)
                throw new SceneFormatException("projectId", "All scene documents must belong to the same project.");
            if (document.Asset.Value == Guid.Empty)
                throw new SceneFormatException("assetId", "Expected a nonempty asset ID.");
            if (!assets.TryAdd(document.Asset, document))
                throw new SceneFormatException("assetId", $"Ambiguous duplicate asset {document.Asset.Value:D}.");
            IndexObjects(document);
            IndexInstances(document);
        }

        if (!localOnly)
            foreach (var instance in instances.Values)
            {
                string location = $"instances[{instance.Id.Value:D}]";
                if (!assets.TryGetValue(instance.Source, out var prefab))
                    throw new SceneFormatException(location, $"Missing source asset {instance.Source.Value:D}.");
                if (!prefab.Instances.IsEmpty)
                    throw new SceneFormatException(location, "Nested instances and instance dependency cycles are unsupported.");
                if (prefab.Objects.Count(obj => obj.Parent is null) != 1)
                    throw new SceneFormatException(location, "Expected one prefab root.");
            }

        foreach (var (sourceId, obj) in objects)
        {
            string location = SceneJson.ObjectLocation(obj.Id);
            if (obj.Parent is { } parent && !objects.ContainsKey(new SourceObjectId(sourceId.Asset, parent)))
                throw new SceneFormatException($"{location}.parent", $"Missing local object {parent.Value:D}.");

            foreach (var component in obj.Components)
                foreach (var link in component.Links)
                {
                    if (localOnly && (link.Target.Instance is not null || sourceId.Asset != link.Target.Source.Asset))
                        continue;
                    ValidateLink(sourceId, component.Slot, link);
                }
        }
    }

    public bool TryResolve(SceneReference reference, [NotNullWhen(true)] out SceneTarget? target)
        => TryResolve(root, reference, out target);

    internal bool TryResolve(AssetId owner, SceneReference reference, [NotNullWhen(true)] out SceneTarget? target)
    {
        target = null;
        if (reference.Instance is { } instance &&
            (!instances.TryGetValue((owner, instance), out var declaration) || declaration.Source != reference.Source.Asset))
            return false;
        if (!objects.TryGetValue(reference.Source, out var obj))
            return false;

        SceneComponent? component = null;
        if (reference.Slot is { } slot)
        {
            component = obj.Components.FirstOrDefault(candidate => candidate.Slot == slot);
            if (component is null)
                return false;
        }
        target = new SceneTarget(obj, component);
        return true;
    }

    private void ValidateLink(SourceObjectId obj, ComponentSlotId slot, SceneLink link)
    {
        string location = $"{SceneJson.ComponentLocation(obj.Object, slot)}.fields.{SceneJson.FieldName(link.FieldId)}";
        if (!TryResolve(obj.Asset, link.Target, out var target))
        {
            if (link.Required)
                throw new SceneFormatException(location, $"Missing required target {link.Target.Source.Asset.Value:D}/" +
                    $"{link.Target.Source.Object.Value:D}/{link.Target.Slot?.Value:D}.");
            return;
        }
        if (link.TargetType is not null && target.Component?.TypeKey != link.TargetType)
            throw new SceneFormatException(location, $"Expected target component type '{link.TargetType}'.");
    }

    private void IndexInstances(SceneDocument document)
    {
        if (document.Instances.IsDefault || document.Instances.Length > SceneFormat.MaxObjects)
            throw new SceneFormatException("instances", $"Expected an array of up to {SceneFormat.MaxObjects} instances.");
        foreach (var instance in document.Instances)
        {
            string location = $"instances[{instance.Id.Value:D}]";
            if (instance.Id.Value == Guid.Empty || !instances.TryAdd((document.Asset, instance.Id), instance))
                throw new SceneFormatException(location, "Empty or duplicate instance ID.");
            if (instance.Source.Value == Guid.Empty)
                throw new SceneFormatException(location, "Missing source asset ID.");
            if (instance.Parent is { } parent && !objects.ContainsKey(new SourceObjectId(document.Asset, parent)))
                throw new SceneFormatException(location, $"Missing local parent {parent.Value:D}.");
        }
    }

    private void IndexObjects(SceneDocument document)
    {
        if (document.Objects.IsDefault || document.Objects.Length > SceneFormat.MaxObjects)
            throw new SceneFormatException("objects", $"Expected an array of up to {SceneFormat.MaxObjects} objects.");
        foreach (var obj in document.Objects)
        {
            string location = SceneJson.ObjectLocation(obj.Id);
            if (obj.Id.Value == Guid.Empty || !objects.TryAdd(new SourceObjectId(document.Asset, obj.Id), obj))
                throw new SceneFormatException($"{location}.id", "Empty or duplicate object ID.");
            if (obj.Name is null || obj.Name.Length > SceneFormat.MaxNameLength)
                throw new SceneFormatException($"{location}.name", $"Expected up to {SceneFormat.MaxNameLength} UTF-16 code units.");
            try
            {
                SceneFormat.Utf8.GetByteCount(obj.Name);
            }
            catch (EncoderFallbackException exception)
            {
                throw new SceneFormatException($"{location}.name", "Invalid Unicode name.", exception);
            }

            if (obj.Components.IsDefault || obj.Components.Length > SceneFormat.MaxComponents)
                throw new SceneFormatException($"{location}.components",
                    $"Expected an array of up to {SceneFormat.MaxComponents} components.");
            var slots = new HashSet<ComponentSlotId>();
            foreach (var component in obj.Components)
                if (component.Slot.Value == Guid.Empty || !slots.Add(component.Slot))
                    throw new SceneFormatException($"{SceneJson.ComponentLocation(obj.Id, component.Slot)}.slotId",
                        "Empty or duplicate component slot ID.");
        }
    }
}
