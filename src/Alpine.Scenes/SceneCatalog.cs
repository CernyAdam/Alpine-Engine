using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Alpine.Scenes;

public sealed class SceneCatalog
{
    private readonly HashSet<AssetId> assets = [];
    private readonly Dictionary<SourceObjectId, SceneObject> objects = [];

    internal SceneCatalog(SceneDocument source, IEnumerable<SceneDocument> dependencies, bool localOnly)
    {
        foreach (var document in dependencies.Prepend(source))
        {
            if (document.Project != source.Project || document.Project.Value == Guid.Empty)
                throw new SceneFormatException("projectId", "All scene documents must belong to the same project.");
            if (document.Asset.Value == Guid.Empty)
                throw new SceneFormatException("assetId", "Expected a nonempty asset ID.");
            if (!assets.Add(document.Asset))
                throw new SceneFormatException("assetId", $"Ambiguous duplicate asset {document.Asset.Value:D}.");
            IndexObjects(document);
        }

        foreach (var (sourceId, obj) in objects)
        {
            string location = SceneJson.ObjectLocation(obj.Id);
            if (obj.Parent is { } parent && !objects.ContainsKey(new SourceObjectId(sourceId.Asset, parent)))
                throw new SceneFormatException($"{location}.parent", $"Missing local object {parent.Value:D}.");

            foreach (var component in obj.Components)
                foreach (var link in component.Links)
                {
                    if (localOnly && sourceId.Asset != link.Target.Source.Asset)
                        continue;
                    ValidateLink(obj.Id, component.Slot, link);
                }
        }
    }

    public bool TryResolve(SceneReference reference, [NotNullWhen(true)] out SceneTarget? target)
    {
        target = null;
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

    private void ValidateLink(SceneObjectId obj, ComponentSlotId slot, SceneLink link)
    {
        string location = $"{SceneJson.ComponentLocation(obj, slot)}.fields.{SceneJson.FieldName(link.FieldId)}";
        if (!TryResolve(link.Target, out var target))
        {
            if (link.Required)
                throw new SceneFormatException(location, $"Missing required target {link.Target.Source.Asset.Value:D}/" +
                    $"{link.Target.Source.Object.Value:D}/{link.Target.Slot?.Value:D}.");
            return;
        }
        if (link.TargetType is not null && target.Component?.TypeKey != link.TargetType)
            throw new SceneFormatException(location, $"Expected target component type '{link.TargetType}'.");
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
