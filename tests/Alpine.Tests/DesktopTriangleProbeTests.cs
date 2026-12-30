using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

public sealed partial class DesktopWindowHostTests
{
    [TestMethod]
    public void TriangleNormalizesPaddedBgraWithoutReversingRowsOrLosingAlpha()
    {
        byte[] source =
        [
            11, 22, 33, 44, 55, 66, 77, 88, 255, 255, 255, 255,
            1, 2, 3, 4, 5, 6, 7, 8, 255, 255, 255, 255
        ];
        byte[] expected = [33, 22, 11, 44, 77, 66, 55, 88, 3, 2, 1, 4, 7, 6, 5, 8];
        CollectionAssert.AreEqual(expected, TrianglePixels.Normalize(new(2, 2, 12), source));
    }

    [TestMethod]
    public void TriangleWritesTintAndBiasAtTheDeclaredOffsets()
    {
        var bytes = TrianglePixels.UniformBytes(incorrect: false);
        float[] expected = [0.75f, 0.5f, 0.25f, 0.875f, 0.0625f, 0.125f, 0.1875f, 0f];
        Assert.HasCount(32, bytes);
        for (var index = 0; index < expected.Length; index++)
            Assert.AreEqual(expected[index], BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(index * 4)));
    }

    [TestMethod]
    [DataRow(2L, 1L)]
    [DataRow(1L, 2L)]
    public void TriangleRejectsStaleFrameOrDeviceGeneration(long frame, long generation)
    {
        var error = Assert.ThrowsExactly<WindowPlatformException>(() =>
            DesktopTriangleProbe.CheckReadbackIdentity(new(1, 1), new(frame, generation)));
        StringAssert.Contains(error.Message, "Stale triangle readback");
    }

    [TestMethod]
    [DataRow("osx-arm64", false, false, "target")]
    [DataRow("osx-arm64", true, false, "bindings")]
    [DataRow("osx-arm64", false, true, "SHA-256")]
    public void TriangleRejectsInvalidShaderSetBeforeCreatingShaders(
        string target, bool changeOffset, bool changePayload, string diagnostic)
    {
        using var fixture = new TriangleFixture(diagnostic == "target" ? "win-x64" : target);
        if (changeOffset)
            fixture.Manifest["shaders"]![1]!["bindings"]![0]!["members"]![1]!["offset"] = 20;
        fixture.Publish();
        if (changePayload)
            File.AppendAllText(Path.Combine(fixture.SetDirectory, "triangle.frag.msl"), " ");

        var time = new WindowTime();
        var platform = new FakePlatform(time);
        using var log = new StringWriter();
        var renderer = new DesktopClearRenderer(platform, time, 1, triangle:
            new DesktopTriangleProbe(platform, fixture.DirectoryPath, TriangleExercise.None, fixture.DirectoryPath));
        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(1, run.ExitCode);
        Assert.IsFalse(platform.Calls.Contains("triangleVertex"));
        var report = ReadEvents(log, "triangleSummary").Single().GetProperty("report");
        StringAssert.Contains(report.GetProperty("error").GetString(), diagnostic);
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    [Timeout(5000)]
    [DataRow(nameof(TriangleExercise.None), "none", 0)]
    [DataRow(nameof(TriangleExercise.CloseAfterQueue), "none", 0)]
    [DataRow(nameof(TriangleExercise.WrongUniform), "Pixel upper", 1)]
    [DataRow(nameof(TriangleExercise.WrongExpectation), "Pixel upper", 1)]
    [DataRow(nameof(TriangleExercise.None), "timed out", 1)]
    [DataRow(nameof(TriangleExercise.None), "Empty or invalid capture", 1)]
    public void TriangleRetiresOnlyAfterCompletionAndReportsFailures(string exerciseName, string diagnostic, int exitCode)
    {
        var exercise = Enum.Parse<TriangleExercise>(exerciseName);
        using var fixture = new TriangleFixture("osx-arm64");
        fixture.Publish();
        var time = new WindowTime();
        var timedOut = diagnostic == "timed out";
        var platform = new FakePlatform(time)
        {
            AllowUnsignaledTriangleFenceRelease = timedOut,
            EmptyTriangleDownload = diagnostic == "Empty or invalid capture"
        };
        var polls = 0;
        platform.OnCall = call =>
        {
            if (call != "pollFence:1")
                return;

            if (timedOut)
                time.Milliseconds += 5_000;
            else if (++polls == 3)
                platform.CompletedFences.Add(1);
        };
        using var log = new StringWriter();
        var renderer = new DesktopClearRenderer(platform, time, 1 + (exercise == TriangleExercise.CloseAfterQueue ? 1 : 0),
            triangle: new DesktopTriangleProbe(platform, fixture.DirectoryPath, exercise, fixture.DirectoryPath));
        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(exitCode, run.ExitCode);
        var report = ReadEvents(log, "triangleSummary").Single().GetProperty("report");
        Assert.IsTrue(report.GetProperty("readbackPendingAtStop").GetBoolean());
        Assert.AreEqual(exercise == TriangleExercise.CloseAfterQueue ? "windowClosed" : "frameLimitReached",
            report.GetProperty("pumpExit").GetString());
        if (exitCode != 0)
            StringAssert.Contains(report.GetProperty("error").GetString(), diagnostic);
        else
            Assert.AreEqual(0, report.GetProperty("maximumError").GetInt32());

        var mapCall = platform.Calls.IndexOf("mapTriangle");
        Assert.AreEqual(timedOut, mapCall < 0);
        if (!timedOut)
            Assert.IsTrue(mapCall > platform.Calls.LastIndexOf("pollFence:1"));
        Assert.IsTrue(platform.Calls.IndexOf("releaseTriangleDownload") > platform.Calls.IndexOf("releaseFence:1"));
        Assert.IsTrue(platform.Calls.IndexOf("releaseTriangleTarget") < platform.Calls.IndexOf("releaseGpu"));
        var summaryPath = report.GetProperty("summaryPath").GetString()!;
        Assert.IsTrue(File.Exists(summaryPath));
        var capture = report.GetProperty("capture").GetString();
        if (timedOut || platform.EmptyTriangleDownload)
            Assert.IsNull(capture);
        else
        {
            Assert.IsNotNull(capture);
            Assert.IsTrue(new FileInfo(Path.Combine(Path.GetDirectoryName(summaryPath)!, capture)).Length > 8);
        }
        AssertRenderRetired(renderer, platform, log);
    }

    [TestMethod]
    public void TriangleDiscardsReadbackWhenSubmissionFails()
    {
        using var fixture = new TriangleFixture("osx-arm64");
        fixture.Publish();
        var time = new WindowTime();
        var platform = new FakePlatform(time) { FailingCall = "submit:1" };
        using var log = new StringWriter();
        var renderer = new DesktopClearRenderer(platform, time, 1, triangle:
            new DesktopTriangleProbe(platform, fixture.DirectoryPath, TriangleExercise.None, fixture.DirectoryPath));

        var run = RunRender(time, platform, renderer, log);

        Assert.AreEqual(1, run.ExitCode);
        Assert.IsFalse(platform.Calls.Contains("mapTriangle"));
        var report = ReadEvents(log, "triangleSummary").Single().GetProperty("report");
        StringAssert.Contains(report.GetProperty("error").GetString(), "submit:1");
        Assert.IsNull(report.GetProperty("capture").GetString());
        AssertRenderRetired(renderer, platform, log);
    }

    private sealed class TriangleFixture : IDisposable
    {
        private static readonly string Key = new('a', 64);
        private readonly string target;

        public TriangleFixture(string target, bool cube = false)
        {
            this.target = target;
            DirectoryPath = Directory.CreateTempSubdirectory("alpine-triangle-").FullName;
            Directory.CreateDirectory(SetDirectory);
            var (format, code, location) = target == "osx-arm64"
                ? ("msl", "#include <metal_stdlib>"u8.ToArray(), "buffer(0)")
                : ("dxil", "DXBC"u8.ToArray(), "b0,space3");
            var source = cube ? "cube" : "triangle";
            var vertex = CreateStage("vert", "vertex", cube ? "CubeVS" : "TriangleVS", "vs_6_0", cube ? 1 : 0);
            var fragment = CreateStage("frag", "fragment", cube ? "CubePS" : "TrianglePS", "ps_6_0", cube ? 0 : 1);
            if (cube)
            {
                vertex["bindings"] = JsonSerializer.SerializeToNode(new[]
                {
                    new
                    {
                        name = "CubeDraw", kind = "uniformBuffer", slot = 0, count = 1, access = "read",
                        binding = format == "msl" ? location : "b0,space1", size = 80,
                        members = new[] { "Column0", "Column1", "Column2", "Column3", "Tint" }
                            .Select((name, index) => new { name, type = "float4", offset = 16 * index, size = 16 })
                    }
                });
            }
            else
                fragment["bindings"] = JsonNode.Parse($$"""
                [{
                  "name": "TriangleColor", "kind": "uniformBuffer", "slot": 0, "count": 1, "access": "read",
                  "binding": "{{location}}", "size": 32, "members": [
                    {"name":"Tint","type":"float4","offset":0,"size":16},
                    {"name":"Bias","type":"float4","offset":16,"size":16}
                  ]
                }]
                """);
            Manifest = new()
            {
                ["key"] = Key, ["schema"] = 1, ["target"] = target, ["sdl"] = "3.4.20",
                ["format"] = format, ["shaders"] = new JsonArray(vertex, fragment)
            };

            JsonObject CreateStage(string suffix, string stage, string entry, string profile, int uniforms)
            {
                var id = $"{source}.{suffix}";
                var artifact = $"{id}.{format}";
                File.WriteAllBytes(Path.Combine(SetDirectory, artifact), code);
                return new()
                {
                    ["id"] = id, ["artifact"] = artifact, ["source"] = $"{source}.hlsl",
                    ["stage"] = stage, ["entry"] = entry, ["profile"] = profile, ["sha256"] = TriangleShaderSet.Digest(code),
                    ["size"] = code.Length, ["samplerPairs"] = new JsonArray(), ["bindings"] = new JsonArray(),
                    ["sdlCounts"] = new JsonObject
                    {
                        ["numSamplers"] = 0, ["numStorageTextures"] = 0, ["numStorageBuffers"] = 0,
                        ["numUniformBuffers"] = uniforms
                    }
                };
            }
        }

        public string DirectoryPath { get; }
        public string SetDirectory => Path.Combine(DirectoryPath, "sets", Key);
        public JsonObject Manifest { get; }

        public void Publish()
        {
            File.WriteAllText(Path.Combine(DirectoryPath, "current.json"),
                JsonSerializer.Serialize(new { schema = 1, target, key = Key, manifest = $"sets/{Key}/manifest.json" }));
            File.WriteAllText(Path.Combine(SetDirectory, "manifest.json"), Manifest.ToJsonString());
        }

        public void Dispose() => Directory.Delete(DirectoryPath, recursive: true);
    }

    private sealed partial class FakePlatform : IDesktopTrianglePlatform
    {
        private int pipelineAttempts;
        private int shadersCreated;
        private int downloadFrame;
        private byte[] triangleBytes = [];
        public bool AllowUnsignaledTriangleFenceRelease { get; init; }
        public bool EmptyTriangleDownload { get; init; }

        public nint CreateTriangleShader(GpuTriangleShader shader)
        {
            Record(shader.Fragment ? "triangleFragment" : "triangleVertex");
            return 10 + ++shadersCreated;
        }

        public nint CreateTrianglePipeline(nint vertex, nint fragment, GpuTrianglePipelineState state)
        {
            Record($"trianglePipeline:{++pipelineAttempts}");
            return 100 + pipelineAttempts;
        }

        public nint CreateTriangleTarget(GpuTriangleTarget target)
        {
            if (cubeMode)
            {
                Record($"cubeColor:{target.Width}x{target.Height}");
                return ++cubeResource;
            }
            Record("triangleTarget");
            return 14;
        }

        public nint CreateTriangleDownload(int byteCount)
        {
            Record("triangleDownload");
            triangleBytes = new byte[byteCount];
            return 15;
        }

        public void RecordTriangle(GpuCommands commands, nint pipeline, nint texture, GpuTriangleTarget target,
            GpuClearColor background, ReadOnlySpan<byte> uniform, nint download, out GpuDrawable? acquired)
        {
            Assert.AreEqual(activeCommand, (int)commands.Handle);
            hasTexture = true;
            acquired = new(1920, 1080);
            Record($"drawTriangle:{activeCommand}");
            if (download == 0)
                return;

            Assert.AreEqual(0, downloadFrame);
            downloadFrame = activeCommand;
            var tint = BinaryPrimitives.ReadSingleLittleEndian(uniform);
            Put(148, 48, 54, 135, tint == 0.75f ? (byte)36 : (byte)193, 223);
            Put(77, 132, 53, 55, 155, 223);
            Put(222, 130, 94, 57, 31, 223);
            Put(25, 30, 24, 16, 8, 255);
            Put(270, 166, 24, 16, 8, 255);

            void Put(int x, int y, byte b, byte g, byte r, byte a)
            {
                var offset = y * target.RowPitchBytes + 4 * x;
                ReadOnlySpan<byte> pixel = [b, g, r, a];
                pixel.CopyTo(triangleBytes.AsSpan(offset, 4));
            }
        }

        public byte[] ReadTriangleDownload(nint download, int byteCount)
        {
            Assert.IsTrue(CompletedFences.Contains(downloadFrame));
            Record("mapTriangle");
            return EmptyTriangleDownload ? [] : triangleBytes;
        }

        public void ReleaseTriangleShader(nint shader) => Record($"releaseTriangleShader:{shader}");
        public void ReleaseTrianglePipeline(nint pipeline) => Record($"releaseTrianglePipeline:{pipeline}");
        public void ReleaseTriangleTarget(nint texture) =>
            Record(cubeMode ? $"releaseCubeTexture:{texture}" : "releaseTriangleTarget");
        public void ReleaseTriangleDownload(nint download) => Record("releaseTriangleDownload");

        public void QueueTriangleWindowClose()
        {
            var pendingFrame = RecoveryUploadCommand != 0 ? RecoveryUploadCommand : downloadFrame;
            Assert.IsTrue(PendingFences.Contains(pendingFrame));
            Assert.IsFalse(CompletedFences.Contains(pendingFrame));
            QueueChange(WindowEvent.CloseRequested, State);
        }
    }
}
