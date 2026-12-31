using System.Text;
using System.Text.Json;
using Alpine.Ecs;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class EcsContractTests
{
    private const int Seed = 41;
    private const string ValueKey = "fixture.speed";
    private const string ReferenceKey = "fixture.link";
    private const string OptionalKey = "fixture.marker";
    private const string FixtureSource = "contract fixture";
    private static readonly PersistentEntityId OwnerId = new(Guid.Parse("5292ab71-7d4a-4341-b044-cdb8a5580143"));
    private static readonly PersistentEntityId TargetId = new(Guid.Parse("619ef825-509b-46c1-8c76-6931571044e4"));

    [TestMethod]
    public void ReversingRegistrationPreservesLookupAndPayloads()
    {
        using var forward = new World(Seed);
        using var reverse = new World(Seed);
        RegisterFixture(forward, reverseOrder: false);
        RegisterFixture(reverse, reverseOrder: true);

        string[] expected = [ReferenceKey, OptionalKey, ValueKey];
        CollectionAssert.AreEqual(expected, forward.Components.GetSchemas().Select(schema => schema.Key).ToArray());
        CollectionAssert.AreEqual(expected, reverse.Components.GetSchemas().Select(schema => schema.Key).ToArray());
        Assert.AreSame(forward.Components.Get<Speed>(), forward.Components.ResolveRequired(ValueKey, 1));
        Assert.AreSame(reverse.Components.Get<Link>(), reverse.Components.ResolveRequired(ReferenceKey, 1));
        Assert.AreNotSame(forward.Components.Get<Speed>(), reverse.Components.Get<Speed>());

        var link = new Link(TargetId);
        var payload = Serialize(forward.Components.Get<Link>(), link);
        Assert.AreEqual("""{"1":"619ef825-509b-46c1-8c76-6931571044e4"}""", payload);
        Assert.AreEqual(payload, Serialize(reverse.Components.Get<Link>(), link));
        using var document = JsonDocument.Parse(payload);
        Assert.AreEqual(link, reverse.Components.Get<Link>().Read(document.RootElement));
        Assert.AreEqual(ValueKey, reverse.Components.Get<Link>().Fields.Single().ReferenceTarget);
    }

    [DataRow(0, 4)]
    [DataRow(8, 4)]
    [DataRow(4, 0)]
    [DataRow(4, 3)]
    [DataRow(4, 2)]
    [TestMethod]
    public void InvalidLayoutsAreRejected(int size, int alignment)
    {
        var error = Assert.ThrowsExactly<ArgumentException>(() => SpeedSchema(size, alignment));
        StringAssert.Contains(error.Message, "size 4 and alignment 4");
        StringAssert.Contains(error.Message, FixtureSource);
    }

    [TestMethod]
    public void DuplicateFieldIdsNameBothFieldsAndTheSource()
    {
        ComponentField[] fields =
        [
            new(1, "speed", ComponentFieldKind.Integer),
            new(1, "limit", ComponentFieldKind.Integer)
        ];
        var error = Assert.ThrowsExactly<ArgumentException>(() => SpeedSchema(fields: fields));
        StringAssert.Contains(error.Message, "'speed'");
        StringAssert.Contains(error.Message, "'limit'");
        StringAssert.Contains(error.Message, FixtureSource);
    }

    [TestMethod]
    public void FieldMetadataOwnsDefaultsAndChecksRangesAndReferenceTargets()
    {
        ComponentSchema<Speed> schema;
        using (var document = JsonDocument.Parse("10"))
        {
            ComponentField[] fields =
                [new(1, "speed", ComponentFieldKind.Integer, "mm/s", document.RootElement, 0, 300)];
            schema = SpeedSchema(fields: fields);
            fields[0] = new(7, "replacement", ComponentFieldKind.Boolean);
        }

        var field = schema.Fields.Single();
        Assert.AreEqual(1, field.Id);
        Assert.AreEqual("mm/s", field.Units);
        Assert.AreEqual(10, field.DefaultValue!.Value.GetInt32());
        Assert.AreEqual(0m, field.Minimum);
        Assert.AreEqual(300m, field.Maximum);
        Assert.ThrowsExactly<ArgumentException>(() => SpeedSchema(fields: [field with { Maximum = 9 }]));
        Assert.ThrowsExactly<ArgumentException>(() => SpeedSchema(fields: [field with { Minimum = 301 }]));
        Assert.ThrowsExactly<ArgumentException>(() =>
            SpeedSchema(fields: [new(1, "target", ComponentFieldKind.EntityReference)]));
    }

    [TestMethod]
    public void KeyAndClrCollisionsNameBothSourcesAndPreserveRegistration()
    {
        using var world = new World(Seed);
        var original = SpeedSchema();
        world.Components.Register(original);

        var keyCollision = Assert.ThrowsExactly<InvalidOperationException>(() =>
            world.Components.Register(RenamedSpeedSchema()));
        var typeCollision = Assert.ThrowsExactly<InvalidOperationException>(() =>
            world.Components.Register(SpeedSchema(key: "fixture.other", source: "other fixture")));

        StringAssert.Contains(keyCollision.Message, FixtureSource);
        StringAssert.Contains(keyCollision.Message, "renamed fixture");
        StringAssert.Contains(typeCollision.Message, FixtureSource);
        StringAssert.Contains(typeCollision.Message, "other fixture");
        Assert.AreSame(original, world.Components.ResolveRequired(ValueKey, 1));
        Assert.HasCount(1, world.Components.GetSchemas());
        Assert.ThrowsExactly<KeyNotFoundException>(() => world.Components.Get<Velocity>());
    }

    [TestMethod]
    public void RequiredPayloadsRejectUnknownKeysAndVersions()
    {
        using var world = new World(Seed);
        world.Components.Register(SpeedSchema());

        Assert.IsFalse(world.Components.TryResolve(ValueKey, 2, out var missing));
        Assert.IsNull(missing);
        var unsupported = Assert.ThrowsExactly<NotSupportedException>(() =>
            world.Components.ResolveRequired(ValueKey, 2));
        StringAssert.Contains(unsupported.Message, "'fixture.speed' v2");
        StringAssert.Contains(unsupported.Message, "registers v1");
        Assert.ThrowsExactly<NotSupportedException>(() => world.Components.ResolveRequired("fixture.unknown", 1));
    }

    [TestMethod]
    public void RenamedClrTypeReadsOriginalPayloadByStableKeyAndVersion()
    {
        using var oldWorld = new World(Seed);
        using var newWorld = new World(Seed);
        oldWorld.Components.Register(SpeedSchema());
        newWorld.Components.Register(RenamedSpeedSchema());
        var original = oldWorld.Components.Get<Speed>();
        var payload = Serialize(original, new(125));
        Assert.AreEqual("""{"1":125}""", payload);

        var resolved = newWorld.Components.ResolveRequired(original.Key, original.Version);
        Assert.AreNotEqual(original.ValueType, resolved.ValueType);
        using var document = JsonDocument.Parse(payload);
        var value = resolved.ReadPayload(document.RootElement);
        Assert.AreEqual(new Velocity(125), (Velocity)value);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            Assert.ThrowsExactly<ArgumentException>(() => resolved.WritePayload(writer, new Speed(125)));
            resolved.WritePayload(writer, value);
        }
        Assert.AreEqual(payload, Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public void WorldsOwnIdentityComponentsResourcesEventsAndRandomState()
    {
        using var first = new World(Seed);
        using var second = new World(Seed);
        RegisterFixture(first, reverseOrder: false);
        RegisterFixture(second, reverseOrder: true);
        Assert.AreNotEqual(first.Id, second.Id);

        var firstOwner = first.Create(OwnerId);
        var secondOwner = second.Create(OwnerId);
        var target = second.Create(TargetId);
        Assert.AreEqual(firstOwner.Local, secondOwner.Local);
        Assert.AreNotEqual(firstOwner, secondOwner);
        Assert.ThrowsExactly<ArgumentException>(() => second.SetComponent(firstOwner, new Speed(30)));
        Assert.IsTrue(second.TryResolve(TargetId, out var resolved));
        Assert.AreEqual(target, resolved);
        Assert.IsFalse(first.TryResolve(TargetId, out _));
        Assert.AreEqual(TargetId, second.GetPersistentId(target));

        first.SetComponent(firstOwner, new Speed(70));
        first.SetComponent(firstOwner, new Marker(true));
        second.SetComponent(secondOwner, new Speed(120));
        second.SetComponent(target, new Speed(230));
        second.SetComponent(secondOwner, new Link(TargetId));
        Assert.IsFalse(second.TryGetComponent(secondOwner, out Marker _));
        first.SetResource(25);
        Assert.IsFalse(second.TryGetResource(out int _));
        second.SetResource(81);
        first.Publish(2);
        Assert.IsFalse(second.TryTakeEvent(out int _));
        second.Publish(5);
        second.Publish(7);
        Assert.IsTrue(first.TryTakeEvent(out int firstEvent));
        Assert.AreEqual(2, firstEvent);

        var firstDraw = first.NextRandom();
        var secondDraw = first.NextRandom();
        var thirdDraw = first.NextRandom();
        Assert.AreEqual(firstDraw, second.NextRandom());
        var firstRegistry = first.Components;
        first.Dispose();
        first.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => firstRegistry.Get<Speed>());
        Assert.ThrowsExactly<ObjectDisposedException>(() => first.Create(TargetId));
        Assert.ThrowsExactly<ObjectDisposedException>(() => first.TryGetComponent(firstOwner, out Speed _));
        Assert.ThrowsExactly<ObjectDisposedException>(() => first.TryGetResource(out int _));
        Assert.ThrowsExactly<ObjectDisposedException>(() => first.Publish(3));
        Assert.ThrowsExactly<ObjectDisposedException>(() => first.NextRandom());

        Assert.AreEqual(secondDraw, second.NextRandom());
        Assert.AreEqual(thirdDraw, second.NextRandom());
        Assert.AreSame(second.Components.Get<Speed>(), second.Components.ResolveRequired(ValueKey, 1));
        Assert.IsTrue(second.TryGetComponent(secondOwner, out Speed speed));
        Assert.AreEqual(new Speed(120), speed);
        Assert.IsTrue(second.TryGetComponent(secondOwner, out Link link));
        Assert.AreEqual(new Link(TargetId), link);
        Assert.IsTrue(second.TryResolve(link.Target, out resolved));
        Assert.IsTrue(second.TryGetComponent(resolved, out Speed targetSpeed));
        Assert.AreEqual(new Speed(230), targetSpeed);
        Assert.IsTrue(second.TryGetResource(out int resource));
        Assert.AreEqual(81, resource);
        Assert.IsTrue(second.TryTakeEvent(out int item));
        Assert.AreEqual(5, item);
        Assert.IsTrue(second.TryTakeEvent(out item));
        Assert.AreEqual(7, item);
        Assert.IsFalse(second.TryTakeEvent(out item));
    }

    [TestMethod]
    public void DefaultIdentitiesAndDuplicatePersistentIdsCannotReferToAnEntity()
    {
        Assert.IsFalse(default(WorldId).IsValid);
        Assert.IsFalse(default(LocalEntityHandle).IsValid);
        Assert.IsFalse(default(EntityReference).IsValid);
        Assert.IsFalse(default(PersistentEntityId).IsValid);

        using var world = new World(Seed);
        Assert.ThrowsExactly<ArgumentException>(() => world.Create(default));
        var entity = world.Create(OwnerId);
        Assert.IsTrue(entity.IsValid);
        Assert.AreEqual(new LocalEntityHandle(0, 1), entity.Local);
        Assert.ThrowsExactly<ArgumentException>(() => world.GetPersistentId(default));
        Assert.ThrowsExactly<ArgumentException>(() => world.GetPersistentId(new(world.Id, new(0, 2))));
        Assert.ThrowsExactly<ArgumentException>(() => world.Create(OwnerId));
        Assert.IsTrue(world.TryResolve(OwnerId, out var resolved));
        Assert.AreEqual(entity, resolved);
    }

    private static void RegisterFixture(World world, bool reverseOrder)
    {
        if (reverseOrder)
        {
            world.Components.Register(MarkerSchema());
            world.Components.Register(LinkSchema());
            world.Components.Register(SpeedSchema());
            return;
        }

        world.Components.Register(SpeedSchema());
        world.Components.Register(LinkSchema());
        world.Components.Register(MarkerSchema());
    }

    private static ComponentSchema<Speed> SpeedSchema(int size = 4, int alignment = 4,
        ComponentField[]? fields = null, string key = ValueKey, string source = FixtureSource) =>
        new(key, 1, source, size, alignment, fields ?? SpeedFields(),
            static payload => new(payload.GetProperty("1").GetInt32()),
            static (writer, speed) => WriteSpeed(writer, speed.MillimetersPerSecond));

    private static ComponentSchema<Velocity> RenamedSpeedSchema() =>
        new(ValueKey, 1, "renamed fixture", 4, 4, SpeedFields(),
            static payload => new(payload.GetProperty("1").GetInt32()),
            static (writer, speed) => WriteSpeed(writer, speed.Rate));

    private static ComponentField[] SpeedFields() =>
        [new(1, "speed", ComponentFieldKind.Integer, "mm/s", JsonSerializer.SerializeToElement(0), 0, 300)];

    private static ComponentSchema<Link> LinkSchema() =>
        new(ReferenceKey, 1, FixtureSource, 16, 4,
            [new(1, "target", ComponentFieldKind.EntityReference, ReferenceTarget: ValueKey)],
            static payload => new(new(payload.GetProperty("1").GetGuid())),
            static (writer, link) =>
            {
                writer.WriteStartObject();
                writer.WriteString("1", link.Target.Value);
                writer.WriteEndObject();
            });

    private static ComponentSchema<Marker> MarkerSchema() =>
        new(OptionalKey, 1, FixtureSource, 1, 1,
            [new(1, "marked", ComponentFieldKind.Boolean, DefaultValue: JsonSerializer.SerializeToElement(false))],
            static payload => new(payload.GetProperty("1").GetBoolean()),
            static (writer, marker) =>
            {
                writer.WriteStartObject();
                writer.WriteBoolean("1", marker.Marked);
                writer.WriteEndObject();
            });

    private static void WriteSpeed(Utf8JsonWriter writer, int speed)
    {
        writer.WriteStartObject();
        writer.WriteNumber("1", speed);
        writer.WriteEndObject();
    }

    private static string Serialize<T>(ComponentSchema<T> schema, T value) where T : unmanaged
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            schema.Write(writer, value);

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private readonly record struct Speed(int MillimetersPerSecond);
    private readonly record struct Velocity(int Rate);
    private readonly record struct Link(PersistentEntityId Target);
    private readonly record struct Marker(bool Marked);
}
