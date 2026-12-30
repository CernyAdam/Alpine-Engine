using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Desktop;
using Alpine.Platform.Sdl;
using Alpine.Runtime;

const string Usage = "Usage: Alpine.Desktop [[--input-diagnostics] [--smoke-ms <1-60000> [--cycles <1-100>]] | " +
    "[--input-diagnostics] --render [--frames <1-60000>] | " +
    "--diagnostics [--simulate-sdl-load-failure] | --gpu-probe | --help]";

if (args is ["--help"])
{
    Console.WriteLine(Usage);
    return 0;
}

if (args is ["--diagnostics"] or ["--diagnostics", "--simulate-sdl-load-failure"])
    return RunDiagnostics(args.Length == 2);

var gpuProbe = args is ["--gpu-probe"];
var inputDiagnostics = args is ["--input-diagnostics", ..];
if (inputDiagnostics)
    args = args[1..];

int? smokeMilliseconds = null;
int? frameLimit = null;
var render = false;
var cycles = 1;
if (!gpuProbe && args.Length != 0)
{
    if (args is ["--render"])
    {
        render = true;
    }
    else if (args is ["--render", "--frames", var frameCount] &&
        int.TryParse(frameCount, NumberStyles.None, CultureInfo.InvariantCulture, out var frames) &&
        frames is >= 1 and <= 60_000)
    {
        render = true;
        frameLimit = frames;
    }
    else if (args is ["--smoke-ms", var duration, ..] &&
        int.TryParse(duration, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds) &&
        milliseconds is >= 1 and <= 60_000 &&
        (args.Length == 2 || (args is [_, _, "--cycles", var count] &&
            int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out cycles) &&
            cycles is >= 1 and <= 100)))
    {
        smokeMilliseconds = milliseconds;
    }
    else
    {
        Console.Error.WriteLine(Usage);
        return 1;
    }
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += Cancel;
try
{
    var sleepClock = new DesktopSleepClock();
    var platform = new SdlDesktopWindow();
    var windowHost = new DesktopWindowHost(platform, Console.Error, TimeProvider.System,
        sleepClock, sleepClock.ReadSleepBias);
    if (gpuProbe || render)
    {
        var target = RuntimeInformation.RuntimeIdentifier;
        if (DesktopGpuProbe.RequestForTarget(target) is not { } request)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                severity = "error",
                subsystem = "graphics",
                @event = render ? "renderSummary" : "gpuProbe",
                target,
                error = "unsupportedTarget",
                remediation = "Run on Apple Silicon macOS with the arm64 SDK or Windows x64 with the x64 SDK."
            }));
            return 1;
        }

        var device = new DesktopGpuProbe(platform, target, request);
        if (render)
        {
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System, frameLimit);
            return windowHost.RunRender(device, renderer, cancellation.Token, inputDiagnostics).ExitCode;
        }
        return windowHost.RunGpuProbe(device, cancellation.Token).ExitCode;
    }

    var report = windowHost.Run(smokeMilliseconds, cycles, cancellation.Token, inputDiagnostics);
    if (smokeMilliseconds.HasValue)
        Console.WriteLine(JsonSerializer.Serialize(report, DesktopWindowHost.JsonOptions));
    return report.ExitCode;
}
finally
{
    Console.CancelKeyPress -= Cancel;
}

void Cancel(object? sender, ConsoleCancelEventArgs eventArgs)
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
}

static int RunDiagnostics(bool injectResolverFailure)
{
    var operationId = Guid.NewGuid();
    var build = RuntimeInfo.InformationalVersion;
    var result = SdlPlatform.Probe(injectResolverFailure);
    Console.Error.WriteLine(JsonSerializer.Serialize(new
    {
        severity = result.Error is null ? "information" : "error",
        subsystem = "platform",
        @event = "sdlNativeProbe",
        build,
        operationId,
        host = "desktop",
        utc = DateTimeOffset.UtcNow,
        osFamily = result.OsFamily,
        osArchitecture = result.OsArchitecture.ToString(),
        processArchitecture = result.ProcessArchitecture.ToString(),
        target = result.Target,
        expectedLibrary = result.ExpectedLibrary,
        expectedNativeVersion = result.ExpectedNativeVersion,
        nativeVersion = result.NativeVersion,
        error = result.Error,
        remediation = result.Remediation,
        injectedResolverFailure = injectResolverFailure
    }));
    return result.Error is null ? 0 : 1;
}
