namespace Alpine.Desktop;

internal static class DesktopPaths
{
#if ALPINE_VERIFICATION_PACKAGE
    private static string Resources { get; } = Path.GetFullPath(OperatingSystem.IsMacOS()
        ? Path.Combine(AppContext.BaseDirectory, "..", "Resources")
        : Path.Combine(AppContext.BaseDirectory, "Resources"));

    public const string ReloadUsage = "[<fixture-directory>]";
    public static string ReloadFixture => Path.Combine(Resources, "reload");
    public static string ChairBundle => Path.Combine(Resources, "content", ChairAsset.Id + ".rigid");
    public static string Shaders(string target) => Path.Combine(Resources, "shaders", target);

    public static string Evidence(string task)
    {
        var root = Environment.GetEnvironmentVariable("ALPINE_EVIDENCE_ROOT");
        if (string.IsNullOrWhiteSpace(root))
            root = Path.Combine(Path.GetTempPath(), "Alpine Verification");
        return Path.Combine(Path.GetFullPath(root), task);
    }
#else
    public const string ReloadUsage = "<fixture-directory>";
    public static string? ReloadFixture => null;
    public static string ChairBundle => Path.Combine("artifacts", "rigid", ChairAsset.Id + ".rigid");
    public static string Shaders(string target) => Path.Combine("artifacts", "shaders", target);
    public static string Evidence(string task) => Path.Combine("artifacts", task);
#endif
}
