using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Alpine.Ecs;

internal sealed unsafe class Chunk : SafeHandle
{
    private readonly ChunkLayout layout;

    internal Chunk(ChunkLayout layout) : base(IntPtr.Zero, ownsHandle: true)
    {
        this.layout = layout;
        var buffer = NativeMemory.AlignedAlloc((nuint)layout.Budget, (nuint)layout.Alignment);
        SetHandle((nint)buffer);
    }

    public override bool IsInvalid => handle == IntPtr.Zero;
    internal int Count { get; set; }
    internal bool IsFull => Count == layout.Capacity;

    internal T Read<T>(int column, int row) where T : unmanaged
    {
        var value = Unsafe.Read<T>(Cell(column, row));
        GC.KeepAlive(this);
        return value;
    }

    internal void Write<T>(int column, int row, T value) where T : unmanaged
    {
        Unsafe.Write(Cell(column, row), value);
        GC.KeepAlive(this);
    }

    internal void CopyTo(int column, int row, Chunk destination, int destinationColumn, int destinationRow)
    {
        var size = layout.Size(column);
        new ReadOnlySpan<byte>(Cell(column, row), size)
            .CopyTo(new Span<byte>(destination.Cell(destinationColumn, destinationRow), size));
        GC.KeepAlive(destination);
        GC.KeepAlive(this);
    }

    internal void ClearRow(int row)
    {
        for (var column = 0; column < layout.ColumnCount; column++)
            new Span<byte>(Cell(column, row), layout.Size(column)).Clear();

        GC.KeepAlive(this);
    }

    private byte* Cell(int column, int row) => (byte*)handle + layout.Offset(column, row);

    protected override bool ReleaseHandle()
    {
        NativeMemory.AlignedFree((void*)handle);
        return true;
    }
}

internal sealed class ChunkAllocator
{
    internal long Allocations { get; private set; }
    internal long Releases { get; private set; }

    internal Chunk Allocate(ChunkLayout layout)
    {
        var chunk = new Chunk(layout);
        Allocations++;
        return chunk;
    }

    internal void Release(Chunk chunk)
    {
        chunk.Dispose();
        Releases++;
    }
}
