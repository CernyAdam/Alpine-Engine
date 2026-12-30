using System.Text.Json;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed record TriangleCookRejection(int Schema, string Target, string BaselineKey,
    bool CandidatePublished, string Stage, string Entry, string Source, int Line, int Column, string Layer,
    string Binding, int ExpectedSlot, int ObservedSlot, string Diagnostic)
{
    public static TriangleCookRejection Load(string directory, string target, string baselineKey)
    {
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(directory, "rejected.json"));
            var rejection = JsonSerializer.Deserialize<TriangleCookRejection>(bytes, DesktopWindowHost.JsonOptions);
            if (rejection is null || rejection.Schema != 1 || rejection.Target != target ||
                rejection.BaselineKey != baselineKey || rejection.CandidatePublished ||
                rejection.Stage != "fragment" || rejection.Entry != "TrianglePS" || rejection.Source != "triangle.hlsl" ||
                rejection.Line < 1 || rejection.Column < 1 || rejection.Binding != "TriangleColor" ||
                rejection.ExpectedSlot != TriangleShaderSet.UniformSlot || rejection.ObservedSlot != 1 ||
                rejection.Layer != (target == "osx-arm64" ? "SPIR-V" : "DXIL") ||
                string.IsNullOrWhiteSpace(rejection.Diagnostic))
                throw new WindowPlatformException("loadTriangleReload", "The recorded cooker rejection does not match the live triangle fixture.");
            return rejection;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new WindowPlatformException("loadTriangleReload", $"Could not read the recorded cooker rejection: {error.Message}");
        }
    }

    public TriangleShaderSet ReadRefusedCandidate()
    {
        TriangleShaderSet.CheckUniformSlot(ObservedSlot, $"{Source}:{Line}:{Column} {Stage} entry {Entry} ({Layer})");
        throw new WindowPlatformException("loadTriangleReload", Diagnostic);
    }
}
