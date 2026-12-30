using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed record TriangleShaderSet(string Key, string ManifestSha256,
    TriangleShaderArtifact Vertex, TriangleShaderArtifact Fragment)
{
    internal const int UniformSlot = 0;

    public static TriangleShaderSet Load(string directory, string target) => Load(directory, target, cube: false);
    public static TriangleShaderSet LoadCube(string directory, string target) => Load(directory, target, cube: true);

    private static TriangleShaderSet Load(string directory, string target, bool cube)
    {
        var (formatName, format) = target switch
        {
            "osx-arm64" => ("msl", GpuShaderFormats.Msl),
            "win-x64" => ("dxil", GpuShaderFormats.Dxil),
            _ => throw Failure($"Unsupported shader target {target}.")
        };

        try
        {
            using var pointer = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, "current.json")));
            var key = RequiredDigest(pointer.RootElement, "key");
            CheckIdentity(pointer.RootElement, target, key, "current.json");
            Require(pointer.RootElement, "manifest", $"sets/{key}/manifest.json", "current.json");

            var setDirectory = Path.Combine(directory, "sets", key);
            var manifestBytes = File.ReadAllBytes(Path.Combine(setDirectory, "manifest.json"));
            using var manifest = JsonDocument.Parse(manifestBytes);
            var root = manifest.RootElement;
            CheckIdentity(root, target, key, "manifest.json");
            Require(root, "format", formatName, "manifest.json");
            Require(root, "sdl", "3.4.20", "manifest.json");
            var source = cube ? "cube" : "triangle";
            return new(key, Digest(manifestBytes),
                LoadStage("vert", "vertex", cube ? "CubeVS" : "TriangleVS", "vs_6_0", fragment: false),
                LoadStage("frag", "fragment", cube ? "CubePS" : "TrianglePS", "ps_6_0", fragment: true));

            TriangleShaderArtifact LoadStage(string suffix, string stage, string entry, string profile, bool fragment)
            {
                var id = $"{source}.{suffix}";
                var location = $"{target} {id} ({entry}/{stage})";
                var matches = root.GetProperty("shaders").EnumerateArray()
                    .Where(shader => shader.GetProperty("id").GetString() == id).ToArray();
                if (matches.Length != 1)
                    throw Failure($"{location}: expected one stage record, observed {matches.Length}.");
                var record = matches[0];
                var file = $"{id}.{formatName}";
                Require(record, "artifact", file, location);
                Require(record, "source", $"{source}.hlsl", location);
                Require(record, "entry", entry, location);
                Require(record, "stage", stage, location);
                Require(record, "profile", profile, location);
                Require(record, "samplerPairs", JsonSerializer.SerializeToElement(Array.Empty<string>()), location);

                var uniformCount = fragment != cube ? 1u : 0u;
                Require(record, "sdlCounts", JsonSerializer.SerializeToElement(new
                {
                    numSamplers = 0, numStorageTextures = 0, numStorageBuffers = 0, numUniformBuffers = uniformCount
                }), location);
                var binding = format == GpuShaderFormats.Msl ? "buffer(0)" : fragment ? "b0,space3" : "b0,space1";
                var bindings = record.GetProperty("bindings");
                if (!cube && fragment && bindings.GetArrayLength() == 1 && bindings[0].TryGetProperty("slot", out var slot))
                    CheckUniformSlot(slot.GetInt32(), $"{location} triangle.hlsl");
                string[] memberNames = cube ? ["Column0", "Column1", "Column2", "Column3", "Tint"] : ["Tint", "Bias"];
                Require(record, "bindings", JsonSerializer.SerializeToElement(uniformCount == 1 ? new[]
                {
                    new
                    {
                        name = cube ? "CubeDraw" : "TriangleColor", kind = "uniformBuffer", slot = UniformSlot,
                        count = 1, access = "read", binding, size = 16 * memberNames.Length,
                        members = memberNames.Select((name, index) => new { name, type = "float4", offset = 16 * index, size = 16 })
                    }
                } : []), location);

                var sha256 = RequiredDigest(record, "sha256");
                var byteCount = record.GetProperty("size").GetInt32();
                var bytes = File.ReadAllBytes(Path.Combine(setDirectory, file));
                if (byteCount <= 0 || bytes.Length != byteCount || Digest(bytes) != sha256)
                    throw Failure($"{location}: {file} failed length or SHA-256 verification (expected {byteCount} bytes and {sha256}).");

                if (format == GpuShaderFormats.Dxil && !bytes.AsSpan().StartsWith("DXBC"u8))
                    throw Failure($"{location}: expected a DXIL container.");
                if (format == GpuShaderFormats.Msl && !new UTF8Encoding(false, true).GetString(bytes).Contains("#include <metal_stdlib>"))
                    throw Failure($"{location}: expected MSL source.");

                return new(file, sha256, new(entry, format, fragment, uniformCount, bytes));
            }
        }
        catch (WindowPlatformException exception) when (cube)
        {
            throw new WindowPlatformException("loadCubeShaders", exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            throw new WindowPlatformException(cube ? "loadCubeShaders" : "loadTriangleShaders", $"Could not load the {target} cooked shader set from {directory}: {exception.Message} " +
                "Cook the matching target first or pass its directory with --shader-dir.");
        }
    }

    internal static void CheckUniformSlot(int observed, string location)
    {
        if (observed != UniformSlot)
            throw Failure($"{location}: TriangleColor expected slot {UniformSlot}, observed slot {observed}.");
    }

    private static void CheckIdentity(JsonElement root, string target, string key, string file)
    {
        Require(root, "schema", JsonSerializer.SerializeToElement(1), file);
        Require(root, "target", target, file);
        Require(root, "key", key, file);
    }

    private static void Require(JsonElement root, string name, string expected, string location) =>
        Require(root, name, JsonSerializer.SerializeToElement(expected), location);

    private static void Require(JsonElement root, string name, JsonElement expected, string location)
    {
        if (!root.TryGetProperty(name, out var observed) || !JsonElement.DeepEquals(expected, observed))
        {
            var value = observed.ValueKind == JsonValueKind.Undefined ? "missing" : observed.GetRawText();
            throw Failure($"{location}: {name} expected {expected.GetRawText()}, observed {value}.");
        }
    }

    private static string RequiredDigest(JsonElement root, string name)
    {
        var digest = root.GetProperty(name).GetString();
        if (digest is not { Length: 64 } || digest.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw Failure($"Shader {name} must be a lowercase SHA-256 digest.");
        return digest;
    }

    internal static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static WindowPlatformException Failure(string message) => new("loadTriangleShaders", message);
}

internal sealed record TriangleShaderArtifact(string File, string Sha256, GpuTriangleShader Shader);
