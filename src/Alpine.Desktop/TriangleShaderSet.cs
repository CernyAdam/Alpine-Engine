using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed record TriangleShaderSet(string Key, string ManifestSha256,
    TriangleShaderArtifact Vertex, TriangleShaderArtifact Fragment, TriangleShaderArtifact? InstanceVertex = null)
{
    internal const int UniformSlot = 0;

    public static TriangleShaderSet Load(string directory, string target) => Load(directory, target, "Triangle");
    public static TriangleShaderSet LoadCube(string directory, string target) => Load(directory, target, "Cube");
    public static TriangleShaderSet LoadMaterial(string directory, string target, bool instanced = false) =>
        Load(directory, target, "Material", instanced);

    private static TriangleShaderSet Load(string directory, string target, string program, bool instanced = false)
    {
        var cube = program == "Cube";
        var material = program == "Material";
        var source = program.ToLowerInvariant();
        var operation = $"load{program}Shaders";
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
            return new(key, Digest(manifestBytes),
                LoadStage("vert", "vertex", $"{program}VS", "vs_6_0", fragment: false),
                LoadStage("frag", "fragment", $"{program}PS", "ps_6_0", fragment: true),
                instanced ? LoadStage("vert", "vertex", "MaterialInstanceVS", "vs_6_0", fragment: false,
                    shaderId: "material-instance.vert") : null);

            TriangleShaderArtifact LoadStage(string suffix, string stage, string entry, string profile, bool fragment, string? shaderId = null)
            {
                var id = shaderId ?? $"{source}.{suffix}";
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
                string[] maps = material && fragment ? ["Base", "Normal", "Surface", "Occlusion", "Emission"] : [];
                var pairs = maps.Select(map => new { texture = $"{map}Image", sampler = $"{map}Sampler" });
                CheckTable("samplerPairs", JsonSerializer.SerializeToElement(pairs), "texture");

                var uniformCount = material ? fragment ? 2u : 1u : fragment != cube ? 1u : 0u;
                Require(record, "sdlCounts", JsonSerializer.SerializeToElement(new
                {
                    numSamplers = maps.Length, numStorageTextures = 0, numStorageBuffers = 0, numUniformBuffers = uniformCount
                }), location);

                var bindings = record.GetProperty("bindings");
                if (!cube && !material && fragment && bindings.GetArrayLength() == 1 && bindings[0].TryGetProperty("slot", out var slot))
                    CheckUniformSlot(slot.GetInt32(), $"{location} triangle.hlsl");

                var expected = new List<object>();
                for (var index = 0; index < maps.Length; index++)
                {
                    expected.Add(new
                    {
                        name = $"{maps[index]}Image", kind = "sampledTexture2D", slot = index, count = 1, access = "read",
                        binding = format == GpuShaderFormats.Msl ? $"texture({index})" : $"t{index},space2"
                    });
                    expected.Add(new
                    {
                        name = $"{maps[index]}Sampler", kind = "sampler", slot = index, count = 1, access = "sample",
                        binding = format == GpuShaderFormats.Msl ? $"sampler({index})" : $"s{index},space2"
                    });
                }
                if (material)
                {
                    if (fragment)
                    {
                        Uniform("MaterialLight", 0, "Sun", "Ambient", "View");
                        Uniform("MaterialValues", 1, "BaseFactor", "Surface", "EmissionCutoff", "Modes");
                    }
                    else
                        Uniform("MaterialDraw", 0, "Clip0", "Clip1", "Clip2", "Clip3", "Normal0", "Normal1", "Normal2",
                            "World0", "World1", "World2");
                }
                else if (uniformCount == 1)
                {
                    if (cube)
                        Uniform("CubeDraw", UniformSlot, "Column0", "Column1", "Column2", "Column3", "Tint");
                    else
                        Uniform("TriangleColor", UniformSlot, "Tint", "Bias");
                }
                CheckTable("bindings", JsonSerializer.SerializeToElement(expected), "name");

                void Uniform(string name, int slot, params string[] members) => expected.Add(new
                {
                    name, kind = "uniformBuffer", slot, count = 1, access = "read",
                    binding = format == GpuShaderFormats.Msl ? $"buffer({slot})" : $"b{slot},space{(fragment ? 3 : 1)}",
                    size = 16 * members.Length,
                    members = members.Select((member, index) => new { name = member, type = "float4", offset = 16 * index, size = 16 })
                });

                void CheckTable(string name, JsonElement table, string key)
                {
                    var observed = record.GetProperty(name);
                    if (!JsonElement.DeepEquals(Sorted(table), Sorted(observed)))
                        throw Failure($"{location}: {name} expected {table.GetRawText()}, observed {observed.GetRawText()}.");

                    JsonElement Sorted(JsonElement rows) => JsonSerializer.SerializeToElement(rows.EnumerateArray()
                        .OrderBy(row => row.GetProperty(key).GetString(), StringComparer.Ordinal));
                }

                var sha256 = RequiredDigest(record, "sha256");
                var byteCount = record.GetProperty("size").GetInt32();
                var bytes = File.ReadAllBytes(Path.Combine(setDirectory, file));
                if (byteCount <= 0 || bytes.Length != byteCount || Digest(bytes) != sha256)
                    throw Failure($"{location}: {file} failed length or SHA-256 verification (expected {byteCount} bytes and {sha256}).");

                if (format == GpuShaderFormats.Dxil && !bytes.AsSpan().StartsWith("DXBC"u8))
                    throw Failure($"{location}: expected a DXIL container.");
                if (format == GpuShaderFormats.Msl && !new UTF8Encoding(false, true).GetString(bytes).Contains("#include <metal_stdlib>"))
                    throw Failure($"{location}: expected MSL source.");

                return new(file, sha256, new(entry, format, fragment, uniformCount, bytes, (uint)maps.Length));
            }
        }
        catch (WindowPlatformException exception) when (program != "Triangle")
        {
            throw new WindowPlatformException(operation, exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            throw new WindowPlatformException(operation, $"Could not load the {target} cooked shader set from {directory}: {exception.Message} " +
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
