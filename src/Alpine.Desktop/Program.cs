using System.Text.Json;
using Alpine.Platform.Sdl;
using Alpine.Runtime;

const string Usage = "Usage: Alpine.Desktop [--diagnostics [--simulate-sdl-load-failure] | --help]";

if (args.Length == 0)
    return RuntimeBootstrap.Run(RuntimeHostKind.Desktop, Console.Error);

if (args is ["--help"])
{
    Console.WriteLine(Usage);
    return 0;
}

var injectResolverFailure = args is ["--diagnostics", "--simulate-sdl-load-failure"];
if (args is not ["--diagnostics"] && !injectResolverFailure)
{
    Console.Error.WriteLine(Usage);
    return 1;
}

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
