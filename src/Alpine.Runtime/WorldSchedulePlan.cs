using System.Collections.Immutable;
using Alpine.Ecs;

namespace Alpine.Runtime;

internal sealed class WorldSchedulePlan
{
    internal static readonly WorldPhase[] Phases = Enum.GetValues<WorldPhase>();

    internal WorldSchedulePlan(World world, IEnumerable<WorldSystem> systems)
    {
        var entries = systems.OrderBy(system => system.Key, StringComparer.Ordinal).ToArray();
        var byKey = entries.ToDictionary(system => system.Key, StringComparer.Ordinal);
        var componentTypes = world.Components.GetSchemas().Select(schema => schema.ValueType).ToHashSet();
        var next = entries.ToDictionary(system => system.Key, _ => new SortedSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        var incoming = entries.ToDictionary(system => system.Key, _ => 0, StringComparer.Ordinal);

        foreach (var system in entries)
        {
            Validate(system, world, componentTypes);
            foreach (var key in system.Before.Order(StringComparer.Ordinal))
                AddEdge(system, Resolve(system, key));
            foreach (var key in system.After.Order(StringComparer.Ordinal))
                AddEdge(Resolve(system, key), system);
        }

        // A ready queue makes the topological order independent of registration order.
        var batches = ImmutableArray.CreateBuilder<Batch>();
        foreach (var phase in Phases)
        {
            var inPhase = entries.Where(system => system.Phase == phase).ToArray();
            var ready = new SortedSet<string>(
                inPhase.Where(system => incoming[system.Key] == 0).Select(system => system.Key),
                StringComparer.Ordinal);
            var batch = new List<WorldSystem>();
            var ordered = 0;
            while (ready.Count != 0)
            {
                var key = ready.Min!;
                ready.Remove(key);
                var system = byKey[key];
                if (batch.Any(prior => next[prior.Key].Contains(key) || Conflicts(prior, system)))
                {
                    batches.Add(new(phase, [.. batch]));
                    batch.Clear();
                }

                batch.Add(system);
                ordered++;
                foreach (var dependent in next[key])
                    if (--incoming[dependent] == 0)
                        ready.Add(dependent);
            }

            if (ordered != inPhase.Length)
            {
                var cycle = ShortestCycle(entries.Where(system => incoming[system.Key] != 0), next);
                throw new InvalidOperationException($"System dependency cycle: {string.Join(" -> ", cycle)}.");
            }
            if (batch.Count > 0)
                batches.Add(new(phase, [.. batch]));
        }

        Batches = batches.ToImmutable();
        Trace = [.. Batches.Select(batch => new ScheduledBatch(batch.Phase,
            [.. batch.Systems.Select(system => system.Key)]))];
        SystemOrder = Batches.SelectMany(batch => batch.Systems).Select((system, index) => (system.Key, Index: index))
            .ToDictionary(item => item.Key, item => item.Index, StringComparer.Ordinal);

        WorldSystem Resolve(WorldSystem system, string key) =>
            !string.IsNullOrWhiteSpace(key) && byKey.TryGetValue(key, out var dependency) ? dependency :
            throw new InvalidOperationException($"System '{system.Key}' depends on unknown system '{key}'.");

        void AddEdge(WorldSystem from, WorldSystem to)
        {
            if (from.Phase > to.Phase)
                throw new InvalidOperationException(
                    $"System dependency '{from.Key}' ({from.Phase}) -> '{to.Key}' ({to.Phase}) crosses phases backwards.");
            if (from.Phase == to.Phase && next[from.Key].Add(to.Key))
                incoming[to.Key]++;
        }
    }

    internal ImmutableArray<Batch> Batches { get; }
    internal ImmutableArray<ScheduledBatch> Trace { get; }
    internal Dictionary<string, int> SystemOrder { get; }

    internal static bool HasWrites(WorldSystem system) =>
        system.WriteComponents.Length != 0 || system.WriteResources.Length != 0;

    private static void Validate(WorldSystem system, World world, HashSet<Type> components)
    {
        var (key, phase, execute) = system;
        if (!Enum.IsDefined(phase) || execute is null || system.RequiredResources.IsDefault ||
            system.ReadResources.IsDefault || system.WriteResources.IsDefault ||
            system.ReadComponents.IsDefault || system.WriteComponents.IsDefault ||
            system.Before.IsDefault || system.After.IsDefault || system.WorkKeys.IsDefaultOrEmpty ||
            system.WorkKeys.Any(work => work < 0) || system.WorkKeys.Distinct().Count() != system.WorkKeys.Length)
            throw new InvalidOperationException($"System '{key}' has an invalid descriptor.");

        if (phase == WorldPhase.Publication && (HasWrites(system) || system.RequestsStructuralChanges))
            throw new InvalidOperationException($"System '{key}' declares writes in Publication.");

        foreach (var type in system.RequiredResources.Concat(system.ReadResources).Concat(system.WriteResources))
            if (type is null || !world.HasResource(type))
                throw new InvalidOperationException($"System '{key}' requires missing resource '{type?.FullName}'.");

        foreach (var type in system.ReadComponents.Concat(system.WriteComponents))
            if (type is null || !components.Contains(type))
                throw new InvalidOperationException($"System '{key}' accesses unregistered component '{type?.FullName}'.");
    }

    private static bool Conflicts(WorldSystem left, WorldSystem right) =>
        Intersects(left.WriteComponents, right.ReadComponents, right.WriteComponents) ||
        Intersects(right.WriteComponents, left.ReadComponents, left.WriteComponents) ||
        Intersects(left.WriteResources, right.ReadResources, right.WriteResources) ||
        Intersects(right.WriteResources, left.ReadResources, left.WriteResources);

    private static bool Intersects(ImmutableArray<Type> writes, ImmutableArray<Type> reads,
        ImmutableArray<Type> otherWrites) =>
        writes.Any(type => reads.Contains(type) || otherWrites.Contains(type));

    private static string[] ShortestCycle(IEnumerable<WorldSystem> candidates,
        Dictionary<string, SortedSet<string>> next)
    {
        string[] best = [];
        foreach (var system in candidates)
        {
            var start = system.Key;
            var parents = new Dictionary<string, string?>(StringComparer.Ordinal) { [start] = null };
            var queue = new Queue<string>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var current))
            {
                if (next[current].Contains(start))
                {
                    var path = new List<string>();
                    for (string? node = current; node is not null; node = parents[node])
                        path.Add(node);
                    path.Reverse();
                    path.Add(start);
                    if (best.Length == 0 || path.Count < best.Length)
                        best = path.ToArray();
                    break;
                }

                foreach (var key in next[current])
                    if (parents.TryAdd(key, current))
                        queue.Enqueue(key);
            }
        }

        return best;
    }

    internal sealed record Batch(WorldPhase Phase, ImmutableArray<WorldSystem> Systems);
}
