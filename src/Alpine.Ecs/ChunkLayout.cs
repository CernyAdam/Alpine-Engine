namespace Alpine.Ecs;

internal sealed class ChunkLayout
{
    internal const int EntityColumn = 0;
    internal const int FirstComponentColumn = 1;

    private readonly int[] sizes;
    private readonly int[] offsets;

    internal ChunkLayout(ComponentSchema[] schemas, int budget, bool requireCapacity = true)
    {
        sizes = new int[checked(schemas.Length + FirstComponentColumn)];
        offsets = new int[sizes.Length];
        var alignments = new int[sizes.Length];
        sizes[EntityColumn] = sizeof(int);
        alignments[EntityColumn] = sizeof(int);
        long rowBytes = sizeof(int);
        var alignment = IntPtr.Size;
        for (var i = 0; i < schemas.Length; i++)
        {
            var schema = schemas[i];
            var column = i + FirstComponentColumn;
            sizes[column] = schema.Size;
            alignments[column] = schema.Alignment;
            rowBytes = checked(rowBytes + schema.Size);
            alignment = Math.Max(alignment, schema.Alignment);
        }

        // Without padding, this is the upper bound. Find the largest row count
        // whose aligned columns still fit in the budget.
        var lower = 0;
        var upper = (int)(budget / rowBytes);
        while (lower < upper)
        {
            var middle = lower + (upper - lower + 1) / 2;
            if (PlaceColumns(middle, alignments, budget))
                lower = middle;
            else
                upper = middle - 1;
        }

        if (lower == 0 && requireCapacity)
            throw new InvalidOperationException($"The component set cannot fit one row in a {budget}-byte chunk.");

        PlaceColumns(lower, alignments, budget);
        Capacity = lower;
        RowBytes = lower == 0 ? 0 : (int)rowBytes;
        Alignment = alignment;
        Budget = budget;
    }

    internal int Capacity { get; }
    internal int RowBytes { get; }
    internal int Alignment { get; }
    internal int Budget { get; }
    internal int ColumnCount => sizes.Length;

    internal int Size(int column) => sizes[column];

    internal int Offset(int column, int row) => offsets[column] + row * sizes[column];

    private bool PlaceColumns(int capacity, int[] alignments, int budget)
    {
        long end = 0;
        for (var column = 0; column < sizes.Length; column++)
        {
            var alignment = alignments[column];
            var start = checked((end + alignment - 1) & -(long)alignment);
            end = checked(start + (long)sizes[column] * capacity);
            if (end > budget)
                return false;

            offsets[column] = (int)start;
        }

        return true;
    }
}
