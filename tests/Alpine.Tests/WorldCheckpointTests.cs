using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using Alpine.Core;
using Alpine.Ecs;
using Alpine.Runtime;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Tests;

[TestClass]
public sealed class WorldCheckpointTests
{
    private static readonly PersistentEntityId Root = new(new Guid("00000000-0000-0000-0000-000000000001"));
    private static readonly PersistentEntityId Target = new(new Guid("00000000-0000-0000-0000-000000000002"));
    private static readonly Guid Project = new("9bd1e7a5-65fa-4ea6-9aa4-c92309406ef3");
    private readonly record struct Hinge(EntityReference Target, double Radians);

    [TestMethod]
    public void PausedClockMotionAllocatorsAndMigratedLinkContinueAcrossProviders()
    {
        var originalTime = new ProbeTime(7, 1000);
        var (session, world, _) = Start(1, originalTime);
        using var original = session;
        var retiredId = world.AllocatePersistentId();
        world.Writer.Destroy(world.Create(retiredId));
        _ = world.NextRandom();
        _ = world.NextRandom();

        Assert.AreEqual(1, original.Step(1).TicksAdvanced);
        originalTime.Advance(1);
        Assert.AreEqual(0, original.AdvanceFrame().TicksAdvanced);
        original.SetPauseReason("user", true);
        original.SetPauseReason("emergency", true);
        var state = original.CaptureState();
        Assert.AreEqual(new FixedStepState(0, 3, 7, false), state.Clock);
        Assert.AreEqual((2L, 331), (state.CompletedMotionSteps, state.MotionRemainder));

        var directory = Directory.CreateTempSubdirectory("alpine-a08-clock-");
        try
        {
            var path = Path.Combine(directory.FullName, "paused.alpine");
            original.SaveCheckpoint(path, Format(1));
            var newTime = new ProbeTime(10, 5000);
            World? stage = null;
            using var loaded = WorldSession.LoadCheckpoint(path, Format(2, (world, _) => stage = world),
                new(RuntimeHostKind.Headless), 64 * 1024, timeSource: newTime, reverseAllocation: true);
            var restored = stage!;
            var saved = loaded.CaptureState();
            Assert.AreEqual(state.Clock, saved.Clock);
            Assert.AreEqual((2L, 331), (saved.CompletedMotionSteps, saved.MotionRemainder));
            CollectionAssert.AreEqual(new[] { "emergency", "user" }, saved.PauseReasons.ToArray());
            CollectionAssert.AreEqual(state.RandomCursors.ToArray(), saved.RandomCursors.ToArray());
            Assert.AreEqual(world.NextRandom(), restored.NextRandom());
            Assert.AreEqual(world.AllocatePersistentId(), restored.AllocatePersistentId());
            Assert.IsTrue(restored.TryResolve(Root, out var hingeEntity));
            Assert.IsTrue(restored.TryGetComponent(hingeEntity, out Hinge hinge));
            Assert.AreEqual(Math.PI / 2, hinge.Radians, 1e-12);
            Assert.AreEqual(Target, restored.GetPersistentId(hinge.Target));
            Assert.AreNotEqual(world.Id, hinge.Target.World);
            Assert.IsFalse(restored.TryResolve(retiredId, out _));

            newTime.Advance(1000);
            loaded.SetPauseReason("user", false);
            Assert.AreEqual(0, loaded.Step(1).TicksAdvanced);
            Assert.AreEqual(0, loaded.AdvanceFrame().TicksAdvanced);
            loaded.SetPauseReason("emergency", false);
            Assert.AreEqual(0, loaded.AdvanceFrame().TicksAdvanced);
            newTime.Advance(2);
            Assert.AreEqual(1, loaded.AdvanceFrame().TicksAdvanced);
            Assert.AreEqual(new FixedStepState(0, 1, 35, false), loaded.CaptureState().Clock);
            Assert.AreEqual((4L, 662), (loaded.CaptureState().CompletedMotionSteps, loaded.CaptureState().MotionRemainder));
            original.SetPauseReason("user", false);
            original.SetPauseReason("emergency", false);
            Assert.AreEqual(1, original.Step(1).TicksAdvanced);
            CollectionAssert.AreEqual(original.ReadCommittedEvents(1, 1).Single().Payload.ToArray(),
                loaded.ReadCommittedEvents(1, 1).Single().Payload.ToArray());

            loaded.SaveCheckpoint(path, Format(2));
            using var currentVersion = WorldSession.LoadCheckpoint(path, Format(2),
                new(RuntimeHostKind.Headless), 16 * 1024);
            Assert.AreEqual(2L, currentVersion.CompletedTick);
            Assert.AreEqual(new FixedStepState(0, 1, 35, false), currentVersion.CaptureState().Clock);
            Console.WriteLine("A08 paused 3/7 tick and 331/1000 motion remainder; resumed at 1/35 tick, migration v1 degrees to v2 radians.");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    [DataRow("truncation")]
    [DataRow("bad-crc")]
    [DataRow("duplicate-id")]
    [DataRow("bad-link")]
    [DataRow("directory-offset")]
    [DataRow("newer-container")]
    [DataRow("newer-required-chunk")]
    [DataRow("newer-required-component")]
    public void RejectedCheckpointKeepsTheActiveSessionAndInputBytes(string fault)
    {
        var (active, _, _) = Start(1, new ProbeTime(10, 0));
        Assert.AreEqual(1, active.Step(1).TicksAdvanced);
        var prior = active;
        var directory = Directory.CreateTempSubdirectory("alpine-a08-failure-");
        try
        {
            var path = Path.Combine(directory.FullName, "failure.alpine");
            active.SaveCheckpoint(path, Format(1));
            var invalid = Mutate(File.ReadAllBytes(path), fault);
            File.WriteAllBytes(path, invalid);
            if (fault.StartsWith("newer", StringComparison.Ordinal))
                Assert.ThrowsExactly<NotSupportedException>(() =>
                    WorldSession.ReloadCheckpoint(ref active, path, Format(1), 64 * 1024));
            else
                Assert.ThrowsExactly<InvalidDataException>(() =>
                    WorldSession.ReloadCheckpoint(ref active, path, Format(1), 64 * 1024));

            Assert.AreSame(prior, active);
            Assert.AreEqual(1L, active.CompletedTick);
            Assert.AreEqual(1, active.Step(1).TicksAdvanced);
            CollectionAssert.AreEqual(invalid, File.ReadAllBytes(path));
        }
        finally
        {
            active.Dispose();
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void InvalidTemporaryCheckpointPreservesTheLastPublishedFile()
    {
        var (session, _, simulation) = Start(1, new ProbeTime(10, 0));
        using var active = session;
        var directory = Directory.CreateTempSubdirectory("alpine-a08-save-");
        try
        {
            var path = Path.Combine(directory.FullName, "slot.alpine");
            active.SaveCheckpoint(path, Format(1));
            var previous = File.ReadAllBytes(path);
            simulation.Value = -1;
            Assert.ThrowsExactly<InvalidDataException>(() => active.SaveCheckpoint(path, Format(1)));
            CollectionAssert.AreEqual(previous, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static byte[] Mutate(byte[] bytes, string fault)
    {
        const int directoryOffset = 16;
        var directory = (int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(directoryOffset));
        var entityEntry = directory + 2 * 64;
        var start = (int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(entityEntry + 24));
        var size = (int)BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(entityEntry + 32));
        var firstId = start + 24;
        var componentKeyLength = firstId + 16 + 4 + 4;
        var version = componentKeyLength + 4 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(componentKeyLength));
        var fields = version + 4 + 4;
        var secondId = fields + 16 + sizeof(double);
        switch (fault)
        {
            case "truncation": return bytes[..^1];
            case "bad-crc": bytes[fields] ^= 0x80; return bytes;
            case "directory-offset":
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(directoryOffset), ulong.MaxValue);
                return bytes;
            case "newer-container":
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 2);
                return bytes;
            case "newer-required-chunk":
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(entityEntry + 20), 2);
                return bytes;
            case "newer-required-component":
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(version), 2);
                break;
            case "duplicate-id":
                bytes.AsSpan(firstId, 16).CopyTo(bytes.AsSpan(secondId, 16));
                break;
            case "bad-link":
                bytes.AsSpan(fields, 16).Fill(0xAA);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(fault));
        }

        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(entityEntry + 48),
            ~Crc32.Update(uint.MaxValue, bytes.AsSpan(start, size)));
        return bytes;
    }

    private static ComponentSchema<Hinge> Schema(int version) =>
        new("fixture.a08.hinge", version, "E3-10", Unsafe.SizeOf<Hinge>(), 8, [], _ => default, (_, _) => { });

    private static WorldCheckpointFormat Format(int version, Action<World, ProbeSimulation>? observe = null) =>
        new(Project, 1, 1,
        [
            new WorldCheckpointComponent<Hinge>(Schema(version), (writer, world, hinge) =>
            {
                WorldCheckpointComponent.WriteReference(writer, world, hinge.Target);
                writer.Write(version == 1 ? hinge.Radians / Math.PI * 180 : hinge.Radians);
            }, (reader, storedVersion, world) =>
            {
                var target = WorldCheckpointComponent.ReadReference(reader, world);
                var angle = reader.ReadDouble();
                Require(double.IsFinite(angle), "Invalid checkpoint hinge angle.");
                return new(target, storedVersion == 1 ? angle / 180 * Math.PI : angle);
            })
        ], (writer, _, simulation) => writer.Write(((ProbeSimulation)simulation).Value),
        (reader, _, world, _) =>
        {
            var value = reader.ReadInt32();
            Require(value >= 0, "Invalid checkpoint probe value.");
            var probe = new ProbeSimulation { Value = value };
            return new CheckpointSimulation(probe, session =>
            {
                Register(session);
                observe?.Invoke(world, probe);
            });
        });

    private static (WorldSession, World, ProbeSimulation) Start(int version, ProbeTime time)
    {
        var world = new World(41010, 16 * 1024);
        world.Components.Register(Schema(version));
        var root = world.Create(Root);
        var target = world.Create(Target);
        world.SetComponent(root, new Hinge(target, Math.PI / 2));
        var probe = new ProbeSimulation();
        var session = new WorldSession(world, probe, new(RuntimeHostKind.Headless), new()
        {
            TicksPerWallSecond = 3, DomainTickMilliseconds = 333, MotionStepsPerDomainSecond = 7
        }, time);
        Register(session);
        Assert.IsTrue(session.Start());
        return (session, world, probe);
    }

    private static void Register(WorldSession session)
    {
        session.RegisterSystem(new("a08-random", WorldPhase.Decisions, work =>
        {
            Span<byte> value = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(value, work.NextRandom(Root));
            work.Emit(default, 1, value);
        }));
    }

    private sealed class ProbeSimulation : IWorldSimulation
    {
        public int Value { get; set; }
        public long GetRevision(World world) => 0;
        public bool ValidatePayload(in CommandEnvelope command) => false;
        public bool ApplyCommand(World world, in CommandEnvelope command) => false;
        public void ApplyEvent(World world, in ScheduledEvent scheduledEvent) { }
        public void AdvanceTick(World world, in WorldTick tick) { }
    }

    private sealed class ProbeTime(long frequency, long timestamp) : TimeProvider
    {
        public override long TimestampFrequency => frequency;
        public override long GetTimestamp() => timestamp;
        internal void Advance(long units) => timestamp += units;
    }
}
