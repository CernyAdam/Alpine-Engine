using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Ecs;
using static Alpine.EcsTrial.TrialData;

namespace Alpine.EcsTrial;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args is ["--candidates"])
            {
                Console.WriteLine(string.Join(' ', Candidate.Names));
                return 0;
            }

            var trial = TrialCase.Parse(args);
            var candidate = Candidate.Parse(args[1])!;
            if (trial.Mode == "decision")
            {
                var warmup = trial with { Population = 1000, Repeats = 1 };
                if (trial.Workload == "day")
                    DayWorkload.Run(warmup, candidate, null);
                else
                    StorageWorkloads.Run(warmup, candidate, null);
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
            }

            var measurement = trial.Mode is "smoke" or "decision" ? new Measurement() : null;
            var evidence = trial.Workload switch
            {
                "verify" => DayWorkload.VerifyPortable(trial, candidate),
                "day" => DayWorkload.Run(trial, candidate, measurement),
                _ => StorageWorkloads.Run(trial, candidate, measurement)
            };

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema = 1, candidate = candidate.Name, trial.Workload, trial.Population, trial.Repeats, trial.Workers,
                trial.Seed, trial.Mode, dataset = trial.Dataset.Version, evidence, timing = measurement?.Result(),
                rid = RuntimeInformation.RuntimeIdentifier, runtime = RuntimeInformation.FrameworkDescription,
                arch = RuntimeInformation.ProcessArchitecture.ToString(),
                osArch = RuntimeInformation.OSArchitecture.ToString(), serverGc = GCSettings.IsServerGC,
                gcMode = GCSettings.LatencyMode.ToString()
            }, Json));
            return 0;
        }
        catch (TrialRejectedException error)
        {
            Console.Error.WriteLine($"Trial rejected: {error.Message}");
            return 4;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

internal sealed record Candidate(string Name, int Budget, bool IsArch)
{
    internal static string[] Names =>
#if TRIAL_ARCH
        ["owned16", "owned32", "owned64", "arch"];
#else
        ["owned16", "owned32", "owned64"];
#endif

    internal static Candidate? Parse(string name, bool allowUnavailable = false) => name switch
    {
        "owned16" => new(name, 16 * 1024, false),
        "owned32" => new(name, 32 * 1024, false),
        "owned64" => new(name, 64 * 1024, false),
#if TRIAL_ARCH
        "arch" => new(name, World.DefaultChunkBudget, true),
#else
        "arch" when allowUnavailable => null,
        "arch" => throw new ArgumentException("Arch is absent from this owned-only build. Restore and build with TrialArch=true."),
#endif
        _ => throw new ArgumentException($"Unknown candidate '{name}'.")
    };

    internal World Create(int seed) => Create(seed, Budget);

    internal World Create(int seed, int budget)
    {
#if TRIAL_ARCH
        if (IsArch)
            return new World(seed, budget, 1, new ArchStorage());
#endif
        return new World(seed, budget);
    }

    internal static Layout[] Layouts(World world)
    {
#if TRIAL_ARCH
        if (world.TrialStorage is ArchStorage arch)
            return arch.Layouts();
#endif
        return [.. world.OwnedLayouts().OrderBy(layout => layout.Signature, StringComparer.Ordinal)
            .Select(layout => new Layout(layout.Signature, layout.Rows, layout.Chunks, layout.Live, sizeof(int)))];
    }
}

internal sealed record Dataset(int Version, uint Seed, int DayParties, int DayPeople, int FirstWinner,
    string DayDigest, string ConformanceDigest, string CheckpointDigest);

internal sealed record TrialCase(Dataset Dataset, string CheckpointPath, string Workload, int Population, int Repeats,
    int Workers, string Control, string Mode)
{
    internal uint Seed => Dataset.Seed;

    internal static TrialCase Parse(string[] args)
    {
        if (args.Length != 8)
            throw new ArgumentException("Expected dataset.json candidate workload population repeats workers control mode.");
        var dataset = JsonSerializer.Deserialize<Dataset>(File.ReadAllBytes(args[0]), Json)
            ?? throw new InvalidDataException("Dataset is empty.");
        var workload = args[2];
        var population = int.Parse(args[3], NumberStyles.None, CultureInfo.InvariantCulture);
        var repeats = int.Parse(args[4], NumberStyles.None, CultureInfo.InvariantCulture);
        var workers = int.Parse(args[5], NumberStyles.None, CultureInfo.InvariantCulture);
        var control = args[6];
        var mode = args[7];
        if (dataset.Version != 1 || workload is not ("day" or "verify") && !StorageWorkloads.Names.Contains(workload) ||
            population is not (4 or 1000 or 40000 or 200000) || repeats < 1 || workers is < 1 or > 3 ||
            mode is not ("check" or "smoke" or "decision") ||
            mode != "check" && (control != "none" || population == 4 || workload == "verify") ||
            workload == "day" && (population == 4 || repeats != 1) ||
            workload is not ("day" or "verify") && workers != 1 ||
            (control, workload) is not (("none", _) or ("omitted-work", "movement") or ("changed-winner", "day")
                or ("missing-metadata", "movement")))
            throw new ArgumentException("Unsupported workload, fixture version, population, repeat count, worker count or control.");
        var checkpoint = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!,
            "..", "checkpoints", "a08-conformance-v1.alpine"));
        return new(dataset, checkpoint, workload, population, repeats, workers, control, mode);
    }
}

internal sealed record Layout(string Signature, int RowsPerChunk, int Chunks, int LiveEntities, int EntityColumnBytes);
internal sealed record Work(long Visits, long Metric, int LiveEntities, int Ticks = 0, int Commands = 0, int Events = 0,
    int Parties = 0, int People = 0, int Dispatches = 0, long Credits = 0, int BlockedDispatches = 0, int BoardedPeople = 0,
    long Issued = 0, long PartyBalance = 0, int ObservedThreads = 0, int PeakConcurrentJobs = 0);
internal sealed record Evidence(Work Work, string StateDigest, string? MetadataDigest, Layout[] Layouts,
    string? QueueDigest = null, string? PortableDigest = null);

internal sealed class Measurement
{
    private long started, elapsed, allocated;
    private readonly int[] collections = new int[GC.MaxGeneration + 1];
    private long[] workingSet = [];
    private long retainedHeap;

    internal void Start()
    {
        for (var generation = 0; generation < collections.Length; generation++)
            collections[generation] = GC.CollectionCount(generation);
        allocated = GC.GetTotalAllocatedBytes(precise: true);
        started = Stopwatch.GetTimestamp();
    }

    internal void Stop()
    {
        elapsed = Stopwatch.GetTimestamp() - started;
        allocated = GC.GetTotalAllocatedBytes(precise: true) - allocated;
        for (var generation = 0; generation < collections.Length; generation++)
            collections[generation] = GC.CollectionCount(generation) - collections[generation];
    }

    internal void SampleRetained()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        var gc = GC.GetGCMemoryInfo();
        retainedHeap = gc.HeapSizeBytes - gc.FragmentedBytes;
        using var process = Process.GetCurrentProcess();
        workingSet = new long[5];
        for (var index = 0; index < workingSet.Length; index++)
        {
            Thread.Sleep(100);
            process.Refresh();
            workingSet[index] = process.WorkingSet64;
        }
    }

    internal object Result()
    {
        Require(elapsed > 0 && workingSet.Length == 5 && workingSet.All(value => value > 0),
            "Missing timing or process memory samples.");
        return new
        {
            milliseconds = elapsed * 1000.0 / Stopwatch.Frequency, allocatedBytes = allocated, collections,
            retainedHeapBytes = retainedHeap, workingSetBytes = workingSet, medianWorkingSetBytes = workingSet.Order().ElementAt(2)
        };
    }
}
