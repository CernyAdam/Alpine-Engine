using System.Collections.Immutable;
using System.Text.Json;

namespace Alpine.Scenes;

public enum SceneFieldKind { Boolean, Integer, Number, String, Vector3, Quaternion, SourceReference, AssetReference }

public sealed record SceneField(int Id, SceneFieldKind Kind, bool Required = true,
    double? Minimum = null, double? Maximum = null, string? TargetType = null);

public sealed class SceneComponentSchema
{
    public SceneComponentSchema(string typeKey, int version, IEnumerable<SceneField> fields)
    {
        if (!SceneJson.IsTypeKey(typeKey))
            throw new ArgumentException("Expected a stable scene component key.", nameof(typeKey));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentNullException.ThrowIfNull(fields);

        var sorted = fields.Take(SceneFormat.MaxFields + 1).OrderBy(field => field.Id).ToImmutableArray();
        if (sorted.Length > SceneFormat.MaxFields)
            throw new ArgumentException($"A schema may declare up to {SceneFormat.MaxFields} fields.", nameof(fields));

        int previousId = 0;
        foreach (var field in sorted)
        {
            if (field.Id <= previousId || !Enum.IsDefined(field.Kind))
                throw new ArgumentException($"'{typeKey}' v{version} has an invalid or duplicate field ID {field.Id}.",
                    nameof(fields));
            if ((field.Minimum is double minimum && !double.IsFinite(minimum)) ||
                (field.Maximum is double maximum && !double.IsFinite(maximum)) ||
                field.Minimum > field.Maximum ||
                ((field.Minimum.HasValue || field.Maximum.HasValue) &&
                    field.Kind is not (SceneFieldKind.Number or SceneFieldKind.Vector3)))
                throw new ArgumentException($"'{typeKey}' v{version} field {field.Id} has invalid numeric bounds.",
                    nameof(fields));
            if (field.Kind == SceneFieldKind.AssetReference && field.TargetType is null ||
                field.TargetType is not null && (field.Kind is not (SceneFieldKind.SourceReference or
                    SceneFieldKind.AssetReference) || !SceneJson.IsTypeKey(field.TargetType)))
                throw new ArgumentException($"'{typeKey}' v{version} field {field.Id} has an invalid target type.",
                    nameof(fields));
            previousId = field.Id;
        }

        TypeKey = typeKey;
        Version = version;
        Fields = sorted;
    }

    public string TypeKey { get; }
    public int Version { get; }
    public ImmutableArray<SceneField> Fields { get; }
}

public sealed record SceneFieldMigration(string TypeKey, int FromVersion, Func<JsonElement, JsonElement> Upgrade);
