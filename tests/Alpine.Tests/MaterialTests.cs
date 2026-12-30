using System.Numerics;
using System.Runtime.CompilerServices;
using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

[TestClass]
public sealed class MaterialTests
{
    [TestMethod]
    public void MaterialSphereHasOutwardTrianglesAndAContinuousTangentFrameAtTheBackSeam()
    {
        const int slices = 48, stacks = 24;
        var (vertices, indices) = MaterialFixture.Sphere(slices, stacks);
        Assert.HasCount((slices + 1) * (stacks + 1), vertices);
        Assert.HasCount(slices * (stacks - 1) * 6, indices);
        Assert.AreEqual(48, Unsafe.SizeOf<GpuMaterialVertex>());
        Assert.AreEqual(160, Unsafe.SizeOf<GpuMaterialTransform>());
        Assert.AreEqual(48, Unsafe.SizeOf<GpuMaterialLight>());
        Assert.AreEqual(64, Unsafe.SizeOf<GpuMaterialConstants>());
        foreach (var vertex in vertices)
        {
            var tangent = new Vector3(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z);
            Assert.AreEqual(1, vertex.Normal.Length(), 1e-6f);
            Assert.AreEqual(1, tangent.Length(), 1e-6f);
            Assert.AreEqual(0, Vector3.Dot(vertex.Normal, tangent), 1e-6f);
            Assert.AreEqual(-1f, vertex.Tangent.W);
            Assert.AreEqual(vertex.Position, vertex.Normal);
        }
        for (var y = 0; y <= stacks; y++)
        {
            var left = vertices[y * (slices + 1)];
            var right = vertices[y * (slices + 1) + slices];
            Assert.AreEqual(left.Position, right.Position);
            Assert.AreEqual(left.Normal, right.Normal);
            Assert.AreEqual(left.Tangent, right.Tangent);
            Assert.AreEqual(new Vector2(0, (float)y / stacks), left.Uv);
            Assert.AreEqual(new Vector2(1, (float)y / stacks), right.Uv);
        }
        for (var i = 0; i < indices.Length; i += 3)
        {
            Assert.IsTrue(indices.AsSpan(i, 3).ToArray().All(index => index < vertices.Length));
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            var cross = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            Assert.IsGreaterThan(0f, Vector3.Dot(cross, a.Position + b.Position + c.Position));
            Assert.IsLessThanOrEqualTo(1f / slices + 1e-6f, Math.Max(a.Uv.X, Math.Max(b.Uv.X, c.Uv.X)) -
                Math.Min(a.Uv.X, Math.Min(b.Uv.X, c.Uv.X)));
        }
        Assert.AreEqual(Vector3.UnitY, vertices[0].Normal);
        Assert.AreEqual(-Vector3.UnitY, vertices[^1].Normal);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MaterialFixture.Sphere(400, 400));
    }

    [TestMethod]
    public void MaterialTextureRepackagesPaddedSourceRowsAndSnapshotsBothMips()
    {
        var top = Enumerable.Range(1, 48).Select(value => (byte)value).ToArray();
        byte[] lower = [90, 91, 92, 93];
        var texture = new GpuTextureData(3, 3, GpuTextureEncoding.Srgb,
            new(0, 3, 3, 16, top), new(1, 1, 1, 4, lower));

        top[0] = 0;
        lower[0] = 0;
        Assert.AreEqual(2, texture.Levels);
        Assert.AreEqual(new GpuTextureCopy(0, 3, 3, 12, 0), texture.Copies[0]);
        Assert.AreEqual(new GpuTextureCopy(1, 1, 1, 4, 512), texture.Copies[1]);
        var bytes = texture.CopyStaging();
        Assert.AreEqual(516, bytes.Length);
        Assert.AreEqual(1, bytes[0]);
        Assert.AreEqual(17, bytes[12]);
        Assert.AreEqual(33, bytes[24]);
        CollectionAssert.AreEqual(new byte[] { 90, 91, 92, 93 }, bytes[512..]);
        bytes[512] = 0;
        Assert.AreEqual(90, texture.CopyStaging()[512]);
    }

    [TestMethod]
    public void MaterialTextureRejectsInvalidBoundsPitchesLengthsAndMipChains()
    {
        var source = new GpuTextureMip(0, 2, 2, 8, new byte[16]);
        var lower = new GpuTextureMip(1, 1, 1, 4, new byte[4]);
        Assert.ThrowsExactly<ArgumentException>(() => Image(0, 2, source));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, -1, source));
        Assert.ThrowsExactly<ArgumentException>(() => Image(int.MaxValue, 2, source));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source with { Width = 3 }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source with { RowPitch = 4 }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source with { RowPitch = 9, Bytes = new byte[18] }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source with { RowPitch = int.MaxValue - 3 }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source with { Bytes = new byte[15] }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source with { Bytes = new byte[17] }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source, lower with { Level = 0 }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source, lower with { Height = 2 }));
        Assert.ThrowsExactly<ArgumentException>(() => Image(2, 2, source, lower, lower with { Level = 2 }));

        static GpuTextureData Image(int width, int height, params GpuTextureMip[] levels) =>
            new(width, height, GpuTextureEncoding.Linear, levels);
    }

    [TestMethod]
    public void MaterialValuesValidateSupportedAlphaModesAndFiniteFactors()
    {
        var values = MaterialValues.Default with { Alpha = MaterialAlpha.Mask, Cutoff = 0.3f, DoubleSided = true };
        Assert.AreEqual(0.3f, values.ToGpu().EmissionCutoff.W);
        Assert.AreEqual(1f, values.ToGpu().Modes.X);
        Assert.AreEqual(0f, MaterialValues.Default.ToGpu().Modes.X);
        Assert.ThrowsExactly<NotSupportedException>(() => (values with { Alpha = MaterialAlpha.Blend }).ToGpu());
        Assert.ThrowsExactly<ArgumentException>(() => (values with { Roughness = float.NaN }).ToGpu());
    }
}

public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    public void MaterialTexturePublishesOnlyAfterTheFenceAndKeepsTheOldRevisionForItsReaders()
    {
        var platform = new FakePlatform(new WindowTime());
        var ledger = new FrameResourceLedger();
        var slot = new MaterialTextureSlot(platform, ledger, "base", GpuTextureEncoding.Srgb);
        var firstUpload = MaterialFrame(ledger, 0);
        var first = slot.Stage(firstUpload, MaterialPixel());
        Assert.IsNull(slot.ActiveRevision);
        Assert.IsTrue(slot.Pending);
        Assert.ThrowsExactly<InvalidOperationException>(() => slot.Reference(firstUpload));
        Assert.ThrowsExactly<InvalidOperationException>(() => slot.Stage(firstUpload, MaterialPixel()));
        Assert.IsFalse(platform.Calls.Contains("releaseTriangleDownload"));
        CompleteMaterialFrame(platform, ledger, firstUpload, 1);

        var reader = MaterialFrame(ledger, 1);
        Assert.AreEqual(first.Texture, slot.Reference(reader));
        var secondUpload = MaterialFrame(ledger, 2);
        var second = slot.Stage(secondUpload, MaterialPixel());
        Assert.AreEqual(1L, slot.ActiveRevision);
        CompleteMaterialFrame(platform, ledger, secondUpload, 2);
        Assert.AreEqual(2L, slot.ActiveRevision);
        Assert.IsFalse(platform.Calls.Contains($"releaseCubeTexture:{first.Texture}"));

        var nextReader = MaterialFrame(ledger, 0);
        Assert.AreEqual(second.Texture, slot.Reference(nextReader));
        CompleteMaterialFrame(platform, ledger, reader, 3);
        Assert.IsTrue(platform.Calls.Contains($"releaseCubeTexture:{first.Texture}"));
        slot.Close();
        Assert.IsFalse(platform.Calls.Contains($"releaseCubeTexture:{second.Texture}"));
        CompleteMaterialFrame(platform, ledger, nextReader, 4);
        Assert.IsTrue(platform.Calls.Contains($"releaseCubeTexture:{second.Texture}"));
        Assert.HasCount(0, ledger.Outstanding);
    }

    [TestMethod]
    public void MaterialTextureFailedReplacementRetiresTheCandidateAndKeepsTheLiveTexture()
    {
        var platform = new FakePlatform(new WindowTime());
        var ledger = new FrameResourceLedger();
        var slot = new MaterialTextureSlot(platform, ledger, "base", GpuTextureEncoding.Srgb);
        var initial = MaterialFrame(ledger, 0);
        var good = slot.Stage(initial, MaterialPixel());
        CompleteMaterialFrame(platform, ledger, initial, 1);

        var replacement = MaterialFrame(ledger, 1);
        platform.FailMaterialStaging = true;
        Assert.ThrowsExactly<WindowPlatformException>(() => slot.Stage(replacement, MaterialPixel()));
        Assert.AreEqual(1L, slot.ActiveRevision);
        Assert.IsFalse(slot.Pending);
        Assert.AreEqual(1, ledger.Counts[(int)FrameResourceKind.SampledTexture].Outstanding);
        Assert.AreEqual(good.Texture, slot.Reference(replacement));

        platform.FailMaterialStaging = false;
        var rejected = slot.Stage(replacement, MaterialPixel());
        CompleteMaterialFrame(platform, ledger, replacement, 2, valid: false);
        Assert.AreEqual(1L, slot.ActiveRevision);
        Assert.IsTrue(platform.Calls.Contains($"releaseCubeTexture:{rejected.Texture}"));
        Assert.IsFalse(platform.Calls.Contains($"releaseCubeTexture:{good.Texture}"));
        slot.Close();
        Assert.HasCount(0, ledger.Outstanding);
    }

    [TestMethod]
    public void MaterialTextureCloseOrCancelledCommandsDiscardAnUnpublishedUpload()
    {
        var platform = new FakePlatform(new WindowTime());
        var ledger = new FrameResourceLedger();
        var slot = new MaterialTextureSlot(platform, ledger, "base", GpuTextureEncoding.Srgb);
        var cancelled = MaterialFrame(ledger, 0);
        slot.Stage(cancelled, MaterialPixel());
        cancelled.Retire(platform, safeToRelease: true);
        ledger.Retire(cancelled.Label);
        Assert.IsNull(slot.ActiveRevision);
        Assert.IsFalse(slot.Pending);

        var closing = MaterialFrame(ledger, 1);
        var candidate = slot.Stage(closing, MaterialPixel());
        slot.Close();
        Assert.IsTrue(slot.Pending);
        Assert.IsFalse(platform.Calls.Contains($"releaseCubeTexture:{candidate.Texture}"));
        CompleteMaterialFrame(platform, ledger, closing, 2);
        Assert.IsNull(slot.ActiveRevision);
        Assert.IsFalse(slot.Pending);
        Assert.IsTrue(platform.Calls.Contains($"releaseCubeTexture:{candidate.Texture}"));
        Assert.HasCount(0, ledger.Outstanding);
    }

    [TestMethod]
    public void MaterialTexturesUseNamedNeutralSlotsAndRejectInvalidSamplerOrRequiredInput()
    {
        var platform = new FakePlatform(new WindowTime());
        var ledger = new FrameResourceLedger();
        var upload = MaterialFrame(ledger, 0);
        var kinds = Enum.GetValues<MaterialMapKind>();
        var neutrals = kinds.Select(kind => new MaterialTextureSlot(platform, ledger, $"Neutral{kind}",
            MaterialTextures.Encoding(kind))).ToArray();
        var textures = neutrals.Select(slot => slot.Stage(upload, MaterialPixel(slot.Encoding)).Texture).ToArray();
        CompleteMaterialFrame(platform, ledger, upload, 1);

        var supplied = new Dictionary<MaterialMapKind, MaterialMap>();
        var material = new MaterialTextures(neutrals, supplied);
        Assert.AreEqual("NeutralNormal", material[MaterialMapKind.Normal].Texture.Name);
        var frame = MaterialFrame(ledger, 1);
        var samplers = new Dictionary<GpuTextureSampler, nint> { [GpuTextureSampler.LinearRepeat] = 81 };
        Assert.ThrowsExactly<InvalidOperationException>(() => material.Bind(frame, samplers));
        samplers.Add(GpuTextureSampler.NearestClamp, 82);
        var bindings = material.Bind(frame, samplers);
        CollectionAssert.AreEqual(textures, bindings.Select(binding => binding.Texture).ToArray());
        Assert.IsTrue(bindings.All(binding => binding.Sampler == 82));
        Assert.ThrowsExactly<NotSupportedException>(() => new MaterialTextures(neutrals, supplied, ["KHR_materials_transmission"]));
        supplied[MaterialMapKind.Normal] = new(neutrals[0], GpuTextureSampler.NearestClamp);
        Assert.ThrowsExactly<NotSupportedException>(() => new MaterialTextures(neutrals, supplied));
        supplied[MaterialMapKind.Normal] = new(neutrals[1], GpuTextureSampler.NearestClamp, TexCoord: 1);
        Assert.ThrowsExactly<NotSupportedException>(() => new MaterialTextures(neutrals, supplied));
        supplied[MaterialMapKind.Normal] = new(neutrals[1], (GpuTextureSampler)42);
        Assert.ThrowsExactly<NotSupportedException>(() => new MaterialTextures(neutrals, supplied));

        CompleteMaterialFrame(platform, ledger, frame, 2);
        foreach (var neutral in neutrals)
            neutral.Close();
        Assert.HasCount(0, ledger.Outstanding);
    }

    private static GpuTextureData MaterialPixel(GpuTextureEncoding encoding = GpuTextureEncoding.Srgb) =>
        new(1, 1, encoding, new GpuTextureMip(0, 1, 1, 4, new byte[] { 160, 90, 40, 255 }));

    private static DesktopClearRenderer.FrameContext MaterialFrame(FrameResourceLedger ledger, int slot)
    {
        var frame = new DesktopClearRenderer.FrameContext(ledger, slot);
        ledger.Retire(frame.Begin());
        return frame;
    }

    private static void CompleteMaterialFrame(FakePlatform platform, FrameResourceLedger ledger,
        DesktopClearRenderer.FrameContext frame, int fence, bool valid = true)
    {
        platform.PendingFences.Add(fence);
        platform.CompletedFences.Add(fence);
        frame.SetFence(new GpuFence(fence), readbacksValid: valid);
        frame.Retire(platform, safeToRelease: true);
        ledger.Retire(frame.Label);
    }

    private sealed partial class FakePlatform : IDesktopMaterialPlatform
    {
        public bool FailMaterialStaging { get; set; }
        public int RecoveryUploadCommand { get; private set; }
        public nint CreateMaterialTexture(GpuTextureData data)
        {
            cubeMode = true;
            return ++cubeResource;
        }

        public nint CreateMaterialUpload(byte[] bytes)
        {
            if (FailMaterialStaging)
                throw new WindowPlatformException("createMaterialUpload", "Injected staging allocation failure.");
            return ++cubeResource;
        }

        public nint CreateMaterialPipeline(nint vertex, nint fragment, bool doubleSided, bool mirrored, bool instanced = false) =>
            ++cubeResource;

        public nint CreateMaterialSampler(GpuTextureSampler sampler) => ++cubeResource;
        public void ReleaseMaterialSampler(nint sampler) => Record($"releaseMaterialSampler:{sampler}");

        public void RecordMaterialTextureUpload(GpuCommands commands, GpuMaterialTextureUpload upload)
        {
            Assert.AreEqual(activeCommand, (int)commands.Handle);
            Assert.IsFalse(hasTexture);
            Assert.AreNotEqual(0, upload.Staging);
            RecoveryUploadCommand = activeCommand;
        }

        public void RecordMaterial(GpuCommands commands, Func<GpuMaterialFrame> prepare, out GpuDrawable? acquired)
        {
            Assert.AreEqual(activeCommand, (int)commands.Handle);
            hasTexture = true;
            acquired = new((uint)State.DrawableWidth, (uint)State.DrawableHeight);
            var frame = prepare();
            if (frame.Download != 0)
                downloadFrame = activeCommand;
        }
    }
}
