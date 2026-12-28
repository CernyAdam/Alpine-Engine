using System.Diagnostics;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

if (args is not [("write-lock" or "verify-lock" or "smoke"), var value])
{
    Console.Error.WriteLine("Run from the engine root with write-lock <version>, verify-lock <lock-path>, or smoke <lock-path>.");
    return 1;
}

var repoPath = Directory.GetCurrentDirectory();
var packagesPath = Path.Combine(repoPath, "artifacts", "packages");
try
{
    if (!File.Exists(Path.Combine(repoPath, "Alpine.slnx")))
        throw new InvalidDataException("Run the package tool from the Alpine Engine Git root.");

    if (args[0] == "write-lock")
    {
        var candidate = EngineLock.FromPackage(packagesPath, value);
        var candidatePath = Path.Combine(packagesPath, candidate.Version, "engine.lock.json");
        candidate.Write(candidatePath);
        Console.WriteLine($"Wrote lock candidate '{Path.GetRelativePath(repoPath, candidatePath)}' with SHA-256 {candidate.Sha256}.");
        return 0;
    }

    var engineLock = EngineLock.Read(value);
    var packagePath = engineLock.VerifyPackage(packagesPath);
    Console.WriteLine($"Verified '{Path.GetRelativePath(repoPath, packagePath)}' with SHA-256 {engineLock.Sha256}.");
    if (args[0] == "smoke")
        RunSmoke(repoPath, packagesPath, engineLock, packagePath);

    return 0;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or XmlException)
{
    Console.Error.WriteLine($"Package check failed. {error.Message}");
    return 1;
}

static void RunSmoke(string repoPath, string packagesPath, EngineLock engineLock, string packagePath)
{
    var directory = Directory.CreateTempSubdirectory("Alpine package smoke ");
    try
    {
        var relativePath = Path.GetRelativePath(repoPath, directory.FullName);
        if (relativePath != ".." && !relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
            !Path.IsPathRooted(relativePath))
            throw new InvalidDataException("Point the system temporary directory outside the engine repository and rerun.");

        RunConsumer(repoPath, directory.FullName, engineLock, Path.GetDirectoryName(packagePath)!);
        RunRejectionChecks(directory.FullName, packagesPath, engineLock, packagePath);
        engineLock.VerifyPackage(packagesPath);
        Console.WriteLine($"Original package SHA-256 is still {engineLock.Sha256} after the rejection checks.");
    }
    finally
    {
        directory.Delete(recursive: true);
    }
}

static void RunConsumer(string repoPath, string directory, EngineLock engineLock, string feedPath)
{
    File.Copy(Path.Combine(repoPath, "global.json"), Path.Combine(directory, "global.json"));
    File.WriteAllText(Path.Combine(directory, "Consumer.csproj"), $$"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="{{engineLock.PackageId}}" Version="[{{engineLock.Version}}]" />
          </ItemGroup>
        </Project>
        """);
    File.WriteAllText(Path.Combine(directory, "Program.cs"), """
        System.Console.WriteLine(Alpine.Core.BuildIdentity.InformationalVersion);
        """);

    var configPath = Path.Combine(directory, "NuGet.Config");
    new XDocument(new XElement("configuration",
        new XElement("packageSources", new XElement("clear"),
            new XElement("add", new XAttribute("key", "AlpineLocal"), new XAttribute("value", feedPath))),
        new XElement("fallbackPackageFolders", new XElement("clear")))).Save(configPath);

    var cachePath = Path.Combine(directory, "packages");
    RunDotnet(directory, cachePath, "restore", "Consumer.csproj", "--configfile", configPath,
        "--packages", cachePath, "--no-http-cache", "-p:NuGetAudit=false");
    RunDotnet(directory, cachePath, "build", "Consumer.csproj", "--configuration", "Release", "--no-restore",
        "-p:UseSharedCompilation=false");
    var identity = RunDotnet(directory, cachePath, Path.Combine("bin", "Release", "net10.0", "Consumer.dll"));
    if (identity.Split('+', 2)[0] != engineLock.Version)
        throw new InvalidDataException($"Consumer reported build identity '{identity}' for pinned version '{engineLock.Version}'.");

    Console.WriteLine($"External net10.0 consumer read build identity {identity}.");
}

static void RunRejectionChecks(string directory, string packagesPath, EngineLock engineLock, string packagePath)
{
    var lockPath = Path.Combine(directory, "engine.lock.json");
    (engineLock with { Schema = 2 }).Write(lockPath);
    ExpectRejection("Unsupported engine lock schema 2", () => EngineLock.Read(lockPath));

    File.WriteAllText(lockPath, $$"""
        {"schema":1,"packageId":"{{engineLock.PackageId}}","sha256":"{{engineLock.Sha256}}"}
        """);
    ExpectRejection("Set 'version'", () => EngineLock.Read(lockPath));

    (engineLock with { Version = "0.0.0-missing" }).Write(lockPath);
    ExpectRejection("Missing package Alpine.Core 0.0.0-missing",
        () => EngineLock.Read(lockPath).VerifyPackage(packagesPath));

    engineLock.Write(lockPath);
    var alteredRoot = Path.Combine(directory, "altered packages");
    var alteredFeed = Directory.CreateDirectory(Path.Combine(alteredRoot, engineLock.Version));
    var alteredPath = Path.Combine(alteredFeed.FullName, Path.GetFileName(packagePath));
    File.Copy(packagePath, alteredPath);
    using (var stream = File.Open(alteredPath, FileMode.Append))
        stream.WriteByte(0);

    ExpectRejection("SHA-256 mismatch", () => EngineLock.Read(lockPath).VerifyPackage(alteredRoot));
}

static void ExpectRejection(string diagnostic, Action action)
{
    try
    {
        action();
    }
    catch (Exception error) when ((error is FileNotFoundException or InvalidDataException) &&
                                  error.Message.Contains(diagnostic, StringComparison.Ordinal))
    {
        Console.WriteLine($"Rejected as expected. {error.Message}");
        return;
    }

    throw new InvalidDataException($"The lock check did not report '{diagnostic}'.");
}

static string RunDotnet(string directory, string cachePath, params string[] arguments)
{
    var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
    {
        WorkingDirectory = directory,
        RedirectStandardOutput = true,
        UseShellExecute = false
    };
    start.Environment["NUGET_PACKAGES"] = cachePath;
    start.Environment.Remove("NUGET_FALLBACK_PACKAGES");
    foreach (var argument in arguments)
        start.ArgumentList.Add(argument);

    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEnd().Trim();
    process.WaitForExit();
    Console.WriteLine(output);
    if (process.ExitCode != 0)
        throw new InvalidDataException($"dotnet {arguments[0]} exited with code {process.ExitCode}. See the consumer output.");

    return output;
}
