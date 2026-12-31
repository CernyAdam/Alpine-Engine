namespace Alpine.Ecs;

internal sealed class Archetype(ComponentSchema[] signature, ChunkLayout layout, ChunkAllocator allocator)
{
    private readonly List<Chunk> chunks = [];
    // Toggling a component always leads to the same signature in this archetype.
    internal Dictionary<ComponentSchema, Archetype> Transitions { get; } = [];

    internal ComponentSchema[] Signature { get; } = signature;
    internal int Count { get; private set; }
    internal int ChunkCount => chunks.Count;
    internal int ChunkCapacity => layout.Capacity;
    internal int RowBytes => layout.RowBytes;

    internal Chunk GetChunk(int index) => chunks[index];

    internal int FindColumn(ComponentSchema schema)
    {
        // The layout reserves column zero for the slot index.
        for (var i = 0; i < Signature.Length; i++)
            if (Signature[i] == schema)
                return i + ChunkLayout.FirstComponentColumn;

        return -1;
    }

    internal (int Chunk, int Row) Add(int index)
    {
        if (chunks.Count == 0 || chunks[^1].IsFull)
        {
            chunks.EnsureCapacity(checked(chunks.Count + 1));
            chunks.Add(allocator.Allocate(layout));
        }

        var chunk = chunks[^1];
        var row = chunk.Count;
        chunk.Write(ChunkLayout.EntityColumn, row, index);
        chunk.Count++;
        Count++;
        return (chunks.Count - 1, row);
    }

    internal T Read<T>(int chunk, int row, int column) where T : unmanaged => chunks[chunk].Read<T>(column, row);

    internal void Write<T>(int chunk, int row, int column, T value) where T : unmanaged =>
        chunks[chunk].Write(column, row, value);

    internal void CopySharedTo(int chunk, int row, Archetype destination, int destinationChunk, int destinationRow)
    {
        for (var i = 0; i < Signature.Length; i++)
        {
            var destinationColumn = destination.FindColumn(Signature[i]);
            if (destinationColumn >= 0)
                chunks[chunk].CopyTo(i + ChunkLayout.FirstComponentColumn, row,
                    destination.chunks[destinationChunk], destinationColumn, destinationRow);
        }
    }

    internal int Remove(int chunk, int row)
    {
        var last = chunks[^1];
        var lastRow = last.Count - 1;
        var movedIndex = -1;
        if (chunk != chunks.Count - 1 || row != lastRow)
        {
            movedIndex = last.Read<int>(ChunkLayout.EntityColumn, lastRow);
            for (var column = 0; column < layout.ColumnCount; column++)
                last.CopyTo(column, lastRow, chunks[chunk], column, row);
        }

        last.ClearRow(lastRow);
        last.Count--;
        Count--;
        if (last.Count == 0)
        {
            allocator.Release(last);
            chunks.RemoveAt(chunks.Count - 1);
        }

        return movedIndex;
    }

    internal void ReleaseChunks()
    {
        foreach (var chunk in chunks)
            allocator.Release(chunk);

        chunks.Clear();
        Transitions.Clear();
        Count = 0;
    }
}
