using System.Collections;
using Alpine.Ecs;
using Alpine.Runtime;
using static Alpine.EcsTrial.TrialData;

namespace Alpine.EcsTrial;

internal static class StorageWorkloads
{
    internal static readonly string[] Names = ["churn", "movement", "sparse", "sets", "queue", "save"];
    private static readonly Type[] MotionTypes = [typeof(Motion)];

    internal static Evidence Run(TrialCase input, Candidate candidate, Measurement? measurement)
    {
        using var world = candidate.Create((int)input.Seed);
        Register(world, input.Control == "missing-metadata");
        var metadata = Metadata(world);
        var entities = Populate(world, input.Population, input.Seed, mixed: true);
        var movement = world.Query(required: MotionTypes);
        var sparse = world.Query(required: [typeof(Sparse), typeof(Motion)], excluded: [typeof(Blocked)]);
        using var queueHash = System.Security.Cryptography.IncrementalHash.CreateHash(
            System.Security.Cryptography.HashAlgorithmName.SHA256);
        byte[]? extracted = null;
        long visits = 0, metric = 0;
        var repeats = input.Repeats;

        measurement?.Start();
        switch (input.Workload)
        {
            case "churn":
            case "sets":
                visits = Change(world, input, entities);
                break;
            case "movement":
                for (var pass = 0; pass < repeats - (input.Control == "omitted-work" ? 1 : 0); pass++)
                    visits += Move(movement);
                break;
            case "sparse":
                for (var pass = 0; pass < repeats; pass++)
                    visits += ReadSparse(sparse, ref metric);
                break;
            case "queue":
                for (var pass = 0; pass < repeats; pass++)
                    visits += Allocate(movement, queueHash, ref metric);
                break;
            case "save":
                for (var pass = 0; pass < repeats; pass++)
                {
                    extracted = CheckpointEntities.Capture(world, Format);
                    // The E3-10 entity section starts with seed and two cursors, then row count.
                    visits += System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(extracted.AsSpan(20));
                    metric += extracted.Length;
                }
                break;
        }
        measurement?.Stop();
        measurement?.SampleRetained();
        var layouts = Candidate.Layouts(world);

        var expectedVisits = input.Workload switch
        {
            "churn" => 3L * repeats * Changes(input.Population),
            "sets" => (long)repeats * Changes(input.Population),
            "sparse" => (long)((input.Population + 15) / 32) * repeats,
            _ => (long)input.Population * repeats
        };
        Require(visits == expectedVisits, $"Work count for {input.Workload}: expected {expectedVisits}, actual {visits}.");
        VerifyMotion(movement, input.Population, input.Seed, input.Workload == "movement" ? repeats : 0);
        var state = extracted ?? CheckpointEntities.Capture(world, Format);
        if (input.Workload == "save")
        {
            // Validate extraction in a fresh store and reversed allocation order after the timing window.
            using var restored = CheckpointEntities.Restore(state, Format, candidate.Budget,
                reverse: true, (seed, _) => candidate.Create(seed));
            Require(CheckpointEntities.Capture(restored, Format).AsSpan().SequenceEqual(state),
                "Reverse-allocation entity extraction did not round-trip.");
        }

        return new(new(visits, metric, input.Population), Digest(state), metadata, layouts,
            QueueDigest: input.Workload == "queue" ? Convert.ToHexStringLower(queueHash.GetHashAndReset()) : null);
    }

    private static int Changes(int population) => Math.Max(1, population / 16);

    private static long Change(World world, TrialCase input, EntityReference[] entities)
    {
        var churn = input.Workload == "churn";
        var hasSparse = Enumerable.Range(0, entities.Length).Select(index => index % 16 == 0).ToArray();
        var actual = 0L;
        var state = input.Seed;
        for (var batch = 0; batch < input.Repeats; batch++)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            var first = (int)(state % (uint)entities.Length);
            var buffer = world.CreateCommandBuffer(new(1, 0));
            for (var offset = 0; offset < Changes(entities.Length); offset++)
            {
                var index = (first + offset) % entities.Length;
                if (churn)
                {
                    buffer.Destroy(entities[index]);
                    var created = buffer.Create(Id(index + 1));
                    buffer.SetComponent(created, MotionAt(index + 1, input.Seed));
                }
                else if (hasSparse[index])
                    buffer.RemoveComponent<Sparse>(entities[index]);
                else
                    buffer.SetComponent(entities[index], new Sparse(1));
                hasSparse[index] = !hasSparse[index];
            }
            buffer.Submit();
            var playback = world.Playback(input.Workload);
            actual += playback.Commands.Count(command => command.Outcome == StructuralOutcome.Applied);

            if (!churn)
                continue;
            for (var offset = 0; offset < Changes(entities.Length); offset++)
            {
                var index = (first + offset) % entities.Length;
                Require(world.TryResolve(Id(index + 1), out var replacement) && replacement != entities[index],
                    "Churn did not replace a lifetime.");
                entities[index] = replacement;
            }
        }
        return actual;
    }

    internal static long Move(WorldQuery query)
    {
        long visits = 0;
        using var borrow = query.BorrowWrite();
        foreach (var chunk in borrow)
        {
            Require(chunk.TryGetColumn<Motion>(out var column), "Movement column is absent.");
            var count = chunk.Count;
            for (var row = 0; row < count; row++)
            {
                var value = column[row];
                column[row] = value with { Position = value.Position + value.Velocity };
            }
            visits += count;
        }
        return visits;
    }

    private static long ReadSparse(WorldQuery query, ref long metric)
    {
        long visits = 0;
        using var borrow = query.BorrowRead();
        foreach (var chunk in borrow)
        {
            Require(chunk.TryGetColumn<Motion>(out var column), "Sparse query motion column is absent.");
            for (var row = 0; row < chunk.Count; row++)
            {
                metric += column[row].Position;
                visits++;
            }
        }
        return visits;
    }

    private static long Allocate(WorldQuery query, System.Security.Cryptography.IncrementalHash journal, ref long seats)
    {
        var candidates = new List<Motion>();
        using (var borrow = query.BorrowRead())
        {
            foreach (var chunk in borrow)
            {
                Require(chunk.TryGetColumn<Motion>(out var column), "Queue motion column is absent.");
                for (var row = 0; row < chunk.Count; row++)
                    candidates.Add(column[row]);
            }
        }
        candidates.Sort((left, right) => (left.Position % 8, left.Ordinal).CompareTo((right.Position % 8, right.Ordinal)));

        Span<int> remaining = stackalloc int[8];
        remaining.Fill(16);
        Span<byte> assignment = stackalloc byte[8];
        foreach (var value in candidates)
        {
            var station = value.Position % remaining.Length;
            var size = 1 + value.Velocity % 4;
            if (size > remaining[station])
                continue;
            remaining[station] -= size;
            seats += size;
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(assignment, value.Ordinal);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(assignment[4..], size);
            journal.AppendData(assignment);
        }
        return candidates.Count;
    }

    internal static void VerifyMotion(WorldQuery query, int count, uint seed, int passes)
    {
        var seen = new BitArray(count);
        var visits = 0;
        using var borrow = query.BorrowRead();
        foreach (var chunk in borrow)
        {
            Require(chunk.TryGetColumn<Motion>(out var column), "Verification motion column is absent.");
            for (var row = 0; row < chunk.Count; row++)
            {
                var value = column[row];
                var index = value.Ordinal - 1;
                Require((uint)index < (uint)count && !seen[index], "Motion row is out of range or duplicated.");
                var initial = MotionAt(value.Ordinal, seed);
                Require(value.Position == initial.Position + passes * initial.Velocity &&
                    value.Velocity == initial.Velocity, $"Motion state differs for ordinal {value.Ordinal}.");
                seen[index] = true;
                visits++;
            }
        }
        Require(visits == count, $"Motion row count differs: expected {count}, actual {visits}.");
    }

    internal static void VerifyLifetime(Candidate candidate, uint seed)
    {
        using var world = candidate.Create((int)seed);
        Register(world);
        var first = world.Create(Id(1));
        world.SetComponent(first, MotionAt(1, seed));
        var neighbor = world.Create(Id(2));
        world.SetComponent(neighbor, MotionAt(2, seed));
        world.Writer.Destroy(first);
        var replacement = world.Create(Id(3));
        world.SetComponent(replacement, MotionAt(3, seed));
        Require(replacement.Local.Index == first.Local.Index && replacement.Local.Generation != first.Local.Generation,
            "A06 did not exercise slot reuse.");
        var buffer = world.CreateCommandBuffer(new(1, 0));
        buffer.SetComponent(first, MotionAt(9, seed));
        buffer.RemoveComponent<Motion>(first);
        buffer.Destroy(first);
        buffer.Submit();
        Require(world.Playback("a06").Commands.Select(item => item.Outcome)
            .SequenceEqual(Enumerable.Repeat(StructuralOutcome.StaleEntity, 3)), "Stale structural target was accepted.");
        ExpectStale(() => world.TryGetComponent(first, out Motion _));
        ExpectStale(() => world.SetComponent(first, MotionAt(9, seed)));
        ExpectStale(() => world.Writer.Destroy(first));
        Require(world.TryGetComponent(replacement, out Motion current) && current == MotionAt(3, seed) &&
            world.TryGetComponent(neighbor, out current) && current == MotionAt(2, seed) &&
            !world.TryResolve(Id(1), out _), "A06 damaged a live row or retained an expired persistent ID.");

        world.SetComponent(neighbor, new Link(Id(3)));
        world.Writer.SetColdData(neighbor, [17, 12, 41]);
        var bytes = CheckpointEntities.Capture(world, Format);
        using var other = CheckpointEntities.Restore(bytes, Format, 64 * 1024, reverse: true,
            candidate.IsArch ? null : (restoredSeed, _) => Candidate.Parse("arch", allowUnavailable: true)?.Create(restoredSeed)
                ?? new World(restoredSeed, 64 * 1024));
        Span<byte> cold = stackalloc byte[3];
        Require(CheckpointEntities.Capture(other, Format).AsSpan().SequenceEqual(bytes) &&
            other.TryResolve(Id(2), out var restoredNeighbor) &&
            other.TryCopyColdData(restoredNeighbor, cold, out var length) && length == 3 &&
            cold.SequenceEqual(new byte[] { 17, 12, 41 }) &&
            other.TryGetComponent(restoredNeighbor, out Link link) && link.Target == Id(3) &&
            other.TryResolve(link.Target, out var restoredTarget) && restoredTarget.World != replacement.World &&
            other.TryGetComponent(restoredTarget, out Motion target) && target == MotionAt(3, seed),
            "Cross-layout state or persistent link differs after restore.");
    }

    private static void ExpectStale(Action operation)
    {
        try { operation(); }
        catch (ArgumentException) { return; }
        throw new TrialRejectedException("A stale handle was accepted.");
    }
}
