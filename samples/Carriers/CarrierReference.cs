using System.Numerics;

namespace Alpine.CarrierSample;

internal sealed record CarrierMarker(string Name, long Tick, (float X, float Z)[] Positions,
    float Alpha = 1, bool HighCamera = false);

internal sealed record CarrierAssignment(Guid Carrier, Guid? Rider);
internal sealed record CarrierLedger(int Departures, int Boarded, int Alighted, int Occupied, int Waiting,
    int RiderCredits, int StationCredits);
internal sealed record CarrierCommitted(long Tick, CarrierAssignment[] Assignments, CarrierDispatch[] Dispatches,
    CarrierLedger Ledger, long[] AppliedCommands);
internal sealed record CarrierPoseMeasurement(Guid Carrier, Guid? Rider,
    CarrierPoint ExpectedBody, CarrierPoint Body, CarrierPoint? ExpectedSocket, CarrierPoint? Socket,
    float PositionErrorMeters, float BodyErrorMeters, float? SocketErrorMeters);
internal sealed record CarrierMarkerResult(string Marker, CarrierCommitted Committed, long? PreviousViewTick,
    int ViewRevision, float Alpha, CarrierPoseMeasurement[] Poses);

internal static class CarrierReference
{
    internal const float Scale = .8f, ToleranceMeters = .00001f;
    // Explicit v1 fixtures, independent of the travel loop and the cooked asset.
    internal static IReadOnlyList<CarrierMarker> Markers { get; } =
    [
        new("departure", 1, [(-4, 0), (4, 0), (0, 4)]),
        new("approach-blend", 4, [(-1.5f, 0), (4, 2.5f), (-2.5f, 4)], Alpha: .5f),
        new("midpoint", 5, [(0, 0), (4, 4), (-4, 4)]),
        new("stop-start", 6, [(0, 0), (4, 4), (-4, 4)]),
        new("stop-hold", 9, [(0, 0), (4, 4), (-4, 4)]),
        new("resumed", 10, [(1, 0), (3, 4), (-4, 3)]),
        new("save-mid-ride", 11, [(2, 0), (2, 4), (-4, 2)]),
        new("after-reload", 12, [(3, 0), (1, 4), (-4, 1)], HighCamera: true),
        new("next-dispatch", 13, [(4, 0), (0, 4), (-4, 0)]),
        new("loop-midpoint", 17, [(4, 4), (-4, 4), (0, 0)], HighCamera: true),
        new("third-dispatch", 22, [(-1, 4), (-3, 0), (4, 1)]),
        new("before-wrap", 28, [(-4, 1), (3, 0), (1, 4)]),
        new("wraparound", 29, [(-4, 0), (4, 0), (0, 4)])
    ];

    private static readonly CarrierDispatch[] Departures =
    [
        new(1, 1, CarrierSimulation.Id(1).Value, 1, null, CarrierSimulation.RiderId(101)),
        new(2, 13, CarrierSimulation.Id(3).Value, 2, null, CarrierSimulation.RiderId(102)),
        new(3, 21, CarrierSimulation.Id(2).Value, 3, null, CarrierSimulation.RiderId(103)),
        new(4, 29, CarrierSimulation.Id(1).Value, 4, CarrierSimulation.RiderId(101), CarrierSimulation.RiderId(104))
    ];

    // From the E2-09 authored-rest oracle, in carrier-local coordinates.
    internal static readonly Vector3 RestBody = new(-.25f, .375f, .125f);
    internal static readonly Vector3 RestGrip = new(-.375f, 2.25f, .4375f);

    internal static void Verify(CarrierMarker marker, CarrierCommitted actual)
    {
        var tick = marker.Tick;
        var entries = Departures.Where(entry => entry.Tick <= tick).ToArray();
        var assignments = CarrierSimulation.Carriers.Select(carrier =>
            new CarrierAssignment(carrier.Value, entries.LastOrDefault(entry => entry.Carrier == carrier.Value)?.Boarded));
        var alighted = tick == 29 ? 1 : 0;
        var arrived = tick >= 7 ? 4 : tick >= 5 ? 3 : 2;
        var ledger = new CarrierLedger(entries.Length, entries.Length, alighted, entries.Length - alighted,
            arrived - entries.Length, 21 * arrived - 7 * entries.Length, 7 * entries.Length);
        long[] commands = tick < 6 ? [] : tick < 10 ? [1] : [1, 2];
        if (actual.Tick != tick || !actual.Assignments.SequenceEqual(assignments) ||
            !actual.Dispatches.SequenceEqual(entries) || actual.Ledger != ledger ||
            !actual.AppliedCommands.SequenceEqual(commands))
            throw new InvalidOperationException($"Committed carrier state differs at {marker.Name}, tick {tick}.");
    }

    internal static CarrierPoseMeasurement[] Measure(CarrierMarker marker, CarrierPose[] poses)
    {
        var results = new CarrierPoseMeasurement[poses.Length];
        for (var index = 0; index < poses.Length; index++)
        {
            var pose = poses[index];
            var (x, z) = marker.Positions[index];
            var expectedOrigin = new Vector3(x, 2.4f, z);
            var expectedBody = RestBody * Scale + expectedOrigin;
            var expectedGrip = RestGrip * Scale + expectedOrigin;
            var positionError = Vector3.Distance(expectedOrigin, pose.Origin);
            var bodyError = Vector3.Distance(expectedBody, pose.Body.Translation);
            float? socketError = pose.Attachment is { } socket ? Vector3.Distance(expectedGrip, socket.Translation) : null;
            if (!(positionError <= ToleranceMeters && bodyError <= ToleranceMeters) ||
                (socketError.HasValue && !(socketError <= ToleranceMeters)))
                throw new InvalidOperationException($"Carrier {pose.Id} pose differs at {marker.Name}, tick {marker.Tick}.");
            results[index] = new(pose.Id, pose.Rider, CarrierPoint.From(expectedBody), CarrierPoint.From(pose.Body.Translation),
                pose.Rider.HasValue ? CarrierPoint.From(expectedGrip) : null,
                pose.Attachment is { } attachment ? CarrierPoint.From(attachment.Translation) : null,
                positionError, bodyError, socketError);
        }
        return results;
    }
}
