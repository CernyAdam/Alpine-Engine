namespace Alpine.Ecs;

// Internal comparison seam. The World still owns public identities, borrows, metadata and command playback.
internal interface ITrialStorage : IDisposable
{
    void Create(int slot);
    void Destroy(int slot);
    bool TryGet<T>(int slot, out T value) where T : unmanaged;
    bool Set<T>(int slot, T value) where T : unmanaged;
    bool Remove(int slot, Type type);
    ComponentSchema[] GetSignature(int slot, ComponentRegistry registry);
    Func<IEnumerable<ITrialChunk>> CreateQuery(ComponentSchema[] required, ComponentSchema[] excluded);
}

internal interface ITrialChunk
{
    int Count { get; }
    int SlotAt(int row);
    bool Has<T>() where T : unmanaged;
    T Read<T>(int row) where T : unmanaged;
    void Write<T>(int row, T value) where T : unmanaged;
}
