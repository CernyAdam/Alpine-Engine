using System.Buffers.Binary;
using System.Collections.Immutable;
using Alpine.Ecs;
using Alpine.Runtime;

namespace Alpine.CarrierSample;

internal sealed class CarrierSimulation : IWorldSimulation
{
    internal const int Version = 1, Seed = 41011, Fare = 7, TicksPerSecond = 4;
    internal const int StartBudget = 16 * 1024, ReloadBudget = 64 * 1024;
    internal const int LapMeters = 24, Count = 3;
    internal const string ViewKey = "carrier-sample.view";
    private const int SetStopped = 1, DispatchEvent = 1;
    private static readonly (int Id, int ArrivalTick)[] Queue = [(101, 1), (102, 1), (103, 5), (104, 7)];
    private static readonly Guid ChairAsset = new("461daa4a-9c38-4490-90a0-169a5e282520");
    private bool stopped;
    private int nextRider, departures;

    internal static PersistentEntityId Id(int value) => new(new Guid(value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1));
    internal static int ArrivalsAt(long tick) => Queue.Count(rider => rider.ArrivalTick <= tick);
    internal static Guid? RiderId(int value) => value == 0 ? null : Id(value).Value;
    internal static IEnumerable<PersistentEntityId> Carriers => Enumerable.Range(1, Count).Select(Id);

    internal static WorldSession Start(RuntimeHostKind kind, TimeProvider time, out CarrierLayout layout)
    {
        var world = new World(Seed, StartBudget);
        WorldSession? session = null;
        try
        {
            world.Components.Register(Schema);
            var slots = new int[Count];
            for (var index = 0; index < Count; index++)
            {
                var entity = world.Create(Id(index + 1));
                world.SetComponent(entity, new State((index * 8 + LapMeters - 1) % LapMeters, 0));
                slots[index] = entity.Local.Index;
            }

            var fixture = new CarrierSimulation();
            session = new(world, fixture, new RuntimeDiagnostics(kind),
                new WorldSessionOptions { TicksPerWallSecond = TicksPerSecond, MaxTicksPerFrame = 4 }, time);
            fixture.Configure(session);
            if (!session.Start() ||
                session.Submit(new(1, 6, 1, 1, Version, SetStopped, [1])) != SubmissionStatus.Accepted ||
                session.Submit(new(2, 10, 1, 2, Version, SetStopped, [0])) != SubmissionStatus.Accepted)
                throw new InvalidOperationException("Could not start the carrier fixture.");
            layout = new(world.ChunkBudget, slots, session.Options.MaxWorkers);
            return session;
        }
        catch
        {
            if (session is null)
                world.Dispose();
            else
                session.Dispose();
            throw;
        }
    }

    private void Configure(WorldSession session)
    {
        session.RegisterSystem(new("carrier-sample.travel", WorldPhase.Allocation, Travel)
        {
            WriteComponents = [typeof(State)]
        });
        session.RegisterSystem(new(ViewKey, WorldPhase.Publication, Publish)
        {
            ReadComponents = [typeof(State)]
        });
    }

    private void Travel(SystemWork work)
    {
        if (stopped)
            return;

        var tick = work.Tick.Number;
        work.ReadEntities<State>((id, entity, state) =>
        {
            var key = new SimulationOutputKey(0, 0, id);
            work.Propose(key, commit =>
            {
                var distance = (state.Distance + 1) % LapMeters;
                var rider = state.Rider;
                if (distance == 0)
                {
                    rider = nextRider < Queue.Length && Queue[nextRider].ArrivalTick <= tick
                        ? Queue[nextRider++].Id : 0;
                    Span<byte> payload = stackalloc byte[12];
                    BinaryPrimitives.WriteInt32LittleEndian(payload, ++departures);
                    BinaryPrimitives.WriteInt32LittleEndian(payload[4..], state.Rider);
                    BinaryPrimitives.WriteInt32LittleEndian(payload[8..], rider);
                    commit.Emit(key, DispatchEvent, payload);
                }
                commit.WriteComponent(entity, new State(distance, rider));
            });
        });
    }

    private static void Publish(SystemWork work)
    {
        if (!work.WantsView)
            return;
        work.ReadEntities<State>((id, _, state) =>
        {
            Span<byte> payload = stackalloc byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(payload, state.Distance);
            BinaryPrimitives.WriteInt32LittleEndian(payload[4..], state.Rider);
            work.WriteViewItem(new(0, 0, id), payload);
        });
    }

    internal static ImmutableArray<CarrierDispatch> Dispatches(WorldSession session) =>
        [.. session.ReadCommittedEvents(0, int.MaxValue).Select(entry =>
        {
            var bytes = entry.Payload.AsSpan();
            return new CarrierDispatch(entry.Sequence, entry.Tick, entry.OutputKey.Subject.Value,
                BinaryPrimitives.ReadInt32LittleEndian(bytes), RiderId(BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])),
                RiderId(BinaryPrimitives.ReadInt32LittleEndian(bytes[8..])));
        })];

    public long GetRevision(World world) => Version;
    public bool ValidatePayload(in CommandEnvelope command) =>
        command.Kind == SetStopped && command.Payload.Length == 1 && command.Payload[0] <= 1;
    public bool ApplyCommand(World world, in CommandEnvelope command)
    {
        stopped = command.Payload[0] == 1;
        return true;
    }
    public void ApplyEvent(World world, in ScheduledEvent scheduledEvent) { }
    public void AdvanceTick(World world, in WorldTick tick) { }

    internal static WorldCheckpointFormat Checkpoint(Action<CarrierLayout>? observeLayout = null) =>
        new(new Guid("ae5e031e-991b-4b79-8f5a-2574877faed1"), Version, 1,
            [new WorldCheckpointComponent<State>(Schema, (writer, _, state) =>
            {
                writer.Write(state.Distance);
                writer.Write(state.Rider);
            }, (reader, _, _) => new(reader.ReadInt32(), reader.ReadInt32()))],
            (writer, _, simulation) =>
            {
                var sample = (CarrierSimulation)simulation;
                writer.Write(sample.stopped);
                writer.Write(sample.nextRider);
                writer.Write(sample.departures);
            },
            (reader, _, world, tick) =>
            {
                var stop = reader.ReadByte();
                var fixture = new CarrierSimulation
                {
                    stopped = stop == 1,
                    nextRider = reader.ReadInt32(),
                    departures = reader.ReadInt32()
                };
                if (stop > 1 || fixture.nextRider < 0 || fixture.nextRider > Queue.Length ||
                    fixture.departures < fixture.nextRider || fixture.departures > tick ||
                    world.GetStorageStats().LiveEntities != Count)
                    throw new InvalidDataException("Invalid carrier checkpoint state.");

                var riders = new HashSet<int>();
                var slots = new List<int>();
                foreach (var id in Carriers)
                {
                    if (!world.TryResolve(id, out var entity) || !world.TryGetComponent<State>(entity, out var state) ||
                        state.Distance is < 0 or >= LapMeters ||
                        (state.Rider != 0 && (!Queue.Take(fixture.nextRider).Any(rider => rider.Id == state.Rider) ||
                            !riders.Add(state.Rider))))
                        throw new InvalidDataException("Invalid carrier checkpoint entity.");
                    slots.Add(entity.Local.Index);
                }
                return new(fixture, session =>
                {
                    fixture.Configure(session);
                    observeLayout?.Invoke(new(world.ChunkBudget, [.. slots], session.Options.MaxWorkers));
                });
            })
        {
            ContentDependencies = [ChairAsset]
        };

    private readonly record struct State(int Distance, int Rider);

    private static readonly ComponentSchema<State> Schema = new(
        "sample.carrier", Version, "carrier fixture", 8, 4,
        [new(1, "distance", ComponentFieldKind.Integer, "m", Minimum: 0, Maximum: LapMeters - 1),
         new(2, "rider", ComponentFieldKind.Integer, Minimum: 0)],
        value => new(value.GetProperty("distance").GetInt32(), value.GetProperty("rider").GetInt32()),
        (writer, state) =>
        {
            writer.WriteStartObject();
            writer.WriteNumber("distance", state.Distance);
            writer.WriteNumber("rider", state.Rider);
            writer.WriteEndObject();
        });
}

internal sealed record CarrierLayout(int ChunkBudget, int[] Slots, int Workers);
internal sealed record CarrierDispatch(long Sequence, long Tick, Guid Carrier, int Departure, Guid? Alighted, Guid? Boarded);
