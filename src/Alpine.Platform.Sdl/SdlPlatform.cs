using System.Runtime.InteropServices;
using SDL3;

namespace Alpine.Platform.Sdl;

public static class SdlPlatform
{
    private const int ExpectedVersion = 3_004_020;
    private static readonly Lock BindingLock = new();
    private static nint nativeHandle;

    public static SdlProbeResult Probe(bool injectResolverFailure = false)
    {
        (string, string, string?, Architecture?) platform =
            OperatingSystem.IsMacOS() ? ("macOS", "osx", "libSDL3.dylib", Architecture.Arm64) :
            OperatingSystem.IsWindows() ? ("Windows", "win", "SDL3.dll", Architecture.X64) :
            (OperatingSystem.IsLinux() ? "Linux" : "Other", "unsupported", null, null);
        var (osFamily, ridPrefix, library, requiredArchitecture) = platform;
        var osArchitecture = RuntimeInformation.OSArchitecture;
        var processArchitecture = RuntimeInformation.ProcessArchitecture;
        var target = $"{ridPrefix}-{processArchitecture.ToString().ToLowerInvariant()}";
        var result = new SdlProbeResult(osFamily, osArchitecture, processArchitecture, target, library,
            FormatVersion(ExpectedVersion));

        if (library is null || osArchitecture != requiredArchitecture || processArchitecture != requiredArchitecture)
            return result with
            {
                Error = "unsupportedTarget",
                Remediation = "Use the native arm64 .NET SDK on Apple Silicon or the native x64 .NET SDK on Windows x64."
            };

        var restore = $"Restore the complete {target} Desktop package with its app-local {library}. " +
            "For a source checkout, run dotnet restore Alpine.slnx --locked-mode and rebuild.";
        try
        {
            Bind(target, library, injectResolverFailure);
            var version = SDL.GetVersion();
            result = result with { NativeVersion = FormatVersion(version) };
            return version == ExpectedVersion ? result : result with
            {
                Error = "nativeVersionMismatch",
                Remediation = restore
            };
        }
        catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            if (OperatingSystem.IsWindows() && exception is DllNotFoundException)
                restore += " If SDL3.dll is present, check the Microsoft Visual C++ v14 x64 Redistributable.";

            return result with
            {
                Error = exception switch
                {
                    BadImageFormatException => "invalidNativeImage",
                    EntryPointNotFoundException => "missingNativeEntryPoint",
                    _ => "nativeLoadFailed"
                },
                Remediation = injectResolverFailure ? $"Remove --simulate-sdl-load-failure and retry. {restore}" : restore
            };
        }
    }

    private static void Bind(string target, string library, bool injectResolverFailure)
    {
        lock (BindingLock)
        {
            if (nativeHandle != 0 && !injectResolverFailure)
                return;

            var packagePath = Path.Combine(AppContext.BaseDirectory, "runtimes", target, "native", library);
            var path = File.Exists(packagePath) ? packagePath : Path.Combine(AppContext.BaseDirectory, library);
            Func<string, nint> load = injectResolverFailure ? static _ => throw new DllNotFoundException() : NativeLibrary.Load;
            var handle = load(path);
            try
            {
                NativeLibrary.SetDllImportResolver(typeof(SDL).Assembly,
                    (name, _, _) => name == "SDL3" ? handle : IntPtr.Zero);
            }
            catch
            {
                NativeLibrary.Free(handle);
                throw;
            }

            // P/Invoke caches entry points. Keep the resolved image loaded for the process lifetime.
            nativeHandle = handle;
        }
    }

    private static string FormatVersion(int version) => FormattableString.Invariant(
        $"{SDL.VersionNumMajor(version)}.{SDL.VersionNumMinor(version)}.{SDL.VersionNumMicro(version)}");
}

public sealed record SdlProbeResult(
    string OsFamily,
    Architecture OsArchitecture,
    Architecture ProcessArchitecture,
    string Target,
    string? ExpectedLibrary,
    string ExpectedNativeVersion,
    string? NativeVersion = null,
    string? Error = null,
    string? Remediation = null);
