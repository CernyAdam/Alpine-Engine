using SDL3;

namespace Alpine.Platform.Sdl;

public sealed partial class SdlDesktopWindow : IDesktopFramePlatform
{
    public void SetFramesInFlight(int count)
    {
        RequireOwnerThread();
        if (!SDL.SetGPUAllowedFramesInFlight(gpuDevice, checked((uint)count)))
            throw Failure("SDL_SetGPUAllowedFramesInFlight");
    }

    public GpuCommands AcquireCommands()
    {
        RequireOwnerThread();
        var commands = SDL.AcquireGPUCommandBuffer(gpuDevice);
        return commands != 0 ? new(commands) : throw Failure("SDL_AcquireGPUCommandBuffer");
    }

    public void RecordSwapchainClear(GpuCommands commands, GpuClearColor color, out GpuDrawable? acquired)
    {
        RequireOwnerThread();
        acquired = AcquireSwapchain(commands, out var texture);
        if (acquired is { HasArea: true })
            SDL.EndGPURenderPass(BeginClearPass(commands, texture, color));
    }

    private GpuDrawable? AcquireSwapchain(GpuCommands commands, out nint texture)
    {
        if (!SDL.AcquireGPUSwapchainTexture(commands.Handle, window, out texture, out var width, out var height))
            throw Failure("SDL_AcquireGPUSwapchainTexture");
        return texture == 0 ? null : new GpuDrawable(width, height);
    }

    private static nint BeginClearPass(GpuCommands commands, nint texture, GpuClearColor color)
    {
        ReadOnlySpan<SDL.GPUColorTargetInfo> targets = stackalloc SDL.GPUColorTargetInfo[]
        {
            new()
            {
                Texture = texture,
                ClearColor = new SDL.FColor { R = color.Red, G = color.Green, B = color.Blue, A = color.Alpha },
                LoadOp = SDL.GPULoadOp.Clear,
                StoreOp = SDL.GPUStoreOp.Store
            }
        };
        var pass = SDL.BeginGPURenderPass(commands.Handle, targets, 1, 0);
        if (pass == 0)
            throw Failure("SDL_BeginGPURenderPass");
        return pass;
    }

    public GpuFence Submit(GpuCommands commands)
    {
        RequireOwnerThread();
        var fence = SDL.SubmitGPUCommandBufferAndAcquireFence(commands.Handle);
        return fence != 0 ? new(fence) : throw Failure("SDL_SubmitGPUCommandBufferAndAcquireFence");
    }

    public void Cancel(GpuCommands commands)
    {
        RequireOwnerThread();
        if (!SDL.CancelGPUCommandBuffer(commands.Handle))
            throw Failure("SDL_CancelGPUCommandBuffer");
    }

    public bool IsComplete(GpuFence fence)
    {
        RequireOwnerThread();
        return SDL.QueryGPUFence(gpuDevice, fence.Handle);
    }

    public void WaitForFence(GpuFence fence)
    {
        RequireOwnerThread();
        ReadOnlySpan<nint> fences = stackalloc nint[] { fence.Handle };
        if (!SDL.WaitForGPUFences(gpuDevice, true, fences, 1))
            throw Failure("SDL_WaitForGPUFences");
    }

    public void WaitForIdle()
    {
        RequireOwnerThread();
        if (!SDL.WaitForGPUIdle(gpuDevice))
            throw Failure("SDL_WaitForGPUIdle");
    }

    public void ReleaseFence(GpuFence fence)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUFence(gpuDevice, fence.Handle);
    }
}
