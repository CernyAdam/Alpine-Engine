using System.Runtime.ExceptionServices;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class DesktopClearRenderer(
    IDesktopFramePlatform platform, TimeProvider time, int? frameLimit,
    Action<DesktopClearRenderer.FrameContext, GpuCommands>? recordWork = null, DesktopTriangleProbe? triangle = null,
    DesktopCubeProbe? cube = null, MaterialSession? material = null)
{
    private const int FramesInFlight = 3;
    private static long nextDeviceGeneration;
    internal static readonly GpuClearColor ClearColor = new(0.06f, 0.48f, 0.36f, 1f);
    private readonly FrameResourceLedger ledger = new();
    private readonly Dictionary<FrameResourceKind, FrameResourceLabel> sessionResources = [];
    private readonly FrameContext[] contexts = new FrameContext[FramesInFlight];
    private readonly Queue<FrameContext> pending = new(FramesInFlight);
    private int nextContext;
    private bool surfaceDirty = true;
    private bool restorePending;

    internal FrameResourceLedger Ledger => ledger;
    internal long DeviceGeneration => sessionResources[FrameResourceKind.Device].Generation;

    public DesktopTriangleProbe? Triangle => triangle;
    public DesktopCubeProbe? Cube => cube;
    public MaterialSession? Material => material;
    public int? FrameLimit => frameLimit;
    public long Attempts { get; private set; }
    public long Presented { get; private set; }
    public long SkippedMinimized { get; private set; }
    public long SkippedZeroSize { get; private set; }
    public long SkippedSuspended { get; private set; }
    public long SkippedNoDrawable { get; private set; }
    public long Skipped => SkippedMinimized + SkippedZeroSize + SkippedSuspended + SkippedNoDrawable;
    public long ResizeEvents { get; private set; }
    public long MinimizeEvents { get; private set; }
    public long RestoreEvents { get; private set; }
    public long RestoredPresentations { get; private set; }
    public long SurfaceRefreshes { get; private set; }
    public GpuDrawable? RefreshedSize { get; private set; }
    public GpuDrawable? PresentedSize { get; private set; }
    public int ReuseWaits { get; private set; }
    public int DrainWaits { get; private set; }
    public int IdleWaits { get; private set; }
    public double WaitMilliseconds { get; private set; }
    public bool BackOff { get; private set; }
    public FrameResourceCounts[] ResourceCounts => ledger.Counts;
    public FrameResourceLabel[] Outstanding => ledger.Outstanding;

    public void Register(FrameResourceKind kind)
    {
        var generation = kind == FrameResourceKind.Device ? Interlocked.Increment(ref nextDeviceGeneration) : 1;
        sessionResources.Add(kind, ledger.Create(kind, generation, "desktop"));
    }

    public void Retire(FrameResourceKind kind)
    {
        if (sessionResources.Remove(kind, out var label))
            ledger.Retire(label);
    }

    public void Start()
    {
        platform.SetFramesInFlight(FramesInFlight);
        for (var index = 0; index < contexts.Length; index++)
            contexts[index] = new FrameContext(ledger, index);
    }

    public void WindowChanged(WindowEvent change)
    {
        switch (change)
        {
            case WindowEvent.Resized or WindowEvent.PixelSizeChanged or WindowEvent.DisplayChanged or WindowEvent.DisplayScaleChanged:
                ResizeEvents++;
                break;
            case WindowEvent.Minimized:
                MinimizeEvents++;
                break;
            case WindowEvent.Restored or WindowEvent.Maximized:
                RestoreEvents++;
                restorePending = true;
                break;
            case WindowEvent.Suspended or WindowEvent.Resumed:
                break;
            default:
                return;
        }

        cube?.InvalidateViewport();
        surfaceDirty = true;
        BackOff = false;
    }

    public void Render(WindowState state, bool suspended, Func<WindowState> readSurface, Action refreshFormat,
        CancellationToken cancellation, Action<Exception> finishFailed)
    {
        while (pending.TryPeek(out var oldest) && oldest.Fence is { } fence && platform.IsComplete(fence))
        {
            pending.Dequeue();
            oldest.Retire(platform, safeToRelease: true);
        }

        if (cancellation.IsCancellationRequested)
            return;

        if (surfaceDirty && !suspended && HasSurface(state))
            state = readSurface();
        if (suspended || !HasSurface(state))
        {
            if (!surfaceDirty)
                cube?.InvalidateViewport();
            Attempts++;
            if (suspended)
                SkippedSuspended++;
            else if (state.Minimized)
                SkippedMinimized++;
            else
                SkippedZeroSize++;
            surfaceDirty = true;
            BackOff = true;
            return;
        }

        // The circular slot can still be in use only when every slot is pending.
        if (pending.Count == contexts.Length)
        {
            ReuseWaits++;
            var oldest = pending.Peek();
            WaitFor(oldest);
            pending.Dequeue();
            oldest.Retire(platform, safeToRelease: true);
            if (cancellation.IsCancellationRequested)
                return;
        }

        if (surfaceDirty)
        {
            refreshFormat();
            RefreshedSize = new((uint)state.DrawableWidth, (uint)state.DrawableHeight);
            SurfaceRefreshes++;
            surfaceDirty = false;
            if (cancellation.IsCancellationRequested)
                return;
        }

        triangle?.BeforeFrame();
        Attempts++;
        var commands = platform.AcquireCommands();
        var context = contexts[nextContext];
        var commandLabel = context.Begin();
        GpuDrawable? acquired = null;
        ExceptionDispatchInfo? failure = null;
        try
        {
            if (material is not null)
            {
                material.Record(context, commands, new(Attempts, DeviceGeneration), out acquired);
            }
            else if (cube is not null)
            {
                cube.Record(context, commands, state, new(Attempts, DeviceGeneration), out acquired);
            }
            else if (triangle is null)
            {
                platform.RecordSwapchainClear(commands, ClearColor, out acquired);
                recordWork?.Invoke(context, commands);
            }
            else
            {
                triangle.Record(context, commands, new(Attempts, DeviceGeneration),
                    out acquired);
            }
        }
        catch (Exception exception)
        {
            failure = ExceptionDispatchInfo.Capture(exception);
        }

        try
        {
            // SDL requires submission once a texture is acquired. Work recorded without
            // a drawable also needs a fence. An empty buffer can be cancelled.
            if (acquired.HasValue || (recordWork is not null && failure is null))
            {
                nextContext = (nextContext + 1) % contexts.Length;
                pending.Enqueue(context);
                context.SetFence(platform.Submit(commands), readbacksValid: failure is null);
                if (failure is null)
                {
                    triangle?.AfterSubmit();
                    material?.AfterSubmit();
                }
            }
            else
            {
                try
                {
                    platform.Cancel(commands);
                }
                catch
                {
                    nextContext = (nextContext + 1) % contexts.Length;
                    pending.Enqueue(context);
                    throw;
                }
                context.Retire(platform, safeToRelease: true);
            }
        }
        catch (Exception exception) when (failure is not null)
        {
            finishFailed(exception);
        }
        finally
        {
            ledger.Retire(commandLabel);
        }
        failure?.Throw();

        BackOff = !acquired.HasValue || !acquired.Value.HasArea;
        if (BackOff)
        {
            if (acquired.HasValue)
                SkippedZeroSize++;
            else
                SkippedNoDrawable++;
            // SDL can observe a lost drawable before a corresponding window event.
            cube?.InvalidateViewport();
            surfaceDirty = true;
            return;
        }

        Presented++;
        PresentedSize = acquired;
        if (restorePending)
        {
            RestoredPresentations++;
            restorePending = false;
        }
    }

    public void Drain(Action<Exception> cleanupFailed)
    {
        material?.BeginClose();
        ExceptionDispatchInfo? failure = null;
        var deviceIdle = false;
        while (pending.TryDequeue(out var context))
        {
            var safeToRelease = deviceIdle;
            var allowReadbacks = true;
            if ((triangle is not null || cube is not null || material is not null) &&
                (triangle?.TimedOut == true || cube?.TimedOut == true || material?.TimedOut == true || !context.Fence.HasValue))
            {
                // SDL defers destruction of the GPU allocations referenced by its commands.
                // With no confirmed fence, drop the CPU readback and hand the native owners back to SDL.
                safeToRelease = true;
                allowReadbacks = false;
            }
            if (!safeToRelease)
            {
                try
                {
                    if (context.Fence is not { } fence)
                        WaitForIdle();
                    else if (!platform.IsComplete(fence))
                    {
                        DrainWaits++;
                        WaitFor(context);
                    }
                    safeToRelease = true;
                }
                catch (Exception exception)
                {
                    Record(exception);
                    if (triangle is not null || cube is not null || material is not null)
                    {
                        safeToRelease = true;
                        allowReadbacks = false;
                    }
                    else if (context.Fence.HasValue)
                    {
                        try
                        {
                            WaitForIdle();
                            safeToRelease = true;
                        }
                        catch (Exception idleFailure)
                        {
                            Record(idleFailure);
                        }
                    }
                }
            }

            context.Retire(platform, safeToRelease, Record, allowReadbacks);
        }

        foreach (var context in contexts)
            ledger.Retire(context.Label);
        failure?.Throw();

        void WaitForIdle()
        {
            IdleWaits++;
            var start = time.GetTimestamp();
            try
            {
                platform.WaitForIdle();
                deviceIdle = true;
            }
            finally
            {
                WaitMilliseconds += time.GetElapsedTime(start).TotalMilliseconds;
            }
        }

        void Record(Exception exception)
        {
            failure ??= ExceptionDispatchInfo.Capture(exception);
            cleanupFailed(exception);
        }
    }

    public static bool HasSurface(WindowState state) =>
        !state.Minimized && state.DrawableWidth > 0 && state.DrawableHeight > 0;

    private void WaitFor(FrameContext context)
    {
        var start = time.GetTimestamp();
        try
        {
            if (cube is not null)
                cube.WaitForFence(platform, context.Fence!.Value, time, start);
            else if (material is not null)
                material.WaitForFence(platform, context.Fence!.Value, time, start);
            else if (triangle is not null)
                triangle.WaitForFence(platform, context.Fence!.Value, time, start);
            else
                platform.WaitForFence(context.Fence!.Value);
        }
        finally
        {
            context.FenceWaitMilliseconds = time.GetElapsedTime(start).TotalMilliseconds;
            WaitMilliseconds += context.FenceWaitMilliseconds;
        }
    }

    internal sealed class FrameContext(FrameResourceLedger ledger, int slot)
    {
        private readonly string owner = $"frameContext[{slot}]";
        private readonly List<(FrameResourceLabel Label, Action Release)> transients = [];
        private readonly List<Action<bool>> completions = [];
        private readonly List<(FrameResourceLabel Label, Action<bool> Finish)> readbacks = [];
        private long generation;
        private FrameResourceLabel fenceLabel;
        private bool readbacksValid;

        public FrameResourceLabel Label { get; } = ledger.Create(FrameResourceKind.FrameContext, 1, $"frameContext[{slot}]");
        public GpuFence? Fence { get; private set; }

        public double FenceWaitMilliseconds { get; set; }

        public FrameResourceLabel Begin()
        {
            FenceWaitMilliseconds = 0;
            return ledger.Create(FrameResourceKind.Commands, ++generation, owner);
        }

        public void TrackTransient(Action release, FrameResourceKind kind = FrameResourceKind.Transient) =>
            transients.Add((ledger.Create(kind, generation, owner), release));

        public void TrackCompletion(Action<bool> finish) => completions.Add(finish);

        public void TrackReadback(Action<bool> finish) =>
            readbacks.Add((ledger.Create(FrameResourceKind.Readback, generation, owner), finish));

        public void SetFence(GpuFence fence, bool readbacksValid)
        {
            Fence = fence;
            fenceLabel = ledger.Create(FrameResourceKind.Fence, generation, owner);
            this.readbacksValid = readbacksValid;
        }

        public void Retire(IDesktopFramePlatform platform, bool safeToRelease, Action<Exception>? cleanupFailed = null,
            bool allowReadbacks = true)
        {
            ExceptionDispatchInfo? failure = null;
            if (safeToRelease)
            {
                var completed = Fence.HasValue && readbacksValid && allowReadbacks;
                foreach (var finish in completions)
                {
                    try
                    {
                        finish(completed);
                    }
                    catch (Exception exception)
                    {
                        Record(exception);
                    }
                }
                completions.Clear();
                foreach (var (label, finish) in readbacks)
                {
                    try
                    {
                        finish(readbacksValid && allowReadbacks);
                    }
                    catch (Exception exception)
                    {
                        Record(exception);
                    }
                    finally
                    {
                        ledger.Retire(label);
                    }
                }
                foreach (var (label, release) in transients)
                    Release(label, release);
                readbacks.Clear();
                transients.Clear();
            }

            if (Fence is { } fence)
            {
                Fence = null;
                try
                {
                    platform.ReleaseFence(fence);
                    ledger.Retire(fenceLabel);
                }
                catch (Exception exception)
                {
                    Record(exception);
                }
            }
            readbacksValid = false;
            failure?.Throw();

            void Release(FrameResourceLabel label, Action release)
            {
                try
                {
                    release();
                    ledger.Retire(label);
                }
                catch (Exception exception)
                {
                    Record(exception);
                }
            }

            void Record(Exception exception)
            {
                if (cleanupFailed is not null)
                    cleanupFailed(exception);
                else
                    failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }
    }
}
