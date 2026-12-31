namespace Alpine.Runtime;

// The session gate makes view acquisition atomic with the completed tick and event journal.
internal sealed class WorldViewRing(object gate)
{
    private readonly Slot[] slots = [new(), new(), new()];
    private Slot? previous;
    private Slot? latest;
    private int writer;
    private bool closed;

    internal long Skipped { get; private set; }
    internal bool CanWrite => slots[writer].Pins == 0;

    internal void Publish(WorldViewSample? sample)
    {
        if (sample is null)
        {
            Skipped++;
            return;
        }

        var slot = slots[writer];
        slot.Sample = sample;
        previous = latest;
        latest = slot;
        writer = (writer + 1) % slots.Length;
    }

    internal IViewLease? Acquire()
    {
        if (latest is null)
            return null;

        var lease = new Lease(this, latest, previous);
        latest.Pins++;
        if (previous is not null)
            previous.Pins++;
        return lease;
    }

    internal void Close()
    {
        closed = true;
        latest = previous = null;
        foreach (var slot in slots)
            if (slot.Pins == 0)
                slot.Sample = null;
    }

    private void Release(Slot slot)
    {
        if (--slot.Pins == 0 && closed)
            slot.Sample = null;
    }

    private sealed class Slot
    {
        internal WorldViewSample? Sample;
        internal int Pins;
    }

    private sealed class Lease(WorldViewRing ring, Slot latest, Slot? previous) : IViewLease
    {
        private bool disposed;

        public WorldViewSample Latest => Read(latest)!;
        public WorldViewSample? Previous => Read(previous);

        public void Dispose()
        {
            lock (ring.Gate)
            {
                if (disposed)
                    return;
                disposed = true;
                ring.Release(latest);
                if (previous is not null)
                    ring.Release(previous);
            }
        }

        private WorldViewSample? Read(Slot? slot)
        {
            lock (ring.Gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                return slot?.Sample;
            }
        }
    }

    private object Gate => gate;
}
