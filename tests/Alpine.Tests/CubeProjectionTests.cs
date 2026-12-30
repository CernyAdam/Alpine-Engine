using System.Numerics;
using Alpine.Core;
using Alpine.Desktop;
using Alpine.Platform.Sdl;

namespace Alpine.Tests;

[TestClass]
public sealed class CubeProjectionTests
{
    [TestMethod]
    public void WorldTransformAppliesScaleThenRotationThenTranslationThenParent()
    {
        var parent = Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(10, 20, 30);
        var world = WorldTransforms.Compose(new(2, 3, 4), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2),
            new(1, 2, 3), parent);
        Assert.IsLessThan(0.00001f, Vector3.Distance(new(23, 19, 38), Vector3.Transform(new Vector3(1, 2, 3), world)));
        Assert.AreEqual(-Vector3.UnitZ, Vector3.Cross(Vector3.UnitY, Vector3.UnitX));

        var projection = OrbitPose.Fixed.ViewProjection(CubeFixture.Target(320, 240));
        var point = new Vector4(1, 2, 3, 1);
        var matrix = world * projection;
        var uniform = CubeFixture.UploadMatrix(matrix, Vector3.One);
        var shaderClip = uniform.Column0 * point.X + uniform.Column1 * point.Y +
            uniform.Column2 * point.Z + uniform.Column3;
        Assert.IsLessThan(0.00001f, Vector4.Distance(Vector4.Transform(point, matrix), shaderClip));
    }

    [TestMethod]
    [DataRow(960, 540, 960, 540, 320, 240)]
    [DataRow(960, 540, 1920, 1080, 1920, 1080)]
    [DataRow(800, 600, 1200, 1050, 480, 540)]
    [DataRow(720, 500, 1439, 1001, 512, 216)]
    public void ProjectsAndInvertsAtIndependentLogicalDrawableAndTargetSizes(
        int logicalWidth, int logicalHeight, int width, int height, int targetWidth, int targetHeight)
    {
        var window = new WindowState(logicalWidth, logicalHeight, width, height, Focused: true, Minimized: false);
        var display = new PixelViewport(43, 21, width - 63, height - 31);
        var target = CubeFixture.Target(targetWidth, targetHeight);
        var viewport = new CubeViewport(8, window, display, target, OrbitPose.Fixed.ViewProjection(target));
        foreach (var point in CubeFixture.Points)
        {
            var reference = CubeEvidence.Reference(point, target);
            var actual = viewport.Project(point);
            Assert.IsNotNull(actual);
            Assert.IsLessThan(CubeEvidence.CpuTolerancePixels,
                double.Hypot(actual.Value.X - reference.X, actual.Value.Y - reference.Y));

            var logical = viewport.ToLogical(reference);
            var pick = viewport.Pick(logical, viewport.Revision);
            Assert.IsNotNull(pick);
            Assert.IsLessThan(CubeEvidence.RayToleranceMeters, CubeEvidence.ReferenceRayMiss(pick.Value, target, display, reference));
            Assert.IsNull(viewport.Pick(logical, viewport.Revision + 1));
        }

        Assert.IsNull(viewport.Pick(viewport.ToLogical(new(targetWidth + 0.1, 20)), viewport.Revision));
        Assert.IsNull(viewport.Pick(viewport.ToLogical(new(20, -0.1)), viewport.Revision));
        Assert.IsNull(viewport.Project(OrbitPose.Fixed.Eye * 2));
        Assert.IsNull(viewport.Project(OrbitPose.Fixed.Eye * 0.995f));
        Assert.IsNull(viewport.Project(-OrbitPose.Fixed.Eye * 10));
        Assert.IsNull(viewport.Project(new(100, 0, 0)));
        Assert.IsNull(viewport.Project(new(float.NaN, 0, 0)));

        var minimized = viewport with { Window = window with { Minimized = true } };
        Assert.IsNull(minimized.Pick(viewport.ToLogical(new(20, 20)), minimized.Revision));
        Assert.IsNull(minimized.Project(Vector3.Zero));
        var zero = viewport with { Window = window with { DrawableHeight = 0 } };
        Assert.IsNull(zero.Pick(viewport.ToLogical(new(20, 20)), zero.Revision));
        Assert.IsNotNull(viewport.Pick(viewport.ToLogical(new(20, 20)), viewport.Revision));
    }

    [TestMethod]
    public void PerspectiveMapsTheRightHandedNearAndFarPlanesToZeroAndOne()
    {
        var target = CubeFixture.Target(320, 240);
        var pose = new OrbitPose(Vector3.Zero, -Vector3.UnitZ);
        var matrix = pose.ViewProjection(target);
        var near = Vector4.Transform(new Vector4(0, 0, -OrbitPose.Near, 1), matrix);
        var far = Vector4.Transform(new Vector4(0, 0, -OrbitPose.Far, 1), matrix);
        Assert.AreEqual(0, near.Z / near.W, 0.000001);
        Assert.AreEqual(1, far.Z / far.W, 0.000001);
    }

    [TestMethod]
    public void OrbitBoundsPitchAndZoomAndDiscardsMotionAfterCancellation()
    {
        var camera = new OrbitCamera(fixedPose: false);
        var start = camera.Pose;
        var stamp = new InputStamp(0, 1, 1);
        var position = new InputPoint(40, 60);
        camera.Handle(new PointerButton(stamp, position, PointerButton.Primary, true), true, null);
        camera.Handle(new PointerMotion(stamp with { DeviceId = 2 }, position, new(20, 10), 1), true, null);
        Assert.AreEqual(start, camera.Pose);

        var motion = new PointerMotion(stamp, position, new(40, 10_000), 1);
        camera.Handle(motion, true, null);
        Assert.AreNotEqual(start, camera.Pose);
        Assert.IsLessThan(0.98f, camera.Pose.Eye.Y / camera.Pose.Eye.Length());
        var dragged = camera.Pose;
        camera.Cancel();
        camera.Handle(motion, true, null);
        Assert.AreEqual(dragged, camera.Pose);

        var scroll = new PointerScroll(stamp, position, new(0, 10000));
        camera.Handle(scroll, false, new(DesktopActionKind.Scroll, stamp, scroll));
        Assert.AreEqual(3.5, camera.Pose.Eye.Length(), 0.00001);
        scroll = scroll with { Delta = new(0, -10000) };
        camera.Handle(scroll, false, new(DesktopActionKind.Scroll, stamp, scroll));
        Assert.AreEqual(28, camera.Pose.Eye.Length(), 0.00001);

        var fixedCamera = new OrbitCamera(fixedPose: true);
        fixedCamera.Handle(scroll, false, new(DesktopActionKind.Scroll, stamp, scroll));
        Assert.AreEqual(OrbitPose.Fixed, fixedCamera.Pose);
    }

    [TestMethod]
    public void GeometryUsesOutwardWindingAndSelectsTheMirroredPipeline()
    {
        var vertices = CubeFixture.Vertices;
        var indices = CubeFixture.Indices;
        for (var index = 0; index < CubeFixture.CubeIndexCount; index += 3)
        {
            var a = vertices[indices[index]].Position;
            var b = vertices[indices[index + 1]].Position;
            var c = vertices[indices[index + 2]].Position;
            Assert.IsGreaterThan(0, Vector3.Dot(a + b + c, Vector3.Cross(b - a, c - a)));
            a.X = -a.X;
            b.X = -b.X;
            c.X = -c.X;
            Assert.IsLessThan(0, Vector3.Dot(a + b + c, Vector3.Cross(b - a, c - a)));
        }
        var target = CubeFixture.Target(320, 240);
        var draws = CubeFixture.Draws(OrbitPose.Fixed, target, CubeCase.Mirrored, 1, 2, 3, diagnostics: true);
        Assert.AreEqual((nint)2, draws[0].Pipeline);
        Assert.AreEqual((nint)1, draws[1].Pipeline);
        Assert.AreEqual(CubeFixture.CubeIndexCount, draws[0].IndexCount);
    }
}
