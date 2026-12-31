using System.Collections.Frozen;
using System.Collections.Immutable;

namespace Alpine.Runtime;

public readonly record struct RouteNodeId(int Value) : IComparable<RouteNodeId>
{
    public int CompareTo(RouteNodeId other) => Value.CompareTo(other.Value);
}

public readonly record struct RouteEdgeId(int Value);

public readonly record struct RouteEdge(RouteEdgeId Id, RouteNodeId From, RouteNodeId To, long Cost,
    bool IsOpen = true);

/// <summary>Publishes whole graph revisions at owner-driven tick barriers.</summary>
public sealed class RouteGraph
{
    private readonly object publication = new();
    private RouteGraphSnapshot current = new(0, 0, [], []);

    /// <summary>The snapshot remains readable across publications. Its lifetime follows ordinary references.</summary>
    public RouteGraphSnapshot AcquireSnapshot() => Volatile.Read(ref current);

    /// <summary>Replaces the graph at a new tick. Invalid input leaves the published snapshot intact.</summary>
    public bool TryPublish(long tick, IEnumerable<RouteNodeId> nodes, IEnumerable<RouteEdge> edges, out string? error)
    {
        if (!TryValidate(nodes, edges, out var nodeIds, out var graphEdges, out error))
            return false;

        lock (publication)
        {
            if (tick <= current.Tick)
            {
                error = $"Publication tick {tick} must follow tick {current.Tick}.";
                return false;
            }

            var snapshot = new RouteGraphSnapshot(checked(current.Revision + 1), tick,
                [.. nodeIds.Order()], [.. graphEdges.OrderBy(edge => edge.Id.Value)]);
            Volatile.Write(ref current, snapshot);
        }
        error = null;
        return true;
    }

    internal static RouteGraph Restore(long revision, long tick, IEnumerable<RouteNodeId> nodes,
        IEnumerable<RouteEdge> edges)
    {
        if (revision < 0 || tick < revision || (revision == 0) != (tick == 0))
            throw new InvalidDataException("Invalid checkpoint graph revision.");
        if (!TryValidate(nodes, edges, out var nodeIds, out var graphEdges, out var error))
            throw new InvalidDataException(error);
        if (revision == 0 && (nodeIds.Count != 0 || graphEdges.Count != 0))
            throw new InvalidDataException("An unpublished graph must be empty.");
        return new RouteGraph
        {
            current = new RouteGraphSnapshot(revision, tick,
                [.. nodeIds.Order()], [.. graphEdges.OrderBy(edge => edge.Id.Value)])
        };
    }

    private static bool TryValidate(IEnumerable<RouteNodeId> nodes, IEnumerable<RouteEdge> edges,
        out HashSet<RouteNodeId> nodeIds, out List<RouteEdge> graphEdges, out string? error)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);

        nodeIds = [];
        graphEdges = [];
        foreach (var node in nodes)
        {
            if (node.Value <= 0 || !nodeIds.Add(node))
            {
                error = $"Invalid or duplicate node ID {node.Value}.";
                return false;
            }
        }

        var edgeIds = new HashSet<RouteEdgeId>();
        foreach (var edge in edges)
        {
            if (edge.Id.Value <= 0 || !edgeIds.Add(edge.Id))
            {
                error = $"Invalid or duplicate edge ID {edge.Id.Value}.";
                return false;
            }
            if (!nodeIds.Contains(edge.From) || !nodeIds.Contains(edge.To) || edge.Cost < 0)
            {
                error = $"Edge {edge.Id.Value} has a missing endpoint or negative cost.";
                return false;
            }
            graphEdges.Add(edge);
        }

        error = null;
        return true;
    }

    /// <summary>Rechecks a proposal at admission, against the owner's current live request and graph.</summary>
    public RouteTraversal CheckTraversal(RouteProposal proposal, RouteRequest? currentRequest)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (proposal.Request != currentRequest)
            return RouteTraversal.Discarded;
        if (proposal.Snapshot != AcquireSnapshot())
            return RouteTraversal.Retry;

        return proposal.Path.Status switch
        {
            RouteSearchStatus.Complete => RouteTraversal.Ready,
            RouteSearchStatus.Unreachable => RouteTraversal.Waiting,
            _ => RouteTraversal.Retry
        };
    }
}

public sealed partial class RouteGraphSnapshot
{
    private readonly FrozenDictionary<RouteNodeId, ImmutableArray<RouteEdge>> outgoing;
    private readonly FrozenDictionary<RouteNodeId, ImmutableArray<RouteEdge>> incoming;

    internal RouteGraphSnapshot(long revision, long tick, ImmutableArray<RouteNodeId> nodes,
        ImmutableArray<RouteEdge> edges)
    {
        Revision = revision;
        Tick = tick;
        Nodes = nodes;
        Edges = edges;
        outgoing = edges.GroupBy(edge => edge.From).ToFrozenDictionary(group => group.Key, group => group.ToImmutableArray());
        incoming = edges.GroupBy(edge => edge.To).ToFrozenDictionary(group => group.Key, group => group.ToImmutableArray());
    }

    public long Revision { get; }
    public long Tick { get; }
    public ImmutableArray<RouteNodeId> Nodes { get; }
    public ImmutableArray<RouteEdge> Edges { get; }
}
