using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace Alpine.Scenes;

public sealed class SceneFormat
{
    public const int DocumentVersion = 1;
    public const int MaxDocumentBytes = 1_048_576;
    public const int MaxDepth = 32;
    public const int MaxObjects = 4096;
    public const int MaxComponents = 64;
    public const int MaxFields = 128;
    public const int MaxNameLength = 256;
    public const int MaxTypeKeyLength = 128;
    public const int MaxStringLength = 4096;
    public const int MaxOpaqueBytes = 65_536;

    internal static readonly UTF8Encoding Utf8 = new(false, true);

    private readonly Dictionary<(string Key, int Version), SceneComponentSchema> schemas = [];
    private readonly Dictionary<string, int> latest = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Key, int Version), SceneFieldMigration> migrations = [];

    public SceneFormat(IEnumerable<SceneComponentSchema> schemas, IEnumerable<SceneFieldMigration>? migrations = null)
    {
        foreach (var schema in schemas)
        {
            if (!this.schemas.TryAdd((schema.TypeKey, schema.Version), schema))
                throw new ArgumentException($"Duplicate scene schema '{schema.TypeKey}' v{schema.Version}.", nameof(schemas));
            latest[schema.TypeKey] = Math.Max(latest.GetValueOrDefault(schema.TypeKey), schema.Version);
        }
        foreach (var migration in migrations ?? [])
        {
            if (migration.Upgrade is null || migration.FromVersion == int.MaxValue ||
                !this.schemas.ContainsKey((migration.TypeKey, migration.FromVersion)) ||
                !this.schemas.ContainsKey((migration.TypeKey, migration.FromVersion + 1)) ||
                !this.migrations.TryAdd((migration.TypeKey, migration.FromVersion), migration))
                throw new ArgumentException($"Invalid or duplicate migration for '{migration.TypeKey}' v{migration.FromVersion}.",
                    nameof(migrations));
        }
    }

    public SceneDocument Read(Stream input)
    {
        var buffer = new byte[MaxDocumentBytes + 1];
        int length = input.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (length > MaxDocumentBytes)
            throw new SceneFormatException("scene", $"Document exceeds {MaxDocumentBytes} bytes.");

        SceneDocument source;
        try
        {
            Utf8.GetCharCount(buffer, 0, length);
            using var json = JsonDocument.Parse(buffer.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = MaxDepth });
            source = ParseDocument(json.RootElement);
        }
        catch (DecoderFallbackException exception)
        {
            throw new SceneFormatException("scene", "Invalid UTF-8.", exception);
        }
        catch (JsonException exception)
        {
            throw new SceneFormatException("scene", $"Invalid JSON. {exception.Message}", exception);
        }

        // Other assets are supplied together for validation, so cross-asset forward links can resolve.
        _ = new SceneCatalog(source, [], localOnly: true);
        return source;
    }

    public SceneCatalog Validate(SceneDocument source, params SceneDocument[] dependencies) =>
        new(source, dependencies, localOnly: false);

    public byte[] Normalize(SceneDocument source, params SceneDocument[] dependencies)
    {
        Validate(source, dependencies);
        var bytes = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(bytes, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", DocumentVersion);
            writer.WriteString("projectId", source.Project.Value);
            writer.WriteString("assetId", source.Asset.Value);
            writer.WriteStartArray("objects");
            foreach (var obj in source.Objects.OrderBy(obj => obj.Id.Value))
                WriteObject(writer, obj);
            writer.WriteEndArray();
            if (!source.Instances.IsEmpty)
            {
                writer.WriteStartArray("instances");
                foreach (var instance in source.Instances.OrderBy(instance => instance.Id.Value))
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", instance.Id.Value);
                    writer.WriteString("sourceAssetId", instance.Source.Value);
                    if (instance.Parent is { } parent)
                        writer.WriteString("parent", parent.Value);
                    else
                        writer.WriteNull("parent");
                    writer.WriteEndObject();
                    CheckSize(writer);
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
            CheckSize(writer);
        }

        var result = new byte[bytes.WrittenCount + 1];
        bytes.WrittenSpan.CopyTo(result);
        result[^1] = (byte)'\n';
        return result;
    }

    public void Save(string path, SceneDocument source, params SceneDocument[] dependencies)
    {
        byte[] bytes = Normalize(source, dependencies);
        string destination = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".alpine-scene-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite: true);
            created = false;
        }
        finally
        {
            if (created)
                File.Delete(temporary);
        }
    }

    public SceneCookPlan PrepareCook(SceneDocument source, params SceneDocument[] dependencies)
    {
        var catalog = Validate(source, dependencies);
        ValidateCookComponents(catalog, dependencies.Prepend(source));
        return new SceneCookPlan(source.Project, source.Asset, CookObjects(source));
    }

    internal static void ValidateCookComponents(SceneCatalog catalog, IEnumerable<SceneDocument> documents)
    {
        foreach (var document in documents)
            foreach (var obj in document.Objects)
                foreach (var component in obj.Components)
                {
                    if (component.IsReadOnly && component.Required)
                        throw new SceneFormatException(SceneJson.ComponentLocation(obj.Id, component.Slot),
                            $"Cooking requires a reader for '{component.TypeKey}' v{component.Version}.");
                    foreach (var link in component.Links)
                    {
                        if (link.Required && catalog.TryResolve(document.Asset, link.Target, out var target) &&
                            target.Component is { IsReadOnly: true })
                            throw new SceneFormatException(
                                $"{SceneJson.ComponentLocation(obj.Id, component.Slot)}.fields.{SceneJson.FieldName(link.FieldId)}",
                                "Required target would be omitted from the cook.");
                    }
                }

    }

    internal static ImmutableArray<SceneCookObject> CookObjects(SceneDocument source) =>
        source.Objects.OrderBy(obj => obj.Id.Value).Select(obj => new SceneCookObject(obj.Id, obj.Parent,
            obj.Components.Where(component => !component.IsReadOnly).OrderBy(component => component.Slot.Value)
                .ToImmutableArray())).ToImmutableArray();

    public SceneDocument Migrate(SceneDocument source, params SceneDocument[] dependencies)
    {
        Validate(source, dependencies);
        var candidate = source with
        {
            Objects = source.Objects.Select(obj => obj with
            {
                Components = obj.Components.Select(component => Upgrade(obj.Id, component)).ToImmutableArray()
            }).ToImmutableArray()
        };
        // Validate the entire candidate, including links, before returning any migrated values.
        Validate(candidate, dependencies);
        return candidate;
    }

    public SceneDocument Copy(SceneDocument source, params SceneDocument[] dependencies)
    {
        Validate(source, dependencies);
        var used = dependencies.Select(document => document.Asset.Value).ToHashSet();
        used.Add(source.Asset.Value);
        used.Add(source.Project.Value);
        foreach (var instance in source.Instances)
            used.Add(instance.Id.Value);
        foreach (var obj in source.Objects)
        {
            used.Add(obj.Id.Value);
            foreach (var component in obj.Components)
            {
                if (component.IsReadOnly)
                    throw new SceneFormatException(SceneJson.ComponentLocation(obj.Id, component.Slot),
                        "Copy requires a known schema to remap the component's internal links.");
                used.Add(component.Slot.Value);
                foreach (var link in component.Links)
                {
                    if (link.Target.Source.Asset != source.Asset)
                        continue;
                    used.Add(link.Target.Source.Object.Value);
                    if (link.Target.Slot is { } slot)
                        used.Add(slot.Value);
                }
            }
        }

        var asset = new AssetId(FreshId(used));
        var objects = source.Objects.ToDictionary(obj => obj.Id, _ => new SceneObjectId(FreshId(used)));
        var slots = source.Objects.SelectMany(obj => obj.Components.Select(component => (obj.Id, component.Slot)))
            .ToDictionary(key => key, _ => new ComponentSlotId(FreshId(used)));

        var instances = source.Instances.ToDictionary(instance => instance.Id, _ => new SceneInstanceId(FreshId(used)));

        SceneReference Remap(SceneReference reference)
        {
            if (reference.Instance is { } instance)
                return reference with { Instance = instances.GetValueOrDefault(instance, instance) };
            if (reference.Source.Asset != source.Asset)
                return reference;

            return new SceneReference(new SourceObjectId(asset, objects.GetValueOrDefault(reference.Source.Object, reference.Source.Object)),
                reference.Slot is { } slot ? slots.GetValueOrDefault((reference.Source.Object, slot), slot) : null);
        }

        var copy = new SceneDocument(source.Project, asset, source.Objects.Select(obj =>
            new SceneObject(objects[obj.Id], obj.Name, obj.Parent is { } parent ? objects[parent] : null,
                obj.Components.Select(component => CopyComponent(component, slots[(obj.Id, component.Slot)], Remap,
                    SceneJson.ComponentLocation(obj.Id, component.Slot))).ToImmutableArray())).ToImmutableArray())
        {
            Instances = source.Instances.Select(instance => instance with
            {
                Id = instances[instance.Id],
                Parent = instance.Parent is { } parent ? objects[parent] : null
            }).ToImmutableArray()
        };
        Validate(copy, [source, .. dependencies]);
        return copy;
    }

    private SceneDocument ParseDocument(JsonElement root)
    {
        const string location = "scene";
        var members = SceneJson.Members(root, location, int.MaxValue);
        int version = SceneJson.PositiveInt(SceneJson.Required(members, "schema", location), "scene.schema");
        if (version != DocumentVersion)
            throw new SceneFormatException("scene.schema", $"Unsupported document version {version}.");
        SceneJson.RequireOnly(members, location, "schema", "projectId", "assetId", "objects", "instances");
        var project = new ProjectId(SceneJson.Id(SceneJson.Required(members, "projectId", location), "scene.projectId"));
        var asset = new AssetId(SceneJson.Id(SceneJson.Required(members, "assetId", location), "scene.assetId"));

        var objects = ImmutableArray.CreateBuilder<SceneObject>();
        foreach (var obj in SceneJson.Array(SceneJson.Required(members, "objects", location), "scene.objects", MaxObjects))
            objects.Add(ParseObject(obj, $"scene.objects[{objects.Count}]"));
        var instances = ImmutableArray.CreateBuilder<SceneInstance>();
        if (members.TryGetValue("instances", out var declarations))
            foreach (var declaration in SceneJson.Array(declarations, "scene.instances", MaxObjects))
                instances.Add(ParseInstance(declaration, $"scene.instances[{instances.Count}]"));

        return new SceneDocument(project, asset, objects.ToImmutable()) { Instances = instances.ToImmutable() };
    }

    private static SceneInstance ParseInstance(JsonElement value, string location)
    {
        var members = SceneJson.Members(value, location, 3);
        SceneJson.RequireOnly(members, location, "id", "sourceAssetId", "parent");
        var id = new SceneInstanceId(SceneJson.Id(SceneJson.Required(members, "id", location), $"{location}.id"));
        var source = new AssetId(SceneJson.Id(SceneJson.Required(members, "sourceAssetId", location),
            $"{location}.sourceAssetId"));
        var parent = SceneJson.Required(members, "parent", location);
        return new SceneInstance(id, source, parent.ValueKind == JsonValueKind.Null
            ? null
            : new SceneObjectId(SceneJson.Id(parent, $"{location}.parent")));
    }

    private SceneObject ParseObject(JsonElement value, string location)
    {
        var members = SceneJson.Members(value, location, 4);
        var id = new SceneObjectId(SceneJson.Id(SceneJson.Required(members, "id", location), $"{location}.id"));
        location = SceneJson.ObjectLocation(id);
        SceneJson.RequireOnly(members, location, "id", "name", "parent", "components");
        string name = SceneJson.String(SceneJson.Required(members, "name", location), $"{location}.name", MaxNameLength);
        var parentValue = SceneJson.Required(members, "parent", location);
        SceneObjectId? parent = parentValue.ValueKind == JsonValueKind.Null
            ? null
            : new SceneObjectId(SceneJson.Id(parentValue, $"{location}.parent"));
        var components = ImmutableArray.CreateBuilder<SceneComponent>();
        foreach (var component in SceneJson.Array(SceneJson.Required(members, "components", location),
                     $"{location}.components", MaxComponents))
            components.Add(ParseComponent(component, id, $"{location}.components[{components.Count}]"));

        return new SceneObject(id, name, parent, components.ToImmutable());
    }

    private SceneComponent ParseComponent(JsonElement value, SceneObjectId owner, string location)
    {
        var members = SceneJson.Members(value, location, 5);
        var slot = new ComponentSlotId(SceneJson.Id(SceneJson.Required(members, "slotId", location), $"{location}.slotId"));
        location = SceneJson.ComponentLocation(owner, slot);
        SceneJson.RequireOnly(members, location, "slotId", "type", "version", "required", "fields");
        string key = SceneJson.String(SceneJson.Required(members, "type", location), $"{location}.type", MaxTypeKeyLength);
        if (!SceneJson.IsTypeKey(key))
            throw new SceneFormatException($"{location}.type", "Invalid stable component key.");
        int version = SceneJson.PositiveInt(SceneJson.Required(members, "version", location), $"{location}.version");
        bool required = SceneJson.Boolean(SceneJson.Required(members, "required", location), $"{location}.required");
        var fields = SceneJson.Required(members, "fields", location);
        return ScenePayload.Read(slot, key, version, required, fields, schemas.GetValueOrDefault((key, version)),
            $"{location}.fields");
    }

    private static void WriteObject(Utf8JsonWriter writer, SceneObject obj)
    {
        writer.WriteStartObject();
        writer.WriteString("id", obj.Id.Value);
        writer.WriteString("name", obj.Name);
        if (obj.Parent is { } parent)
            writer.WriteString("parent", parent.Value);
        else
            writer.WriteNull("parent");

        writer.WriteStartArray("components");
        foreach (var component in obj.Components.OrderBy(component => component.Slot.Value))
        {
            writer.WriteStartObject();
            writer.WriteString("slotId", component.Slot.Value);
            writer.WriteString("type", component.TypeKey);
            writer.WriteNumber("version", component.Version);
            writer.WriteBoolean("required", component.Required);
            writer.WritePropertyName("fields");
            if (component.IsReadOnly)
                writer.WriteRawValue(component.Fields.GetRawText(), skipInputValidation: true);
            else
                component.Fields.WriteTo(writer);
            writer.WriteEndObject();
            CheckSize(writer);
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
        CheckSize(writer);
    }

    private static void CheckSize(Utf8JsonWriter writer)
    {
        if (writer.BytesCommitted + writer.BytesPending + 1 > MaxDocumentBytes)
            throw new SceneFormatException("scene", $"Normalized document exceeds {MaxDocumentBytes} bytes.");
    }

    private SceneComponent Upgrade(SceneObjectId owner, SceneComponent component)
    {
        if (component.IsReadOnly)
            return component;

        string location = $"{SceneJson.ComponentLocation(owner, component.Slot)}.fields";
        if (!schemas.ContainsKey((component.TypeKey, component.Version)))
            throw new SceneFormatException(location, $"No migration schema for '{component.TypeKey}' v{component.Version}.");
        int target = latest[component.TypeKey];
        while (component.Version < target)
        {
            if (!migrations.TryGetValue((component.TypeKey, component.Version), out var migration))
                throw new SceneFormatException(location, $"No migration from '{component.TypeKey}' v{component.Version}.");

            JsonElement fields;
            try
            {
                fields = migration.Upgrade(component.Fields);
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException or
                InvalidOperationException or OverflowException or JsonException)
            {
                throw new SceneFormatException(location,
                    $"Migration of '{component.TypeKey}' from v{component.Version} failed. {exception.Message}", exception);
            }

            int version = component.Version + 1;
            component = ScenePayload.Read(component.Slot, component.TypeKey, version, component.Required, fields,
                schemas[(component.TypeKey, version)], location);
        }
        return component;
    }

    private static Guid FreshId(HashSet<Guid> used)
    {
        Guid id;
        do
            id = Guid.NewGuid();
        while (id == Guid.Empty || !used.Add(id));
        return id;
    }

    private static SceneComponent CopyComponent(SceneComponent component, ComponentSlotId slot,
        Func<SceneReference, SceneReference> remap, string location)
    {
        var references = component.Links.ToDictionary(link => SceneJson.FieldName(link.FieldId), link => remap(link.Target));
        var bytes = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(bytes))
        {
            writer.WriteStartObject();
            foreach (var field in component.Fields.EnumerateObject())
            {
                writer.WritePropertyName(field.Name);
                if (references.TryGetValue(field.Name, out var reference))
                    SceneJson.WriteReference(writer, reference);
                else
                    field.Value.WriteTo(writer);
            }
            writer.WriteEndObject();
        }
        using var fields = JsonDocument.Parse(bytes.WrittenMemory);
        return ScenePayload.Read(slot, component.TypeKey, component.Version, component.Required, fields.RootElement,
            component.Schema, $"{location}.fields");
    }
}
