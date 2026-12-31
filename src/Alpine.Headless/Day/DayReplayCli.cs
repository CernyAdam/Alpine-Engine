using System.Globalization;
using System.Text.Json;

namespace Alpine.Headless;

internal static class DayReplayCli
{
    internal static int Run(string[] args, TextWriter output, TextWriter errors)
    {
        Options options;
        JsonElement? expected = null;
        try
        {
            options = Parse(args);
            if (options.Expect is { } path)
            {
                using var stream = File.OpenRead(path);
                using var document = JsonDocument.Parse(stream, new() { AllowDuplicateProperties = false });
                var report = document.RootElement;
                if (report.ValueKind != JsonValueKind.Object || !report.TryGetProperty("schema", out var schema) ||
                    schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) ||
                    version != DayScenario.Version || !report.TryGetProperty("outcome", out var outcome) ||
                    outcome.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException($"Day expectations require a schema {DayScenario.Version} report with an outcome.");
                expected = outcome.Clone();
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or JsonException or NotSupportedException)
        {
            errors.WriteLine($"Invalid day input. {error.Message}");
            return 1;
        }

        DayReport actual;
        try
        {
            actual = DayReplay.Run(DayScenario.Create(options.Scenario), options.Workers, options.Reverse, options.Frames, errors);
        }
        catch (InvalidOperationException error)
        {
            errors.WriteLine($"Day verification failed. {error.Message}");
            return 5;
        }

        if (expected is { } baseline)
        {
            var outcome = JsonSerializer.SerializeToElement(actual.Outcome, DayScenario.Json);
            if (FindDifference(baseline, outcome) is { } difference)
            {
                errors.WriteLine($"Day assertion failed at {difference}");
                return 4;
            }
        }

        output.WriteLine(JsonSerializer.Serialize(actual, DayScenario.Json));
        return 0;
    }

    private static Options Parse(string[] args)
    {
        if (args.Length < 2 || args[1] is not ("conformance" or "fast" or "full"))
            throw new InvalidDataException("--day requires conformance, fast or full.");

        var workers = 1;
        string? expect = null;
        var reverse = false;
        int[] frames = [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 2; index < args.Length; index++)
        {
            var flag = args[index];
            if (!seen.Add(flag))
                throw new InvalidDataException($"{flag} can only be supplied once.");

            switch (flag)
            {
                case "--workers":
                    if (++index >= args.Length || !int.TryParse(args[index], NumberStyles.None,
                            CultureInfo.InvariantCulture, out workers) || workers is < 1 or > 3)
                        throw new InvalidDataException("--workers requires an integer from 1 to 3.");
                    break;
                case "--reverse":
                    reverse = true;
                    break;
                case "--irregular-frames":
                    frames = [25, 115, 40, 390, 1290];
                    break;
                case "--expect":
                    if (++index >= args.Length || string.IsNullOrWhiteSpace(args[index]) ||
                        args[index].StartsWith("--", StringComparison.Ordinal))
                        throw new InvalidDataException("--expect requires a report path.");
                    expect = args[index];
                    break;
                default:
                    throw new InvalidDataException($"Unknown day option '{flag}'. Run --help for usage.");
            }
        }

        return new(args[1], workers, reverse, frames, expect);
    }

    private static string? FindDifference(JsonElement expected, JsonElement actual)
    {
        if (Equal(expected, actual))
            return null;
        if (!Equal(Property(expected, "input"), Property(actual, "input")))
            return "tick 0, resource input, event scenario.";

        var expectedTrace = Array(Property(expected, "trace"));
        var actualTrace = Array(Property(actual, "trace"));
        for (var index = 0; index < Math.Max(expectedTrace.Length, actualTrace.Length); index++)
        {
            var before = expectedTrace.ElementAtOrDefault(index);
            var after = actualTrace.ElementAtOrDefault(index);
            if (Equal(before, after))
                continue;

            var tick = Property(after, "tick").ValueKind == JsonValueKind.Number
                ? Property(after, "tick").GetInt64() : index;
            var expectedEvents = Array(Property(before, "events"));
            var actualEvents = Array(Property(after, "events"));
            for (var eventIndex = 0; eventIndex < Math.Max(expectedEvents.Length, actualEvents.Length); eventIndex++)
            {
                var oldEvent = expectedEvents.ElementAtOrDefault(eventIndex);
                var newEvent = actualEvents.ElementAtOrDefault(eventIndex);
                if (!Equal(oldEvent, newEvent))
                    return $"tick {tick}, {DescribeEventDifference(oldEvent, newEvent)}";
            }

            var expectedResources = Array(Property(before, "resources"));
            var actualResources = Array(Property(after, "resources"));
            for (var resourceIndex = 0; resourceIndex < Math.Max(expectedResources.Length, actualResources.Length); resourceIndex++)
            {
                var oldResource = expectedResources.ElementAtOrDefault(resourceIndex);
                var newResource = actualResources.ElementAtOrDefault(resourceIndex);
                if (!Equal(oldResource, newResource))
                    return $"tick {tick}, resource {Label(newResource, oldResource, "resource")}, event canonical state.";
            }
            return $"tick {tick}, resource day, event checkpoint.";
        }
        return $"tick {actualTrace.Length - 1}, resource day, event totals or report structure.";
    }

    private static string DescribeEventDifference(JsonElement expected, JsonElement actual)
    {
        var before = Property(expected, "event");
        var after = Property(actual, "event");
        var station = Label(after, before, "station");
        var command = Label(after, before, "command");
        var sequence = Label(actual, expected, "sequence");
        var prefix = $"resource station/{station}, event {command} (sequence {sequence}).";
        var expectedSeats = Array(Property(before, "assignments"));
        var actualSeats = Array(Property(after, "assignments"));
        for (var index = 0; index < Math.Max(expectedSeats.Length, actualSeats.Length); index++)
        {
            var oldSeat = expectedSeats.ElementAtOrDefault(index);
            var newSeat = actualSeats.ElementAtOrDefault(index);
            if (!Equal(oldSeat, newSeat))
                return $"{prefix} Seat assignment {index + 1} differs. Expected {DescribeSeat(oldSeat)}, " +
                    $"actual {DescribeSeat(newSeat)}.";
        }
        return prefix;
    }

    private static string DescribeSeat(JsonElement seat) => seat.ValueKind == JsonValueKind.Undefined ? "no party" :
        $"party {Label(seat, default, "party")} at seat {Label(seat, default, "firstSeat")} " +
        $"for {Label(seat, default, "seats")} seats via {Label(seat, default, "route")}";

    private static JsonElement Property(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static JsonElement[] Array(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().ToArray() : [];

    private static bool Equal(JsonElement left, JsonElement right) =>
        left.ValueKind == JsonValueKind.Undefined || right.ValueKind == JsonValueKind.Undefined
            ? left.ValueKind == right.ValueKind
            : JsonElement.DeepEquals(left, right);

    private static string Label(JsonElement primary, JsonElement fallback, string name)
    {
        var value = Property(primary, name);
        return (value.ValueKind == JsonValueKind.Undefined ? Property(fallback, name) : value).ToString();
    }

    private sealed record Options(string Scenario, int Workers, bool Reverse, int[] Frames, string? Expect);
}
