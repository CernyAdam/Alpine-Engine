using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

const string Solution = "Alpine.slnx";
const string Core = "src/Alpine.Core/Alpine.Core.csproj";
const string Smoke = "tools/Alpine.PackageSmoke/Alpine.PackageSmoke.csproj";
const string ReleaseOutput = "bin/Release/net10.0";
const string Desktop = "src/Alpine.Desktop/" + ReleaseOutput + "/Alpine.Desktop.dll";
const string Headless = "src/Alpine.Headless/" + ReleaseOutput + "/Alpine.Headless.dll";
const string PackageSmoke = "tools/Alpine.PackageSmoke/" + ReleaseOutput + "/Alpine.PackageSmoke.dll";
string[] serial = ["-m:1", "-nr:false"];
string[] build = ["--configuration", "Release", .. serial, "-p:UseSharedCompilation=false"];
var root = Directory.GetCurrentDirectory();

if (!File.Exists(Solution) || !File.Exists("global.json"))
{
    Console.Error.WriteLine("Run the verifier from the Alpine Engine Git root.");
    return 2;
}

var desktopCheck = args is ["--desktop", "window" or "cycles" or "input"] ? args[1] : null;
var requiredTarget = args is ["--require-target", "osx-arm64" or "win-x64", ..] ? args[1] : null;
var cacheArgs = requiredTarget is null ? args : args[2..];
var offlineCache = cacheArgs is ["--offline-cache", var cache] && Directory.Exists(cache) ? Path.GetFullPath(cache) : null;
if (desktopCheck is null && cacheArgs.Length != 0 && offlineCache is null)
{
    Console.Error.WriteLine("dotnet run --project tools/Alpine.Verify --configuration Release -- [--require-target osx-arm64|win-x64] [--offline-cache <directory>] | --desktop window|cycles|input");
    return 2;
}

var os = OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows" :
    OperatingSystem.IsLinux() ? "Linux" : "Other";
var osArchitecture = RuntimeInformation.OSArchitecture;
var processArchitecture = RuntimeInformation.ProcessArchitecture;
var nativeTarget = (os, osArchitecture, processArchitecture) switch
{
    ("macOS", Architecture.Arm64, Architecture.Arm64) => "osx-arm64",
    ("Windows", Architecture.X64, Architecture.X64) => "win-x64",
    _ => null
};

var steps = new Dictionary<string, CheckResult>();
string? sdkVersion = null;
var exitCode = 1;
var scratchCleanupFailed = false;
var startedUtc = DateTimeOffset.UtcNow;
var reportPath = $"artifacts/e1-verify/{Guid.NewGuid():N}.json";
var reportOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

foreach (var name in new[] { "sdk", "lockedRestore", "releaseBuild", "tests", "headlessDependencyBoundary",
    "isolatedPackage", "repeatableReplay", "nativeDiagnostics" })
{
    steps.Add(name, new(name == "sdk" || desktopCheck is null ? "notReached" : "desktopOnly"));
}
foreach (var name in new[] { "window", "cycles", "input" })
    steps.Add("desktop-" + name, new(name == desktopCheck ? "notReached" : "manualOptInRequired"));

DirectoryInfo? scratch = null;
try
{
    await Check("sdk", async _ =>
    {
        using var settings = JsonDocument.Parse(File.ReadAllText("global.json"));
        var pin = Version.Parse(settings.RootElement.GetProperty("sdk").GetProperty("version").GetString()!);
        var selected = (await Dotnet(["--version"], 20)).Output.Trim();
        Require(Version.TryParse(selected, out var version) && version.Revision == -1 &&
            version.Major == pin.Major && version.Minor == pin.Minor &&
            version.Build / 100 == pin.Build / 100 && version >= pin, "sdkDoesNotMatchPin");
        sdkVersion = selected;
        Require(requiredTarget is null || nativeTarget == requiredTarget, "runnerArchitectureMismatch");
    });

    if (desktopCheck is null)
        await VerifyAutomation();
    else
        await VerifyDesktop(desktopCheck);
    exitCode = 0;
}
catch (CheckFailed error)
{
    exitCode = error.ExitCode;
}
finally
{
    try
    {
        scratch?.Delete(recursive: true);
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
    {
        scratchCleanupFailed = true;
        if (exitCode == 0)
            exitCode = 1;
        Console.Error.WriteLine("FAIL temporary directory cleanup");
    }

    Directory.CreateDirectory("artifacts/e1-verify");
    File.WriteAllText(reportPath, JsonSerializer.Serialize(new
    {
        schema = 1,
        startedUtc,
        mode = desktopCheck ?? "automation",
        status = exitCode == 0 ? "pass" : "fail",
        exitCode,
        os,
        osArchitecture = osArchitecture.ToString(),
        processArchitecture = processArchitecture.ToString(),
        runtime = Environment.Version.ToString(),
        sdkVersion,
        nativeTarget,
        requiredTarget,
        scratchCleanupFailed,
        restoreMode = offlineCache is null ? "configuredSources" : "offlineCache",
        checks = steps
    }, reportOptions) + "\n");
    Console.WriteLine($"Summary written to {reportPath}");
    foreach (var (name, step) in steps.Where(entry => entry.Value.Status == "skipped"))
        Console.WriteLine($"SKIPPED {name} ({step.Reason})");
}

return exitCode;

async Task VerifyAutomation()
{
    async Task Restore(string project)
    {
        string[] source = offlineCache is null ? [] :
            ["--source", offlineCache, "--packages", offlineCache, "-p:NuGetAudit=false"];
        await Dotnet(["restore", project, "--locked-mode", .. serial, .. source], 360);
    }

    await Check("lockedRestore", async _ =>
    {
        await Restore(Solution);
        await Restore(Smoke);
    });
    await Check("releaseBuild", async _ =>
    {
        await Dotnet(["build", Solution, "--no-restore", .. build], 240);
        await Dotnet(["build", Smoke, "--no-restore", .. build], 120);
    });

    var dependencyPasses = new HashSet<string>(StringComparer.Ordinal);
    await Check("tests", async step =>
    {
        var testDirectory = Path.Combine(GetScratch(), "TestResults");
        var result = await Dotnet(["test", Solution, "--configuration", "Release", "--no-build",
            .. serial, "--logger", "trx", "--results-directory", testDirectory,
            "--", "RunConfiguration.TreatNoTestsAsError=true"], 180, allowFailure: true);
        var reports = Directory.Exists(testDirectory) ? Directory.GetFiles(testDirectory, "*.trx") : [];
        var total = 0;
        var executed = 0;
        var passed = 0;
        var failed = 0;
        var passedByClass = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var report in reports)
        {
            var run = XDocument.Load(report).Root!;
            var ns = run.Name.Namespace;
            var counters = run.Element(ns + "ResultSummary")?.Element(ns + "Counters");
            Require(counters is not null, "missingTrxCounters");
            total += (int)counters!.Attribute("total")!;
            executed += (int)counters.Attribute("executed")!;
            passed += (int)counters.Attribute("passed")!;
            failed += (int)counters.Attribute("failed")!;
            var classes = run.Descendants(ns + "UnitTest").ToDictionary(
                test => (string)test.Attribute("id")!,
                test => (string?)test.Element(ns + "TestMethod")?.Attribute("className"),
                StringComparer.Ordinal);
            foreach (var test in run.Descendants(ns + "UnitTestResult").Where(test => (string?)test.Attribute("outcome") == "Passed"))
            {
                dependencyPasses.Add((string)test.Attribute("testName")!);
                if (classes.TryGetValue((string)test.Attribute("testId")!, out var name) && name is not null)
                    passedByClass[name] = passedByClass.GetValueOrDefault(name) + 1;
            }
        }
        step.Evidence = new { total, executed, passed, failed, skipped = total - executed, passedByClass };
        if (result.ExitCode != 0)
            throw new CheckFailed(total == 0 ? "testCommandFailedWithoutResults" : "subcommandFailed", result.ExitCode);
        Require(total > 0 && executed > 0 && passed > 0, "noTestsRan");
        Require(failed == 0, "testsFailed");
    });
    await Check("headlessDependencyBoundary", _ =>
    {
        Require(dependencyPasses.Contains("ProductionProjectsFollowTheDependencyGraph") &&
            dependencyPasses.Contains("HeadlessOutputHasOnlyManagedEngineDependencies"), "dependencyTestsDidNotPass");
        return Task.CompletedTask;
    });

    await Check("isolatedPackage", async step =>
    {
        var version = (await Dotnet(["msbuild", Core, "-nologo", "-getProperty:PackageVersion", "-p:Configuration=Release", .. serial], 30)).Output.Trim();
        Require(Regex.IsMatch(version, @"\A\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?\z"), "invalidPackageVersion");
        var staging = Path.Combine(GetScratch(), "Package staging");
        var feed = Path.Combine(staging, "artifacts", "packages", version);
        Directory.CreateDirectory(feed);
        File.Copy("global.json", Path.Combine(staging, "global.json"));
        File.Copy(Solution, Path.Combine(staging, Solution));
        await Dotnet(["pack", Core, "--configuration", "Release", "--no-build", "--no-restore",
            "--output", feed, .. serial], 90);
        var tool = Path.Combine(root, PackageSmoke);
        await Dotnet([tool, "write-lock", version], 30, directory: staging);
        await Dotnet([tool, "smoke", $"artifacts/packages/{version}/engine.lock.json"], 180, directory: staging);
        step.Evidence = new { packageVersion = version };
    });

    await Check("repeatableReplay", async step =>
    {
        var reference = Path.Combine(root, "docs/e1/examples/gate-reference.json");
        var expected = File.ReadAllText(reference).Replace("\r\n", "\n", StringComparison.Ordinal);
        var headless = Path.Combine(root, Headless);
        var directory = GetScratch();
        const string report = "gate-run.json";
        var first = await Dotnet([headless, "--scenario", "gate", "--seed", "41", "--ticks", "12",
            "--culture", "en-US", "--expect", reference, "--report", report], 30, directory, displayFree: true);
        var second = await Dotnet([headless, "--replay", report, "--culture", "fr-FR", "--frames-ms", "25,115,40",
            "--expect", reference], 30, directory, displayFree: true);
        var third = await Dotnet([headless, "--replay", report, "--culture", "ar-SA", "--frames-ms", "1290",
            "--expect", reference], 30, directory, displayFree: true);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        Require(first.OutputBytes.AsSpan().SequenceEqual(expectedBytes) &&
            second.OutputBytes.AsSpan().SequenceEqual(expectedBytes) &&
            third.OutputBytes.AsSpan().SequenceEqual(expectedBytes) &&
            File.ReadAllBytes(Path.Combine(directory, report)).AsSpan().SequenceEqual(expectedBytes), "replayBytesDiffer");
        using var fixture = JsonDocument.Parse(expected);
        var fingerprint = fixture.RootElement.GetProperty("finalStateFingerprint").GetString();
        Require(fingerprint is not null && Regex.IsMatch(fingerprint, @"\A[0-9a-f]{64}\z"), "invalidReplayFingerprint");
        step.Evidence = new
        {
            scenario = "gate", seed = 41, completedTicks = 12, processes = 3,
            referenceSha256 = Convert.ToHexStringLower(SHA256.HashData(expectedBytes)),
            finalStateFingerprint = fingerprint
        };
    });
    if (nativeTarget is null)
    {
        steps["nativeDiagnostics"].Reason = "unsupportedNativeTarget";
        return;
    }
    await Check("nativeDiagnostics", async step =>
    {
        var result = await Dotnet([Desktop, "--diagnostics"], 25, displayFree: true);
        var probe = DiagnosticRecords(result.Error).Single(record => Event(record) == "sdlNativeProbe");
        var version = probe.GetProperty("nativeVersion").GetString();
        Require(result.OutputBytes.Length == 0 && probe.GetProperty("error").ValueKind == JsonValueKind.Null &&
            probe.GetProperty("target").GetString() == nativeTarget &&
            probe.GetProperty("osArchitecture").GetString() == osArchitecture.ToString() &&
            probe.GetProperty("processArchitecture").GetString() == processArchitecture.ToString() &&
            version == probe.GetProperty("expectedNativeVersion").GetString() &&
            version is not null && Regex.IsMatch(version, @"\A\d+\.\d+\.\d+\z"), "invalidNativeProbe");
        step.Evidence = new { nativeVersion = version };
    });
}

Task VerifyDesktop(string mode) => Check("desktop-" + mode, async step =>
{
    Require(nativeTarget is not null, "unsupportedNativeTarget");
    string[] command = mode switch
    {
        "cycles" => [Desktop, "--smoke-ms", "250", "--cycles", "100"],
        "input" => [Desktop, "--input-diagnostics"],
        _ => [Desktop]
    };
    var result = await Dotnet(command, mode switch { "cycles" => 180, "input" => 720, _ => 120 },
        showDiagnostics: mode != "cycles");
    var records = DiagnosticRecords(result.Error).ToArray();
    var driver = nativeTarget == "osx-arm64" ? "cocoa" : "windows";
    var expectedCycles = mode == "cycles" ? 100 : 1;
    var opened = records.Where(record => Event(record) == "windowOpened").ToArray();
    var ended = records.Where(record => Event(record) == "windowCycleEnded").ToArray();
    Require(opened.Length == expectedCycles && ended.Length == expectedCycles &&
        opened.All(record => record.GetProperty("videoDriver").GetString() == driver), "nativeWindowOrCycleCountMismatch");
    for (var index = 0; index < ended.Length; index++)
    {
        var cycle = ended[index];
        var reason = cycle.GetProperty("reason").GetString();
        var owned = cycle.GetProperty("outstandingOwnedHandles");
        Require(cycle.GetProperty("cycle").GetInt32() == index + 1 &&
            cycle.GetProperty("opened").GetInt32() == index + 1 &&
            cycle.GetProperty("closed").GetInt32() == index + 1 &&
            owned.GetProperty("windows").GetInt32() == 0 &&
            owned.GetProperty("videoSubsystemReferences").GetInt32() == 0 &&
            (mode == "cycles" ? reason == "timedOut" : reason is "windowClosed" or "quitRequested"),
            "windowExitOrOwnershipMismatch");
    }
    Require(mode != "input" || records.Any(record => Event(record) == "inputSummary"), "missingInputSummary");
    step.Evidence = new { videoDriver = driver, opened = opened.Length, closed = ended.Length,
        outstandingWindows = 0, outstandingVideoReferences = 0 };
});

string GetScratch() => (scratch ??= Directory.CreateTempSubdirectory("Alpine E1 verification ")).FullName;

async Task Check(string name, Func<CheckResult, Task> action)
{
    var step = steps[name];
    Console.WriteLine($"RUN {name}");
    try
    {
        await action(step);
        step.Status = "pass";
        step.Reason = null;
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception error) when (error is CheckFailed or IOException or UnauthorizedAccessException or
        Win32Exception or InvalidOperationException or FormatException or ArgumentException or
        JsonException or KeyNotFoundException or System.Xml.XmlException)
    {
        var failure = error as CheckFailed ?? new CheckFailed(error.GetType().Name);
        step.Status = "fail";
        step.Reason = failure.Reason;
        step.ExitCode = failure.ExitCode;
        Console.Error.WriteLine($"FAIL {name} ({step.Reason}, exit {step.ExitCode})");
        throw failure;
    }
}

async Task<CommandResult> Dotnet(string[] arguments, int seconds, string? directory = null,
    bool displayFree = false, bool showDiagnostics = false, bool allowFailure = false)
{
    var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
    {
        WorkingDirectory = directory ?? root,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
        StandardErrorEncoding = Encoding.UTF8
    };
    foreach (var argument in arguments)
        start.ArgumentList.Add(argument);
    start.Environment["DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER"] = "1";
    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    if (displayFree)
    {
        start.Environment.Remove("DISPLAY");
        start.Environment.Remove("WAYLAND_DISPLAY");
        start.Environment["SDL_VIDEO_DRIVER"] = start.Environment["SDL_VIDEODRIVER"] = "alpine-unavailable";
        start.Environment["SDL_AUDIO_DRIVER"] = start.Environment["SDL_AUDIODRIVER"] = "alpine-unavailable";
    }

    if (cancellation.IsCancellationRequested)
        throw new CheckFailed("cancelled", 130);
    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
    deadline.CancelAfter(TimeSpan.FromSeconds(seconds));
    using var process = Process.Start(start) ?? throw new CheckFailed("processStartFailed");
    var output = ReadOutput(process.StandardOutput.BaseStream, deadline.Token);
    var errors = ReadErrors(process.StandardError, showDiagnostics, deadline.Token);
    try
    {
        await Task.WhenAll(process.WaitForExitAsync(deadline.Token), output, errors);
    }
    catch (OperationCanceledException)
    {
        if (!process.HasExited)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            process.WaitForExit(5_000);
        }
        throw cancellation.IsCancellationRequested ? new CheckFailed("cancelled", 130) : new CheckFailed("timeout", 124);
    }
    if (!allowFailure && process.ExitCode != 0)
        throw new CheckFailed("subcommandFailed", process.ExitCode);
    return new(process.ExitCode, await output, await errors);
}

static async Task<byte[]> ReadOutput(Stream source, CancellationToken stop)
{
    using var output = new MemoryStream();
    await source.CopyToAsync(output, stop);
    return output.ToArray();
}

static async Task<string> ReadErrors(StreamReader reader, bool showDiagnostics, CancellationToken stop)
{
    if (!showDiagnostics)
        return await reader.ReadToEndAsync(stop);
    var text = new StringBuilder();
    while (await reader.ReadLineAsync(stop) is { } line)
    {
        Console.Error.WriteLine(line);
        text.AppendLine(line);
    }
    return text.ToString();
}

static IEnumerable<JsonElement> DiagnosticRecords(string lines)
{
    foreach (var line in lines.Split('\n', StringSplitOptions.RemoveEmptyEntries))
    {
        using var record = JsonDocument.Parse(line);
        yield return record.RootElement.Clone();
    }
}

static string? Event(JsonElement record) => record.GetProperty("event").GetString();

static void Require(bool condition, string reason)
{
    if (!condition)
        throw new CheckFailed(reason);
}

sealed class CheckResult(string reason)
{
    public string Status { get; set; } = "skipped";
    public string? Reason { get; set; } = reason;
    public int? ExitCode { get; set; }
    public object? Evidence { get; set; }
}

sealed class CheckFailed(string reason, int exitCode = 1) : Exception
{
    public string Reason { get; } = reason;
    public int ExitCode { get; } = exitCode;
}

sealed record CommandResult(int ExitCode, byte[] OutputBytes, string Error)
{
    public string Output => Encoding.UTF8.GetString(OutputBytes);
}
