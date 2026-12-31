using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Alpine.Runtime;

namespace Alpine.Headless;

internal static class ReplayCli
{
    private const int Schema = 1;
    private const int MaxTicks = 10_000;
    private const int MaxCommands = 128;
    private const int MaxInputBytes = 32 * 1024;
    private const int TicksPerSecond = 10;
    private const int InvalidInput = 1;
    private const int FailedAssertion = 4;
    private const int InternalFault = 5;
    private const string Usage = """
        Alpine.Headless
          --scenario gate --seed INT32 --ticks 0..10000
          --replay PATH
          [--report PATH] [--expect PATH] [--culture NAME] [--frames-ms N[,N...]]
          --day conformance|fast|full [--workers 1..3] [--reverse] [--irregular-frames] [--expect PATH]
          --diagnostics
          --help

        With no arguments the host runs its startup and shutdown smoke check.
        """;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        NumberHandling = JsonNumberHandling.Strict
    };

    public static int Run(string[] args, TextWriter output, TextWriter errors)
    {
        if (args.Length == 0)
            return RuntimeBootstrap.Run(RuntimeHostKind.Headless, errors) == 0 ? 0 : InternalFault;
        if (args is ["--help"])
        {
            output.WriteLine(Usage);
            return 0;
        }
        if (args is ["--diagnostics"])
        {
            WriteResult(output, JsonSerializer.Serialize(new
            {
                build = RuntimeInfo.InformationalVersion,
                osFamily = GetOsFamily(),
                osArchitecture = RuntimeInformation.OSArchitecture.ToString(),
                processArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
                runtime = RuntimeInformation.FrameworkDescription
            }, JsonOptions));
            return 0;
        }

        ReplayOptions options;
        GateFixture fixture;
        JsonElement? expected;
        try
        {
            options = ParseOptions(args);
            if (options.Culture is { } culture)
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            fixture = new GateFixture(options.Input.Seed, options.Input.Commands);
            expected = options.ExpectPath is { } path ? ReadEnvelope(path) : null;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or
            UnauthorizedAccessException or ArgumentException or JsonException or NotSupportedException)
        {
            errors.WriteLine($"Invalid replay input. {exception.Message}");
            return InvalidInput;
        }

        var frames = options.FrameMilliseconds;
        var time = frames.Length == 0 ? null : new ReplayTime();
        using var host = new RuntimeHost(
            new RuntimeDiagnostics(RuntimeHostKind.Headless, sink: new JsonLinesDiagnosticSink(errors)),
            new FixedStepClock(TicksPerSecond, maxTicksPerFrame: 8, timeSource: time));
        if (host.Start())
        {
            if (time is null)
                host.AdvanceTicks(options.Input.RequestedTicks, fixture.AdvanceTick);
            else
                AdvanceFrames(host, fixture, time, frames, options.Input.RequestedTicks);
        }
        host.Stop();
        if (host.ExitCode != 0 || host.CompletedTicks != options.Input.RequestedTicks)
        {
            errors.WriteLine("The replay stopped before completing successfully. See runtime diagnostics.");
            return InternalFault;
        }

        var state = fixture.GetResult();
        if (!state.TokensConserved || !state.FifoOrderPreserved)
        {
            errors.WriteLine("Replay assertion failed. Gate token conservation or FIFO order was violated.");
            return FailedAssertion;
        }

        var report = new ReplayReport(Schema, options.Input, host.CompletedTicks, state.FinalStateFingerprint,
            state.CommittedEventCount, state.DuplicateCount,
            new GateInvariants(state.InitialTokenCount, state.WaitingTokenCount, state.AdmittedTokenCount,
                state.TokensConserved, state.FifoOrderPreserved));
        var result = JsonSerializer.SerializeToElement(report, JsonOptions);
        if (expected is { } baseline && !JsonElement.DeepEquals(baseline, result))
        {
            var differences = result.EnumerateObject()
                .Where(field => !baseline.TryGetProperty(field.Name, out var value) ||
                    !JsonElement.DeepEquals(field.Value, value))
                .Select(field => field.Name)
                .ToArray();
            var fields = differences.Length == 0 ? "additional fields in the expected report" : string.Join(", ", differences);
            errors.WriteLine($"Replay assertion failed. Report differs from --expect ({fields}).");
            return FailedAssertion;
        }

        var json = result.GetRawText();
        if (options.ReportPath is { } reportPath)
        {
            try
            {
                WriteReport(reportPath, json);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException)
            {
                errors.WriteLine($"Could not write replay report. {exception.Message}");
                return InternalFault;
            }
        }
        WriteResult(output, json);
        return 0;
    }

    private static ReplayOptions ParseOptions(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < args.Length; index += 2)
        {
            var flag = args[index];
            if (flag is not ("--scenario" or "--seed" or "--ticks" or "--replay" or "--report" or
                "--expect" or "--culture" or "--frames-ms"))
                throw new InvalidDataException($"Unknown argument '{flag}'. Run --help for usage.");
            if (index + 1 == args.Length || string.IsNullOrWhiteSpace(args[index + 1]) ||
                args[index + 1].StartsWith("--", StringComparison.Ordinal))
                throw new InvalidDataException($"{flag} requires a value.");
            if (!values.TryAdd(flag, args[index + 1]))
                throw new InvalidDataException($"{flag} can only be supplied once.");
        }

        ReplayInput input;
        if (values.TryGetValue("--replay", out var replayPath))
        {
            if (values.ContainsKey("--scenario") || values.ContainsKey("--seed") || values.ContainsKey("--ticks"))
                throw new InvalidDataException("Choose either --replay or the --scenario, --seed and --ticks options.");
            var envelope = ReadEnvelope(replayPath);
            if (!envelope.TryGetProperty("input", out var recorded))
                throw new InvalidDataException("The replay document requires an input object.");
            input = recorded.Deserialize<ReplayInput>(JsonOptions)
                ?? throw new InvalidDataException("The replay document requires an input object.");
        }
        else
        {
            input = new ReplayInput(
                Require(values, "--scenario"),
                ParseInteger(Require(values, "--seed"), "--seed"),
                ParseInteger(Require(values, "--ticks"), "--ticks"),
                [new(2, 101), new(2, 101), new(4, 102)]);
        }
        if (input.Scenario != "gate")
            throw new InvalidDataException("Unknown scenario. The supported scenario is 'gate'.");
        if (input.RequestedTicks is < 0 or > MaxTicks)
            throw new InvalidDataException("--ticks must be between 0 and 10000.");
        if (input.Commands is null || input.Commands.Length > MaxCommands ||
            input.Commands.Any(command => command.Tick > MaxTicks))
            throw new InvalidDataException("Replay commands require an array of up to 128 entries with ticks at most 10000.");

        int[] frames = [];
        if (values.TryGetValue("--frames-ms", out var partition))
        {
            var parts = partition.Split(',', 33);
            if (parts.Length > 32)
                throw new InvalidDataException("--frames-ms accepts up to 32 intervals.");
            frames = Array.ConvertAll(parts, part => ParseInteger(part, "--frames-ms"));
            if (frames.Any(milliseconds => milliseconds is < 1 or > 10_000))
                throw new InvalidDataException("--frames-ms intervals must be between 1 and 10000 milliseconds.");
        }

        return new ReplayOptions(input, values.GetValueOrDefault("--report"), values.GetValueOrDefault("--expect"),
            values.GetValueOrDefault("--culture"), frames);
    }

    private static string Require(Dictionary<string, string> values, string flag) =>
        values.TryGetValue(flag, out var value) ? value : throw new InvalidDataException($"{flag} is required.");

    private static int ParseInteger(string value, string flag) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : throw new InvalidDataException($"{flag} requires a signed 32-bit decimal integer.");

    private static JsonElement ReadEnvelope(string path)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[MaxInputBytes + 1];
        var read = stream.ReadAtLeast(buffer, buffer.Length, false);
        if (read > MaxInputBytes)
            throw new InvalidDataException("Replay documents are limited to 32 KiB.");

        var json = buffer.AsMemory(0, read);
        if (json.Span.StartsWith(Encoding.UTF8.Preamble))
            json = json[Encoding.UTF8.Preamble.Length..];
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schema", out var schema) ||
            schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version != Schema)
            throw new InvalidDataException("Replay documents require schema 1.");
        return root.Clone();
    }

    private static void AdvanceFrames(RuntimeHost host, GateFixture fixture, ReplayTime time,
        int[] frames, int requestedTicks)
    {
        var remaining = requestedTicks * (time.TimestampFrequency / TicksPerSecond);
        var frameIndex = 0;
        while (host.CompletedTicks < requestedTicks && host.ExitCode == 0)
        {
            // Clip total wall time to the last requested boundary, then drain any capped tick debt.
            var elapsed = Math.Min(remaining, frames[frameIndex]);
            time.Advance(elapsed);
            remaining -= elapsed;
            host.AdvanceFrame(fixture.AdvanceTick);
            frameIndex = (frameIndex + 1) % frames.Length;
        }
    }

    private static void WriteReport(string path, string json)
    {
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".alpine-{Guid.NewGuid():N}.tmp");
        var staged = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                staged = true;
                stream.Write(Encoding.UTF8.GetBytes(json + "\n"));
            }
            File.Move(temporary, destination, overwrite: true);
            staged = false;
        }
        finally
        {
            if (staged)
                File.Delete(temporary);
        }
    }

    private static void WriteResult(TextWriter output, string json)
    {
        output.Write(json);
        output.Write('\n');
    }

    private static string GetOsFamily() => OperatingSystem.IsMacOS() ? "macOS" :
        OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsLinux() ? "Linux" : "Other";

    private sealed class ReplayTime : TimeProvider
    {
        private long elapsed;

        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => elapsed;
        public void Advance(long milliseconds) => elapsed += milliseconds;
    }

    private sealed record ReplayOptions(ReplayInput Input, string? ReportPath, string? ExpectPath,
        string? Culture, int[] FrameMilliseconds);

    private sealed record ReplayInput(string Scenario, int Seed, int RequestedTicks, GateCommand[] Commands);

    private sealed record ReplayReport(int Schema, ReplayInput Input, long CompletedTicks,
        string FinalStateFingerprint, int CommittedEventCount, int DuplicateCount, GateInvariants Invariants);

    private sealed record GateInvariants(int InitialTokenCount, int WaitingTokenCount, int AdmittedTokenCount,
        bool TokensConserved, bool FifoOrderPreserved);
}
