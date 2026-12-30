using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal readonly record struct TriangleShaderId(string Sha256, GpuShaderFormats Format, string Entry)
{
    public static TriangleShaderId From(TriangleShaderArtifact artifact) =>
        new(artifact.Sha256, artifact.Shader.Format, artifact.Shader.Entry);
}

internal readonly record struct TrianglePipelineKey(TriangleShaderId Vertex, TriangleShaderId Fragment,
    GpuTrianglePipelineState State);
internal readonly record struct TrianglePipelineId(long DeviceGeneration, long Serial);
internal sealed record TrianglePipelineRetirement(TrianglePipelineId Pipeline, long? LastReferencingFrame);
internal sealed record TrianglePipelineCacheCounts(int Creations, int Hits, int Retirements, int Live);

// One cache per device session, used on the window thread. The live selection and each recorded frame
// hold references independently. An entry with no references has no reason to keep its native owners.
internal sealed class TrianglePipelineCache(IDesktopTrianglePlatform platform, FrameResourceLedger ledger, long generation)
{
    private readonly Dictionary<TrianglePipelineKey, Entry> entries = [];
    private readonly List<TrianglePipelineRetirement> retirements = [];
    private int creations;
    private int hits;

    public TrianglePipelineCacheCounts Counts => new(creations, hits, retirements.Count, entries.Count);
    public TrianglePipelineRetirement[] Retirements => [.. retirements];

    public Entry Acquire(TriangleShaderSet shaders, GpuTrianglePipelineState state)
    {
        var key = new TrianglePipelineKey(TriangleShaderId.From(shaders.Vertex), TriangleShaderId.From(shaders.Fragment), state);
        if (entries.TryGetValue(key, out var existing))
        {
            hits++;
            existing.References++;
            return existing;
        }

        var vertex = Create(FrameResourceKind.VertexShader, () => platform.CreateTriangleShader(shaders.Vertex.Shader));
        try
        {
            var fragment = Create(FrameResourceKind.FragmentShader, () => platform.CreateTriangleShader(shaders.Fragment.Shader));
            try
            {
                var pipeline = Create(FrameResourceKind.Pipeline,
                    () => platform.CreateTrianglePipeline(vertex.Handle, fragment.Handle, state));
                var entry = new Entry(key, new(generation, pipeline.Label.Id), pipeline, vertex, fragment);
                entries.Add(key, entry);
                creations++;
                return entry;
            }
            catch
            {
                ReleaseOwner(fragment, platform.ReleaseTriangleShader);
                throw;
            }
        }
        catch
        {
            ReleaseOwner(vertex, platform.ReleaseTriangleShader);
            throw;
        }
    }

    public void TrackFrame(Entry entry, DesktopClearRenderer.FrameContext context, TriangleFrameId frame)
    {
        if (frame.DeviceGeneration != generation || !entries.TryGetValue(entry.Key, out var owned) || owned != entry)
            throw new InvalidOperationException("The triangle pipeline does not belong to this device generation.");
        context.TrackTransient(() => Release(entry), FrameResourceKind.PipelineReference);
        entry.References++;
        entry.LastReferencingFrame = frame.FrameId;
    }

    public void Release(Entry entry)
    {
        if (--entry.References != 0)
            return;

        entries.Remove(entry.Key);
        try
        {
            ReleaseOwner(entry.Pipeline, platform.ReleaseTrianglePipeline);
        }
        finally
        {
            try
            {
                ReleaseOwner(entry.Fragment, platform.ReleaseTriangleShader);
            }
            finally
            {
                ReleaseOwner(entry.Vertex, platform.ReleaseTriangleShader);
            }
        }
        retirements.Add(new(entry.Id, entry.LastReferencingFrame));
    }

    private Owner Create(FrameResourceKind kind, Func<nint> create)
    {
        var handle = create();
        return new(handle, ledger.Create(kind, generation, "trianglePipelineCache"));
    }

    private void ReleaseOwner(Owner owner, Action<nint> release)
    {
        release(owner.Handle);
        ledger.Retire(owner.Label);
    }

    internal readonly record struct Owner(nint Handle, FrameResourceLabel Label);

    internal sealed class Entry(TrianglePipelineKey key, TrianglePipelineId id, Owner pipeline, Owner vertex, Owner fragment)
    {
        public TrianglePipelineKey Key { get; } = key;
        public TrianglePipelineId Id { get; } = id;
        public nint Handle => Pipeline.Handle;
        public Owner Pipeline { get; } = pipeline;
        public Owner Vertex { get; } = vertex;
        public Owner Fragment { get; } = fragment;
        public int References { get; set; } = 1;
        public long? LastReferencingFrame { get; set; }
    }
}

internal sealed class TrianglePipelineSelection(TrianglePipelineCache cache, TriangleShaderSet initial) : IDisposable
{
    public TrianglePipelineCache.Entry Active { get; private set; } = cache.Acquire(initial, GpuTrianglePipelineState.Default);

    // Called at a frame boundary after the previous submission has attached its pipeline reference.
    public TriangleReplacement Replace(Func<TriangleShaderSet> load)
    {
        var previous = Active;
        TrianglePipelineCache.Entry candidate;
        try
        {
            candidate = cache.Acquire(load(), previous.Key.State);
        }
        catch (WindowPlatformException error)
        {
            return new(false, previous.Id, Active.Id, error.Operation, error.Message);
        }

        Active = candidate;
        cache.Release(previous);
        return new(true, previous.Id, candidate.Id, null, null);
    }

    public void Dispose() => cache.Release(Active);
}

internal sealed record TriangleReplacement(bool Accepted, TrianglePipelineId Previous, TrianglePipelineId Active,
    string? Operation, string? Error);
