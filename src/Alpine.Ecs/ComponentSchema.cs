using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Alpine.Ecs;

public enum ComponentFieldKind { Boolean, Integer, Number, String, EntityReference }

public sealed record ComponentField(
    int Id,
    string Name,
    ComponentFieldKind Kind,
    string? Units = null,
    JsonElement? DefaultValue = null,
    decimal? Minimum = null,
    decimal? Maximum = null,
    string? ReferenceTarget = null);

public abstract class ComponentSchema
{
    internal ComponentSchema(string key, int version, string source, Type valueType,
        int size, int alignment, IEnumerable<ComponentField> fields)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentNullException.ThrowIfNull(fields);

        Key = key;
        Version = version;
        Source = source;
        ValueType = valueType;
        Size = size;
        Alignment = alignment;

        var byId = new Dictionary<int, ComponentField>();
        foreach (var field in fields)
        {
            ArgumentNullException.ThrowIfNull(field);
            if (field.Id <= 0 || string.IsNullOrWhiteSpace(field.Name) || !Enum.IsDefined(field.Kind))
                throw InvalidField(field, "Field IDs must be positive and fields need a name and a known kind.");
            if (byId.TryGetValue(field.Id, out var previous))
                throw InvalidField(field, $"Field ID {field.Id} also belongs to '{previous.Name}'.");

            Validate(field);
            byId.Add(field.Id, field with { DefaultValue = field.DefaultValue?.Clone() });
        }

        Fields = Array.AsReadOnly(byId.Values.OrderBy(field => field.Id).ToArray());
    }

    public string Key { get; }
    public int Version { get; }
    public string Source { get; }
    public Type ValueType { get; }
    public int Size { get; }
    public int Alignment { get; }
    public IReadOnlyList<ComponentField> Fields { get; }

    public abstract object ReadPayload(JsonElement payload);

    public abstract void WritePayload(Utf8JsonWriter writer, object value);

    private void Validate(ComponentField field)
    {
        var numeric = field.Kind is ComponentFieldKind.Integer or ComponentFieldKind.Number;
        if ((!numeric && (field.Minimum.HasValue || field.Maximum.HasValue)) || field.Minimum > field.Maximum)
            throw InvalidField(field, "Ranges require a numeric kind and ordered bounds.");

        if (field.Kind == ComponentFieldKind.EntityReference
                ? string.IsNullOrWhiteSpace(field.ReferenceTarget)
                : field.ReferenceTarget is not null)
            throw InvalidField(field, "A reference target is required for entity reference fields only.");

        if (field.DefaultValue is not { } value)
            return;

        var valid = field.Kind switch
        {
            ComponentFieldKind.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            ComponentFieldKind.Integer => value.ValueKind == JsonValueKind.Number &&
                value.TryGetInt64(out var integer) && InRange(field, integer),
            ComponentFieldKind.Number => value.ValueKind == JsonValueKind.Number &&
                value.TryGetDecimal(out var number) && InRange(field, number),
            ComponentFieldKind.String => value.ValueKind == JsonValueKind.String,
            ComponentFieldKind.EntityReference => value.ValueKind == JsonValueKind.Null ||
                (value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) && id != Guid.Empty),
            _ => false
        };
        if (!valid)
            throw InvalidField(field, "The default must match the field kind and its declared range.");
    }

    private static bool InRange(ComponentField field, decimal value) =>
        (!field.Minimum.HasValue || value >= field.Minimum.Value) &&
        (!field.Maximum.HasValue || value <= field.Maximum.Value);

    private ArgumentException InvalidField(ComponentField field, string reason) =>
        new($"Component '{Key}' v{Version} from '{Source}', field '{field.Name}'. {reason}", "fields");
}

public sealed class ComponentSchema<T> : ComponentSchema where T : unmanaged
{
    private readonly Func<JsonElement, T> read;
    private readonly Action<Utf8JsonWriter, T> write;

    public ComponentSchema(string key, int version, string source, int size, int alignment,
        IEnumerable<ComponentField> fields, Func<JsonElement, T> read, Action<Utf8JsonWriter, T> write)
        : base(key, version, source, typeof(T), size, alignment, fields)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(write);

        var probe = new AlignmentProbe();
        var actualSize = Unsafe.SizeOf<T>();
        var actualAlignment = (int)Unsafe.ByteOffset(ref probe.Prefix, ref Unsafe.As<T, byte>(ref probe.Value));
        if (size <= 0 || alignment <= 0 || (alignment & (alignment - 1)) != 0 ||
            size % alignment != 0 || size != actualSize || alignment != actualAlignment)
            throw new ArgumentException(
                $"Component '{key}' v{version} from '{source}' declares size {size} and alignment {alignment}. " +
                $"The managed layout requires size {actualSize} and alignment {actualAlignment}.");

        this.read = read;
        this.write = write;
    }

    public T Read(JsonElement payload) => read(payload);

    public void Write(Utf8JsonWriter writer, T value) => write(writer, value);

    public override object ReadPayload(JsonElement payload) => Read(payload);

    public override void WritePayload(Utf8JsonWriter writer, object value)
    {
        if (value is not T typed)
            throw new ArgumentException($"Component '{Key}' v{Version} requires a value of type '{ValueType.FullName}'.", nameof(value));

        Write(writer, typed);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AlignmentProbe
    {
        public byte Prefix;
        public T Value;
    }
}
