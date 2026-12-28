using Alpine.Core;

namespace Alpine.Runtime;

public static class RuntimeInfo
{
    public static string InformationalVersion => BuildIdentity.InformationalVersion;
}
