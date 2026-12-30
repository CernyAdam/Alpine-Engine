namespace Alpine.Platform.Sdl;

public interface IDesktopFramePlatform
{
    void SetFramesInFlight(int count);
    GpuCommands AcquireCommands();

    // Set acquired as soon as SDL returns a texture, even if recording later fails.
    // A null result on normal return means SDL succeeded without a drawable.
    void RecordSwapchainClear(GpuCommands commands, GpuClearColor color, out GpuDrawable? acquired);

    // Both operations consume the command buffer, including on failure.
    GpuFence Submit(GpuCommands commands);
    void Cancel(GpuCommands commands);
    bool IsComplete(GpuFence fence);
    void WaitForFence(GpuFence fence);
    void WaitForIdle();
    void ReleaseFence(GpuFence fence);
}

public readonly struct GpuCommands
{
    internal GpuCommands(nint handle) => Handle = handle;
    internal nint Handle { get; }
}

public readonly struct GpuFence
{
    internal GpuFence(nint handle) => Handle = handle;
    internal nint Handle { get; }
}

public readonly record struct GpuDrawable(uint Width, uint Height)
{
    public bool HasArea => Width > 0 && Height > 0;
}

public readonly record struct GpuClearColor(float Red, float Green, float Blue, float Alpha);
