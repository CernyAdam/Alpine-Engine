using Alpine.Desktop;
using Alpine.Platform.Sdl;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Alpine.Tests;

[TestClass]
public sealed class WindowPointerTransformTests
{
    [TestMethod]
    [DataRow(400, 200)]
    [DataRow(500, 250)]
    [DataRow(600, 300)]
    [DataRow(800, 400)]
    [DataRow(500, 300)]
    public void MapsPointsWithDrawableRatiosOnEachAxis(int pixelWidth, int pixelHeight)
    {
        var transform = new WindowPointerTransform(new(400, 200, pixelWidth, pixelHeight,
            Focused: true, Minimized: false, PixelDensity: 1.5f, DisplayScale: 2f));

        Check(new(0, 0), new(0, 0));
        Check(new(399, 0), new(399d * pixelWidth / 400, 0));
        Check(new(0, 199), new(0, 199d * pixelHeight / 200));
        Check(new(399, 199), new(399d * pixelWidth / 400, 199d * pixelHeight / 200));
        Check(new(200, 100), new(pixelWidth / 2d, pixelHeight / 2d));

        Assert.IsNull(transform.Map(new(400, 0)));
        Assert.IsNull(transform.Map(new(0, 200)));
        Assert.IsNull(transform.Map(new(-0.001, 50)));
        Assert.IsNull(transform.Map(new(50, -0.001)));
        Assert.IsNull(transform.Map(new(double.NaN, 0)));

        void Check(InputPoint logical, InputPoint expected)
        {
            var actual = transform.Map(logical);
            Assert.AreEqual(expected, actual?.Framebuffer);
            Assert.AreEqual(expected, actual?.Viewport);
        }
    }

    [TestMethod]
    public void AppliesFramebufferViewportOffsetAfterScalingAndExcludesFarEdges()
    {
        var transform = new WindowPointerTransform(new(400, 200, 500, 300, true, false),
            new PixelViewport(50, 30, 200, 150));

        Assert.AreEqual(new PointerCoordinates(new(50, 30), new(0, 0)), transform.Map(new(40, 20)));
        Assert.AreEqual(new PointerCoordinates(new(125, 75), new(75, 45)), transform.Map(new(100, 50)));
        Assert.AreEqual(new PointerCoordinates(new(248.75, 178.5), new(198.75, 148.5)), transform.Map(new(199, 119)));
        Assert.IsNull(transform.Map(new(39.9, 20)));
        Assert.IsNull(transform.Map(new(40, 19.9)));
        Assert.IsNull(transform.Map(new(200, 40)));
        Assert.IsNull(transform.Map(new(60, 120)));
        Assert.IsNull((transform with { Viewport = new PixelViewport(0, 0, 0, 100) }).Map(new(0, 0)));
    }

    [TestMethod]
    [DataRow(0, 200, 500, 300, false)]
    [DataRow(400, 0, 500, 300, false)]
    [DataRow(400, 200, 0, 300, false)]
    [DataRow(400, 200, 500, 0, false)]
    [DataRow(0, 0, 0, 0, true)]
    [DataRow(400, 200, 500, 300, true)]
    public void UnavailableSurfacesNeverMapTheOrigin(int width, int height, int pixelsX, int pixelsY, bool minimized)
    {
        var transform = new WindowPointerTransform(new(width, height, pixelsX, pixelsY, true, minimized));

        Assert.IsFalse(transform.HasSurface);
        Assert.IsNull(transform.Map(new(0, 0)));
    }
}
