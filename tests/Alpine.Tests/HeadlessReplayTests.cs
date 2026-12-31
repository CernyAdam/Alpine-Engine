using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class HeadlessReplayTests
{
    private static readonly string Reference = Path.Combine(AppContext.BaseDirectory, "gate-reference.json");

    [TestMethod]
    public async Task GateReferenceMatchesInFreshProcessesAcrossCulturesAndFramePartitions()
    {
        var stepped = await RunHeadless("--scenario", "gate", "--seed", "41", "--ticks", "12",
            "--culture", "en-US", "--expect", Reference);
        var shortFrames = await RunHeadless("--replay", Reference, "--culture", "fr-FR",
            "--frames-ms", "25,115,40", "--expect", Reference);
        var longFrame = await RunHeadless("--replay", Reference, "--culture", "ar-SA",
            "--frames-ms", "1290", "--expect", Reference);

        foreach (var run in new[] { stepped, shortFrames, longFrame })
        {
            Assert.AreEqual(0, run.ExitCode, run.Error);
            CollectionAssert.AreEqual(new[] { "initializing", "running", "stopping", "disposed" },
                run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                    .Select(line =>
                    {
                        using var diagnostic = JsonDocument.Parse(line);
                        return diagnostic.RootElement.GetProperty("event").GetString();
                    }).ToArray());
        }
        Assert.AreEqual(stepped.Output, shortFrames.Output);
        Assert.AreEqual(stepped.Output, longFrame.Output);
        Assert.AreEqual(File.ReadAllText(Reference).TrimEnd('\r', '\n') + "\n", stepped.Output);
        using var report = JsonDocument.Parse(stepped.Output);
        var result = report.RootElement;
        Assert.AreEqual(12, result.GetProperty("completedTicks").GetInt32());
        Assert.AreEqual(2, result.GetProperty("committedEventCount").GetInt32());
        Assert.AreEqual(1, result.GetProperty("duplicateCount").GetInt32());
        Assert.AreEqual(1, result.GetProperty("invariants").GetProperty("waitingTokenCount").GetInt32());
        Assert.AreEqual(4, result.GetProperty("invariants").GetProperty("admittedTokenCount").GetInt32());
    }

    [TestMethod]
    public async Task ZeroTickAndFixedTickBoundariesAreExplicit()
    {
        var zero = await RunHeadless("--scenario", "gate", "--seed", "-2147483648", "--ticks", "0",
            "--frames-ms", "1,80");
        Assert.AreEqual(0, zero.ExitCode, zero.Error);
        using var zeroReport = JsonDocument.Parse(zero.Output);
        var result = zeroReport.RootElement;
        Assert.AreEqual(0, result.GetProperty("completedTicks").GetInt32());
        Assert.AreEqual(0, result.GetProperty("committedEventCount").GetInt32());
        Assert.AreEqual(0, result.GetProperty("duplicateCount").GetInt32());
        Assert.AreEqual(4, result.GetProperty("invariants").GetProperty("waitingTokenCount").GetInt32());

        var two = await RunHeadless("--scenario", "gate", "--seed", "41", "--ticks", "2");
        Assert.AreEqual(0, two.ExitCode, two.Error);
        using var twoReport = JsonDocument.Parse(two.Output);
        result = twoReport.RootElement;
        Assert.AreEqual(2, result.GetProperty("completedTicks").GetInt32());
        Assert.AreEqual(1, result.GetProperty("committedEventCount").GetInt32());
        Assert.AreEqual(1, result.GetProperty("duplicateCount").GetInt32());
        Assert.AreEqual(3, result.GetProperty("invariants").GetProperty("waitingTokenCount").GetInt32());
    }

    [TestMethod]
    public async Task InvalidInputAndFailedAssertionsPreserveAnExistingReport()
    {
        var directory = Directory.CreateTempSubdirectory("alpine-replay-");
        try
        {
            var reportPath = Path.Combine(directory.FullName, "report with spaces.json");
            File.WriteAllText(reportPath, "old report");
            var replayPath = Path.Combine(directory.FullName, "recorded.json");
            File.WriteAllText(replayPath, File.ReadAllText(Reference), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var good = await RunHeadless("--replay", replayPath, "--expect", Reference, "--report", reportPath);
            Assert.AreEqual(0, good.ExitCode, good.Error);
            var prior = File.ReadAllBytes(reportPath);
            Assert.AreEqual(good.Output, File.ReadAllText(reportPath));

            var changedPath = Path.Combine(directory.FullName, "changed.json");
            File.WriteAllText(changedPath, good.Output.Replace("\"tick\":4", "\"tick\":7", StringComparison.Ordinal));
            var changed = await RunHeadless("--replay", changedPath, "--expect", Reference, "--report", reportPath);
            Assert.AreEqual(4, changed.ExitCode, changed.Error);
            Assert.AreEqual("", changed.Output);
            StringAssert.Contains(changed.Error, "Replay assertion failed");
            StringAssert.Contains(changed.Error, "finalStateFingerprint");

            var differentSeed = await RunHeadless("--scenario", "gate", "--seed", "42", "--ticks", "12",
                "--expect", Reference, "--report", reportPath);
            Assert.AreEqual(4, differentSeed.ExitCode, differentSeed.Error);
            Assert.AreEqual("", differentSeed.Output);
            StringAssert.Contains(differentSeed.Error, "invariants");

            foreach (var (arguments, message) in new (string[], string)[]
            {
                (["--report", reportPath], "--scenario is required"),
                (["--scenario", "gate", "--seed", "41", "--report", reportPath, "--ticks"], "--ticks requires a value"),
                (["--scenario", "gate", "--seed", "1,000", "--ticks", "12"], "--seed requires"),
                (["--scenario", "gate", "--seed", "2147483648", "--ticks", "12"], "--seed requires"),
                (["--scenario", "gate", "--seed", "41", "--ticks", "1.5"], "--ticks requires a signed"),
                (["--scenario", "gate", "--seed", "41", "--ticks", "-1"], "between 0 and 10000"),
                (["--scenario", "gate", "--seed", "41", "--ticks", "10001"], "between 0 and 10000"),
                (["--scenario", "unknown", "--seed", "41", "--ticks", "12"], "Unknown scenario"),
                (["--replay", Reference, "--seed", "42"], "Choose either --replay"),
                (["--replay", Reference, "--frames-ms", "0"], "between 1 and 10000"),
                (["--replay", Reference, "--unexpected", "1"], "Unknown argument")
            })
            {
                var invalid = await RunHeadless(arguments);
                Assert.AreEqual(1, invalid.ExitCode, invalid.Error);
                Assert.AreEqual("", invalid.Output);
                StringAssert.Contains(invalid.Error, message);
            }

            var badReplay = Path.Combine(directory.FullName, "bad-replay.json");
            File.WriteAllText(badReplay, good.Output.Replace("\"id\":102", "\"id\":101", StringComparison.Ordinal));
            var conflict = await RunHeadless("--replay", badReplay, "--report", reportPath);
            Assert.AreEqual(1, conflict.ExitCode, conflict.Error);
            Assert.AreEqual("", conflict.Output);
            StringAssert.Contains(conflict.Error, "A repeated command ID must have the same tick");

            File.WriteAllText(badReplay, good.Output.Replace("\"seed\":41", "\"seed\":41,\"seed\":42",
                StringComparison.Ordinal));
            var invalidJson = await RunHeadless("--replay", badReplay, "--report", reportPath);
            Assert.AreEqual(1, invalidJson.ExitCode, invalidJson.Error);
            Assert.AreEqual("", invalidJson.Output);
            StringAssert.Contains(invalidJson.Error, "seed");
            CollectionAssert.AreEqual(prior, File.ReadAllBytes(reportPath));
            Assert.IsEmpty(Directory.GetFiles(directory.FullName, ".alpine-*.tmp"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task DiagnosticsDescribeTheRuntimeSeparatelyFromReplay()
    {
        var run = await RunHeadless("--diagnostics");
        Assert.AreEqual(0, run.ExitCode, run.Error);
        Assert.AreEqual("", run.Error);
        using var document = JsonDocument.Parse(run.Output);
        var result = document.RootElement;
        Assert.AreEqual(Alpine.Runtime.RuntimeInfo.InformationalVersion, result.GetProperty("build").GetString());
        Assert.IsFalse(string.IsNullOrEmpty(result.GetProperty("osFamily").GetString()));
        Assert.IsFalse(string.IsNullOrEmpty(result.GetProperty("osArchitecture").GetString()));
        Assert.IsFalse(string.IsNullOrEmpty(result.GetProperty("processArchitecture").GetString()));
        StringAssert.StartsWith(result.GetProperty("runtime").GetString()!, ".NET");
    }

    internal static async Task<(int ExitCode, string Output, string Error)> RunHeadless(params string[] args)
    {
        var directory = DependencyTests.HeadlessOutputDirectory;
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.ArgumentList.Add(Path.Combine(directory, "Alpine.Headless.dll"));
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        start.Environment.Remove("DISPLAY");
        start.Environment.Remove("WAYLAND_DISPLAY");
        start.Environment["SDL_VIDEODRIVER"] = "alpine-unavailable";
        start.Environment["SDL_AUDIODRIVER"] = "alpine-unavailable";

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start Alpine.Headless.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            return (process.ExitCode, await output, await errors);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            throw;
        }
    }
}
