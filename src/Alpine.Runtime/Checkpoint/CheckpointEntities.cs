using Alpine.Ecs;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Runtime;

internal static class CheckpointEntities
{
    private const int MaxComponentsPerEntity = 64;
    private const int MaxComponentBytes = 64 * 1024;

    private sealed record Payload(WorldCheckpointComponent Codec, int Version, byte[] Bytes);
    private sealed record Row(PersistentEntityId Id, byte[] Cold, Payload[] Components);

    internal static byte[] Capture(World world, WorldCheckpointFormat format) => Encode(writer =>
    {
        var (cursor, randomDraws) = world.CheckpointCursors;
        Require(randomDraws <= World.MaxCheckpointRandomDraws, "Legacy random stream exceeds the v1 cursor limit.");
        writer.Write(world.Seed);
        writer.Write(cursor);
        writer.Write(randomDraws);
        var countOffset = writer.BaseStream.Position;
        writer.Write(0);
        var count = 0;
        world.VisitCheckpointEntities(MaxRecords, (id, entity, schemas, cold) =>
        {
            Require(schemas.Length <= MaxComponentsPerEntity, "Too many components on a checkpoint entity.");
            WriteGuid(writer, id.Value);
            WriteBytes(writer, cold);
            writer.Write(schemas.Length);
            foreach (var schema in schemas)
            {
                if (!format.Components.TryGetValue(schema.Key, out var codec) ||
                    codec.Schema.Version != schema.Version || codec.Schema.ValueType != schema.ValueType)
                    throw new NotSupportedException($"Missing checkpoint writer for '{schema.Key}' v{schema.Version}.");

                WriteText(writer, schema.Key);
                writer.Write(schema.Version);
                var payload = Encode(fields => codec.Write(fields, world, entity));
                Require(payload.Length <= MaxComponentBytes, "Checkpoint component payload exceeds the v1 limit.");
                WriteBytes(writer, payload);
            }
            count++;
        });

        var end = writer.BaseStream.Position;
        writer.BaseStream.Position = countOffset;
        writer.Write(count);
        writer.BaseStream.Position = end;
    });

    internal static World Restore(byte[] payload, WorldCheckpointFormat format, int chunkBudget, bool reverse,
        Func<int, int, World>? createWorld = null)
    {
        World? world = null;
        try
        {
            return Decode(payload, reader =>
            {
                var seed = reader.ReadInt32();
                var cursor = reader.ReadInt64();
                var draws = reader.ReadInt64();
                var count = Count(reader, MaxRecords, 24);
                var rows = new List<Row>(count);
                var ids = new HashSet<PersistentEntityId>();
                var coldRemaining = World.MaxColdBytesPerWorld;
                for (var index = 0; index < count; index++)
                {
                    var id = new PersistentEntityId(ReadGuid(reader));
                    Require(id.IsValid && ids.Add(id), $"Empty or duplicate checkpoint entity ID {id.Value:D}.");
                    var cold = ReadBytes(reader, Math.Min(coldRemaining, World.MaxColdBytesPerEntity));
                    coldRemaining -= cold.Length;
                    var components = new Payload[Count(reader, MaxComponentsPerEntity, 9)];
                    var keys = new HashSet<string>(StringComparer.Ordinal);
                    for (var column = 0; column < components.Length; column++)
                    {
                        var key = ReadText(reader);
                        var version = reader.ReadInt32();
                        Require(keys.Add(key) && version > 0, $"Invalid or duplicate checkpoint component '{key}'.");
                        if (!format.Components.TryGetValue(key, out var codec) || version > codec.Schema.Version)
                            throw new NotSupportedException($"Required checkpoint component '{key}' v{version} requires a compatible game.");
                        components[column] = new(codec, version, ReadBytes(reader, MaxComponentBytes));
                    }
                    rows.Add(new(id, cold, components));
                }

                world = createWorld?.Invoke(seed, chunkBudget) ?? new World(seed, chunkBudget);
                world.RestoreCheckpointCursors(cursor, draws);
                foreach (var codec in format.Components.Values)
                    codec.Register(world);

                if (reverse)
                    rows.Reverse();
                foreach (var row in rows)
                    world.Create(row.Id);
                foreach (var row in rows)
                {
                    world.TryResolve(row.Id, out var entity);
                    if (row.Cold.Length > 0)
                        world.Writer.SetColdData(entity, row.Cold);
                    foreach (var component in row.Components)
                        Decode(component.Bytes, fields =>
                        {
                            component.Codec.Read(fields, component.Version, world, entity);
                            return true;
                        });
                }
                return world;
            });
        }
        catch
        {
            world?.Dispose();
            throw;
        }
    }
}
