using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    public void TrianglePipelineCacheSeparatesEveryPipelineKeyField()
    {
        using var fixture = new TriangleFixture("osx-arm64");
        fixture.Publish();
        var shaders = TriangleShaderSet.Load(fixture.DirectoryPath, "osx-arm64");
        var state = GpuTrianglePipelineState.Default;
        var ledger = new FrameResourceLedger();
        var platform = new FakePlatform(new WindowTime()) { CallBudget = 150 };
        var cache = new TrianglePipelineCache(platform, ledger, 5);
        var initial = cache.Acquire(shaders, state);
        var sameContent = cache.Acquire(shaders with { Key = "another-cook", ManifestSha256 = "other-manifest" }, state);
        Assert.AreSame(initial, sameContent);
        cache.Release(sameContent);

        var otherKeys = new[]
        {
            (shaders with { Vertex = ChangeContent(shaders.Vertex) }, state),
            (shaders with { Fragment = ChangeContent(shaders.Fragment) }, state),
            (shaders, state with { VariantBits = 1 }),
            (shaders, state with { VertexLayout = "position" }),
            (shaders, state with { Depth = "test and write" }),
            (shaders, state with { Blend = "alpha" }),
            (shaders, state with { Cull = "back" }),
            (shaders, state with { SampleCount = 4 }),
            (shaders, state with { ColorFormat = "R8G8B8A8Unorm" }),
            (shaders, state with { DepthFormat = "D32Float" })
        };
        var entries = otherKeys.Select(key => cache.Acquire(key.Item1, key.Item2)).ToArray();
        Assert.AreEqual(11, entries.Select(entry => entry.Handle).Append(initial.Handle).Distinct().Count());
        Assert.AreEqual(new TrianglePipelineCacheCounts(11, 1, 0, 11), cache.Counts);

        var newDevice = new TrianglePipelineCache(platform, ledger, 6);
        var newEntry = newDevice.Acquire(shaders, state);
        Assert.AreEqual(6L, newEntry.Id.DeviceGeneration);
        Assert.AreNotEqual(initial.Handle, newEntry.Handle);
        var frame = new DesktopClearRenderer.FrameContext(ledger, 0);
        Assert.ThrowsExactly<InvalidOperationException>(() => newDevice.TrackFrame(initial, frame, new(1, 6)));
        Assert.ThrowsExactly<InvalidOperationException>(() => cache.TrackFrame(initial, frame, new(1, 6)));
        ledger.Retire(frame.Label);
        newDevice.Release(newEntry);
        foreach (var entry in entries)
            cache.Release(entry);
        cache.Release(initial);
        Assert.AreEqual(new TrianglePipelineCacheCounts(11, 1, 11, 0), cache.Counts);
        Assert.HasCount(0, ledger.Outstanding);
    }

    [TestMethod]
    public void TrianglePipelineRollsBackLayoutAndDeviceFailuresAndWaitsForFinalFence()
    {
        using var baseline = new TriangleFixture("osx-arm64");
        using var incompatible = new TriangleFixture("osx-arm64");
        baseline.Publish();
        incompatible.Manifest["shaders"]![1]!["bindings"]![0]!["slot"] = 1;
        incompatible.Publish();
        var shaders = TriangleShaderSet.Load(baseline.DirectoryPath, "osx-arm64");
        var replacement = shaders with { Fragment = ChangeContent(shaders.Fragment) };
        var ledger = new FrameResourceLedger();
        var platform = new FakePlatform(new WindowTime()) { FailingCall = "trianglePipeline:2" };
        var cache = new TrianglePipelineCache(platform, ledger, 5);
        using (var selection = new TrianglePipelineSelection(cache, shaders))
        {
            var original = selection.Active;
            var rejectedLayout = selection.Replace(() => TriangleShaderSet.Load(incompatible.DirectoryPath, "osx-arm64"));
            Assert.IsFalse(rejectedLayout.Accepted);
            StringAssert.Contains(rejectedLayout.Error, "expected slot 0, observed slot 1");
            Assert.AreSame(original, selection.Active);
            Assert.AreEqual(1, platform.Calls.Count(call => call.StartsWith("triangleVertex", StringComparison.Ordinal)));

            var rejectedDevice = selection.Replace(() => replacement);
            Assert.IsFalse(rejectedDevice.Accepted);
            Assert.AreEqual("trianglePipeline:2", rejectedDevice.Operation);
            Assert.AreSame(original, selection.Active);
            Assert.AreEqual(new TrianglePipelineCacheCounts(1, 0, 0, 1), cache.Counts);
            CollectionAssert.Contains(platform.Calls, "releaseTriangleShader:13");
            CollectionAssert.Contains(platform.Calls, "releaseTriangleShader:14");
            Assert.IsFalse(platform.Calls.Contains("releaseTriangleShader:11"));
            Assert.IsFalse(platform.Calls.Contains("releaseTriangleShader:12"));

            var first = HoldFrame(selection.Active, 1);
            var last = HoldFrame(selection.Active, 2);
            var accepted = selection.Replace(() => replacement);
            Assert.IsTrue(accepted.Accepted);
            Assert.AreNotEqual(original.Handle, selection.Active.Handle);
            Assert.AreEqual(new TrianglePipelineCacheCounts(2, 0, 0, 2), cache.Counts);

            Complete(first, 1);
            Assert.HasCount(0, cache.Retirements);
            Assert.IsFalse(platform.Calls.Contains("releaseTrianglePipeline:101"));
            Complete(last, 2);
            Assert.AreEqual(new TrianglePipelineRetirement(original.Id, 2), cache.Retirements.Single());
            Assert.IsTrue(platform.Calls.Contains("releaseTrianglePipeline:101"));
            Assert.AreEqual(new TrianglePipelineCacheCounts(2, 0, 1, 1), cache.Counts);
        }
        Assert.HasCount(0, ledger.Outstanding);
        Assert.AreEqual(new TrianglePipelineCacheCounts(2, 0, 2, 0), cache.Counts);

        DesktopClearRenderer.FrameContext HoldFrame(TrianglePipelineCache.Entry entry, int id)
        {
            var frame = new DesktopClearRenderer.FrameContext(ledger, id);
            cache.TrackFrame(entry, frame, new(id, 5));
            platform.PendingFences.Add(id);
            frame.SetFence(new(id), readbacksValid: true);
            return frame;
        }

        void Complete(DesktopClearRenderer.FrameContext frame, int id)
        {
            Assert.IsFalse(platform.IsComplete(frame.Fence!.Value));
            platform.CompletedFences.Add(id);
            Assert.IsTrue(platform.IsComplete(frame.Fence.Value));
            frame.Retire(platform, safeToRelease: true);
            ledger.Retire(frame.Label);
        }
    }

    private static TriangleShaderArtifact ChangeContent(TriangleShaderArtifact artifact)
    {
        byte[] code = [.. artifact.Shader.Code, (byte)' '];
        return artifact with { Sha256 = TriangleShaderSet.Digest(code), Shader = artifact.Shader with { Code = code } };
    }
}
