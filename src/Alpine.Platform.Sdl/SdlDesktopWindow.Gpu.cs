using SDL3;

namespace Alpine.Platform.Sdl;

public sealed partial class SdlDesktopWindow : IDesktopGpuPlatform
{
    private nint gpuDevice;

    public void CreateGpuDevice(GpuDeviceRequest request)
    {
        RequireOwnerThread();
        if (window == 0 || gpuDevice != 0)
            throw new InvalidOperationException("GPU device creation requires an open desktop window and no existing device.");

        SDL.GPUShaderFormat formats = 0;
        if (request.ShaderFormats.HasFlag(GpuShaderFormats.Dxil))
            formats |= SDL.GPUShaderFormat.DXIL;
        if (request.ShaderFormats.HasFlag(GpuShaderFormats.Msl))
            formats |= SDL.GPUShaderFormat.MSL;
        if (request.ShaderFormats.HasFlag(GpuShaderFormats.MetalLib))
            formats |= SDL.GPUShaderFormat.MetalLib;

        gpuDevice = SDL.CreateGPUDevice(formats, request.DebugMode, request.Driver);
        if (gpuDevice == 0)
        {
            throw Failure("SDL_CreateGPUDevice",
                $"Could not create {request.Driver} with {request.ShaderFormats}. " +
                "Check for a compatible GPU and current OS and driver support, and clear any SDL_GPU_DRIVER override.");
        }
    }

    public GpuDeviceInfo ReadGpuDeviceInfo()
    {
        RequireOwnerThread();
        var properties = SDL.GetGPUDeviceProperties(gpuDevice);
        var adapter = properties == 0 ? null : SDL.GetStringProperty(properties, SDL.Props.GPUDeviceNameString, null!);
        return new GpuDeviceInfo(SDL.GetGPUDeviceDriver(gpuDevice), adapter,
            SDL.GetGPUShaderFormats(gpuDevice).ToString());
    }

    public void ClaimWindowForGpu()
    {
        RequireOwnerThread();
        if (!SDL.ClaimWindowForGPUDevice(gpuDevice, window))
            throw Failure("SDL_ClaimWindowForGPUDevice", "Retry from a logged-in desktop with the native SDL video driver.");
    }

    public GpuSwapchainInfo ReadGpuSwapchainInfo()
    {
        RequireOwnerThread();
        var format = SDL.GetGPUSwapchainTextureFormat(gpuDevice, window);
        var supported = format != SDL.GPUTextureFormat.Invalid && SDL.GPUTextureSupportsFormat(gpuDevice,
            format, SDL.GPUTextureType.TextureType2D, SDL.GPUTextureUsageFlags.ColorTarget);
        return new GpuSwapchainInfo(format.ToString(), supported);
    }

    public void ReleaseWindowFromGpu()
    {
        RequireOwnerThread();
        SDL.ReleaseWindowFromGPUDevice(gpuDevice, window);
    }

    public void DestroyGpuDevice()
    {
        RequireOwnerThread();
        SDL.DestroyGPUDevice(gpuDevice);
        gpuDevice = 0;
    }
}
