using System.Diagnostics;
using System.Runtime.InteropServices;
using SDL3;

namespace Alpine.Platform.Sdl;

public sealed partial class SdlDesktopWindow : IDesktopMaterialPlatform
{
    public nint CreateMaterialPipeline(nint vertex, nint fragment, bool doubleSided, bool mirrored, bool instanced = false)
    {
        RequireOwnerThread();
        var info = new SDL.GPUGraphicsPipelineCreateInfo
        {
            VertexShader = vertex,
            FragmentShader = fragment,
            PrimitiveType = SDL.GPUPrimitiveType.TriangleList,
            RasterizerState = new()
            {
                FillMode = SDL.GPUFillMode.Fill,
                FrontFace = mirrored ? SDL.GPUFrontFace.Clockwise : SDL.GPUFrontFace.CounterClockwise,
                CullMode = doubleSided ? SDL.GPUCullMode.None : SDL.GPUCullMode.Back,
                EnableDepthClip = true
            },
            MultisampleState = new() { SampleCount = SDL.GPUSampleCount.SampleCount1 },
            DepthStencilState = new() { CompareOp = SDL.GPUCompareOp.Less, EnableDepthTest = true, EnableDepthWrite = true },
            TargetInfo = new() { DepthStencilFormat = CubeDepthFormat, HasDepthStencilTarget = true }
        };
        ReadOnlySpan<SDL.GPUVertexBufferDescription> streams =
        [
            new() { Slot = 0, Pitch = 48, InputRate = SDL.GPUVertexInputRate.Vertex },
            new() { Slot = 1, Pitch = GpuMaterialInstance.Stride, InputRate = SDL.GPUVertexInputRate.Instance }
        ];
        ReadOnlySpan<SDL.GPUVertexAttribute> attributes =
        [
            new() { Location = 0, Format = SDL.GPUVertexElementFormat.Float3, Offset = 0 },
            new() { Location = 1, Format = SDL.GPUVertexElementFormat.Float3, Offset = 12 },
            new() { Location = 2, Format = SDL.GPUVertexElementFormat.Float4, Offset = 24 },
            new() { Location = 3, Format = SDL.GPUVertexElementFormat.Float2, Offset = 40 },
            new() { Location = 4, BufferSlot = 1, Format = SDL.GPUVertexElementFormat.Float4, Offset = 0 },
            new() { Location = 5, BufferSlot = 1, Format = SDL.GPUVertexElementFormat.Float4, Offset = 16 }
        ];
        ReadOnlySpan<SDL.GPUColorTargetDescription> targets = [new() { Format = TriangleFormat }];
        var handle = SDL.CreateGPUGraphicsPipeline(gpuDevice, in info,
            instanced ? streams : streams[..1], instanced ? attributes : attributes[..4], targets);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUGraphicsPipeline", "Could not link the material shaders.");
    }

    public nint CreateMaterialTexture(GpuTextureData data)
    {
        RequireOwnerThread();
        const SDL.GPUTextureUsageFlags usage = SDL.GPUTextureUsageFlags.Sampler;
        var info = new SDL.GPUTextureCreateInfo
        {
            Type = SDL.GPUTextureType.TextureType2D,
            Format = data.Encoding == GpuTextureEncoding.Srgb
                ? SDL.GPUTextureFormat.R8G8B8A8UnormSRGB : SDL.GPUTextureFormat.R8G8B8A8Unorm,
            Usage = usage, Width = (uint)data.Width, Height = (uint)data.Height, LayerCountOrDepth = 1,
            NumLevels = (uint)data.Levels, SampleCount = SDL.GPUSampleCount.SampleCount1
        };
        if (!SDL.GPUTextureSupportsFormat(gpuDevice, info.Format, info.Type, usage))
            throw new WindowPlatformException("SDL_GPUTextureSupportsFormat", $"{info.Format} cannot be sampled.");
        var handle = SDL.CreateGPUTexture(gpuDevice, in info);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUTexture", "Could not create a material texture.");
    }

    public nint CreateMaterialSampler(GpuTextureSampler sampler)
    {
        RequireOwnerThread();
        if (!Enum.IsDefined(sampler))
            throw new ArgumentOutOfRangeException(nameof(sampler));
        var linear = sampler == GpuTextureSampler.LinearRepeat;
        var filter = linear ? SDL.GPUFilter.Linear : SDL.GPUFilter.Nearest;
        var address = linear ? SDL.GPUSamplerAddressMode.Repeat : SDL.GPUSamplerAddressMode.ClampToEdge;
        var info = new SDL.GPUSamplerCreateInfo
        {
            MinFilter = filter, MagFilter = filter,
            MipmapMode = linear ? SDL.GPUSamplerMipmapMode.Linear : SDL.GPUSamplerMipmapMode.Nearest,
            AddressModeU = address, AddressModeV = address, AddressModeW = address, MaxLod = 12
        };
        var handle = SDL.CreateGPUSampler(gpuDevice, in info);
        return handle != 0 ? handle : throw Failure("SDL_CreateGPUSampler");
    }

    public void ReleaseMaterialSampler(nint sampler)
    {
        RequireOwnerThread();
        SDL.ReleaseGPUSampler(gpuDevice, sampler);
    }

    public nint CreateMaterialUpload(byte[] bytes)
    {
        RequireOwnerThread();
        var info = new SDL.GPUTransferBufferCreateInfo { Usage = SDL.GPUTransferBufferUsage.Upload, Size = (uint)bytes.Length };
        var handle = SDL.CreateGPUTransferBuffer(gpuDevice, in info);
        if (handle == 0)
            throw Failure("SDL_CreateGPUTransferBuffer", "Could not stage a material upload.");
        try
        {
            var mapped = SDL.MapGPUTransferBuffer(gpuDevice, handle, false);
            if (mapped == 0)
                throw Failure("SDL_MapGPUTransferBuffer", "Could not map a material upload.");
            try
            {
                Marshal.Copy(bytes, 0, mapped, bytes.Length);
            }
            finally
            {
                SDL.UnmapGPUTransferBuffer(gpuDevice, handle);
            }
            return handle;
        }
        catch
        {
            ReleaseTriangleDownload(handle);
            throw;
        }
    }

    public void RecordMaterial(GpuCommands commands, Func<GpuMaterialFrame> prepare, out GpuDrawable? acquired)
    {
        RequireOwnerThread();
        acquired = null;
        var format = SDL.GetGPUSwapchainTextureFormat(gpuDevice, window);
        if (format is not (SDL.GPUTextureFormat.B8G8R8A8Unorm or SDL.GPUTextureFormat.R8G8B8A8Unorm))
            throw new WindowPlatformException("SDL_GetGPUSwapchainTextureFormat",
                $"The material display pass requires a linear UNORM swapchain, observed {format}.");
        acquired = AcquireSwapchain(commands, out var swapchain);
        if (acquired is not { HasArea: true } drawable)
            return;

        var started = Stopwatch.GetTimestamp();
        var frame = prepare();
        var uploadBytes = frame.Instances.Bytes;
        if (frame.MeshUpload != 0 || frame.TextureUploads.Length != 0 || uploadBytes != 0)
            uploadBytes = RecordMaterialUploads(commands, frame);
        var work = DrawMaterials(commands, frame);
        RecordTextureDownload(commands, frame.Color, frame.Target, frame.Download);

        var scale = Math.Min((double)drawable.Width / frame.Target.Width, (double)drawable.Height / frame.Target.Height);
        var width = Math.Max(1u, (uint)(scale * frame.Target.Width));
        var height = Math.Max(1u, (uint)(scale * frame.Target.Height));
        BlitTexture(commands, frame.Color, frame.Target, swapchain,
            new((drawable.Width - width) / 2, (drawable.Height - height) / 2, width, height), SDL.GPULoadOp.Clear);
        frame.Recorded?.Invoke(work with
        {
            UploadBytes = uploadBytes,
            RecordCpuMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds
        });
    }

    private static uint RecordMaterialUploads(GpuCommands commands, GpuMaterialFrame frame)
    {
        var copy = SDL.BeginGPUCopyPass(commands.Handle);
        if (copy == 0)
            throw Failure("SDL_BeginGPUCopyPass", "Could not record material uploads.");
        var bytes = frame.Instances.Bytes;
        if (bytes != 0)
        {
            var source = new SDL.GPUTransferBufferLocation { TransferBuffer = frame.Instances.Staging };
            var destination = new SDL.GPUBufferRegion { Buffer = frame.Instances.Buffer, Size = bytes };
            SDL.UploadToGPUBuffer(copy, in source, in destination, false);
        }
        if (frame.MeshUpload != 0)
        {
            var vertexSource = new SDL.GPUTransferBufferLocation { TransferBuffer = frame.MeshUpload };
            var indexSource = new SDL.GPUTransferBufferLocation { TransferBuffer = frame.MeshUpload, Offset = frame.VertexBytes };
            var vertices = new SDL.GPUBufferRegion { Buffer = frame.Vertices, Size = frame.VertexBytes };
            var indices = new SDL.GPUBufferRegion { Buffer = frame.Indices, Size = frame.IndexBytes };
            SDL.UploadToGPUBuffer(copy, in vertexSource, in vertices, false);
            SDL.UploadToGPUBuffer(copy, in indexSource, in indices, false);
            bytes += frame.VertexBytes + frame.IndexBytes;
        }
        foreach (var upload in frame.TextureUploads)
        {
            RecordTextureUpload(copy, upload);
            bytes += (uint)upload.Data.ByteCount;
        }
        SDL.EndGPUCopyPass(copy);
        return bytes;
    }

    public void RecordMaterialTextureUpload(GpuCommands commands, GpuMaterialTextureUpload upload)
    {
        RequireOwnerThread();
        var copy = SDL.BeginGPUCopyPass(commands.Handle);
        if (copy == 0)
            throw Failure("SDL_BeginGPUCopyPass", "Could not record the recovery upload.");
        try
        {
            RecordTextureUpload(copy, upload);
        }
        finally
        {
            SDL.EndGPUCopyPass(copy);
        }
    }

    private static void RecordTextureUpload(nint copy, GpuMaterialTextureUpload upload)
    {
        foreach (var mip in upload.Data.Copies)
        {
            var source = new SDL.GPUTextureTransferInfo
            {
                TransferBuffer = upload.Staging, Offset = (uint)mip.Offset,
                PixelsPerRow = (uint)(mip.RowPitch / 4), RowsPerLayer = (uint)mip.Height
            };
            var destination = new SDL.GPUTextureRegion
            {
                Texture = upload.Texture, MipLevel = (uint)mip.Level,
                W = (uint)mip.Width, H = (uint)mip.Height, D = 1
            };
            SDL.UploadToGPUTexture(copy, in source, in destination, false);
        }
    }

    private static GpuMaterialWork DrawMaterials(GpuCommands commands, GpuMaterialFrame frame)
    {
        ReadOnlySpan<SDL.GPUColorTargetInfo> colors = [new()
        {
            Texture = frame.Color, ClearColor = new SDL.FColor { R = 8f / 255, G = 16f / 255, B = 24f / 255, A = 1 },
            LoadOp = SDL.GPULoadOp.Clear, StoreOp = SDL.GPUStoreOp.Store
        }];
        var depth = new SDL.GPUDepthStencilTargetInfo
        {
            Texture = frame.Depth, ClearDepth = 1, LoadOp = SDL.GPULoadOp.Clear, StoreOp = SDL.GPUStoreOp.DontCare,
            StencilLoadOp = SDL.GPULoadOp.DontCare, StencilStoreOp = SDL.GPUStoreOp.DontCare
        };
        var pass = SDL.BeginGPURenderPass(commands.Handle, colors, 1, in depth);
        if (pass == 0)
            throw Failure("SDL_BeginGPURenderPass", "Could not begin the material forward pass.");
        var viewport = new SDL.GPUViewport { W = frame.Target.Width, H = frame.Target.Height, MaxDepth = 1 };
        SDL.SetGPUViewport(pass, in viewport);

        int draws = 0, instancedDraws = 0, pipelineBinds = 0;
        long triangles = 0;
        if (frame.Draws.Length > 0)
        {
            ReadOnlySpan<SDL.GPUBufferBinding> vertices = [new() { Buffer = frame.Vertices }];
            SDL.BindGPUVertexBuffers(pass, 0, vertices, 1);
            var index = new SDL.GPUBufferBinding { Buffer = frame.Indices };
            SDL.BindGPUIndexBuffer(pass, in index, SDL.GPUIndexElementSize.IndexElementSize16Bit);
            var light = Bytes(frame.Light);
            SDL.PushGPUFragmentUniformData(commands.Handle, 0, light, (uint)light.Length);
            Span<SDL.GPUTextureSamplerBinding> bindings = stackalloc SDL.GPUTextureSamplerBinding[5];
            Span<SDL.GPUBufferBinding> instanceBinding = stackalloc SDL.GPUBufferBinding[1];
            nint pipeline = 0;
            uint? instanceOffset = null;
            foreach (var draw in frame.Draws)
            {
                if (pipeline != draw.Pipeline)
                {
                    SDL.BindGPUGraphicsPipeline(pass, draw.Pipeline);
                    pipeline = draw.Pipeline;
                    pipelineBinds++;
                }

                var count = Math.Max(1u, draw.InstanceCount);
                if (draw.InstanceCount != 0 && instanceOffset != draw.InstanceOffset)
                {
                    // Rebase the vertex stream explicitly and keep first_instance zero on both backends.
                    instanceBinding[0] = new() { Buffer = frame.Instances.Buffer, Offset = draw.InstanceOffset };
                    SDL.BindGPUVertexBuffers(pass, 1, instanceBinding, 1);
                    instanceOffset = draw.InstanceOffset;
                }
                var transform = Bytes(draw.Transform);
                var material = Bytes(draw.Constants);
                SDL.PushGPUVertexUniformData(commands.Handle, 0, transform, (uint)transform.Length);
                SDL.PushGPUFragmentUniformData(commands.Handle, 1, material, (uint)material.Length);
                for (var slot = 0; slot < bindings.Length; slot++)
                    bindings[slot] = new() { Texture = draw.Bindings[slot].Texture, Sampler = draw.Bindings[slot].Sampler };
                SDL.BindGPUFragmentSamplers(pass, 0, bindings, (uint)bindings.Length);
                SDL.DrawGPUIndexedPrimitives(pass, draw.IndexCount, count, draw.FirstIndex, 0, 0);
                draws++;
                if (draw.InstanceCount != 0)
                    instancedDraws++;
                triangles += (long)(draw.IndexCount / 3) * count;
            }
        }

        SDL.EndGPURenderPass(pass);
        return new(draws, instancedDraws, triangles, pipelineBinds, 0, 0);
    }

    private static ReadOnlySpan<byte> Bytes<T>(in T value) where T : unmanaged =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in value, 1));
}
