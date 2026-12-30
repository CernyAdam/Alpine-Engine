using System.Numerics;
using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal readonly record struct PickRay(Vector3 Origin, Vector3 Direction);
internal readonly record struct OrbitPose(Vector3 Eye, Vector3 Center)
{
    public const float Near = 0.25f;
    public const float Far = 64f;
    public static readonly float FieldOfView = 2 * MathF.Atan(0.5f);
    public static OrbitPose Fixed => new(new(4, 3, 7), Vector3.Zero);

    public Matrix4x4 View => Matrix4x4.CreateLookAt(Eye, Center, Vector3.UnitY);
    public Matrix4x4 ViewProjection(GpuTriangleTarget target) => View *
        Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, (float)target.Width / target.Height, Near, Far);
}

internal readonly record struct CubeViewport(long Revision, WindowState Window, PixelViewport Display,
    GpuTriangleTarget Target, Matrix4x4 ViewProjection)
{
    public InputPoint? Project(Vector3 point)
    {
        if (!new WindowPointerTransform(Window).HasSurface)
            return null;
        var clip = Vector4.Transform(new Vector4(point, 1), ViewProjection);
        if (!float.IsFinite(clip.W) || !(clip.W > 0) || !(clip.Z >= 0 && clip.Z <= clip.W))
            return null;
        var x = (1d + (double)clip.X / clip.W) * Target.Width / 2;
        var y = (1d - (double)clip.Y / clip.W) * Target.Height / 2;
        return InTarget(x, y) ? new(x, y) : null;
    }

    public PickRay? Pick(InputPoint logical, long currentRevision)
    {
        if (Revision != currentRevision ||
            new WindowPointerTransform(Window, Display).Map(logical) is not { } point ||
            !Matrix4x4.Invert(ViewProjection, out var inverse))
            return null;

        // Nearest blits sample the source at the center of the displayed framebuffer pixel.
        var x = SourcePixelCenter(point.Viewport.X, Display.Width, Target.Width);
        var y = SourcePixelCenter(point.Viewport.Y, Display.Height, Target.Height);
        if (!InTarget(x, y))
            return null;

        var clipX = (float)(2 * x / Target.Width - 1);
        var clipY = (float)(1 - 2 * y / Target.Height);
        var near = Unproject(0);
        var far = Unproject(1);
        return new(near, Vector3.Normalize(far - near));

        Vector3 Unproject(float depth)
        {
            var world = Vector4.Transform(new Vector4(clipX, clipY, depth, 1), inverse);
            return new Vector3(world.X, world.Y, world.Z) / world.W;
        }
    }

    public InputPoint ToLogical(InputPoint source) => new(
        (Display.X + source.X * Display.Width / Target.Width) * Window.LogicalWidth / Window.DrawableWidth,
        (Display.Y + source.Y * Display.Height / Target.Height) * Window.LogicalHeight / Window.DrawableHeight);

    private static double SourcePixelCenter(double displayOffset, int displaySize, int targetSize) =>
        Math.Floor((Math.Floor(displayOffset) + 0.5) * targetSize / displaySize) + 0.5;

    private bool InTarget(double x, double y) => x >= 0 && x < Target.Width && y >= 0 && y < Target.Height;
}

internal sealed class OrbitCamera(bool fixedPose)
{
    private static readonly Vector3 FixedEye = OrbitPose.Fixed.Eye;
    private double yaw = Math.Atan2(FixedEye.X, FixedEye.Z);
    private double pitch = Math.Asin(FixedEye.Y / FixedEye.Length());
    private double radius = FixedEye.Length();
    private PointerButton? drag;

    public OrbitPose Pose => fixedPose ? OrbitPose.Fixed : new(new(
        (float)(radius * Math.Cos(pitch) * Math.Sin(yaw)),
        (float)(radius * Math.Sin(pitch)),
        (float)(radius * Math.Cos(pitch) * Math.Cos(yaw))), Vector3.Zero);

    public void Cancel() => drag = null;

    public void Handle(DesktopInput input, bool captured, DesktopAction? action)
    {
        if (fixedPose)
            return;
        switch (input)
        {
            case PointerButton { Button: PointerButton.Primary, Down: true } button when captured:
                drag ??= button;
                break;
            case PointerButton { Button: PointerButton.Primary } when !captured:
                Cancel();
                break;
            case PointerMotion motion when captured && drag is { } press &&
                press.Stamp.DeviceId == motion.Stamp.DeviceId && press.Stamp.WindowId == motion.Stamp.WindowId &&
                double.IsFinite(motion.Delta.X) && double.IsFinite(motion.Delta.Y):
                yaw = Math.IEEERemainder(yaw - motion.Delta.X * 0.01, Math.Tau);
                pitch = Math.Clamp(pitch + motion.Delta.Y * 0.01, -1.35, 1.35);
                break;
        }

        if (action is { Kind: DesktopActionKind.Scroll, Input: PointerScroll scroll } && double.IsFinite(scroll.Delta.Y))
            Zoom(-scroll.Delta.Y * 0.12);
        else if (action is { Kind: DesktopActionKind.Zoom, Input: PointerPinch pinch })
            Zoom(-Math.Log(pinch.Scale));
    }

    private void Zoom(double logScale) => radius = Math.Clamp(radius * Math.Exp(logScale), 3.5, 28);
}
