using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal readonly record struct PixelViewport(int X, int Y, int Width, int Height);
internal readonly record struct PointerCoordinates(InputPoint Framebuffer, InputPoint Viewport);

internal readonly record struct WindowPointerTransform(WindowState Surface, PixelViewport? Viewport = null)
{
    public bool HasSurface => !Surface.Minimized && Surface.LogicalWidth > 0 && Surface.LogicalHeight > 0 &&
        Surface.DrawableWidth > 0 && Surface.DrawableHeight > 0;

    // Both spaces use a top-left origin and half-open bounds. Quantize with floor when indexing pixels.
    public PointerCoordinates? Map(InputPoint logical)
    {
        if (!HasSurface || !(logical.X >= 0 && logical.X < Surface.LogicalWidth &&
                             logical.Y >= 0 && logical.Y < Surface.LogicalHeight))
            return null;

        var viewport = Viewport ?? new PixelViewport(0, 0, Surface.DrawableWidth, Surface.DrawableHeight);
        var pixel = new InputPoint(
            logical.X * Surface.DrawableWidth / Surface.LogicalWidth,
            logical.Y * Surface.DrawableHeight / Surface.LogicalHeight);
        var local = new InputPoint(pixel.X - viewport.X, pixel.Y - viewport.Y);
        return pixel.X < Surface.DrawableWidth && pixel.Y < Surface.DrawableHeight &&
            local.X >= 0 && local.X < viewport.Width && local.Y >= 0 && local.Y < viewport.Height
            ? new PointerCoordinates(pixel, local)
            : null;
    }
}
