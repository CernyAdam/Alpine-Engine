using System.Runtime.InteropServices;
using SDL3;

namespace Alpine.Platform.Sdl;

public sealed partial class SdlDesktopWindow : IDesktopCubePlatform
{
    private const SDL.GPUTextureFormat CubeDepthFormat = SDL.GPUTextureFormat.D32Float;

    public nint CreateCubePipeline(nint vertex, nint fragment, GpuCubeRaster raster)
    {
        RequireOwnerThread();
        var control = raster == GpuCubeRaster.Control;
        var info = new SDL.GPUGraphicsPipelineCreateInfo
        {
            VertexShader = vertex,
            FragmentShader = fragment,
            PrimitiveType = SDL.GPUPrimitiveType.TriangleList,
            RasterizerState = new()
            {
                FillMode = SDL.GPUFillMode.Fill,
                CullMode = control ? SDL.GPUCullMode.None : SDL.GPUCullMode.Back,
                FrontFace = raster == GpuCubeRaster.Mirrored
                    ? SDL.GPUFrontFace.Clockwise : SDL.GPUFrontFace.CounterClockwise,
                EnableDepthClip = true
            },
            MultisampleState = new() { SampleCount = SDL.GPUSampleCount.SampleCount1 },
            DepthStencilState = new()
            {
                CompareOp = SDL.GPUCompareOp.Less,
                EnableDepthTest = !control,
                EnableDepthWrite = !control
            },
            TargetInfo = new() { DepthStencilFormat = CubeDepthFormat, HasDepthStencilTarget = true }
        };
        ReadOnlySpan<SDL.GPUVertexBufferDescription> streams =
            [new() { Slot = 0, Pitch = 24, InputRate = SDL.GPUVertexInputRate.Vertex }];
        ReadOnlySpan<SDL.GPUVertexAttribute> attributes =
        [
            new() { Location = 0, BufferSlot = 0, Format = SDL.GPUVertexElementFormat.Float3, Offset = 0 },
            new() { Location = 1, BufferSlot = 0, Format = SDL.GPUVertexElementFormat.Float3, Offset = 12 }
        ];
        ReadOnlySpan<SDL.GPUColorTargetDescription> targets = [new() { Format = TriangleFormat }];
        var handle = SDL.CreateGPUGraphicsPipeline(gpuDevice, in info, streams, attributes, targets);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUGraphicsPipeline", $"Could not link cube ({raster}).");
    }

    public nint CreateCubeDepth(GpuTriangleTarget target)
    {
        RequireOwnerThread();
        const SDL.GPUTextureUsageFlags usage = SDL.GPUTextureUsageFlags.DepthStencilTarget;
        var info = new SDL.GPUTextureCreateInfo
        {
            Type = SDL.GPUTextureType.TextureType2D, Format = CubeDepthFormat, Usage = usage,
            Width = (uint)target.Width, Height = (uint)target.Height, LayerCountOrDepth = 1, NumLevels = 1,
            SampleCount = SDL.GPUSampleCount.SampleCount1
        };
        if (!SDL.GPUTextureSupportsFormat(gpuDevice, info.Format, info.Type, usage))
            throw new WindowPlatformException("SDL_GPUTextureSupportsFormat", $"{CubeDepthFormat} depth target is unsupported.");
        var handle = SDL.CreateGPUTexture(gpuDevice, in info);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUTexture", "Could not create cube depth target.");
    }

    public nint CreateCubeBuffer(int bytes, bool index)
    {
        RequireOwnerThread();
        var info = new SDL.GPUBufferCreateInfo
        {
            Usage = index ? SDL.GPUBufferUsageFlags.Index : SDL.GPUBufferUsageFlags.Vertex, Size = (uint)bytes
        };
        var handle = SDL.CreateGPUBuffer(gpuDevice, in info);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUBuffer", "Could not create a cube geometry buffer.");
    }

    public nint CreateCubeUpload(ReadOnlySpan<GpuCubeVertex> vertices, ReadOnlySpan<ushort> indices)
    {
        RequireOwnerThread();
        var vertexBytes = MemoryMarshal.AsBytes(vertices).ToArray();
        var indexBytes = MemoryMarshal.AsBytes(indices).ToArray();
        var info = new SDL.GPUTransferBufferCreateInfo
        {
            Usage = SDL.GPUTransferBufferUsage.Upload, Size = (uint)(vertexBytes.Length + indexBytes.Length)
        };
        var handle = SDL.CreateGPUTransferBuffer(gpuDevice, in info);
        if (handle == 0)
            throw Failure("SDL_CreateGPUTransferBuffer", "Could not stage cube geometry.");
        try
        {
            var mapped = SDL.MapGPUTransferBuffer(gpuDevice, handle, false);
            if (mapped == 0)
                throw Failure("SDL_MapGPUTransferBuffer", "Could not map cube upload.");
            try
            {
                Marshal.Copy(vertexBytes, 0, mapped, vertexBytes.Length);
                Marshal.Copy(indexBytes, 0, mapped + vertexBytes.Length, indexBytes.Length);
            }
            finally
            {
                SDL.UnmapGPUTransferBuffer(gpuDevice, handle);
            }
            return handle;
        }
        catch
        {
            ReleaseCubeUpload(handle);
            throw;
        }
    }

    public void ReleaseCubeBuffer(nint buffer)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUBuffer(gpuDevice, buffer);
    }

    public void ReleaseCubeUpload(nint upload) => ReleaseTriangleDownload(upload);

    public void RecordCube(GpuCommands commands, Func<GpuDrawable, GpuCubeFrame> prepare, out GpuDrawable? acquired)
    {
        RequireOwnerThread();
        acquired = AcquireSwapchain(commands, out var swapchain);
        if (acquired is not { HasArea: true } drawable)
            return;

        var frame = prepare(drawable);
        if (frame.Upload != 0)
        {
            var copy = SDL.BeginGPUCopyPass(commands.Handle);
            if (copy == 0)
                throw Failure("SDL_BeginGPUCopyPass", "Could not record cube upload.");
            var vertexSource = new SDL.GPUTransferBufferLocation { TransferBuffer = frame.Upload };
            var indexSource = new SDL.GPUTransferBufferLocation { TransferBuffer = frame.Upload, Offset = frame.VertexBytes };
            var vertices = new SDL.GPUBufferRegion { Buffer = frame.Vertices, Size = frame.VertexBytes };
            var indices = new SDL.GPUBufferRegion { Buffer = frame.Indices, Size = frame.IndexBytes };
            SDL.UploadToGPUBuffer(copy, in vertexSource, in vertices, false);
            SDL.UploadToGPUBuffer(copy, in indexSource, in indices, false);
            SDL.EndGPUCopyPass(copy);
        }

        RenderCubePass(commands, frame, frame.Main);
        RenderCubePass(commands, frame, frame.Inset);
        BlitTexture(commands, frame.Main.Color, frame.Main.Target, swapchain,
            new(0, 0, drawable.Width, drawable.Height), SDL.GPULoadOp.DontCare);
        BlitTexture(commands, frame.Inset.Color, frame.Inset.Target, swapchain, frame.InsetRectangle, SDL.GPULoadOp.Load);
    }

    private static void RenderCubePass(GpuCommands commands, GpuCubeFrame frame, GpuCubePass target)
    {
        ReadOnlySpan<SDL.GPUColorTargetInfo> colors = stackalloc SDL.GPUColorTargetInfo[]
        {
            new()
            {
                Texture = target.Color,
                ClearColor = new SDL.FColor { R = 8f / 255, G = 16f / 255, B = 24f / 255, A = 1 },
                LoadOp = SDL.GPULoadOp.Clear, StoreOp = SDL.GPUStoreOp.Store
            }
        };
        var depth = new SDL.GPUDepthStencilTargetInfo
        {
            Texture = target.Depth, ClearDepth = 1, LoadOp = SDL.GPULoadOp.Clear, StoreOp = SDL.GPUStoreOp.DontCare,
            StencilLoadOp = SDL.GPULoadOp.DontCare, StencilStoreOp = SDL.GPUStoreOp.DontCare
        };
        var pass = SDL.BeginGPURenderPass(commands.Handle, colors, 1, in depth);
        if (pass == 0)
            throw Failure("SDL_BeginGPURenderPass", "Could not begin cube color/depth pass.");

        var viewport = new SDL.GPUViewport { W = target.Target.Width, H = target.Target.Height, MaxDepth = 1 };
        SDL.SetGPUViewport(pass, in viewport);
        ReadOnlySpan<SDL.GPUBufferBinding> vertices = [new() { Buffer = frame.Vertices }];
        SDL.BindGPUVertexBuffers(pass, 0, vertices, 1);
        var index = new SDL.GPUBufferBinding { Buffer = frame.Indices };
        SDL.BindGPUIndexBuffer(pass, in index, SDL.GPUIndexElementSize.IndexElementSize16Bit);

        foreach (var draw in target.Draws)
        {
            SDL.BindGPUGraphicsPipeline(pass, draw.Pipeline);
            var constants = draw.Uniform;
            var uniform = MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in constants, 1));
            SDL.PushGPUVertexUniformData(commands.Handle, 0, uniform, (uint)uniform.Length);
            SDL.DrawGPUIndexedPrimitives(pass, draw.IndexCount, 1, draw.FirstIndex, 0, 0);
        }
        SDL.EndGPURenderPass(pass);
        RecordTextureDownload(commands, target.Color, target.Target, target.Download);
    }
}
