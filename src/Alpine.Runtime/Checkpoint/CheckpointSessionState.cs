using System.Collections.Immutable;
using Alpine.Ecs;
using static Alpine.Runtime.CheckpointData;

namespace Alpine.Runtime;

internal static class CheckpointSessionState
{
    internal static byte[] Capture(WorldSessionState state, ImmutableArray<CommittedWorldEvent> journal) =>
        Encode(writer =>
        {
            var options = state.Options;
            writer.Write(options.TicksPerWallSecond);
            writer.Write(options.Scale.Numerator);
            writer.Write(options.Scale.Denominator);
            writer.Write(options.MaxTicksPerFrame);
            writer.Write(options.Backpressure.ThrottleAtTicks);
            writer.Write(options.Backpressure.StopAtTicks);
            writer.Write(options.DomainTickMilliseconds);
            writer.Write(options.MotionStepsPerDomainSecond);
            writer.Write(options.CommandCapacity);
            writer.Write(options.EventCapacity);
            writer.Write(options.MaxPayloadBytes);
            writer.Write(state.CompletedTick);
            writer.Write(state.CompletedMotionSteps);
            writer.Write(state.MotionRemainder);
            WriteInt128(writer, state.Clock.OutstandingTicks);
            WriteInt128(writer, state.Clock.FractionNumerator);
            WriteInt128(writer, state.Clock.FractionDenominator);
            writer.Write(state.Clock.Throttled);
            WriteList(writer, state.PauseReasons, WriteText);
            WriteList(writer, state.Commands, WriteReceipt);
            WriteList(writer, state.PendingEvents, WriteEvent);
            writer.Write(state.RandomStreamVersion);
            WriteList(writer, state.RandomCursors, (output, cursor) =>
            {
                WriteText(output, cursor.SystemKey);
                WriteGuid(output, cursor.Subject.Value);
                output.Write(cursor.Draws);
            });
            WriteList(writer, journal, WriteJournalEntry);
        });

    internal static (WorldSessionState State, ImmutableArray<CommittedWorldEvent> Journal) Read(
        byte[] bytes, int maxWorkers) => Decode(bytes, reader =>
    {
        var options = new WorldSessionOptions
        {
            TicksPerWallSecond = reader.ReadInt32(),
            Scale = new(reader.ReadInt32(), reader.ReadInt32()),
            MaxTicksPerFrame = reader.ReadInt32(),
            Backpressure = new(reader.ReadInt32(), reader.ReadInt32()),
            DomainTickMilliseconds = reader.ReadInt32(),
            MotionStepsPerDomainSecond = reader.ReadInt32(),
            CommandCapacity = reader.ReadInt32(),
            EventCapacity = reader.ReadInt32(),
            MaxPayloadBytes = reader.ReadInt32(),
            MaxWorkers = maxWorkers
        };
        Require(options.TicksPerWallSecond > 0 && options.Scale.Numerator > 0 && options.Scale.Denominator > 0 &&
            options.MaxTicksPerFrame > 0 && options.Backpressure.ThrottleAtTicks >= options.MaxTicksPerFrame &&
            options.Backpressure.StopAtTicks > options.Backpressure.ThrottleAtTicks &&
            options.DomainTickMilliseconds > 0 && options.MotionStepsPerDomainSecond >= 0,
            "Invalid checkpoint clock or motion options.");
        Require(options.CommandCapacity is > 0 and <= MaxRecords &&
            options.EventCapacity is > 0 and <= MaxRecords && options.MaxPayloadBytes is >= 0 and <= MaxFileBytes,
            "Unsupported checkpoint ingress limits.");

        var tick = reader.ReadInt64();
        var motion = reader.ReadInt64();
        var remainder = reader.ReadInt32();
        var clock = new FixedStepState(ReadInt128(reader), ReadInt128(reader), ReadInt128(reader), ReadFlag(reader));
        var pauses = ReadList(reader, 4096, 4, ReadText);
        var receipts = ReadList(reader, MaxRecords, 45, entry => ReadReceipt(entry, options.MaxPayloadBytes));
        var events = ReadList(reader, options.EventCapacity, 28, entry => ReadEvent(entry, options.MaxPayloadBytes));
        var randomVersion = reader.ReadInt32();
        if (randomVersion != SimulationRandom.Version)
            throw new NotSupportedException($"Unsupported simulation random stream version {randomVersion}.");
        var cursors = ReadList(reader, MaxRecords, 28,
            entry => new SimulationRandomCursor(ReadText(entry), new(ReadGuid(entry)), entry.ReadUInt64()));
        var journal = ReadList(reader, MaxRecords, 26, ReadJournalEntry);
        return (new WorldSessionState(options, tick, motion, remainder, journal.Length, clock, pauses, receipts, events)
            { RandomStreamVersion = randomVersion, RandomCursors = cursors }, journal);
    });

    private static void WriteReceipt(BinaryWriter writer, CommandReceipt receipt)
    {
        var command = receipt.Command;
        writer.Write(command.Id);
        writer.Write(command.Tick);
        writer.Write(command.Source);
        writer.Write(command.Sequence);
        writer.Write(command.ExpectedRevision);
        writer.Write(command.Kind);
        WriteBytes(writer, command.Payload.AsSpan());
        writer.Write(receipt.Result.HasValue);
        if (receipt.Result is { } result)
            writer.Write((byte)result.Outcome);
    }

    private static CommandReceipt ReadReceipt(BinaryReader reader, int maxPayload)
    {
        var command = new CommandEnvelope(reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt32(),
            reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt32(), ImmutableArray.Create(ReadBytes(reader, maxPayload)));
        CommittedCommandResult? result = ReadFlag(reader)
            ? new(command.Id, command.Tick, (CommandOutcome)reader.ReadByte()) : null;
        return new(command, result);
    }

    private static void WriteEvent(BinaryWriter writer, ScheduledEvent entry)
    {
        writer.Write(entry.TimeMilliseconds);
        writer.Write(entry.Source);
        writer.Write(entry.Sequence);
        writer.Write(entry.Kind);
        WriteBytes(writer, entry.Payload.AsSpan());
    }

    private static ScheduledEvent ReadEvent(BinaryReader reader, int maxPayload) =>
        new(reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt64(), reader.ReadInt32(),
            ImmutableArray.Create(ReadBytes(reader, maxPayload)));

    private static void WriteJournalEntry(BinaryWriter writer, CommittedWorldEvent entry)
    {
        writer.Write(entry.Sequence);
        writer.Write(entry.Tick);
        writer.Write(entry.Kind);
        WriteBytes(writer, entry.Payload.AsSpan());
        writer.Write(entry.Scheduled.HasValue);
        if (entry.Scheduled is { } scheduled)
            WriteEvent(writer, scheduled);
        writer.Write(entry.SystemKey is not null);
        if (entry.SystemKey is { } system)
        {
            WriteText(writer, system);
            writer.Write(entry.OutputKey.Group);
            writer.Write(entry.OutputKey.Order);
            WriteGuid(writer, entry.OutputKey.Subject.Value);
        }
    }

    private static CommittedWorldEvent ReadJournalEntry(BinaryReader reader)
    {
        var entry = new CommittedWorldEvent(reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt32(),
            ImmutableArray.Create(ReadBytes(reader, MaxFileBytes)));
        if (ReadFlag(reader))
            entry = entry with { Scheduled = ReadEvent(reader, MaxFileBytes) };
        if (ReadFlag(reader))
            entry = entry with
            {
                SystemKey = ReadText(reader),
                OutputKey = new(reader.ReadInt64(), reader.ReadInt64(), new PersistentEntityId(ReadGuid(reader)))
            };
        return entry;
    }
}
