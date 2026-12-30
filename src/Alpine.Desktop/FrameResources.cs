namespace Alpine.Desktop;

internal enum FrameResourceKind
{
    VideoReference, Window, Device, WindowClaim, FrameContext, Commands, Fence, Transient, Readback,
    VertexShader, FragmentShader, Pipeline, ColorTarget, DownloadBuffer, PipelineReference,
    DepthTarget, VertexBuffer, IndexBuffer, UploadBuffer, AttachmentReference, SampledTexture, Sampler, TextureReference, InstanceBuffer
}

internal readonly record struct FrameResourceLabel(long Id, FrameResourceKind Kind, long Generation, string Owner);
internal readonly record struct FrameResourceCounts(FrameResourceKind Kind, long Created, long Retired, int Peak, int Outstanding);

internal sealed class FrameResourceLedger
{
    private readonly Dictionary<long, FrameResourceLabel> outstanding = [];
    private readonly FrameResourceCounts[] counts = Enum.GetValues<FrameResourceKind>()
        .Select(kind => new FrameResourceCounts(kind, 0, 0, 0, 0)).ToArray();
    private long nextId;

    public FrameResourceLabel Create(FrameResourceKind kind, long generation, string owner)
    {
        var label = new FrameResourceLabel(++nextId, kind, generation, owner);
        outstanding.Add(label.Id, label);
        var counter = counts[(int)kind];
        counts[(int)kind] = counter with
        {
            Created = counter.Created + 1,
            Outstanding = counter.Outstanding + 1,
            Peak = Math.Max(counter.Peak, counter.Outstanding + 1)
        };
        return label;
    }

    public void Retire(FrameResourceLabel label)
    {
        if (!outstanding.Remove(label.Id))
            throw new InvalidOperationException("The frame resource is already retired.");
        var counter = counts[(int)label.Kind];
        counts[(int)label.Kind] = counter with { Retired = counter.Retired + 1, Outstanding = counter.Outstanding - 1 };
    }

    public FrameResourceCounts[] Counts => (FrameResourceCounts[])counts.Clone();
    public FrameResourceLabel[] Outstanding => [.. outstanding.Values];
}
