using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

// Reader for the specific E2-08 acceptance revision. Pinning the manifest also
// fixes the geometry layout, index ranges, hierarchy, image budgets and required maps.
internal sealed record ChairAsset(GpuMaterialVertex[] Vertices, ushort[] Indices, ChairPart[] Parts,
    Dictionary<string, ChairMaterial> Materials, Matrix4x4 Carrier, Matrix4x4 Body, Matrix4x4 Grip,
    string BundleHash, IReadOnlyDictionary<string, string> Dependencies)
{
    internal const string Id = "461daa4a-9c38-4490-90a0-169a5e282520";
    internal const string Fabric = "cccc9222-474f-4efb-8491-ddc40c907f68";
    internal const string Socket = "42631588-60d4-462f-8db0-5d292633430a";
    internal const string Alloy = "56dc7640-ec97-48ba-b9b2-7cb52d4748d2";
    internal const string ManifestHash = "3961cba9083564942724e36c1f2c28e2900f2afada9bd4219653984302921d74";
    internal static string DefaultPath => Path.Combine("artifacts", "rigid", Id + ".rigid");

    public static ChairAsset Load(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 16384 || !BitConverter.IsLittleEndian)
            throw new InvalidDataException("Unsupported E2-08 fixture size or byte order.");
        var bundleHash = Convert.ToHexStringLower(SHA256.HashData(stream));
        stream.Position = 0;
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var entries = zip.Entries.ToDictionary(entry => entry.FullName, StringComparer.Ordinal);
        byte[] Read(string name, int maximum)
        {
            if (!entries.Remove(name, out var entry) || entry.Length > maximum || entry.Length != entry.CompressedLength)
                throw new InvalidDataException($"Missing or invalid stored chair member {name}.");
            using var input = entry.Open();
            var bytes = new byte[checked((int)entry.Length)];
            input.ReadExactly(bytes);
            return bytes;
        }

        var manifestBytes = Read("manifest.json", 2048);
        using var manifest = JsonDocument.Parse(manifestBytes);
        var header = manifest.RootElement;
        if (header.GetProperty("schema").GetInt32() != 1 || header.GetProperty("importer").GetString() != "alpine.rigid/1" ||
            header.GetProperty("assetId").GetString() != Id || Hash(manifestBytes) != ManifestHash)
            throw new InvalidDataException("Expected the verified E2-08 chair manifest, importer and asset ID.");
        var data = new Dictionary<string, byte[]>();
        var dependencies = new Dictionary<string, string>();
        foreach (var member in header.GetProperty("files").EnumerateObject())
        {
            var size = member.Value.GetProperty("bytes").GetInt32();
            var bytes = Read(member.Name, size);
            var digest = Hash(bytes);
            if (bytes.Length != size || digest != member.Value.GetProperty("sha256").GetString())
                throw new InvalidDataException($"Chair dependency {member.Name} failed length or SHA-256 verification.");
            data.Add(member.Name, bytes);
            dependencies.Add(member.Name, digest);
        }
        if (entries.Count != 0)
            throw new InvalidDataException("Unexpected member in chair bundle.");

        using var scene = JsonDocument.Parse(data["scene.json"]);
        var root = scene.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1)
            throw new InvalidDataException("Unsupported chair scene schema.");
        var materials = new Dictionary<string, ChairMaterial>();
        var images = root.GetProperty("images");
        foreach (var material in root.GetProperty("materials").EnumerateArray())
        {
            var id = material.GetProperty("slotId").GetString()!;
            var maps = new Dictionary<MaterialMapKind, ChairMap>();
            var normalStrength = 1f;
            foreach (var binding in material.GetProperty("maps").EnumerateObject())
            {
                var kind = binding.Name switch {
                    "baseColorTexture" => MaterialMapKind.Base, "normalTexture" => MaterialMapKind.Normal,
                    _ => throw new InvalidDataException($"Unsupported chair map {binding.Name}.")
                };
                var map = binding.Value;
                var image = images[map.GetProperty("image").GetInt32()];
                var name = image.GetProperty("payload").GetString()!;
                var width = image.GetProperty("width").GetInt32();
                var height = image.GetProperty("height").GetInt32();
                var encoding = MaterialTextures.Encoding(kind);
                if (map.GetProperty("encoding").GetString() != (encoding == GpuTextureEncoding.Srgb ? "sRGB" : "linear") ||
                    map.GetProperty("sampler").GetString() != "nearest/clamp")
                    throw new InvalidDataException($"Unexpected chair image encoding or sampler for {kind}.");
                if (kind == MaterialMapKind.Normal)
                    normalStrength = map.GetProperty("scale").GetSingle();
                maps.Add(kind, new(name, new(width, height, encoding, new GpuTextureMip(0, width, height, width * 4, data[name])),
                    GpuTextureSampler.NearestClamp));
            }
            if (!maps.ContainsKey(MaterialMapKind.Normal) || (id == Fabric && !maps.ContainsKey(MaterialMapKind.Base)))
                throw new InvalidDataException($"Missing authored map on {id}.");
            var color = Floats(material.GetProperty("baseColorFactor"));
            var emission = Floats(material.GetProperty("emissiveFactor"));
            if (material.GetProperty("alphaMode").GetString() != "OPAQUE" || material.GetProperty("doubleSided").GetBoolean())
                throw new InvalidDataException("Expected single-sided opaque chair slots.");
            var values = MaterialValues.Default with {
                BaseFactor = new(color), Emission = new(emission), NormalStrength = normalStrength,
                Metallic = material.GetProperty("metallicFactor").GetSingle(), Roughness = material.GetProperty("roughnessFactor").GetSingle(),
                Cutoff = material.GetProperty("alphaCutoff").GetSingle()
            };
            materials.Add(id, new(values, maps));
        }
        var mesh = root.GetProperty("mesh");
        var parts = mesh.GetProperty("submeshes").EnumerateArray().Select(part =>
            new ChairPart(part.GetProperty("slotId").GetString()!, part.GetProperty("firstIndex").GetUInt32(),
                part.GetProperty("indexCount").GetUInt32())).ToArray();
        var nodes = root.GetProperty("nodes").EnumerateArray().ToArray();
        var body = nodes.Single(node => node.TryGetProperty("mesh", out var index) && index.GetInt32() == 0);
        var grip = nodes.Single(node => node.TryGetProperty("socketId", out var id) && id.GetString() == Socket);
        var carrier = nodes[body.GetProperty("parent").GetInt32()];
        if (carrier.GetProperty("name").GetString() != "Carrier" || body.GetProperty("name").GetString() != "Body" ||
            nodes[grip.GetProperty("parent").GetInt32()].GetProperty("name").GetString() != "Body")
            throw new InvalidDataException("Expected the Carrier, Body and Grip hierarchy.");
        return new(MemoryMarshal.Cast<byte, GpuMaterialVertex>(data[mesh.GetProperty("vertices").GetString()!]).ToArray(),
            MemoryMarshal.Cast<byte, ushort>(data[mesh.GetProperty("indices").GetString()!]).ToArray(), parts, materials,
            Local(carrier), Local(body), Local(grip), bundleHash, dependencies);
    }

    private static Matrix4x4 Local(JsonElement node) => MemoryMarshal.Read<Matrix4x4>(
        MemoryMarshal.AsBytes(Floats(node.GetProperty("local")).AsSpan()));
    private static float[] Floats(JsonElement value) => value.EnumerateArray().Select(x => x.GetSingle()).ToArray();
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

internal sealed record ChairPart(string SlotId, uint FirstIndex, uint IndexCount)
{
    public T Resolve<T>(IReadOnlyDictionary<string, T> materials) => materials.TryGetValue(SlotId, out var material)
        ? material : throw new InvalidDataException($"Unresolved chair material slot {SlotId}.");
}
internal sealed record ChairMaterial(MaterialValues Values, Dictionary<MaterialMapKind, ChairMap> Maps);
internal sealed record ChairMap(string Payload, GpuTextureData Data, GpuTextureSampler Sampler);
