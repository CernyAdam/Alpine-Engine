namespace Alpine.Platform.Sdl;

public interface IDesktopGpuPlatform
{
    void CreateGpuDevice(GpuDeviceRequest request);
    GpuDeviceInfo ReadGpuDeviceInfo();
    void ClaimWindowForGpu();
    GpuSwapchainInfo ReadGpuSwapchainInfo();
    void ReleaseWindowFromGpu();
    void DestroyGpuDevice();
}

[Flags]
public enum GpuShaderFormats { None = 0, Dxil = 1, Msl = 2, MetalLib = 4 }

public sealed record GpuDeviceRequest(string Driver, GpuShaderFormats ShaderFormats, bool DebugMode);
public sealed record GpuDeviceInfo(string? Driver, string? Adapter, string ShaderFormats);
public sealed record GpuSwapchainInfo(string Format, bool ColorTargetSupported);
