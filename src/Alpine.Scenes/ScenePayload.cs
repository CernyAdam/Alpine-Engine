using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace Alpine.Scenes;

internal static class ScenePayload
{
    internal static SceneComponent Read(ComponentSlotId slot, string typeKey, int version, bool required,
        JsonElement fields, SceneComponentSchema? schema, string location)
    {
        if (fields.ValueKind != JsonValueKind.Object)
            throw new SceneFormatException(location, "Expected a field object.");

        if (schema is null)
        {
            if (Encoding.UTF8.GetByteCount(fields.GetRawText()) > SceneFormat.MaxOpaqueBytes)
                throw new SceneFormatException(location, $"Opaque payload exceeds {SceneFormat.MaxOpaqueBytes} bytes.");
            ValidateOpaque(fields, location);
            return new SceneComponent(slot, typeKey, version, required, fields.Clone(), null, []);
        }

        var members = SceneJson.Members(fields, location, SceneFormat.MaxFields);
        var links = ImmutableArray.CreateBuilder<SceneLink>();
        var bytes = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(bytes))
        {
            writer.WriteStartObject();
            foreach (var field in schema.Fields)
            {
                string name = SceneJson.FieldName(field.Id);
                string fieldLocation = $"{location}.{name}";
                if (members.Remove(name, out var value))
                {
                    writer.WritePropertyName(name);
                    WriteField(writer, field, value, fieldLocation, links);
                }
                else if (field.Required)
                {
                    throw new SceneFormatException(fieldLocation, "Missing required field.");
                }
            }
            if (members.Count != 0)
                throw new SceneFormatException($"{location}.{members.Keys.First()}", "Unknown field for this version.");
            writer.WriteEndObject();
        }
        using var normalized = JsonDocument.Parse(bytes.WrittenMemory);
        return new SceneComponent(slot, typeKey, version, required, normalized.RootElement.Clone(), schema,
            links.ToImmutable());
    }

    private static void WriteField(Utf8JsonWriter writer, SceneField field, JsonElement value, string location,
        ImmutableArray<SceneLink>.Builder links)
    {
        switch (field.Kind)
        {
            case SceneFieldKind.Boolean:
                writer.WriteBooleanValue(SceneJson.Boolean(value, location));
                break;
            case SceneFieldKind.Integer:
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long integer))
                    throw new SceneFormatException(location, "Expected a signed 64-bit integer.");
                writer.WriteNumberValue(integer);
                break;
            case SceneFieldKind.Number:
                writer.WriteNumberValue(SceneJson.Number(value, location, field.Minimum, field.Maximum));
                break;
            case SceneFieldKind.String:
                writer.WriteStringValue(SceneJson.String(value, location, SceneFormat.MaxStringLength));
                break;
            case SceneFieldKind.Vector3:
                WriteVector(writer, value, location, field.Minimum, field.Maximum, quaternion: false);
                break;
            case SceneFieldKind.Quaternion:
                WriteVector(writer, value, location, null, null, quaternion: true);
                break;
            case SceneFieldKind.AssetReference:
                if (value.ValueKind == JsonValueKind.Null && !field.Required)
                    writer.WriteNullValue();
                else
                    writer.WriteStringValue(SceneJson.Id(value, location));
                break;
            case SceneFieldKind.SourceReference:
                if (value.ValueKind == JsonValueKind.Null && !field.Required)
                {
                    writer.WriteNullValue();
                    break;
                }
                var target = SceneJson.Reference(value, location);
                if (field.TargetType is not null && target.Slot is null)
                    throw new SceneFormatException(location, $"A '{field.TargetType}' component slot is required.");
                links.Add(new SceneLink(field.Id, target, field.Required, field.TargetType));
                SceneJson.WriteReference(writer, target);
                break;
        }
    }

    private static void WriteVector(Utf8JsonWriter writer, JsonElement value, string location, double? minimum,
        double? maximum, bool quaternion)
    {
        Span<double> numbers = stackalloc double[quaternion ? 4 : 3];
        int i = 0;
        foreach (var coordinate in SceneJson.Array(value, location, numbers.Length))
        {
            numbers[i] = SceneJson.Number(coordinate, $"{location}[{i}]", minimum, maximum);
            i++;
        }
        if (i != numbers.Length)
            throw new SceneFormatException(location, $"Expected exactly {numbers.Length} coordinates.");

        if (quaternion)
            NormalizeQuaternion(numbers, location);
        writer.WriteStartArray();
        foreach (double number in numbers)
            writer.WriteNumberValue(number == 0 ? 0 : number);
        writer.WriteEndArray();
    }

    private static void NormalizeQuaternion(Span<double> numbers, string location)
    {
        double largest = 0;
        double squared = 0;
        foreach (double number in numbers)
        {
            largest = Math.Max(largest, Math.Abs(number));
            squared += number * number;
        }
        if (largest == 0)
            throw new SceneFormatException(location, "A rotation quaternion must be nonzero.");

        // Preserve the round-tripped unit values within tolerance. Scale first for extreme inputs.
        if (Math.Abs(squared - 1) > 1e-14)
        {
            squared = 0;
            for (int i = 0; i < numbers.Length; i++)
            {
                numbers[i] /= largest;
                squared += numbers[i] * numbers[i];
            }

            double length = Math.Sqrt(squared);
            for (int i = 0; i < numbers.Length; i++)
                numbers[i] /= length;
        }

        // q and -q represent the same rotation. Prefer positive w, then the first nonzero axis.
        double sign = numbers[3];
        for (int i = 0; sign == 0 && i < 3; i++)
            sign = numbers[i];
        if (sign < 0)
            for (int i = 0; i < numbers.Length; i++)
                numbers[i] = -numbers[i];
    }

    private static void ValidateOpaque(JsonElement value, string location)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var (name, member) in SceneJson.Members(value, location, int.MaxValue))
                    ValidateOpaque(member, $"{location}.{name}");
                break;
            case JsonValueKind.Array:
                int i = 0;
                foreach (var member in value.EnumerateArray())
                    ValidateOpaque(member, $"{location}[{i++}]");
                break;
            case JsonValueKind.Number:
                SceneJson.Number(value, location);
                break;
            case JsonValueKind.String:
                SceneJson.String(value, location, SceneFormat.MaxOpaqueBytes);
                break;
        }
    }
}
