namespace Alpine.Desktop;

internal enum FrameResourceKind
{
    VideoReference, Window, Device, WindowClaim, FrameContext, Commands, Fence, Transient, Readback,
    VertexShader, FragmentShader, Pipeline, ColorTarget, DownloadBuffer, PipelineReference,
    DepthTarget, VertexBuffer, IndexBuffer, UploadBuffer, AttachmentReference, SampledTexture, Sampler, TextureReference, InstanceBuffer
}

internal readonly record struct FrameResourceLabel(long Id, FrameResourceKind Kind, long Generation, string Owner)
{
    internal long DeviceGeneration => Kind is FrameResourceKind.VideoReference or FrameResourceKind.Window ? 0 : Generation;
}

internal readonly record struct FrameResourceCounts(FrameResourceKind Kind, long Created, long Retired, int Peak, int Outstanding);

internal sealed record DeviceResourceCounts(long Generation, FrameResourceKind Kind, long Acquired, long Retired,
    long Invalidated, long RetiredByDeviceTeardown, int Outstanding);

internal sealed class FrameResourceLedger
{
    private readonly Dictionary<long, FrameResourceLabel> outstanding = [];
    private readonly FrameResourceCounts[] counts = Enum.GetValues<FrameResourceKind>()
        .Select(kind => new FrameResourceCounts(kind, 0, 0, 0, 0)).ToArray();
    private readonly Dictionary<(long Generation, FrameResourceKind Kind), DeviceResourceCounts> devices = [];
    private readonly HashSet<long> invalidated = [];
    private readonly HashSet<FrameResourceLabel> deferred = [];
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
        var device = DeviceCounts(label);
        devices[(label.DeviceGeneration, kind)] = device with { Acquired = device.Acquired + 1, Outstanding = device.Outstanding + 1 };
        return label;
    }

    public bool CanUse(FrameResourceLabel label) =>
        outstanding.TryGetValue(label.Id, out var live) && live == label && !invalidated.Contains(label.Id);

    public void Invalidate(long generation)
    {
        foreach (var label in outstanding.Values.Where(label => label.DeviceGeneration == generation))
        {
            if (!invalidated.Add(label.Id))
                continue;
            var counter = DeviceCounts(label);
            devices[(generation, label.Kind)] = counter with { Invalidated = counter.Invalidated + 1 };
        }
    }

    // SDL accepted a release, but may still hold the object for submitted work.
    public void DeferToDeviceTeardown(FrameResourceLabel label)
    {
        if (!invalidated.Contains(label.Id) || !deferred.Add(label))
            throw new InvalidOperationException("Only a live, invalidated owner can be deferred once.");
    }

    public void DeviceDestroyed(long generation)
    {
        foreach (var label in deferred.Where(label => label.DeviceGeneration == generation).ToArray())
        {
            deferred.Remove(label);
            Retire(label, byDeviceTeardown: true);
        }
    }

    public void Release(FrameResourceLabel label, Action release, bool gpuMayStillUse = false)
    {
        release();
        if (gpuMayStillUse && invalidated.Contains(label.Id))
            DeferToDeviceTeardown(label);
        else
            Retire(label);
    }

    public void Retire(FrameResourceLabel label) => Retire(label, byDeviceTeardown: false);

    private void Retire(FrameResourceLabel label, bool byDeviceTeardown)
    {
        if (!outstanding.Remove(label.Id))
            throw new InvalidOperationException("The frame resource is already retired.");
        invalidated.Remove(label.Id);
        var device = DeviceCounts(label);
        devices[(label.DeviceGeneration, label.Kind)] = device with
        {
            Retired = device.Retired + (byDeviceTeardown ? 0 : 1),
            RetiredByDeviceTeardown = device.RetiredByDeviceTeardown + (byDeviceTeardown ? 1 : 0),
            Outstanding = device.Outstanding - 1
        };
        var counter = counts[(int)label.Kind];
        counts[(int)label.Kind] = counter with { Retired = counter.Retired + 1, Outstanding = counter.Outstanding - 1 };
    }

    private DeviceResourceCounts DeviceCounts(FrameResourceLabel label) =>
        devices.TryGetValue((label.DeviceGeneration, label.Kind), out var countsForKind)
            ? countsForKind : new(label.DeviceGeneration, label.Kind, 0, 0, 0, 0, 0);

    public DeviceResourceCounts[] ByDevice => [.. devices.Values.OrderBy(count => count.Generation).ThenBy(count => count.Kind)];

    public FrameResourceCounts[] Counts => (FrameResourceCounts[])counts.Clone();
    public FrameResourceLabel[] Outstanding => [.. outstanding.Values];
}
