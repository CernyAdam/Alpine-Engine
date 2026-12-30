using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal readonly record struct ChairPose(Matrix4x4 Body, Matrix4x4 Grip)
{
    internal static readonly int[] Ticks = [0, 24, 336];
    internal static readonly GpuTriangleTarget[] Targets = [CubeFixture.Target(768, 432), CubeFixture.Target(544, 320)];
    internal static readonly Vector3 Center = new(0, 1.2f, 0);
    internal static readonly Vector3 Eye = new(0, 2.4f, -6);
    internal static readonly Vector3 TowardEye = Vector3.Normalize(Eye - Center);
    internal static readonly GpuMaterialLight Light = new(new(Vector3.Normalize(new Vector3(3, 2, -4)), 0.82f),
        new(0.13f, 0.16f, 0.2f, 0), new(TowardEye, 0));
    internal static Matrix4x4 Camera(GpuTriangleTarget target) => Matrix4x4.CreateLookAt(Eye, Center, Vector3.UnitY) *
        Matrix4x4.CreateOrthographic(2.9f * target.Width / target.Height, 2.9f, 0.1f, 16);

    internal static ChairPose At(ChairAsset chair, long tick, bool mirror)
    {
        var rotation = Matrix4x4.CreateRotationY((tick % 360) * (MathF.PI / 180));
        var instance = mirror ? Matrix4x4.CreateScale(-1.15f, 0.9f, 0.72f) : Matrix4x4.Identity;
        var carrier = chair.Carrier * rotation * instance * Matrix4x4.CreateTranslation(mirror ? -1.13f : 1.13f, 0, 0);
        var body = chair.Body * carrier;
        return new(body, chair.Grip * body);
    }
}
