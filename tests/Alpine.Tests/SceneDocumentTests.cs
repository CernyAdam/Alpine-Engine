using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Alpine.Ecs;
using Alpine.Scenes;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class SceneDocumentTests
{
    private const string DoorFile = "gallery-door.json";
    private const string AnchorFile = "gallery-anchor.json";
    private const string UnknownFile = "unknown-component.json";
    private const string HingeKey = "gallery.hinge";
    private const string DoorObject = "bedc2f80-e638-4efb-abc7-c4978b901caa";
    private const string PivotObject = "b0000000-0000-4000-8000-000000000001";
    private const string SecondPivotObject = "b0000000-0000-4000-8000-000000000002";
    private const string FirstHingeSlot = "c0000000-0000-4000-8000-000000000003";
    private const string TargetHingeSlot = "c0000000-0000-4000-8000-000000000004";
    private const string DoorLinkSlot = "c0000000-0000-4000-8000-000000000002";

    private readonly SceneFormat format = new(
        [
            new("alpine.transform", 1,
                [new(1, SceneFieldKind.Vector3), new(2, SceneFieldKind.Quaternion), new(3, SceneFieldKind.Vector3)]),
            new(HingeKey, 1, [new(1, SceneFieldKind.Vector3), new(2, SceneFieldKind.Number, Minimum: -720, Maximum: 720)]),
            new(HingeKey, 2, [new(1, SceneFieldKind.Vector3), new(3, SceneFieldKind.Number, Minimum: -Math.Tau, Maximum: Math.Tau)]),
            new("gallery.door-links", 1,
                [new(1, SceneFieldKind.SourceReference, TargetType: HingeKey), new(2, SceneFieldKind.SourceReference),
                    new(3, SceneFieldKind.SourceReference, Required: false)])
        ],
        [
            new(HingeKey, 1, fields => JsonSerializer.SerializeToElement(new Dictionary<string, object>
            {
                ["1"] = fields.GetProperty("1"),
                ["3"] = fields.GetProperty("2").GetDouble() * (Math.PI / 180)
            }))
        ]);

    [TestMethod]
    public void NormalizeReloadNormalizeMatchesAcrossCulturesAndSourceOrder()
    {
        var original = CultureInfo.CurrentCulture;
        var originalUi = CultureInfo.CurrentUICulture;
        byte[]? expected = null;
        try
        {
            foreach (string culture in new[] { "en-US", "fr-FR" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
                var source = ReadFixture(DoorFile);
                var anchor = ReadFixture(AnchorFile);
                byte[] bytes = format.Normalize(source, anchor);
                var reloaded = Read(bytes);
                CollectionAssert.AreEqual(bytes, format.Normalize(reloaded, anchor), culture);
                CollectionAssert.AreEqual(bytes, format.Normalize(Reverse(source), anchor), culture);
                expected ??= bytes;
                CollectionAssert.AreEqual(expected, bytes, culture);
                AssertDoorValues(reloaded, anchor, "East Door");
                Console.WriteLine($"{culture} normalized {bytes.Length} bytes, SHA-256 {Convert.ToHexString(SHA256.HashData(bytes))}.");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
            CultureInfo.CurrentUICulture = originalUi;
        }
    }

    [TestMethod]
    public void RenameAndRelocateKeepTheSameObjectAndComponentSlot()
    {
        var source = ReadFixture(DoorFile);
        var anchor = ReadFixture(AnchorFile);
        var directory = Directory.CreateTempSubdirectory("alpine-scene-");
        try
        {
            var original = Path.Combine(directory.FullName, "gallery door.json");
            var moved = Path.Combine(directory.CreateSubdirectory("relocated").FullName, "renamed door.json");
            format.Save(original, source, anchor);
            File.Move(original, moved);
            SceneDocument relocated;
            using (var stream = File.OpenRead(moved))
                relocated = format.Read(stream);
            Assert.AreEqual(source.Asset, relocated.Asset);

            var edited = RenameDoor(Reverse(relocated), "Porte est");
            format.Save(moved, edited, anchor);
            var reloaded = Read(File.ReadAllBytes(moved));
            Assert.AreEqual(source.Project, reloaded.Project);
            Assert.AreEqual(source.Asset, reloaded.Asset);
            Assert.AreEqual(OwnedIds(source).Count, OwnedIds(reloaded).Count);
            Assert.IsTrue(OwnedIds(source).SetEquals(OwnedIds(reloaded)));
            AssertDoorValues(reloaded, anchor, "Porte est");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void CopyRemapsParentObjectAndSlotTogetherAndPreservesExternalTargets()
    {
        var source = RenameDoor(Reverse(ReadFixture(DoorFile)), "Porte est");
        var anchor = ReadFixture(AnchorFile);
        var copy = format.Copy(source, anchor);
        SceneDocument reloaded = Read(format.Normalize(copy, source, anchor));
        Assert.AreEqual(source.Project, reloaded.Project);
        Assert.IsFalse(OwnedIds(source).Overlaps(OwnedIds(reloaded)));
        Assert.AreEqual(OwnedIds(source).Count, OwnedIds(reloaded).Count);
        Assert.AreNotEqual(anchor.Asset, reloaded.Asset);

        var root = reloaded.Objects.Single(obj => obj.Parent is null);
        Assert.AreEqual("Porte est", root.Name);
        Assert.AreEqual(2, reloaded.Objects.Count(obj => obj.Name == "Pivot" && obj.Parent == root.Id));

        var catalog = format.Validate(reloaded, source, anchor);
        var links = root.Components.Single(component => component.TypeKey == "gallery.door-links").Fields;
        var internalLink = Link(links, "1");
        Assert.AreEqual(reloaded.Asset, internalLink.Source.Asset);
        Assert.IsTrue(catalog.TryResolve(internalLink, out var pivot));
        Assert.AreEqual(root.Id, pivot!.Object.Parent);
        Assert.AreEqual(2, pivot.Object.Components.Length);
        Assert.AreEqual(internalLink.Slot, pivot.Component!.Slot);
        Assert.AreEqual(1, pivot.Component.Version);
        Assert.AreEqual(90d, pivot.Component.Fields.GetProperty("2").GetDouble());

        Assert.AreEqual(Link(DoorLinks(source), "2"), Link(links, "2"));
        Assert.IsTrue(catalog.TryResolve(Link(links, "2"), out var external));
        Assert.AreEqual("External stop", external!.Object.Name);

        Assert.AreEqual(reloaded.Asset, Link(links, "3").Source.Asset);
        Assert.IsFalse(catalog.TryResolve(Link(links, "3"), out _));
        AssertDoorValues(source, anchor, "Porte est");
    }

    [TestMethod]
    public void AmbiguousAssetsAndDanglingExternalReferencesPreventReplacingGoodSource()
    {
        var source = ReadFixture(DoorFile);
        var anchor = ReadFixture(AnchorFile);
        var directory = Directory.CreateTempSubdirectory("alpine-scene-");
        try
        {
            var path = Path.Combine(directory.FullName, DoorFile);
            format.Save(path, source, anchor);
            var goodBytes = File.ReadAllBytes(path);
            var edited = RenameDoor(source, "Replacement attempt");

            var missing = Assert.ThrowsExactly<SceneFormatException>(() => format.Save(path, edited));
            StringAssert.Contains(missing.Message, DoorObject);
            StringAssert.Contains(missing.Location, $"{DoorLinkSlot}].fields.2");
            StringAssert.Contains(missing.Message, "Missing required target");
            CollectionAssert.AreEqual(goodBytes, File.ReadAllBytes(path));

            var duplicate = Assert.ThrowsExactly<SceneFormatException>(() => format.PrepareCook(source, edited, anchor));
            StringAssert.Contains(duplicate.Message, "Ambiguous duplicate asset");
            StringAssert.Contains(duplicate.Message, source.Asset.Value.ToString("D"));
            Assert.ThrowsExactly<SceneFormatException>(() => format.Save(path, edited, source, anchor));
            CollectionAssert.AreEqual(goodBytes, File.ReadAllBytes(path));
            Assert.HasCount(1, directory.GetFiles());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void UnknownVersionSurvivesEditsAndOptionalCookingSkipsItsOpaquePayload()
    {
        var source = ReadFixture(UnknownFile);
        var original = source.Objects.Single().Components.Single(component => component.IsReadOnly);
        var before = original.Fields.GetRawText();
        var edited = RenameDoor(Reverse(source), "Spare door accents é");
        var reloaded = Read(format.Normalize(edited));
        Assert.AreEqual("Spare door accents é", reloaded.Objects.Single().Name);
        var opaque = reloaded.Objects.Single().Components.Single(component => component.IsReadOnly);
        Assert.AreEqual(original.Slot, opaque.Slot);
        Assert.AreEqual(99, opaque.Version);
        Assert.AreEqual(before, opaque.Fields.GetRawText());
        CollectionAssert.AreEqual(format.Normalize(edited), format.Normalize(reloaded));
        Assert.AreEqual("alpine.transform", format.PrepareCook(reloaded).Objects.Single().Components.Single().TypeKey);
        Assert.ThrowsExactly<SceneFormatException>(() => format.Copy(reloaded));
    }

    [TestMethod]
    public void RequiredUnknownTypeAndRequiredLinksToSkippedSlotsBlockCooking()
    {
        var required = ReadText(Fixture(UnknownFile)
            .Replace("gallery.hinge", "gallery.future", StringComparison.Ordinal)
            .Replace("\"required\": false", "\"required\": true", StringComparison.Ordinal));
        var reloaded = Read(format.Normalize(required));
        var unknown = Assert.ThrowsExactly<SceneFormatException>(() => format.PrepareCook(reloaded));
        StringAssert.Contains(unknown.Location, DoorObject);
        StringAssert.Contains(unknown.Message, "gallery.future' v99");

        var anchor = ReadFixture(AnchorFile);
        var skipped = ReadText(Fixture(DoorFile).Replace(
            "\"version\": 1,\n          \"required\": true,\n          \"fields\": {\"2\": 90",
            "\"version\": 99,\n          \"required\": false,\n          \"fields\": {\"2\": 90",
            StringComparison.Ordinal));
        var omitted = Assert.ThrowsExactly<SceneFormatException>(() => format.PrepareCook(skipped, anchor));
        StringAssert.Contains(omitted.Location, $"{DoorLinkSlot}].fields.1");
        StringAssert.Contains(omitted.Message, "omitted from the cook");
    }

    [TestMethod]
    public void MigrationUpgradesACopyAndTypedBindingsSurviveARenamedClrClass()
    {
        var source = ReadFixture(DoorFile);
        var anchor = ReadFixture(AnchorFile);
        var before = format.Normalize(source, anchor);
        var candidate = format.Migrate(source, anchor);
        var migratedBytes = format.Normalize(candidate, anchor);
        var migrated = Read(migratedBytes);
        var catalog = format.Validate(migrated, anchor);
        Assert.IsTrue(catalog.TryResolve(Link(DoorLinks(migrated), "1"), out var target));
        var hinge = target!.Component!;
        Assert.AreEqual(new ComponentSlotId(Guid.Parse(TargetHingeSlot)), hinge.Slot);
        Assert.AreEqual(2, hinge.Version);
        Assert.IsFalse(hinge.Fields.TryGetProperty("2", out _));
        Assert.AreEqual(Math.PI / 2, hinge.Fields.GetProperty("3").GetDouble(), 1e-14);

        using var oldWorld = new World(1);
        using var newWorld = new World(1);
        oldWorld.Components.Register(Binding(fields => new HingeValue(Axis(fields), Angle(fields)),
            value => (value.Axis, value.Radians)));
        newWorld.Components.Register(Binding(fields => new RenamedHingeValue(Axis(fields), Angle(fields)),
            value => (value.Axis, value.Radians)));
        var oldBinding = oldWorld.Components.ResolveRequired(hinge.TypeKey, hinge.Version);
        var newBinding = newWorld.Components.ResolveRequired(hinge.TypeKey, hinge.Version);
        Assert.AreNotEqual(oldBinding.ValueType.Name, newBinding.ValueType.Name);
        var oldValue = (HingeValue)oldBinding.ReadPayload(hinge.Fields);
        var newValue = (RenamedHingeValue)newBinding.ReadPayload(hinge.Fields);
        Assert.AreEqual(Math.PI / 2, oldValue.Radians, 1e-14);
        Assert.AreEqual(oldValue.Radians, newValue.Radians);
        Assert.AreEqual(Vector3.UnitY, oldValue.Axis);
        Assert.AreEqual(oldValue.Axis, newValue.Axis);
        byte[] oldPayload = Encode(oldBinding, oldValue);
        CollectionAssert.AreEqual(oldPayload, Encode(newBinding, newValue));
        using var encoded = JsonDocument.Parse(oldPayload);
        Assert.IsTrue(JsonElement.DeepEquals(hinge.Fields, encoded.RootElement));
        CollectionAssert.AreEqual(migratedBytes, format.Normalize(migrated, anchor));
        CollectionAssert.AreEqual(before, format.Normalize(source, anchor));
    }

    [TestMethod]
    public void FailedMigrationReportsTheNewFieldAndLeavesTheOriginalIntact()
    {
        var source = ReadText(Fixture(DoorFile).Replace("\"2\": 90", "\"2\": 450", StringComparison.Ordinal));
        var anchor = ReadFixture(AnchorFile);
        var before = format.Normalize(source, anchor);
        var exception = Assert.ThrowsExactly<SceneFormatException>(() => format.Migrate(source, anchor));
        StringAssert.Contains(exception.Location, $"{TargetHingeSlot}].fields.3");
        StringAssert.Contains(exception.Message, "outside its schema bounds");
        CollectionAssert.AreEqual(before, format.Normalize(source, anchor));
        Assert.AreEqual(450d, source.Objects.SelectMany(obj => obj.Components)
            .Single(component => component.Slot.Value == Guid.Parse(TargetHingeSlot)).Fields.GetProperty("2").GetDouble());
    }

    [TestMethod]
    public void DuplicateEscapedFieldNameReportsObjectSlotAndField()
    {
        var error = Assert.ThrowsExactly<SceneFormatException>(() => ReadFixture("duplicate-field.json"));
        StringAssert.Contains(error.Location, DoorObject);
        StringAssert.Contains(error.Location, $"{TargetHingeSlot}].fields.2");
        StringAssert.Contains(error.Message, "Duplicate JSON property");
    }

    [TestMethod]
    [DataRow("\"schema\": 1", "\"schema\": 2", "scene.schema", "Unsupported document version")]
    [DataRow("3.125", "1e99999", ".fields.1[0]", "finite number")]
    [DataRow("3.125", "NaN", "scene", "Invalid JSON")]
    [DataRow("0, -3, 0, -4", "0, 0, 0, 0", ".fields.2", "nonzero")]
    [DataRow("\"2\": 90", "\"02\": 90", ".fields.2", "Missing required field")]
    [DataRow(SecondPivotObject, PivotObject, ".id", "duplicate object ID")]
    [DataRow(FirstHingeSlot, TargetHingeSlot, ".slotId", "duplicate component slot")]
    [DataRow("\"slotId\": \"" + TargetHingeSlot + "\", \"objectId\"", "\"slotId\": \"c0000000-0000-4000-8000-000000000009\", \"objectId\"",
        ".fields.1", "Missing required target")]
    [DataRow("\"type\": \"gallery.hinge\",\n          \"version\": 1", "\"type\": \"gallery.unavailable\",\n          \"version\": 1",
        ".fields.1", "Expected target component type")]
    public void RejectsMalformedDocumentsWithContext(string oldText, string newText, string location, string message)
    {
        var error = Assert.ThrowsExactly<SceneFormatException>(() => ReadText(
            Fixture(DoorFile).Replace(oldText, newText, StringComparison.Ordinal)));
        StringAssert.Contains(error.Location, location);
        StringAssert.Contains(error.Message, message);
    }

    [TestMethod]
    [DataRow("[0, -1e308, 0, -1e308]", 0.7071067811865475, 0.7071067811865475)]
    [DataRow("[0, -1e-310, 0, 0]", 1d, 0d)]
    public void ExtremeFiniteQuaternionsNormalizeAndRoundTrip(string quaternion, double y, double w)
    {
        var scene = ReadText(Fixture(DoorFile).Replace("[0, -3, 0, -4]", quaternion, StringComparison.Ordinal));
        var anchor = ReadFixture(AnchorFile);
        var bytes = format.Normalize(scene, anchor);
        var reloaded = Read(bytes);
        var unit = Transform(reloaded).GetProperty("2");
        Assert.AreEqual(y, unit[1].GetDouble(), 1e-15);
        Assert.AreEqual(w, unit[3].GetDouble(), 1e-15);
        CollectionAssert.AreEqual(bytes, format.Normalize(reloaded, anchor));
    }

    [TestMethod]
    public void RejectsInvalidUtf8OversizeDeepAndMalformedOpaquePayloads()
    {
        var bytes = Encoding.UTF8.GetBytes(Fixture(UnknownFile));
        bytes[Array.IndexOf(bytes, (byte)'S')] = 0xff;
        StringAssert.Contains(Assert.ThrowsExactly<SceneFormatException>(() => Read(bytes)).Message, "Invalid UTF-8");

        var oversized = new byte[SceneFormat.MaxDocumentBytes + 1];
        StringAssert.Contains(Assert.ThrowsExactly<SceneFormatException>(() => Read(oversized)).Message, "Document exceeds");
        var opaque = Fixture(UnknownFile).Replace("false }}", "\"" + new string('a', SceneFormat.MaxOpaqueBytes) + "\" }}",
            StringComparison.Ordinal);
        StringAssert.Contains(Assert.ThrowsExactly<SceneFormatException>(() => ReadText(opaque)).Message,
            "Opaque payload exceeds");

        var nesting = new string('[', SceneFormat.MaxDepth) + "null" + new string(']', SceneFormat.MaxDepth);
        var deep = Fixture(UnknownFile).Replace("[3.00e+2,\"\\u2603\"]", nesting, StringComparison.Ordinal);
        StringAssert.Contains(Assert.ThrowsExactly<SceneFormatException>(() => ReadText(deep)).Message, "depth");

        var duplicate = Fixture(UnknownFile).Replace("\"custom\":false", "\"custom\":false,\"custom\":true",
            StringComparison.Ordinal);
        var error = Assert.ThrowsExactly<SceneFormatException>(() => ReadText(duplicate));
        StringAssert.Contains(error.Location, ".fields.1.custom");
        StringAssert.Contains(error.Message, "Duplicate JSON property");
    }

    private static Vector3 Axis(JsonElement fields)
    {
        var axis = fields.GetProperty("1");
        return new Vector3(axis[0].GetSingle(), axis[1].GetSingle(), axis[2].GetSingle());
    }

    private static double Angle(JsonElement fields) => fields.GetProperty("3").GetDouble();

    private static ComponentSchema<T> Binding<T>(Func<JsonElement, T> read, Func<T, (Vector3 Axis, double Radians)> get)
        where T : unmanaged =>
        new(HingeKey, 2, "Gallery fixture", 24, sizeof(double),
            [new(3, "Open angle", ComponentFieldKind.Number, "rad")], read,
            (writer, value) =>
            {
                var (axis, radians) = get(value);
                writer.WriteStartObject();
                writer.WriteStartArray("1");
                writer.WriteNumberValue(axis.X);
                writer.WriteNumberValue(axis.Y);
                writer.WriteNumberValue(axis.Z);
                writer.WriteEndArray();
                writer.WriteNumber("3", radians);
                writer.WriteEndObject();
            });

    private static byte[] Encode(ComponentSchema schema, object value)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
            schema.WritePayload(writer, value);
        return stream.ToArray();
    }

    private static JsonElement Transform(SceneDocument source) =>
        source.Objects.Single(obj => obj.Id.Value == Guid.Parse(DoorObject)).Components
            .Single(component => component.TypeKey == "alpine.transform").Fields;

    private static JsonElement DoorLinks(SceneDocument source) =>
        source.Objects.Single(obj => obj.Id.Value == Guid.Parse(DoorObject)).Components
            .Single(component => component.TypeKey == "gallery.door-links").Fields;

    private static SceneReference Link(JsonElement fields, string id)
    {
        var link = fields.GetProperty(id);
        return new SceneReference(
            new SourceObjectId(new AssetId(link.GetProperty("assetId").GetGuid()),
                new SceneObjectId(link.GetProperty("objectId").GetGuid())),
            link.TryGetProperty("slotId", out var slot) ? new ComponentSlotId(slot.GetGuid()) : null);
    }

    private void AssertDoorValues(SceneDocument source, SceneDocument anchor, string name)
    {
        var obj = source.Objects.Single(obj => obj.Id.Value == Guid.Parse(DoorObject));
        Assert.AreEqual(name, obj.Name);
        Assert.AreEqual(2, source.Objects.Count(child => child.Parent == obj.Id && child.Name == "Pivot"));
        var transform = Transform(source);
        var position = transform.GetProperty("1");
        Assert.AreEqual(new Vector3(3.125f, 0, -6.5f),
            new Vector3(position[0].GetSingle(), position[1].GetSingle(), position[2].GetSingle()));
        var quaternion = transform.GetProperty("2");
        Assert.AreEqual(new Quaternion(0, 0.6f, 0, 0.8f),
            new Quaternion(quaternion[0].GetSingle(), quaternion[1].GetSingle(),
                quaternion[2].GetSingle(), quaternion[3].GetSingle()));

        var links = DoorLinks(source);
        var catalog = format.Validate(source, anchor);
        Assert.IsTrue(catalog.TryResolve(Link(links, "1"), out var target));
        Assert.AreEqual(Guid.Parse(PivotObject), target!.Object.Id.Value);
        Assert.AreEqual(Guid.Parse(TargetHingeSlot), target.Component!.Slot.Value);
        Assert.AreEqual(90d, target.Component.Fields.GetProperty("2").GetDouble());
        Assert.AreEqual(Vector3.UnitY, Axis(target.Component.Fields));
        Assert.IsTrue(catalog.TryResolve(Link(links, "2"), out var external));
        Assert.AreEqual(target.Object.Id, external!.Object.Id);
        Assert.AreEqual("External stop", external.Object.Name);
        Assert.IsNull(external.Component);
    }

    private static HashSet<Guid> OwnedIds(SceneDocument source) =>
        source.Objects.SelectMany(obj => obj.Components.Select(component => component.Slot.Value).Prepend(obj.Id.Value))
            .Prepend(source.Asset.Value).ToHashSet();

    private static SceneDocument Reverse(SceneDocument source) => source with
    {
        Objects = source.Objects.Reverse()
            .Select(obj => obj with { Components = obj.Components.Reverse().ToImmutableArray() }).ToImmutableArray()
    };

    private static SceneDocument RenameDoor(SceneDocument source, string name) => source with
    {
        Objects = source.Objects.Select(obj => obj.Id.Value == Guid.Parse(DoorObject) ? obj with { Name = name } : obj)
            .ToImmutableArray()
    };

    private SceneDocument ReadFixture(string file) => ReadText(Fixture(file));

    private static string Fixture(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "scenes", file)).ReplaceLineEndings("\n");

    private SceneDocument ReadText(string text) => Read(Encoding.UTF8.GetBytes(text));

    private SceneDocument Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return format.Read(stream);
    }

    private readonly record struct HingeValue(Vector3 Axis, double Radians);
    private readonly record struct RenamedHingeValue(Vector3 Axis, double Radians);
}
