namespace Alpine.Runtime;

// The session gate makes view acquisition atomic with the completed tick and event journal.
internal sealed class WorldViewRing<T>(object gate) where T : class
{
    private readonly Slot[] slots = [new(), new(), new()];
    private Slot? previous;
    private Slot? latest;
    private int writer;
    private bool closed;
    private int leases;

    internal long Skipped { get; private set; }
    internal int LeaseCount => leases;
    internal bool CanWrite => slots[writer].Pins == 0;

    internal void Publish(T? sample)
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

    internal Lease? Acquire()
    {
        if (latest is null)
            return null;

        var lease = new Lease(this, latest, previous);
        leases++;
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

    internal void WaitForDrain()
    {
        lock (gate)
            while (leases != 0)
                Monitor.Wait(gate);
    }

    private void Release(Slot slot)
    {
        if (--slot.Pins == 0 && closed)
            slot.Sample = null;
    }

    internal sealed class Slot
    {
        internal T? Sample;
        internal int Pins;
    }

    internal sealed class Lease(WorldViewRing<T> ring, Slot latest, Slot? previous) : IDisposable
    {
        private bool disposed;

        public T Latest => Read(latest)!;
        public T? Previous => Read(previous);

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
                if (--ring.leases == 0 && ring.closed)
                    Monitor.PulseAll(ring.Gate);
            }
        }

        private T? Read(Slot? slot)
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
