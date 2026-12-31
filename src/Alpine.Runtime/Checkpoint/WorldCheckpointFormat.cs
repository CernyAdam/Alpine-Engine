using System.Collections.Immutable;
using Alpine.Ecs;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Runtime;

/// <summary>A versioned game binding for checkpointable simulation state.</summary>
/// <remarks>The restore factory validates domain invariants and creates a private simulation. Its optional
/// configure callback registers systems on the staged session. Acquire external resources at host startup.</remarks>
public sealed class WorldCheckpointFormat(
    Guid projectId, int gameVersion, ushort domainVersion, IEnumerable<WorldCheckpointComponent> components,
    Action<BinaryWriter, World, IWorldSimulation> writeDomain,
    Func<BinaryReader, ushort, World, long, CheckpointSimulation> readDomain)
{
    internal IReadOnlyDictionary<string, WorldCheckpointComponent> Components { get; } =
        components.ToDictionary(component => component.Schema.Key, StringComparer.Ordinal);
    internal ushort DomainVersion { get; } = domainVersion > 0
        ? domainVersion : throw new ArgumentOutOfRangeException(nameof(domainVersion));
    internal Action<BinaryWriter, World, IWorldSimulation> WriteDomain { get; } = writeDomain;
    internal Func<BinaryReader, ushort, World, long, CheckpointSimulation> ReadDomain { get; } = readDomain;

    public Guid ProjectId { get; } = projectId != Guid.Empty
        ? projectId : throw new ArgumentException("Supply a project ID.", nameof(projectId));
    public int GameVersion { get; } = gameVersion > 0
        ? gameVersion : throw new ArgumentOutOfRangeException(nameof(gameVersion));
    public ImmutableArray<Guid> ContentDependencies { get; init; } = [];
    public ImmutableArray<string> LicenseNotices { get; init; } = [];

    internal byte[] Manifest() => Encode(writer =>
    {
        WriteGuid(writer, ProjectId);
        writer.Write(1); // Minimum and maximum compatible engine format generation.
        writer.Write(1);
        writer.Write(GameVersion);
        WriteText(writer, "m");
        WriteList(writer, ContentDependencies.Sort(), WriteGuid);
        WriteList(writer, [.. LicenseNotices.Order(StringComparer.Ordinal)], WriteText);
    });

    internal void ValidateManifest(byte[] bytes)
    {
        Decode(bytes, reader =>
        {
            Require(ReadGuid(reader) == ProjectId, "Checkpoint belongs to another project.");
            var minimum = reader.ReadInt32();
            var maximum = reader.ReadInt32();
            var game = reader.ReadInt32();
            if (minimum != 1 || maximum < 1 || game != GameVersion)
                throw new NotSupportedException($"Checkpoint requires engine generation {minimum}–{maximum}, game version {game}.");
            Require(ReadText(reader) == "m", "Unsupported checkpoint source units.");
            var dependencies = ReadList(reader, 4096, 16, ReadGuid);
            Require(dependencies.AsSpan().SequenceEqual(ContentDependencies.Sort().AsSpan()) &&
                !dependencies.Contains(Guid.Empty) && dependencies.Distinct().Count() == dependencies.Length,
                "Checkpoint content dependencies are missing, duplicated or incompatible.");
            var notices = ReadList(reader, 4096, 4, ReadText);
            Require(notices.SequenceEqual(LicenseNotices.Order(StringComparer.Ordinal)),
                "Checkpoint license notices do not match the project.");
            return true;
        });
    }
}

public sealed record CheckpointSimulation(IWorldSimulation Simulation, Action<WorldSession>? Configure = null);

public abstract class WorldCheckpointComponent
{
    internal WorldCheckpointComponent(ComponentSchema schema) => Schema = schema;
    internal ComponentSchema Schema { get; }
    internal abstract void Register(World world);
    internal abstract void Write(BinaryWriter writer, World world, EntityReference entity);
    internal abstract void Read(BinaryReader reader, int version, World world, EntityReference entity);

    /// <summary>Encodes a world-local reference as a stable ID. A default reference encodes an absent link.</summary>
    public static void WriteReference(BinaryWriter writer, World world, EntityReference entity) =>
        WriteGuid(writer, entity == default ? Guid.Empty : world.GetPersistentId(entity).Value);

    /// <summary>Resolves an encoded ID against the fresh world. An absent link is valid only when optional.</summary>
    public static EntityReference ReadReference(BinaryReader reader, World world, bool optional = false)
    {
        var id = new PersistentEntityId(ReadGuid(reader));
        if (!id.IsValid && optional)
            return default;
        if (!world.TryResolve(id, out var entity))
            throw new InvalidDataException($"Missing checkpoint entity reference {id.Value:D}.");
        return entity;
    }
}

/// <summary>Uses the component's stable schema key and a fieldwise binary codec. Read migrates supported older
/// versions directly to the currently registered type and resolves links after all IDs are allocated.</summary>
public sealed class WorldCheckpointComponent<T>(
    ComponentSchema<T> schema, Action<BinaryWriter, World, T> write,
    Func<BinaryReader, int, World, T> read) : WorldCheckpointComponent(schema) where T : unmanaged
{
    internal override void Register(World world) => world.Components.Register(schema);

    internal override void Write(BinaryWriter writer, World world, EntityReference entity)
    {
        if (!world.TryGetComponent<T>(entity, out var value))
            throw new InvalidOperationException($"Missing checkpoint component '{schema.Key}'.");
        write(writer, world, value);
    }

    internal override void Read(BinaryReader reader, int version, World world, EntityReference entity) =>
        world.SetComponent(entity, read(reader, version, world));
}
