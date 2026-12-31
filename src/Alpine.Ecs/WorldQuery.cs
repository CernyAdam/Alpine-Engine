using System.Collections;

namespace Alpine.Ecs;

/// <summary>A world-owned query plan. Chunk and row order can change as entities move.</summary>
public sealed class WorldQuery
{
    private readonly World world;
    private readonly ComponentSchema[] required;
    private readonly ComponentSchema[] excluded;
    private readonly Dictionary<Type, ComponentSchema> columns;
    private int catalogSize = -1;

    internal WorldQuery(World world, ComponentSchema[] required, ComponentSchema[] optional, ComponentSchema[] excluded,
        Func<IEnumerable<ITrialChunk>>? trialQuery)
    {
        this.world = world;
        this.required = required;
        this.excluded = excluded;
        TrialQuery = trialQuery;
        columns = required.Concat(optional).ToDictionary(schema => schema.ValueType);
    }

    internal Func<IEnumerable<ITrialChunk>>? TrialQuery { get; }
    internal Archetype[] Matches { get; private set; } = [];

    /// <summary>Acquires stable read access. Dispose the borrow on its acquiring thread.</summary>
    public QueryBorrow BorrowRead() => world.Borrow(this, writable: false);

    /// <summary>Acquires exclusive access to write component values in matching chunks.</summary>
    public QueryBorrow BorrowWrite() => world.Borrow(this, writable: true);

    internal bool Refresh(ICollection<Archetype> catalog)
    {
        if (catalogSize == catalog.Count)
            return false;

        Matches = catalog.Where(archetype => required.All(schema => archetype.FindColumn(schema) >= 0) &&
            excluded.All(schema => archetype.FindColumn(schema) < 0)).ToArray();
        catalogSize = catalog.Count;
        return true;
    }

    internal ComponentSchema ColumnType<T>() where T : unmanaged =>
        columns.TryGetValue(typeof(T), out var schema) ? schema :
            throw new InvalidOperationException($"Declare '{typeof(T).FullName}' as required or optional to access its column.");
}

/// <summary>A thread-affine lease for typed access to the query's live chunks.</summary>
public sealed class QueryBorrow : IDisposable, IEnumerable<QueryChunk>
{
    private readonly World world;
    private readonly WorldQuery query;
    private readonly Thread owner = Thread.CurrentThread;
    private readonly bool writable;
    private readonly long barrierVersion;
    private bool released;

    internal QueryBorrow(World world, WorldQuery query, bool writable, long barrierVersion)
    {
        this.world = world;
        this.query = query;
        this.writable = writable;
        this.barrierVersion = barrierVersion;
    }

    public IEnumerator<QueryChunk> GetEnumerator()
    {
        RequireActive();
        if (query.TrialQuery is { } trialQuery)
        {
            foreach (var chunk in trialQuery())
            {
                yield return new(this, chunk);
                RequireActive();
            }
            yield break;
        }

        foreach (var archetype in query.Matches)
        {
            for (var index = 0; index < archetype.ChunkCount; index++)
            {
                yield return new(this, archetype, archetype.GetChunk(index));
                RequireActive();
            }
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public void Dispose()
    {
        RequireOwner();
        if (released)
            return;

        released = true;
        world.ReleaseBorrow(writable);
    }

    internal void RequireActive()
    {
        RequireOwner();
        if (world.BarrierVersion != barrierVersion)
            throw new InvalidOperationException("The query borrow expired at a structural barrier.");

        ObjectDisposedException.ThrowIf(released, this);
    }

    internal void RequireWrite()
    {
        RequireActive();
        if (!writable)
            throw new InvalidOperationException("Writing a component column requires an exclusive borrow.");
    }

    internal ComponentSchema ColumnType<T>() where T : unmanaged => query.ColumnType<T>();

    internal EntityReference EntityAt(int index) => world.EntityAt(index);

    private void RequireOwner()
    {
        if (Thread.CurrentThread != owner)
            throw new InvalidOperationException("Use and release the query borrow on its acquiring thread.");
    }
}

public readonly struct QueryChunk
{
    private readonly QueryBorrow borrow;
    private readonly Archetype? archetype;
    private readonly Chunk? chunk;
    private readonly ITrialChunk? trialChunk;

    internal QueryChunk(QueryBorrow borrow, Archetype archetype, Chunk chunk)
    {
        this.borrow = borrow;
        this.archetype = archetype;
        this.chunk = chunk;
    }

    internal QueryChunk(QueryBorrow borrow, ITrialChunk chunk)
    {
        this.borrow = borrow;
        trialChunk = chunk;
    }

    public int Count
    {
        get
        {
            borrow.RequireActive();
            return trialChunk?.Count ?? chunk!.Count;
        }
    }

    public EntityReference GetEntity(int row)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)Count, nameof(row));
        return borrow.EntityAt(trialChunk?.SlotAt(row) ?? chunk!.Read<int>(ChunkLayout.EntityColumn, row));
    }

    /// <summary>Returns false when this chunk lacks the declared optional component.</summary>
    public bool TryGetColumn<T>(out QueryColumn<T> values) where T : unmanaged
    {
        borrow.RequireActive();
        var schema = borrow.ColumnType<T>();
        if (trialChunk is not null)
        {
            var present = trialChunk.Has<T>();
            values = present ? new(borrow, trialChunk) : default;
            return present;
        }

        var column = archetype!.FindColumn(schema);
        if (column < 0)
        {
            values = default;
            return false;
        }

        values = new(borrow, chunk!, column);
        return true;
    }
}

/// <summary>Checked, by-value access to a contiguous chunk column for the lifetime of a borrow.</summary>
public readonly struct QueryColumn<T> where T : unmanaged
{
    private readonly QueryBorrow? borrow;
    private readonly Chunk? chunk;
    private readonly ITrialChunk? trialChunk;
    private readonly int column;

    internal QueryColumn(QueryBorrow borrow, Chunk chunk, int column)
    {
        this.borrow = borrow;
        this.chunk = chunk;
        this.column = column;
    }

    internal QueryColumn(QueryBorrow borrow, ITrialChunk chunk)
    {
        this.borrow = borrow;
        trialChunk = chunk;
    }

    public int Count
    {
        get
        {
            RequirePresent().RequireActive();
            return trialChunk?.Count ?? chunk!.Count;
        }
    }

    public T this[int row]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)Count, nameof(row));
            return trialChunk is null ? chunk!.Read<T>(column, row) : trialChunk.Read<T>(row);
        }
        set
        {
            RequirePresent().RequireWrite();
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)(trialChunk?.Count ?? chunk!.Count), nameof(row));
            if (trialChunk is null)
                chunk!.Write(column, row, value);
            else
                trialChunk.Write(row, value);
        }
    }

    private QueryBorrow RequirePresent() => borrow ??
        throw new InvalidOperationException("The column is absent.");
}
