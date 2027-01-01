using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using Alpine.Core;
using Alpine.Ecs;
using Alpine.Runtime;
using Alpine.Scenes;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Tests;

[TestClass]
public sealed class SceneCheckpointTests
{
    private readonly record struct SceneRow(EntityReference Parent, SceneTransform Local, SceneFlags Flags);
    private sealed record SceneObjectState(SceneNodeAddress Address, ImmutableDictionary<ComponentSlotId, SceneViewComponent> Slots);

    [TestMethod]
    [DataRow(16, 64)]
    [DataRow(64, 16)]
    public void ActivatedSceneRetainsAllFieldsAndLinksAcrossChunkBoundaries(int from, int to)
    {
        using var scene = new SceneActivationTests().OpenCheckpointFixture(from * 1024, out var project, out var assets);
        using var originalView = scene.AcquireView()!;
        var source = originalView.View;
        var world = new World(41010, from * 1024);
        var schema = RowSchema();
        world.Components.Register(schema);
        var sceneState = ProjectScene(source, world);
        var fillerIds = new List<PersistentEntityId>();
        for (var index = 0; index < 900; index++)
        {
            var id = world.AllocatePersistentId();
            fillerIds.Add(id);
            var entity = world.Create(id);
            world.SetComponent(entity, Filler(index));
            if (index % 2 == 0)
                world.Writer.SetColdData(entity, [(byte)index, 0, (byte)(index >> 8)]);
        }

        // Include an entity with no components and no cold data.
        var empty = world.AllocatePersistentId();
        world.Create(empty);
        using var initial = new WorldSession(world, sceneState, new(RuntimeHostKind.Headless));
        Assert.IsTrue(initial.Start());
        Assert.AreEqual(1, initial.Step(1).TicksAdvanced);
        var baseFormat = Format(project, assets, schema);
        var directory = Directory.CreateTempSubdirectory("alpine-a08-scene-");
        try
        {
            var path = Path.Combine(directory.FullName, "scene.alpine");
            initial.SaveCheckpoint(path, baseFormat);
            SceneSimulation? sceneAfter = null;
            World? worldAfter = null;
            using var loaded = WorldSession.LoadCheckpoint(path, Format(project, assets, schema, (restored, stage) =>
            {
                sceneAfter = restored;
                worldAfter = stage;
            }), new(RuntimeHostKind.Headless),
                (Environment.GetEnvironmentVariable("ALPINE_A08_UNCHANGED_LAYOUT_CONTROL") == "1" ? from : to) * 1024,
                reverseAllocation: true);
            Assert.AreEqual(1L, loaded.CompletedTick);
            var restoredWorld = worldAfter!;
            var restoredScene = sceneAfter!;
            Assert.AreNotEqual(world.Id, restoredWorld.Id);
            Assert.AreEqual(world.GetStorageStats().LiveEntities, restoredWorld.GetStorageStats().LiveEntities);
            Assert.IsTrue(restoredWorld.TryResolve(empty, out var blank));
            Assert.IsFalse(restoredWorld.TryGetComponent<SceneRow>(blank, out _));
            Assert.IsFalse(restoredWorld.TryCopyColdData(blank, [], out var blankBytes));
            Assert.AreEqual(0, blankBytes);

            var oldChunks = new HashSet<int>();
            var newChunks = new HashSet<int>();
            var placementsChanged = 0;
            var oldSpot = default((int Capacity, int Chunk, int Row));
            var newSpot = oldSpot;
            for (var index = 0; index < fillerIds.Count; index++)
            {
                var id = fillerIds[index];
                Assert.IsTrue(world.TryResolve(id, out var oldEntity));
                Assert.IsTrue(restoredWorld.TryResolve(id, out var newEntity));
                Assert.IsTrue(restoredWorld.TryGetComponent(newEntity, out SceneRow row));
                Assert.AreEqual(Filler(index), row);
                var actualCold = new byte[3];
                Assert.AreEqual(index % 2 == 0, restoredWorld.TryCopyColdData(newEntity, actualCold, out var length));
                if (index % 2 == 0)
                {
                    Assert.AreEqual(3, length);
                    CollectionAssert.AreEqual(new byte[] { (byte)index, 0, (byte)(index >> 8) }, actualCold);
                }
                else
                    Assert.AreEqual(0, length);
                var before = world.GetPlacement(oldEntity);
                var after = restoredWorld.GetPlacement(newEntity);
                if (index == 0)
                    (oldSpot, newSpot) = (before, after);
                oldChunks.Add(before.Chunk);
                newChunks.Add(after.Chunk);
                if ((before.Chunk, before.Row) != (after.Chunk, after.Row))
                    placementsChanged++;
            }

            Assert.AreNotEqual(oldSpot.Capacity, newSpot.Capacity, "A08 measured chunk capacity did not change.");
            Assert.IsGreaterThan(1, oldChunks.Count);
            Assert.IsGreaterThan(1, newChunks.Count);
            Assert.IsGreaterThan(0, placementsChanged);
            var originalIds = source.Entities.ToDictionary(node => node.Entity, node => node.PersistentId);
            var links = 0;
            foreach (var before in source.Entities)
            {
                Assert.IsTrue(restoredWorld.TryResolve(before.PersistentId, out var handle));
                Assert.AreNotEqual(before.Entity.World, handle.World);
                Assert.IsTrue(restoredWorld.TryGetComponent(handle, out SceneRow row));
                Assert.AreEqual(before.Local, row.Local);
                Assert.AreEqual(before.Flags, row.Flags);
                Assert.AreEqual(before.Parent is { } parent ? source[parent].PersistentId : default,
                    row.Parent == default ? default : restoredWorld.GetPersistentId(row.Parent));
                var after = restoredScene.Objects[before.PersistentId];
                Assert.AreEqual(before.Address, after.Address);
                Assert.AreEqual(before.World, restoredScene.Poses[before.PersistentId]);
                Assert.AreEqual(before.RuntimeActive, restoredScene.Active[before.PersistentId]);
                CollectionAssert.AreEquivalent(before.Components.Keys.ToArray(), after.Slots.Keys.ToArray());
                foreach (var (slot, component) in before.Components)
                {
                    var copy = after.Slots[slot];
                    Assert.AreEqual((component.TypeKey, component.Version), (copy.TypeKey, copy.Version));
                    CollectionAssert.AreEquivalent(component.Fields.Keys.ToArray(), copy.Fields.Keys.ToArray());
                    foreach (var (field, value) in component.Fields)
                    {
                        if (value is SceneEntityLink target)
                        {
                            var resolved = copy.Get<SceneEntityLink>(field);
                            Assert.AreEqual(originalIds[target.Entity], restoredWorld.GetPersistentId(resolved.Entity));
                            Assert.AreEqual(target.Slot, resolved.Slot);
                            links++;
                        }
                        else
                            Assert.AreEqual(value, copy.Fields[field], $"{before.Address} slot {slot} field {field}");
                    }
                }
            }

            Assert.AreEqual(12, restoredScene.Objects.Count);
            Assert.AreEqual(6, links);
            Assert.IsTrue(restoredScene.Objects.Values.Any(node => node.Slots.IsEmpty));
            Assert.AreEqual(world.AllocatePersistentId(), restoredWorld.AllocatePersistentId());
            Console.WriteLine($"A08 scene {from} -> {to} KiB: row capacities {oldSpot.Capacity} -> {newSpot.Capacity}, " +
                $"first filler (chunk,row) ({oldSpot.Chunk},{oldSpot.Row}) -> ({newSpot.Chunk},{newSpot.Row}), " +
                $"{oldChunks.Count} -> {newChunks.Count} occupied chunks, {placementsChanged}/900 filler rows moved, 12 scene nodes, 6 links.");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static SceneRow Filler(int index) =>
        new(default, SceneTransform.Identity with { Position = new(index, -index, index * 0.125) }, SceneFlags.Default);

    private static SceneSimulation ProjectScene(SceneView source, World world)
    {
        var handles = new Dictionary<EntityReference, EntityReference>();
        foreach (var node in source.Entities)
            handles.Add(node.Entity, world.Create(node.PersistentId));
        var state = new SceneSimulation();
        foreach (var node in source.Entities)
        {
            var parent = node.Parent is { } address ? handles[source[address].Entity] : default;
            world.SetComponent(handles[node.Entity], new SceneRow(parent, node.Local, node.Flags));
            var slots = node.Components.ToImmutableDictionary(pair => pair.Key, pair => pair.Value with
            {
                Fields = pair.Value.Fields.ToImmutableDictionary(field => field.Key,
                    field => field.Value is SceneEntityLink link ? link with { Entity = handles[link.Entity] } : field.Value)
            });
            state.Objects.Add(node.PersistentId, new(node.Address, slots));
        }
        return state;
    }

    private static ComponentSchema<SceneRow> RowSchema() => new(
        "fixture.a08.scene-row", 1, "E3-10", Unsafe.SizeOf<SceneRow>(), 8, [], _ => default, (_, _) => { });

    private static WorldCheckpointFormat Format(Guid project, Guid[] assets, ComponentSchema<SceneRow> schema,
        Action<SceneSimulation, World>? observe = null) =>
        new WorldCheckpointFormat(project, 1, 1,
        [
            new WorldCheckpointComponent<SceneRow>(schema, (writer, world, row) =>
            {
                WorldCheckpointComponent.WriteReference(writer, world, row.Parent);
                WritePosition(writer, row.Local.Position);
                WriteRotation(writer, row.Local.Rotation);
                writer.Write(row.Local.Scale.X);
                writer.Write(row.Local.Scale.Y);
                writer.Write(row.Local.Scale.Z);
                writer.Write(row.Flags.RuntimeActive);
                writer.Write(row.Flags.Visible);
                writer.Write(row.Flags.Selectable);
                writer.Write(row.Flags.Collidable);
                writer.Write(row.Flags.Exportable);
            }, (reader, _, world) =>
            {
                var parent = WorldCheckpointComponent.ReadReference(reader, world, optional: true);
                var transform = new SceneTransform(ReadPosition(reader), ReadRotation(reader),
                    new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                var flags = new SceneFlags(ReadFlag(reader), ReadFlag(reader), ReadFlag(reader), ReadFlag(reader), ReadFlag(reader));
                Require(SceneHierarchy.LocalPose.TryCreate(transform, parent == default, out SceneHierarchy.LocalPose _), "Invalid scene row pose.");
                return new(parent, transform, flags);
            })
        ], (writer, world, simulation) => ((SceneSimulation)simulation).Write(writer, world),
        (reader, _, world, _) =>
        {
            var simulation = SceneSimulation.Read(reader, world, assets);
            return new CheckpointSimulation(simulation, _ => observe?.Invoke(simulation, world));
        })
        {
            ContentDependencies = [.. assets]
        };

    private static void WritePosition(BinaryWriter writer, WorldPosition value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    private static WorldPosition ReadPosition(BinaryReader reader) =>
        new(reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble());

    private static void WriteRotation(BinaryWriter writer, Quaternion value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
        writer.Write(value.W);
    }

    private static Quaternion ReadRotation(BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private sealed class SceneSimulation : IWorldSimulation
    {
        private enum Field : byte { Boolean = 1, Integer, Number, Text, Position, Rotation, Asset, Link }

        internal Dictionary<PersistentEntityId, SceneObjectState> Objects { get; } = [];
        internal Dictionary<PersistentEntityId, WorldPose> Poses { get; } = [];
        internal Dictionary<PersistentEntityId, bool> Active { get; } = [];

        public long GetRevision(World world) => 0;
        public bool ValidatePayload(in CommandEnvelope command) => false;
        public bool ApplyCommand(World world, in CommandEnvelope command) => false;
        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent) { }
        public void AdvanceTick(World world, in WorldTick tick) { }

        internal void Write(BinaryWriter writer, World world) =>
            WriteList(writer, [.. Objects.OrderBy(pair => pair.Key.Value)], (output, pair) =>
            {
                WriteGuid(output, pair.Key.Value);
                var (address, slots) = pair.Value;
                WriteGuid(output, address.Source.Asset.Value);
                WriteGuid(output, address.Source.Object.Value);
                WriteGuid(output, address.Instance?.Value ?? Guid.Empty);
                WriteList(output, [.. slots.OrderBy(slot => slot.Key.Value)], (slotWriter, slot) =>
                {
                    WriteGuid(slotWriter, slot.Key.Value);
                    WriteText(slotWriter, slot.Value.TypeKey);
                    slotWriter.Write(slot.Value.Version);
                    WriteList(slotWriter, [.. slot.Value.Fields.OrderBy(field => field.Key)], (fieldWriter, field) =>
                    {
                        fieldWriter.Write(field.Key);
                        WriteField(fieldWriter, world, field.Value);
                    });
                });
            });

        internal static SceneSimulation Read(BinaryReader reader, World world, Guid[] assets)
        {
            var scene = new SceneSimulation();
            var addresses = new Dictionary<EntityReference, SceneNodeAddress>();
            var rows = new Dictionary<PersistentEntityId, SceneRow>();
            foreach (var (id, value) in ReadList(reader, 1000, 68, input => ReadObject(input, world)))
            {
                var (address, _) = value;
                if (!world.TryResolve(id, out var entity) || !world.TryGetComponent(entity, out SceneRow row))
                    throw new InvalidDataException("A saved scene object has no corresponding ECS row.");
                Require(assets.Contains(address.Source.Asset.Value) && address.Source.Object.Value != Guid.Empty &&
                    scene.Objects.TryAdd(id, value), "Invalid checkpoint scene object.");
                rows.Add(id, row);
                addresses.Add(entity, address);
            }

            var nodes = scene.Objects.Select(pair =>
            {
                var row = rows[pair.Key];
                SceneNodeAddress? parent = row.Parent == default ? null : addresses[row.Parent];
                foreach (var link in pair.Value.Slots.Values.SelectMany(component => component.Fields.Values).OfType<SceneEntityLink>())
                    Require(scene.Objects.TryGetValue(world.GetPersistentId(link.Entity), out var target) &&
                        (link.Slot is not { } slot || target.Slots.ContainsKey(slot)), "Checkpoint scene link targets a missing slot.");
                return (new SceneActivationNode(pair.Value.Address, parent, [], []), row.Local, row.Flags);
            }).ToArray();
            var hierarchy = new SceneHierarchy(nodes);
            var ids = scene.Objects.ToDictionary(pair => pair.Value.Address, pair => pair.Key);
            foreach (var node in hierarchy.ParentFirst())
            {
                scene.Poses.Add(ids[node.Address], node.World);
                scene.Active.Add(ids[node.Address], node.Active);
            }
            Require(scene.Poses.Count == scene.Objects.Count, "Checkpoint scene hierarchy contains a cycle.");
            return scene;
        }

        private static (PersistentEntityId Id, SceneObjectState Value) ReadObject(BinaryReader reader, World world)
        {
            var id = new PersistentEntityId(ReadGuid(reader));
            var source = new SourceObjectId(new(ReadGuid(reader)), new(ReadGuid(reader)));
            var instance = ReadGuid(reader);
            var address = new SceneNodeAddress(source, instance == Guid.Empty ? null : new(instance));
            var slots = ReadList(reader, 64, 28, input =>
            {
                var slot = new ComponentSlotId(ReadGuid(input));
                var type = ReadText(input);
                var version = input.ReadInt32();
                var fields = ReadList(input, 64, 5, entry =>
                    KeyValuePair.Create(entry.ReadInt32(), ReadField(entry, world)));
                return KeyValuePair.Create(slot, new SceneViewComponent(type, version, fields.ToImmutableDictionary()));
            });
            return (id, new(address, slots.ToImmutableDictionary()));
        }

        private static void WriteField(BinaryWriter writer, World world, object value)
        {
            switch (value)
            {
                case bool flag: writer.Write((byte)Field.Boolean); writer.Write(flag); break;
                case long number: writer.Write((byte)Field.Integer); writer.Write(number); break;
                case double number: writer.Write((byte)Field.Number); writer.Write(number); break;
                case string text: writer.Write((byte)Field.Text); WriteText(writer, text); break;
                case WorldPosition position: writer.Write((byte)Field.Position); WritePosition(writer, position); break;
                case Quaternion rotation: writer.Write((byte)Field.Rotation); WriteRotation(writer, rotation); break;
                case SceneCpuAssetKey asset:
                    writer.Write((byte)Field.Asset);
                    WriteGuid(writer, asset.Asset.Value);
                    WriteText(writer, asset.TypeKey);
                    break;
                case SceneEntityLink link:
                    writer.Write((byte)Field.Link);
                    WorldCheckpointComponent.WriteReference(writer, world, link.Entity);
                    WriteGuid(writer, link.Slot?.Value ?? Guid.Empty);
                    break;
                default: throw new InvalidDataException("Unknown checkpoint scene field.");
            }
        }

        private static object ReadField(BinaryReader reader, World world) => (Field)reader.ReadByte() switch
        {
            Field.Boolean => ReadFlag(reader),
            Field.Integer => reader.ReadInt64(),
            Field.Number => reader.ReadDouble(),
            Field.Text => ReadText(reader),
            Field.Position => ReadPosition(reader),
            Field.Rotation => ReadRotation(reader),
            Field.Asset => new SceneCpuAssetKey(new(ReadGuid(reader)), ReadText(reader)),
            Field.Link => new SceneEntityLink(WorldCheckpointComponent.ReadReference(reader, world),
                ReadGuid(reader) is var slot && slot != Guid.Empty ? new ComponentSlotId(slot) : null),
            _ => throw new InvalidDataException("Unknown checkpoint scene field.")
        };
    }
}
