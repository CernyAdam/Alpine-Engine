using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class DependencyTests
{
    internal static string HeadlessOutputDirectory { get; } = typeof(DependencyTests).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "HeadlessOutputDirectory").Value!;

    [TestMethod]
    public void ProductionProjectsFollowTheDependencyGraph()
    {
        // The build manifest includes project dependencies even when no code uses them.
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "Alpine.Tests.deps.json");
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var targets = GetRuntimeTarget(manifest);

        AssertDependencies(targets, "Alpine.Core");
        AssertDependencies(targets, "Alpine.Runtime", "Alpine.Core");
        AssertDependencies(targets, "Alpine.Headless", "Alpine.Runtime");
        foreach (var target in targets.EnumerateObject())
        {
            var name = target.Name.Split('/')[0];
            Assert.IsFalse(name is "Alpine.Desktop" or "Alpine.Platform.Sdl" ||
                name.StartsWith("SDL3-CS", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("ppy.SDL3-CS", StringComparison.OrdinalIgnoreCase),
                $"Unexpected desktop dependency {name} in the test graph.");
        }
    }

    [TestMethod]
    public void HeadlessOutputHasOnlyManagedEngineDependencies()
    {
        string[] engineAssemblies = ["Alpine.Headless", "Alpine.Runtime", "Alpine.Core"];
        var directory = HeadlessOutputDirectory;
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "Alpine.Headless.deps.json")));
        var targets = GetRuntimeTarget(manifest);
        CollectionAssert.AreEquivalent(engineAssemblies,
            targets.EnumerateObject().Select(entry => entry.Name.Split('/')[0]).ToArray());
        AssertDependencies(targets, "Alpine.Headless", "Alpine.Runtime");
        AssertDependencies(targets, "Alpine.Runtime", "Alpine.Core");
        AssertDependencies(targets, "Alpine.Core");
        foreach (var target in targets.EnumerateObject())
        {
            Assert.IsFalse(target.Value.TryGetProperty("native", out _), target.Name);
            Assert.IsFalse(target.Value.TryGetProperty("runtimeTargets", out _), target.Name);
        }

        using var runtimeConfig = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(directory, "Alpine.Headless.runtimeconfig.json")));
        var options = runtimeConfig.RootElement.GetProperty("runtimeOptions");
        Assert.AreEqual("Microsoft.NETCore.App", options.GetProperty("framework").GetProperty("name").GetString());
        Assert.IsFalse(options.TryGetProperty("frameworks", out _));

        var files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
        var assemblies = files.Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).ToArray();
        CollectionAssert.AreEquivalent(engineAssemblies.Select(name => name + ".dll").ToArray(),
            assemblies.Select(path => Path.GetRelativePath(directory, path)).ToArray());
        foreach (var path in files)
        {
            var file = Path.GetRelativePath(directory, path);
            var extension = Path.GetExtension(file).ToLowerInvariant();
            Assert.IsFalse(extension is ".dylib" or ".so" or ".bundle" or ".lib" or ".a" or ".node" ||
                file.Contains(".so.", StringComparison.OrdinalIgnoreCase) ||
                file.Contains(".framework", StringComparison.OrdinalIgnoreCase) ||
                (extension == ".exe" && file != "Alpine.Headless.exe"), $"Unexpected native output {file}.");
        }

        var frameworkDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        foreach (var path in assemblies)
        {
            using var stream = File.OpenRead(path);
            using var pe = new PEReader(stream);
            Assert.IsTrue(pe.HasMetadata, path);
            Assert.IsTrue((pe.PEHeaders.CorHeader!.Flags & CorFlags.ILOnly) != 0, path);
            var metadata = pe.GetMetadataReader();
            foreach (var handle in metadata.AssemblyReferences)
            {
                var name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
                Assert.IsTrue(engineAssemblies.Contains(name) ||
                    (!name.StartsWith("System.Drawing", StringComparison.Ordinal) &&
                     File.Exists(Path.Combine(frameworkDirectory, name + ".dll"))),
                    $"{Path.GetFileName(path)} references {name}.");
            }
            foreach (var handle in metadata.MethodDefinitions)
            {
                var method = metadata.GetMethodDefinition(handle);
                Assert.IsFalse((method.Attributes & MethodAttributes.PinvokeImpl) != 0,
                    $"{Path.GetFileName(path)} contains P/Invoke {metadata.GetString(method.Name)}.");
            }
            foreach (var handle in metadata.TypeReferences)
            {
                var type = metadata.GetTypeReference(handle);
                Assert.IsFalse(metadata.GetString(type.Namespace) == "System.Runtime.InteropServices" &&
                    metadata.GetString(type.Name) == "NativeLibrary", $"{Path.GetFileName(path)} loads native libraries.");
            }
        }
    }

    private static JsonElement GetRuntimeTarget(JsonDocument manifest)
    {
        var runtimeTarget = manifest.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString()!;
        return manifest.RootElement.GetProperty("targets").GetProperty(runtimeTarget);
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
