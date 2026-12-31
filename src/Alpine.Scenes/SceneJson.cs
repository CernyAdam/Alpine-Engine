using System.Globalization;
using System.Text.Json;

namespace Alpine.Scenes;

internal static class SceneJson
{
    internal static Dictionary<string, JsonElement> Members(JsonElement value, string location, int maxCount)
    {
        if (value.ValueKind != JsonValueKind.Object)
            throw new SceneFormatException(location, "Expected a JSON object.");

        var members = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            string name;
            try
            {
                name = property.Name;
            }
            catch (InvalidOperationException exception)
            {
                throw new SceneFormatException(location, "Invalid Unicode property name.", exception);
            }
            if (!members.TryAdd(name, property.Value))
                throw new SceneFormatException($"{location}.{name}", "Duplicate JSON property.");
            if (members.Count > maxCount)
                throw new SceneFormatException(location, $"JSON object exceeds {maxCount} properties.");
        }
        return members;
    }

    internal static void RequireOnly(Dictionary<string, JsonElement> members, string location, params string[] names)
    {
        foreach (var name in members.Keys)
            if (!names.Contains(name, StringComparer.Ordinal))
                throw new SceneFormatException($"{location}.{name}", "Unexpected property.");
    }

    internal static JsonElement Required(Dictionary<string, JsonElement> members, string name, string location) =>
        members.TryGetValue(name, out var value)
            ? value
            : throw new SceneFormatException($"{location}.{name}", "Missing property.");

    internal static JsonElement.ArrayEnumerator Array(JsonElement value, string location, int maxCount)
    {
        if (value.ValueKind != JsonValueKind.Array)
            throw new SceneFormatException(location, "Expected an array.");
        if (value.GetArrayLength() > maxCount)
            throw new SceneFormatException(location, $"Array exceeds {maxCount} entries.");
        return value.EnumerateArray();
    }

    internal static Guid Id(JsonElement value, string location)
    {
        string text = String(value, location, 36);
        if (text.Length != 36 || !Guid.TryParseExact(text, "D", out var id) || id == Guid.Empty)
            throw new SceneFormatException(location, "Expected a nonempty GUID in D format.");
        return id;
    }

    internal static int PositiveInt(JsonElement value, string location)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number <= 0)
            throw new SceneFormatException(location, "Expected a positive 32-bit integer.");
        return number;
    }

    internal static bool Boolean(JsonElement value, string location) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new SceneFormatException(location, "Expected a boolean.")
    };

    internal static string String(JsonElement value, string location, int maxLength)
    {
        if (value.ValueKind != JsonValueKind.String)
            throw new SceneFormatException(location, "Expected a string.");
        string result;
        try
        {
            result = value.GetString()!;
        }
        catch (InvalidOperationException exception)
        {
            throw new SceneFormatException(location, "Invalid Unicode string.", exception);
        }
        if (result.Length > maxLength)
            throw new SceneFormatException(location, $"String exceeds {maxLength} UTF-16 code units.");
        return result;
    }

    internal static bool IsTypeKey(string? key) => key is { Length: > 0 and <= SceneFormat.MaxTypeKeyLength } &&
        key.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_');

    internal static string FieldName(int id) => id.ToString(CultureInfo.InvariantCulture);

    internal static double Number(JsonElement value, string location, double? minimum = null, double? maximum = null)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out double number) || !double.IsFinite(number))
            throw new SceneFormatException(location, "Expected a finite number.");
        if (number < minimum || number > maximum)
            throw new SceneFormatException(location, "Number is outside its schema bounds.");
        return number == 0 ? 0 : number;
    }

    internal static SceneReference Reference(JsonElement value, string location)
    {
        var members = Members(value, location, 4);
        RequireOnly(members, location, "assetId", "objectId", "slotId", "instanceId");
        var asset = new AssetId(Id(Required(members, "assetId", location), $"{location}.assetId"));
        var obj = new SceneObjectId(Id(Required(members, "objectId", location), $"{location}.objectId"));
        ComponentSlotId? slot = members.TryGetValue("slotId", out var id)
            ? new ComponentSlotId(Id(id, $"{location}.slotId"))
            : null;
        return new SceneReference(new SourceObjectId(asset, obj), slot)
        {
            Instance = members.TryGetValue("instanceId", out var instance)
                ? new SceneInstanceId(Id(instance, $"{location}.instanceId"))
                : null
        };
    }

    internal static void WriteReference(Utf8JsonWriter writer, SceneReference reference)
    {
        writer.WriteStartObject();
        writer.WriteString("assetId", reference.Source.Asset.Value);
        writer.WriteString("objectId", reference.Source.Object.Value);
        if (reference.Slot is { } slot)
            writer.WriteString("slotId", slot.Value);
        if (reference.Instance is { } instance)
            writer.WriteString("instanceId", instance.Value);
        writer.WriteEndObject();
    }

    internal static string ObjectLocation(SceneObjectId id) => $"objects[{id.Value:D}]";
    internal static string ComponentLocation(SceneObjectId id, ComponentSlotId slot) =>
        $"{ObjectLocation(id)}.components[{slot.Value:D}]";
}
