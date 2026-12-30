using System.Runtime.InteropServices;
using SDL3;

namespace Alpine.Platform.Sdl;

public sealed partial class SdlDesktopWindow : IDesktopTrianglePlatform
{
    private const SDL.GPUTextureFormat TriangleFormat = SDL.GPUTextureFormat.B8G8R8A8Unorm;

    public nint CreateTriangleShader(GpuTriangleShader shader)
    {
        RequireOwnerThread();
        var format = shader.Format switch
        {
            GpuShaderFormats.Dxil => SDL.GPUShaderFormat.DXIL,
            GpuShaderFormats.Msl => SDL.GPUShaderFormat.MSL,
            _ => throw new ArgumentOutOfRangeException(nameof(shader), shader.Format, "Unsupported triangle shader format.")
        };
        if ((SDL.GetGPUShaderFormats(gpuDevice) & format) == 0)
            throw new WindowPlatformException("SDL_GetGPUShaderFormats", $"The selected GPU does not support {format}.");

        var info = new SDL.GPUShaderCreateInfo
        {
            Format = format,
            Stage = shader.Fragment ? SDL.GPUShaderStage.Fragment : SDL.GPUShaderStage.Vertex,
            NumUniformBuffers = shader.UniformBuffers, NumSamplers = shader.Samplers
        };
        var handle = SDL.CreateGPUShader(gpuDevice, in info, shader.Code, shader.Entry);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUShader",
            $"Could not load {shader.Entry} ({format}, {info.Stage}, {info.NumUniformBuffers} uniform buffers).");
    }

    public nint CreateTrianglePipeline(nint vertex, nint fragment, GpuTrianglePipelineState state)
    {
        RequireOwnerThread();
        if (state != GpuTrianglePipelineState.Default)
            throw new WindowPlatformException("createTrianglePipeline", $"Unsupported triangle pipeline state {state}.");
        var info = new SDL.GPUGraphicsPipelineCreateInfo
        {
            VertexShader = vertex,
            FragmentShader = fragment,
            PrimitiveType = SDL.GPUPrimitiveType.TriangleList,
            RasterizerState = new() { FillMode = SDL.GPUFillMode.Fill, CullMode = SDL.GPUCullMode.None },
            MultisampleState = new() { SampleCount = SDL.GPUSampleCount.SampleCount1 }
        };
        ReadOnlySpan<SDL.GPUColorTargetDescription> targets = [new() { Format = TriangleFormat }];
        var handle = SDL.CreateGPUGraphicsPipeline(gpuDevice, in info, [], [], targets);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUGraphicsPipeline",
            $"Could not link TriangleVS and TrianglePS for {TriangleFormat}.");
    }

    public nint CreateTriangleTarget(GpuTriangleTarget target)
    {
        RequireOwnerThread();
        const SDL.GPUTextureUsageFlags usage = SDL.GPUTextureUsageFlags.ColorTarget | SDL.GPUTextureUsageFlags.Sampler;
        var info = new SDL.GPUTextureCreateInfo
        {
            Type = SDL.GPUTextureType.TextureType2D,
            Format = TriangleFormat,
            Usage = usage,
            Width = (uint)target.Width,
            Height = (uint)target.Height,
            LayerCountOrDepth = 1,
            NumLevels = 1,
            SampleCount = SDL.GPUSampleCount.SampleCount1
        };
        if (!SDL.GPUTextureSupportsFormat(gpuDevice, info.Format, info.Type, usage))
            throw new WindowPlatformException("SDL_GPUTextureSupportsFormat", $"{TriangleFormat} does not support the triangle target usage.");
        var handle = SDL.CreateGPUTexture(gpuDevice, in info);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUTexture", "Could not create the offscreen triangle target.");
    }

    public nint CreateTriangleDownload(int byteCount)
    {
        RequireOwnerThread();
        var info = new SDL.GPUTransferBufferCreateInfo { Usage = SDL.GPUTransferBufferUsage.Download, Size = (uint)byteCount };
        var handle = SDL.CreateGPUTransferBuffer(gpuDevice, in info);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUTransferBuffer");
    }

    public void RecordTriangle(GpuCommands commands, nint pipeline, nint texture, GpuTriangleTarget target,
        GpuClearColor background, ReadOnlySpan<byte> uniform, nint download, out GpuDrawable? acquired)
    {
        RequireOwnerThread();
        acquired = AcquireSwapchain(commands, out var swapchain);
        if (acquired is not { HasArea: true } drawable)
            return;

        var width = (uint)target.Width;
        var height = (uint)target.Height;
        SDL.PushGPUFragmentUniformData(commands.Handle, 0, uniform, (uint)uniform.Length);
        var pass = BeginClearPass(commands, texture, background);
        SDL.BindGPUGraphicsPipeline(pass, pipeline);
        SDL.DrawGPUPrimitives(pass, 3, 1, 0, 0);
        SDL.EndGPURenderPass(pass);

        RecordTextureDownload(commands, texture, target, download);

        // Fit the offscreen image to the acquired drawable without distorting its aspect ratio.
        var scale = Math.Min((double)drawable.Width / width, (double)drawable.Height / height);
        var blitWidth = Math.Max(1u, (uint)Math.Round(width * scale));
        var blitHeight = Math.Max(1u, (uint)Math.Round(height * scale));
        BlitTexture(commands, texture, target, swapchain,
            new((drawable.Width - blitWidth) / 2, (drawable.Height - blitHeight) / 2, blitWidth, blitHeight),
            SDL.GPULoadOp.Clear);
    }

    private static void RecordTextureDownload(GpuCommands commands, nint texture, GpuTriangleTarget target, nint download)
    {
        if (download == 0)
            return;
        var copy = SDL.BeginGPUCopyPass(commands.Handle);
        if (copy == 0)
            throw Failure("SDL_BeginGPUCopyPass");
        var source = new SDL.GPUTextureRegion { Texture = texture, W = (uint)target.Width, H = (uint)target.Height, D = 1 };
        var destination = new SDL.GPUTextureTransferInfo
        {
            TransferBuffer = download,
            PixelsPerRow = (uint)(target.RowPitchBytes / 4),
            RowsPerLayer = (uint)target.Height
        };
        SDL.DownloadFromGPUTexture(copy, in source, in destination);
        SDL.EndGPUCopyPass(copy);
    }

    private static void BlitTexture(GpuCommands commands, nint source, GpuTriangleTarget target,
        nint destination, GpuCubeRectangle rectangle, SDL.GPULoadOp load)
    {
        var blit = new SDL.GPUBlitInfo
        {
            Source = new() { Texture = source, W = (uint)target.Width, H = (uint)target.Height },
            Destination = new()
            {
                Texture = destination, X = rectangle.X, Y = rectangle.Y, W = rectangle.Width, H = rectangle.Height
            },
            LoadOp = load,
            ClearColor = new SDL.FColor { A = 1 },
            Filter = SDL.GPUFilter.Nearest
        };
        SDL.BlitGPUTexture(commands.Handle, in blit);
    }

    public byte[] ReadTriangleDownload(nint download, int byteCount)
    {
        RequireOwnerThread();
        var mapped = SDL.MapGPUTransferBuffer(gpuDevice, download, false);
        if (mapped == 0)
            throw Failure("SDL_MapGPUTransferBuffer", "Could not map the completed triangle download.");
        try
        {
            var bytes = new byte[byteCount];
            Marshal.Copy(mapped, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            SDL.UnmapGPUTransferBuffer(gpuDevice, download);
        }
    }

    public void ReleaseTriangleShader(nint shader)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUShader(gpuDevice, shader);
    }

    public void ReleaseTrianglePipeline(nint pipeline)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUGraphicsPipeline(gpuDevice, pipeline);
    }

    public void ReleaseTriangleTarget(nint texture)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUTexture(gpuDevice, texture);
    }

    public void ReleaseTriangleDownload(nint download)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUTransferBuffer(gpuDevice, download);
    }

    public void QueueTriangleWindowClose()
    {
        RequireOwnerThread();
        var id = SDL.GetWindowID(window);
        if (id == 0)
            throw Failure("SDL_GetWindowID");
        var item = new SDL.Event { Window = new() { Type = SDL.EventType.WindowCloseRequested, WindowID = id } };
        if (!SDL.PushEvent(ref item))
            throw Failure("SDL_PushEvent", "Could not queue the triangle close check.");
    }
}
