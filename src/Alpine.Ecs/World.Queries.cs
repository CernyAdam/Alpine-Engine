namespace Alpine.Ecs;

public sealed partial class World
{
    private static readonly EqualityComparer<QueryKey> QueryComparer = EqualityComparer<QueryKey>.Create(
        (left, right) => SignatureComparer.Equals(left.Required, right.Required) &&
            SignatureComparer.Equals(left.Optional, right.Optional) &&
            SignatureComparer.Equals(left.Excluded, right.Excluded),
        key => HashCode.Combine(SignatureComparer.GetHashCode(key.Required),
            SignatureComparer.GetHashCode(key.Optional), SignatureComparer.GetHashCode(key.Excluded)));

    private readonly Dictionary<QueryKey, WorldQuery> queries = new(QueryComparer);
    private int readers;
    private bool writing;
    private long queryRefreshes;

    /// <summary>Gets the cached query for three disjoint sets of registered component types.</summary>
    public WorldQuery Query(IEnumerable<Type>? required = null, IEnumerable<Type>? optional = null,
        IEnumerable<Type>? excluded = null)
    {
        // Enumerate caller input before taking the world lock.
        var requiredTypes = required?.ToArray();
        var optionalTypes = optional?.ToArray();
        var excludedTypes = excluded?.ToArray();
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var key = new QueryKey(ResolveTypes(requiredTypes), ResolveTypes(optionalTypes), ResolveTypes(excludedTypes));
            if (queries.TryGetValue(key, out var query))
                return query;

            if (key.Required.Intersect(key.Optional).Any() || key.Required.Intersect(key.Excluded).Any() ||
                key.Optional.Intersect(key.Excluded).Any())
                throw new ArgumentException("Required, optional and excluded component sets must be disjoint.");

            query = new(this, key.Required, key.Optional, key.Excluded,
                trialStorage?.CreateQuery(key.Required, key.Excluded));
            queries.Add(key, query);
            return query;
        }
    }

    public WorldQueryStats GetQueryStats()
    {
        lock (EntityGate)
            return new(queries.Count, queryRefreshes);
    }

    internal QueryBorrow Borrow(WorldQuery query, bool writable)
    {
        lock (EntityGate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (writing || (writable && readers != 0))
                throw new InvalidOperationException("The requested access conflicts with an active query borrow.");

            if (trialStorage is null && query.Refresh(archetypes.Values))
                queryRefreshes++;

            var borrow = new QueryBorrow(this, query, writable, barrierCount);
            if (writable)
                writing = true;
            else
                readers++;

            return borrow;
        }
    }

    internal void ReleaseBorrow(bool writable)
    {
        lock (EntityGate)
        {
            if (writable)
                writing = false;
            else
                readers--;
        }
    }

    internal long BarrierVersion => Interlocked.Read(ref barrierCount);

    internal EntityReference EntityAt(int index) => new(Id, new(index, locations[index].Generation));

    internal void RequireUnborrowed()
    {
        if (readers != 0 || writing)
            throw new InvalidOperationException("Release all query borrows before mutating or disposing the world.");
    }

    private ComponentSchema[] ResolveTypes(Type[]? types) => types is null ? [] :
        types.Distinct().Select(Components.Get).OrderBy(schema => schema.Key, StringComparer.Ordinal).ToArray();

    private readonly record struct QueryKey(ComponentSchema[] Required, ComponentSchema[] Optional,
        ComponentSchema[] Excluded);
}

public readonly record struct WorldQueryStats(int CachedQueries, long CacheRefreshes);
