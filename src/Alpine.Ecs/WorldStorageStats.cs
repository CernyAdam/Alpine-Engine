namespace Alpine.Ecs;

public readonly record struct WorldStorageStats(
    int LiveEntities,
    int Archetypes,
    long LiveChunks,
    long RowCapacity,
    long OccupiedBytes,
    long ReservedChunkBytes,
    long ChunkAllocations,
    long ChunkReleases,
    int RetiredSlots,
    int ColdBuffers,
    int ColdBytes,
    long ColdBufferAllocations,
    long ColdBufferReleases);
