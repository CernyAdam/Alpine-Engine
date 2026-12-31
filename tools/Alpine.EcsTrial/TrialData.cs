using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.EcsTrial;

internal static class TrialData
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static readonly ComponentSchema<Motion> MotionSchema = new("trial.motion", 1, "e3-12", 12, 4,
        [new(1, "Ordinal", ComponentFieldKind.Integer), new(2, "Position", ComponentFieldKind.Integer, "mm"),
         new(3, "Velocity", ComponentFieldKind.Integer, "mm/tick")],
        payload => payload.Deserialize<Motion>(Json),
        (writer, value) => JsonSerializer.Serialize(writer, value, Json));

    internal static readonly ComponentSchema<Sparse> SparseSchema = new("trial.sparse", 1, "e3-12", 4, 4,
        [new(1, "Value", ComponentFieldKind.Integer)], payload => payload.Deserialize<Sparse>(Json),
        (writer, value) => JsonSerializer.Serialize(writer, value, Json));

    internal static readonly ComponentSchema<Blocked> BlockedSchema = new("trial.blocked", 1, "e3-12", 4, 4,
        [new(1, "Value", ComponentFieldKind.Integer)], payload => payload.Deserialize<Blocked>(Json),
        (writer, value) => JsonSerializer.Serialize(writer, value, Json));

    internal static readonly ComponentSchema<Link> LinkSchema = new("trial.link", 1, "e3-12", 16, 4,
        [new(1, "Target", ComponentFieldKind.EntityReference, ReferenceTarget: "trial.motion")],
        payload => new(new(payload.GetGuid())),
        (writer, value) => writer.WriteStringValue(value.Target.Value));

    internal static readonly WorldCheckpointFormat Format = new(
        new("a6db334f-b6e8-4865-be80-ad7779ae5b91"), 1, 1,
        [
            new WorldCheckpointComponent<Motion>(MotionSchema, (writer, _, motion) =>
            {
                writer.Write(motion.Ordinal);
                writer.Write(motion.Position);
                writer.Write(motion.Velocity);
            }, (reader, _, _) => new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32())),
            new WorldCheckpointComponent<Sparse>(SparseSchema, (writer, _, value) => writer.Write(value.Value),
                (reader, _, _) => new(reader.ReadInt32())),
            new WorldCheckpointComponent<Blocked>(BlockedSchema, (writer, _, value) => writer.Write(value.Value),
                (reader, _, _) => new(reader.ReadInt32())),
            new WorldCheckpointComponent<Link>(LinkSchema,
                (writer, world, value) =>
                {
                    Require(world.TryResolve(value.Target, out var entity), "Missing portable link target.");
                    WorldCheckpointComponent.WriteReference(writer, world, entity);
                }, (reader, _, world) => new(world.GetPersistentId(WorldCheckpointComponent.ReadReference(reader, world))))
        ],
        static (_, _, _) => throw new NotSupportedException("Entity-section workload only."),
        static (_, _, _, _) => throw new NotSupportedException("Entity-section workload only."));

    internal static void Register(World world, bool omitMetadata = false)
    {
        world.Components.Register(omitMetadata
            ? new ComponentSchema<Motion>(MotionSchema.Key, 1, MotionSchema.Source, 12, 4, [],
                MotionSchema.Read, MotionSchema.Write)
            : MotionSchema);
        world.Components.Register(SparseSchema);
        world.Components.Register(BlockedSchema);
        world.Components.Register(LinkSchema);
    }

    internal static string Metadata(World world)
    {
        ComponentSchema[] schemas = [MotionSchema, SparseSchema, BlockedSchema, LinkSchema];
        var snapshot = schemas.OrderBy(schema => schema.Key, StringComparer.Ordinal).Select(expected =>
        {
            Require(world.Components.TryResolve(expected.Key, expected.Version, out var actual) && actual is not null &&
                actual.Source == expected.Source && actual.ValueType == expected.ValueType &&
                actual.Size == expected.Size && actual.Alignment == expected.Alignment &&
                actual.Fields.SequenceEqual(expected.Fields), $"Missing or changed metadata for {expected.Key}.");
            return Describe(actual!);
        }).ToArray();

        var sample = MotionAt(4, 41012);
        var schema = world.Components.Get<Motion>();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
            schema.WritePayload(writer, sample);
        using var value = JsonDocument.Parse(buffer.ToArray());
        Require(schema.Read(value.RootElement) == sample, "Edit metadata payload did not round-trip.");
        return Digest(JsonSerializer.SerializeToUtf8Bytes(snapshot, Json));
    }

    internal static object Describe(ComponentSchema schema) =>
        new { schema.Key, schema.Version, schema.Source, schema.Size, schema.Alignment, schema.Fields };

    internal static PersistentEntityId Id(long ordinal)
    {
        Span<byte> bytes = stackalloc byte[16];
        "E3TRIAL1"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt64BigEndian(bytes[8..], ordinal);
        return new(new Guid(bytes, bigEndian: true));
    }

    internal static Motion MotionAt(int ordinal, uint seed)
    {
        var entropy = unchecked((seed + (uint)ordinal) * 1664525u + 1013904223u);
        return new(ordinal, (int)(entropy % 100_000), 1 + (int)(entropy >> 24) % 17);
    }

    internal static EntityReference[] Populate(World world, int count, uint seed, bool mixed)
    {
        var entities = new EntityReference[count];
        for (var index = 0; index < count; index++)
        {
            var entity = world.Create(Id(index + 1));
            world.SetComponent(entity, MotionAt(index + 1, seed));
            if (mixed && index % 16 == 0)
                world.SetComponent(entity, new Sparse(1));
            if (mixed && index % 32 == 0)
                world.SetComponent(entity, new Blocked(1));
            entities[index] = entity;
        }
        return entities;
    }

    internal static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static void Require(bool condition, string message)
    {
        if (!condition)
            throw new TrialRejectedException(message);
    }
}

internal readonly record struct Motion(int Ordinal, int Position, int Velocity);
internal readonly record struct Sparse(int Value);
internal readonly record struct Blocked(int Value);
internal readonly record struct Link(PersistentEntityId Target);
internal sealed class TrialRejectedException(string message) : Exception(message);
