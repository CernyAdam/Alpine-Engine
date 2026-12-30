using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class DesktopGpuProbe(IDesktopGpuPlatform platform, string target, GpuDeviceRequest request)
{
    public string Target => target;
    public GpuDeviceRequest Request => request;
    public GpuDeviceInfo? DeviceInfo { get; private set; }
    public GpuSwapchainInfo? Swapchain { get; private set; }
    public bool DeviceCreated { get; private set; }
    public bool WindowClaimed { get; private set; }
    public bool OwnsDevice { get; private set; }
    public bool OwnsClaim { get; private set; }

    public static GpuDeviceRequest? RequestForTarget(string target) => target switch
    {
        "win-x64" => new("direct3d12", GpuShaderFormats.Dxil, DebugMode: true),
        "osx-arm64" => new("metal", GpuShaderFormats.Msl | GpuShaderFormats.MetalLib, DebugMode: true),
        _ => null
    };

    public void CreateDevice()
    {
        platform.CreateGpuDevice(request);
        DeviceCreated = OwnsDevice = true;
    }

    public void ClaimWindow(CancellationToken cancellation)
    {
        DeviceInfo = platform.ReadGpuDeviceInfo();
        if (cancellation.IsCancellationRequested)
            return;

        if (!string.Equals(DeviceInfo.Driver, request.Driver, StringComparison.Ordinal))
        {
            throw new WindowPlatformException("SDL_GetGPUDeviceDriver",
                $"Requested {request.Driver} but SDL selected {DeviceInfo.Driver ?? "an unavailable driver"}. " +
                "Clear any SDL_GPU_DRIVER override and verify driver support for this target.");
        }

        platform.ClaimWindowForGpu();
        WindowClaimed = OwnsClaim = true;
    }

    public void InspectSwapchain()
    {
        Swapchain = platform.ReadGpuSwapchainInfo();
        if (!Swapchain.ColorTargetSupported)
        {
            throw new WindowPlatformException("SDL_GetGPUSwapchainTextureFormat",
                $"Swapchain format {Swapchain.Format} is unusable as a 2D color target on {request.Driver}. " +
                "Retry with the native SDL video driver and check GPU driver and display support.");
        }
    }

    public void ReleaseWindow()
    {
        if (!OwnsClaim)
            return;
        platform.ReleaseWindowFromGpu();
        OwnsClaim = false;
    }

    public void DestroyDevice()
    {
        if (!OwnsDevice)
            return;
        platform.DestroyGpuDevice();
        OwnsDevice = false;
        // The pinned Metal and D3D12 destructors also retire any remaining claims.
        OwnsClaim = false;
    }
}
