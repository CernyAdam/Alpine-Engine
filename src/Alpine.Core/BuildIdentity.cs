using System.Reflection;

namespace Alpine.Core;

public static class BuildIdentity
{
    public static string InformationalVersion { get; } = typeof(BuildIdentity).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
}
