using System.Diagnostics.CodeAnalysis;

namespace Alpine.Ecs;

public sealed class ComponentRegistry
{
    private readonly object gate;
    private readonly Dictionary<string, ComponentSchema> byKey = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, ComponentSchema> byType = [];
    private bool closed;

    internal ComponentRegistry(object gate) => this.gate = gate;

    public void Register<T>(ComponentSchema<T> schema) where T : unmanaged
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            ArgumentNullException.ThrowIfNull(schema);

            if (byKey.TryGetValue(schema.Key, out var existing) || byType.TryGetValue(typeof(T), out existing))
                throw new InvalidOperationException(
                    $"Component '{schema.Key}' v{schema.Version} from '{schema.Source}' ({typeof(T).FullName}) " +
                    $"conflicts with '{existing.Key}' v{existing.Version} from '{existing.Source}' ({existing.ValueType.FullName}).");

            byKey.Add(schema.Key, schema);
            byType.Add(typeof(T), schema);
        }
    }

    public ComponentSchema<T> Get<T>() where T : unmanaged => (ComponentSchema<T>)Get(typeof(T));

    internal ComponentSchema Get(Type type)
    {
        if (!TryGet(type, out var schema))
            throw new KeyNotFoundException($"Component CLR type '{type.FullName}' is unregistered in this world.");

        return schema;
    }

    internal bool TryGet(Type type, [NotNullWhen(true)] out ComponentSchema? schema)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            return byType.TryGetValue(type, out schema);
        }
    }

    public IReadOnlyList<ComponentSchema> GetSchemas()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            return byKey.Values.OrderBy(schema => schema.Key, StringComparer.Ordinal).ToArray();
        }
    }

    public bool TryResolve(string key, int version, [NotNullWhen(true)] out ComponentSchema? schema)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            ArgumentException.ThrowIfNullOrWhiteSpace(key);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
            if (byKey.TryGetValue(key, out schema) && schema.Version == version)
                return true;

            schema = null;
            return false;
        }
    }

    public ComponentSchema ResolveRequired(string key, int version)
    {
        lock (gate)
        {
            if (TryResolve(key, version, out var schema))
                return schema;
            if (byKey.TryGetValue(key, out var registered))
                throw new NotSupportedException(
                    $"Required component '{key}' v{version} is unsupported. '{registered.Source}' registers v{registered.Version}.");

            throw new NotSupportedException($"Required component '{key}' v{version} is unregistered.");
        }
    }

    internal void Close()
    {
        // The owning world holds the shared gate during teardown.
        closed = true;
        byKey.Clear();
        byType.Clear();
    }
}
