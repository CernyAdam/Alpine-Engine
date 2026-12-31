using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using Alpine.Runtime;

namespace Alpine.CarrierSample;

internal readonly record struct CarrierPoint(float X, float Y, float Z)
{
    internal static CarrierPoint From(Vector3 point) => new(point.X, point.Y, point.Z);
}

internal readonly record struct CarrierPosition(Guid Id, Vector3 Origin, Guid? Rider);
internal sealed record CarrierSampleView(long Tick, int Revision, ImmutableArray<CarrierPosition> Carriers)
{
    internal static CarrierSampleView Read(WorldViewSample view, int revision) => new(view.Tick, revision,
        [.. view.Items.Where(item => item.SystemKey == CarrierSimulation.ViewKey).Select(item =>
        {
            var bytes = item.Data.AsSpan();
            return new CarrierPosition(item.Key.Subject.Value, Position(BinaryPrimitives.ReadInt32LittleEndian(bytes)),
                CarrierSimulation.RiderId(BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])));
        })]);

    // The sample's level, clockwise rectangle is parameterized by whole meters on [0, 24).
    private static Vector3 Position(int distance) => distance switch
    {
        < 8 => new(-4 + distance, 2.4f, 0),
        < 12 => new(4, 2.4f, distance - 8),
        < 20 => new(16 - distance, 2.4f, 4),
        _ => new(-4, 2.4f, 24 - distance)
    };
}

internal readonly record struct CarrierPose(Guid Id, Vector3 Origin, Matrix4x4 Instance, Matrix4x4 Body,
    Guid? Rider, Matrix4x4? Attachment);

internal static class CarrierPresentation
{
    internal static CarrierPose[] Extract(CarrierSampleView latest, CarrierSampleView? previous,
        float alpha, Matrix4x4 bodyLocal, Matrix4x4 socketLocal, float scale)
    {
        // A missing tick or different source revision snaps to the latest available completed pose.
        var adjacent = previous is not null && previous.Revision == latest.Revision && previous.Tick == latest.Tick - 1;
        var prior = adjacent ? previous!.Carriers.ToDictionary(carrier => carrier.Id) : null;
        var poses = new CarrierPose[latest.Carriers.Length];
        for (var index = 0; index < poses.Length; index++)
        {
            var carrier = latest.Carriers[index];
            var origin = prior is not null && prior.TryGetValue(carrier.Id, out var old)
                ? Vector3.Lerp(old.Origin, carrier.Origin, Math.Clamp(alpha, 0, 1)) : carrier.Origin;
            var instance = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(origin);
            var body = bodyLocal * instance;
            // Each occupied socket composes from its own carrier. A newly boarded rider appears at that socket.
            Matrix4x4? attachment = carrier.Rider.HasValue ? socketLocal * body : null;
            poses[index] = new(carrier.Id, origin, instance, body, carrier.Rider, attachment);
        }
        return poses;
    }
}
