using System.Collections.Immutable;
using Alpine.Ecs;

namespace Alpine.Runtime;

public enum RouteSearchStatus { Complete, Unreachable, Stale, Deferred }

public readonly record struct RoutePath(long Revision, RouteSearchStatus Status, int Expansions,
    UInt128? Cost, ImmutableArray<RouteEdgeId> Edges);

public readonly record struct RouteReachability(long Revision, RouteSearchStatus Status, int Expansions,
    ImmutableArray<RouteNodeId> Nodes);

public readonly record struct RouteRequest(long Id, EntityReference Caller, RouteNodeId From, RouteNodeId To);

public sealed class RouteProposal
{
    internal RouteProposal(RouteGraphSnapshot snapshot, RouteRequest request, RoutePath path)
    {
        Snapshot = snapshot;
        Request = request;
        Path = path;
    }

    internal RouteGraphSnapshot Snapshot { get; }
    public RouteRequest Request { get; }
    public RoutePath Path { get; }
}

public enum RouteTraversal { Ready, Waiting, Retry, Discarded }

public sealed partial class RouteGraphSnapshot
{
    /// <summary>Finds one path using cost, then node ID for expansion, and ascending edge ID within a node.
    /// Equal-cost arrivals retain the first predecessor.</summary>
    public RoutePath FindPath(RouteNodeId from, RouteNodeId to, int expansionBudget,
        Func<RouteEdge, bool>? filter = null, long? expectedRevision = null, CancellationToken cancellationToken = default)
    {
        var search = Search(from, to, expansionBudget, filter, expectedRevision, cancellationToken, reverse: false);
        if (search.Status != RouteSearchStatus.Complete)
            return new(Revision, search.Status, search.Expansions, null, []);

        var labels = search.Labels!;
        var path = new List<RouteEdgeId>();
        var node = to;
        while (node != from)
        {
            if (path.Count >= search.Expansions - 1 || labels[node].Previous is not { } edge)
                throw new InvalidOperationException("The route predecessor chain did not reach its origin.");
            path.Add(edge.Id);
            node = edge.From;
        }

        path.Reverse();
        return new(Revision, search.Status, search.Expansions, labels[to].Cost, [.. path]);
    }

    /// <summary>Finds all reachable nodes, or all nodes that can reach the origin when searching in reverse.</summary>
    public RouteReachability FindReachable(RouteNodeId origin, int expansionBudget, Func<RouteEdge, bool>? filter = null,
        bool reverse = false, long? expectedRevision = null, CancellationToken cancellationToken = default)
    {
        var search = Search(origin, null, expansionBudget, filter, expectedRevision, cancellationToken, reverse);
        return new(Revision, search.Status, search.Expansions,
            search.Status == RouteSearchStatus.Complete ? [.. search.Labels!.Keys.Order()] : []);
    }

    public RouteProposal Propose(RouteRequest request, int expansionBudget,
        Func<RouteEdge, bool>? filter = null, CancellationToken cancellationToken = default)
    {
        if (request.Id <= 0 || !request.Caller.IsValid)
            throw new ArgumentException("A route request requires a positive ID and a world-qualified caller.", nameof(request));

        return new(this, request, FindPath(request.From, request.To, expansionBudget, filter,
            cancellationToken: cancellationToken));
    }

    private SearchResult Search(RouteNodeId origin, RouteNodeId? destination, int budget, Func<RouteEdge, bool>? filter,
        long? expectedRevision, CancellationToken cancellationToken, bool reverse)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(budget);
        if (expectedRevision is { } revision && revision != Revision)
            return new(RouteSearchStatus.Stale, 0);
        if (cancellationToken.IsCancellationRequested)
            return new(RouteSearchStatus.Deferred, 0);
        if (Nodes.BinarySearch(origin) < 0 || (destination is { } target && Nodes.BinarySearch(target) < 0))
            return new(RouteSearchStatus.Unreachable, 0);

        var adjacency = reverse ? incoming : outgoing;
        var labels = new Dictionary<RouteNodeId, Label> { [origin] = new(0, null) };
        var frontier = new PriorityQueue<RouteNodeId, (UInt128 Cost, RouteNodeId Node)>();
        frontier.Enqueue(origin, (0, origin));
        var expansions = 0;
        while (frontier.TryDequeue(out var node, out var priority))
        {
            if (cancellationToken.IsCancellationRequested)
                return new(RouteSearchStatus.Deferred, expansions);
            if (labels[node].Cost != priority.Cost)
                continue;
            if (expansions == budget)
                return new(RouteSearchStatus.Deferred, expansions);

            expansions++;
            if (node == destination)
                return new(RouteSearchStatus.Complete, expansions, labels);
            if (!adjacency.TryGetValue(node, out var edges))
                continue;

            foreach (var edge in edges)
            {
                if (cancellationToken.IsCancellationRequested)
                    return new(RouteSearchStatus.Deferred, expansions);
                if (!edge.IsOpen || (filter is not null && !filter(edge)))
                    continue;

                var next = reverse ? edge.From : edge.To;
                // At most Nodes.Length edges contribute to a candidate. UInt128 covers that bound at long.MaxValue.
                var cost = priority.Cost + (UInt128)edge.Cost;
                if (labels.TryGetValue(next, out var known) && known.Cost <= cost)
                    continue;

                labels[next] = new(cost, edge);
                frontier.Enqueue(next, (cost, next));
            }
        }

        if (cancellationToken.IsCancellationRequested)
            return new(RouteSearchStatus.Deferred, expansions);
        return destination.HasValue ? new(RouteSearchStatus.Unreachable, expansions) :
            new(RouteSearchStatus.Complete, expansions, labels);
    }

    private readonly record struct Label(UInt128 Cost, RouteEdge? Previous);
    private readonly record struct SearchResult(RouteSearchStatus Status, int Expansions,
        Dictionary<RouteNodeId, Label>? Labels = null);
}
