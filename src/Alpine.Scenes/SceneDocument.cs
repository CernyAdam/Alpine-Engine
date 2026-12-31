using System.Collections.Immutable;
using System.Text.Json;

namespace Alpine.Scenes;

public readonly record struct ProjectId(Guid Value);
public readonly record struct AssetId(Guid Value);
public readonly record struct SceneObjectId(Guid Value);
public readonly record struct SceneInstanceId(Guid Value);
public readonly record struct ComponentSlotId(Guid Value);

public readonly record struct SourceObjectId(AssetId Asset, SceneObjectId Object);
public readonly record struct SceneReference(SourceObjectId Source, ComponentSlotId? Slot = null)
{
    public SceneInstanceId? Instance { get; init; }
}
public readonly record struct SceneInstanceAddress(SceneInstanceId Instance, SceneObjectId SourceObject,
    ComponentSlotId? Slot = null);

public sealed record SceneDocument(ProjectId Project, AssetId Asset, ImmutableArray<SceneObject> Objects)
{
    public ImmutableArray<SceneInstance> Instances { get; init; } = [];
}

public sealed record SceneInstance(SceneInstanceId Id, AssetId Source, SceneObjectId? Parent);

public sealed record SceneObject(SceneObjectId Id, string Name, SceneObjectId? Parent,
    ImmutableArray<SceneComponent> Components);

public sealed class SceneComponent
{
    internal SceneComponent(ComponentSlotId slot, string typeKey, int version, bool required, JsonElement fields,
        SceneComponentSchema? schema, ImmutableArray<SceneLink> links)
    {
        Slot = slot;
        TypeKey = typeKey;
        Version = version;
        Required = required;
        Fields = fields;
        Schema = schema;
        Links = links;
    }

    public ComponentSlotId Slot { get; }
    public string TypeKey { get; }
    public int Version { get; }
    public bool Required { get; }
    public JsonElement Fields { get; }
    public bool IsReadOnly => Schema is null;

    public SceneComponentSchema? Schema { get; }
    internal ImmutableArray<SceneLink> Links { get; }
}

internal readonly record struct SceneLink(int FieldId, SceneReference Target, bool Required, string? TargetType);

public sealed record SceneTarget(SceneObject Object, SceneComponent? Component);

public sealed record SceneCookPlan(ProjectId Project, AssetId Asset, ImmutableArray<SceneCookObject> Objects);

public sealed record SceneCookObject(SceneObjectId Id, SceneObjectId? Parent, ImmutableArray<SceneComponent> Components);

public sealed class SceneFormatException : FormatException
{
    internal SceneFormatException(string location, string message, Exception? inner = null)
        : base($"{location}: {message}", inner) => Location = location;

    public string Location { get; }
}
