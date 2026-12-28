using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

internal sealed record EngineLock(int Schema, string PackageId, string Version, string Sha256)
{
    private const int SupportedSchema = 1;
    private const string CorePackageId = "Alpine.Core";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static EngineLock Read(string lockPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(lockPath));
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("engine.lock.json must contain a JSON object.");

        if (!root.TryGetProperty("schema", out var schema) ||
            schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var schemaVersion))
            throw new InvalidDataException("Set 'schema' to the supported compatibility schema 1.");
        if (schemaVersion != SupportedSchema)
            throw new InvalidDataException($"Unsupported engine lock schema {schemaVersion}. Use schema 1 or update the reader.");

        var packageId = ReadString(root, "packageId");
        if (packageId != CorePackageId)
            throw new InvalidDataException($"Set 'packageId' to '{CorePackageId}'. Found '{packageId}'.");

        var version = ReadString(root, "version");
        CheckVersion(version);
        var sha256 = ReadString(root, "sha256");
        if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Set 'sha256' to the 64 hexadecimal digits of the package's SHA-256 digest.");

        return new EngineLock(schemaVersion, packageId, version, sha256);
    }

    public static EngineLock FromPackage(string packagesPath, string version)
    {
        CheckVersion(version);
        var packagePath = FindPackage(packagesPath, CorePackageId, version);
        CheckPackageIdentity(packagePath, CorePackageId, version);
        return new EngineLock(SupportedSchema, CorePackageId, version, ComputeDigest(packagePath));
    }

    public string VerifyPackage(string packagesPath)
    {
        var packagePath = FindPackage(packagesPath, PackageId, Version);
        var actual = ComputeDigest(packagePath);
        if (!actual.Equals(Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"SHA-256 mismatch for {PackageId} {Version}. Expected {Sha256}, got {actual}. " +
                "Restore the pinned package or regenerate the lock after reviewing an intentional rebuild.");
        }

        CheckPackageIdentity(packagePath, PackageId, Version);
        return packagePath;
    }

    public void Write(string lockPath) =>
        File.WriteAllText(lockPath, JsonSerializer.Serialize(this, JsonOptions) + "\n");

    private static string ComputeDigest(string packagePath)
    {
        using var stream = File.OpenRead(packagePath);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static void CheckPackageIdentity(string packagePath, string packageId, string version)
    {
        using var archive = ZipFile.OpenRead(packagePath);
        using var nuspec = (archive.GetEntry($"{packageId}.nuspec") ??
            throw new InvalidDataException($"Repack {packageId} {version}. The package manifest is missing.")).Open();
        var root = XDocument.Load(nuspec).Root;
        var metadata = root?.Element(root.Name.Namespace + "metadata");
        if (metadata?.Element(metadata.Name.Namespace + "id")?.Value != packageId ||
            metadata.Element(metadata.Name.Namespace + "version")?.Value != version)
            throw new InvalidDataException($"Repack {packageId} {version}. The package manifest identity differs from the requested identity.");
    }

    private static string FindPackage(string packagesPath, string packageId, string version)
    {
        var packagePath = Path.Combine(packagesPath, version, $"{packageId}.{version}.nupkg");
        if (!File.Exists(packagePath))
        {
            throw new FileNotFoundException(
                $"Missing package {packageId} {version} at '{packagePath}'. " +
                "Place that exact version there or pack a revision that produces it.");
        }

        return packagePath;
    }

    private static string ReadString(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException($"Set '{name}' to a nonempty string in engine.lock.json.");

        return value.GetString()!;
    }

    private static void CheckVersion(string version)
    {
        const string pattern = @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[a-z0-9]+([.-][a-z0-9]+)*)?\z";
        if (!Regex.IsMatch(version, pattern, RegexOptions.NonBacktracking))
            throw new InvalidDataException($"Use an exact three-component package version such as 0.1.0-dev.1. Got '{version}'.");
    }
}
