using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class DependencyTests
{
    [TestMethod]
    public void ProductionProjectsFollowTheDependencyGraph()
    {
        // The build manifest includes project dependencies even when no code uses them.
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "Alpine.Tests.deps.json");
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var runtimeTarget = manifest.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()!;
        var targets = manifest.RootElement.GetProperty("targets").GetProperty(runtimeTarget);

        AssertDependencies(targets, "Alpine.Core");
        AssertDependencies(targets, "Alpine.Runtime", "Alpine.Core");
        AssertDependencies(targets, "Alpine.Headless", "Alpine.Runtime");
        AssertDependencies(targets, "Alpine.Desktop", "Alpine.Runtime");
    }

    private static void AssertDependencies(JsonElement targets, string project, params string[] expected)
    {
        var entry = targets.EnumerateObject()
            .Single(candidate => candidate.Name.StartsWith($"{project}/", StringComparison.Ordinal))
            .Value;
        var actual = entry.TryGetProperty("dependencies", out var dependencies)
            ? dependencies.EnumerateObject().Select(dependency => dependency.Name).ToArray()
            : [];

        CollectionAssert.AreEquivalent(expected, actual, $"Unexpected dependencies for {project}.");
    }
}
