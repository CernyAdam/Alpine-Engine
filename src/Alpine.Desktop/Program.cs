using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Alpine.Desktop;
using Alpine.Platform.Sdl;
using Alpine.Runtime;

const string Usage = "Usage: Alpine.Desktop [[--input-diagnostics] [--smoke-ms <1-60000> [--cycles <1-100>]] | " +
    "[--input-diagnostics] --render [--frames <1-60000>] | --resize-probe | " +
    "--triangle [--shader-dir <target-directory>] [--exercise <wrong-uniform|wrong-expectation|close-after-queue>] | " +
    "--triangle-reload " + DesktopPaths.ReloadUsage + " | (--cube | --cube-probe) [--shader-dir <target-directory>] | " +
    "--material-probe [--shader-dir <target-directory>] [--exercise <flipped-texture|wrong-gamma|close-during-upload>] | " +
    "(--chair | --chair-probe) [--shader-dir <target-directory>] [--chair-bundle <file>] [--exercise wrong-anchor] | " +
    "(--hillside | --hillside-probe) [--shader-dir <target-directory>] [--chair-bundle <file>] " +
    "[--exercise <close-during-upload|recover-during-upload|fail-recreation> (probe only)] | " +
    "(--carriers | --carriers-probe) [--shader-dir <target-directory>] [--chair-bundle <file>] | " +
    "--hillside-stress [--shader-dir <target-directory>] | --diagnostics [--simulate-sdl-load-failure] | --gpu-probe | --help]";

if (args is ["--help"])
{
    Console.WriteLine(Usage);
    return 0;
}

if (args is ["--diagnostics"] or ["--diagnostics", "--simulate-sdl-load-failure"])
    return RunDiagnostics(args.Length == 2);

var gpuProbe = args is ["--gpu-probe"];
var resizeProbe = args is ["--resize-probe"];
var reload = args switch
{
    ["--triangle-reload", var fixture] when !string.IsNullOrWhiteSpace(fixture) => fixture,
    ["--triangle-reload"] => DesktopPaths.ReloadFixture,
    _ => null
};
var triangle = args is ["--triangle", ..] || reload is not null;
var cubeProbe = args is ["--cube-probe", ..];
var cube = cubeProbe || args is ["--cube", ..];
var chairProbe = args is ["--chair-probe", ..];
var chair = chairProbe || args is ["--chair", ..];
var carrierProbe = args is ["--carriers-probe", ..];
var carriers = carrierProbe || args is ["--carriers", ..];
var material = args is ["--material-probe", ..];
HillsideMode? hillside = args.FirstOrDefault() switch
{
    "--hillside" => HillsideMode.Preview,
    "--hillside-probe" => HillsideMode.Capture,
    "--hillside-stress" => HillsideMode.Stress,
    _ => null
};
string? shaderDirectory = null;
string? bundle = null;
var wrongAnchor = false;
var recovery = RecoveryExercise.None;
if (chair || carriers || hillside.HasValue)
{
    for (var i = 1; i < args.Length; i += 2)
    {
        if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
            return InvalidSceneOptions();
        switch (args[i])
        {
            case "--chair-bundle" when bundle is null && hillside != HillsideMode.Stress: bundle = args[i + 1]; break;
            case "--shader-dir" when shaderDirectory is null: shaderDirectory = args[i + 1]; break;
            case "--exercise" when chairProbe && !wrongAnchor && args[i + 1] == "wrong-anchor": wrongAnchor = true; break;
            case "--exercise" when hillside == HillsideMode.Capture && recovery == RecoveryExercise.None:
                recovery = args[i + 1] switch
                {
                    "close-during-upload" => RecoveryExercise.CloseDuringUpload,
                    "recover-during-upload" => RecoveryExercise.RecoverDuringUpload,
                    "fail-recreation" => RecoveryExercise.FailRecreation,
                    _ => RecoveryExercise.None
                };
                if (recovery == RecoveryExercise.None)
                    return InvalidSceneOptions();
                break;
            default: return InvalidSceneOptions();
        }
    }
}
int InvalidSceneOptions()
{
    Console.Error.WriteLine(Usage);
    return 1;
}
var exercise = TriangleExercise.None;
if (triangle && reload is null && !ReadTriangleOptions(args.AsSpan(1), out shaderDirectory, out exercise))
{
    Console.Error.WriteLine(Usage);
    return 1;
}
if (cube && args.Length != 1)
{
    if (args is not [_, "--shader-dir", var directory] || string.IsNullOrWhiteSpace(directory))
    {
        Console.Error.WriteLine(Usage);
        return 1;
    }
    shaderDirectory = directory;
}
var materialExercise = MaterialExercise.None;
if (material && !ReadMaterialOptions(args.AsSpan(1), out shaderDirectory, out materialExercise))
{
    Console.Error.WriteLine(Usage);
    return 1;
}
var inputDiagnostics = args is ["--input-diagnostics", ..];
if (inputDiagnostics)
    args = args[1..];

int? smokeMilliseconds = null;
int? frameLimit = null;
var render = resizeProbe;
var cycles = 1;
if (!gpuProbe && !resizeProbe && !triangle && !cube && !material && !chair && !carriers && !hillside.HasValue && args.Length != 0)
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
    if (gpuProbe || render || triangle || cube || material || chair || carriers || hillside.HasValue)
    {
        var target = RuntimeInformation.RuntimeIdentifier;
        if (DesktopGpuProbe.RequestForTarget(target) is not { } request)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                severity = "error",
                subsystem = "graphics",
                @event = recovery != RecoveryExercise.None ? "uploadRecoverySummary" : hillside == HillsideMode.Stress ? "hillsideStressSummary" : hillside.HasValue ? "hillsideSummary" : carriers ? "carrierSummary" : chair ? "chairSummary" : material ? "materialSummary" : cube ? "cubeSummary" : triangle ? "triangleSummary" : render ? "renderSummary" : "gpuProbe",
                target,
                error = "unsupportedTarget",
                remediation = "Run on Apple Silicon macOS with the arm64 SDK or Windows x64 with the x64 SDK."
            }));
            return 1;
        }

        var device = new DesktopGpuProbe(platform, target, request);
        shaderDirectory ??= DesktopPaths.Shaders(target);
        if (carriers)
        {
            var probe = new CarrierHillside(platform, shaderDirectory, bundle ?? DesktopPaths.ChairBundle, carrierProbe,
                DesktopPaths.Evidence("e3-11"));
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System,
                carrierProbe ? MaterialSession.FrameLimit : null, material: probe);
            return windowHost.RunRender(device, renderer, cancellation.Token,
                afterRender: carrierProbe ? () => probe.ObserveResize(renderer) : null).ExitCode;
        }
        if (hillside is { } mode)
        {
            var probe = new HillsideProbe(platform, shaderDirectory, bundle ?? DesktopPaths.ChairBundle, mode,
                DesktopPaths.Evidence(recovery == RecoveryExercise.None ? "e2-10" : "e2-11"), recovery);
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System,
                mode == HillsideMode.Preview ? null : MaterialSession.FrameLimit, material: probe);
            return windowHost.RunRender(device, renderer, cancellation.Token).ExitCode;
        }
        if (chair)
        {
            var probe = new ChairProbe(platform, shaderDirectory, bundle ?? DesktopPaths.ChairBundle,
                chairProbe, wrongAnchor, DesktopPaths.Evidence("e2-09"));
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System, chairProbe ? MaterialSession.FrameLimit : null,
                material: probe);
            return windowHost.RunRender(device, renderer, cancellation.Token).ExitCode;
        }
        if (material)
        {
            var probe = new DesktopMaterialProbe(platform, shaderDirectory, materialExercise, DesktopPaths.Evidence("e2-07"));
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System, DesktopMaterialProbe.FrameLimit, material: probe);
            return windowHost.RunRender(device, renderer, cancellation.Token).ExitCode;
        }
        if (cube)
        {
            var probe = new DesktopCubeProbe(platform, shaderDirectory, cubeProbe, DesktopPaths.Evidence("e2-06"));
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System,
                cubeProbe ? DesktopCubeProbe.FrameLimit : null, cube: probe);
            return windowHost.RunRender(device, renderer, cancellation.Token).ExitCode;
        }
        if (triangle)
        {
            var probe = new DesktopTriangleProbe(platform, shaderDirectory, exercise,
                DesktopPaths.Evidence(reload is null ? "e2-04" : "e2-05"), reload);
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System, DesktopTriangleProbe.FrameLimit, triangle: probe);
            return windowHost.RunRender(device, renderer, cancellation.Token).ExitCode;
        }
        if (render)
        {
            var renderer = new DesktopClearRenderer(platform, TimeProvider.System, resizeProbe ? 90 : frameLimit);
            var resize = resizeProbe ? new DesktopResizeProbe(platform, renderer) : null;
            var result = windowHost.RunRender(device, renderer, cancellation.Token, inputDiagnostics,
                afterRender: resize is null ? null : resize.Advance);
            return result.ExitCode == 0 && resize is { Completed: false } ? 1 : result.ExitCode;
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

static bool ReadTriangleOptions(ReadOnlySpan<string> arguments, out string? shaderDirectory, out TriangleExercise exercise)
{
    shaderDirectory = null;
    exercise = TriangleExercise.None;
    while (!arguments.IsEmpty)
    {
        switch (arguments)
        {
            case ["--shader-dir", var directory, ..] when shaderDirectory is null && !string.IsNullOrWhiteSpace(directory):
                shaderDirectory = directory;
                break;
            case ["--exercise", var value, ..] when exercise == TriangleExercise.None:
                exercise = value switch
                {
                    "wrong-uniform" => TriangleExercise.WrongUniform,
                    "wrong-expectation" => TriangleExercise.WrongExpectation,
                    "close-after-queue" => TriangleExercise.CloseAfterQueue,
                    _ => TriangleExercise.None
                };
                if (exercise == TriangleExercise.None)
                    return false;
                break;
            default:
                return false;
        }
        arguments = arguments[2..];
    }
    return true;
}

static bool ReadMaterialOptions(ReadOnlySpan<string> arguments, out string? shaderDirectory, out MaterialExercise exercise)
{
    shaderDirectory = null;
    exercise = MaterialExercise.None;
    while (!arguments.IsEmpty)
    {
        switch (arguments)
        {
            case ["--shader-dir", var directory, ..] when shaderDirectory is null && !string.IsNullOrWhiteSpace(directory):
                shaderDirectory = directory;
                break;
            case ["--exercise", var value, ..] when exercise == MaterialExercise.None:
                exercise = value switch
                {
                    "flipped-texture" => MaterialExercise.FlippedTexture,
                    "wrong-gamma" => MaterialExercise.WrongGamma,
                    "close-during-upload" => MaterialExercise.CloseDuringUpload,
                    _ => MaterialExercise.None
                };
                if (exercise == MaterialExercise.None)
                    return false;
                break;
            default:
                return false;
        }
        arguments = arguments[2..];
    }
    return true;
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
