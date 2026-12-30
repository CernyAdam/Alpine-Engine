using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal sealed class DesktopResizeProbe(SdlDesktopWindow window, DesktopClearRenderer renderer)
{
    private const int Width = 800;
    private const int Height = 450;
    private enum Stage { Initial, Resized, Minimized, Restored }
    private Stage stage;
    private GpuDrawable resizedDrawable;

    public bool Completed => stage == Stage.Restored && renderer.RestoreEvents > 0 &&
        renderer.RestoredPresentations > 0 && renderer.PresentedSize == resizedDrawable;

    public void Advance()
    {
        switch (stage)
        {
            case Stage.Initial when renderer.Presented >= 5:
                // Change both dimensions before the final resize so maximize and size constraints stay observable.
                window.ResizeWindow(740, 410);
                window.ResizeWindow(Width, Height);
                stage = Stage.Resized;
                break;
            case Stage.Resized when renderer.ResizeEvents > 0:
                var size = window.ReadWindowState();
                if (size.LogicalWidth == Width && size.LogicalHeight == Height &&
                    renderer.PresentedSize is { } drawable &&
                    drawable.Width == size.DrawableWidth && drawable.Height == size.DrawableHeight)
                {
                    resizedDrawable = drawable;
                    window.MinimizeWindow();
                    stage = Stage.Minimized;
                }
                break;
            case Stage.Minimized when renderer.MinimizeEvents > 0 && renderer.SkippedMinimized >= 2:
                window.RestoreWindow();
                stage = Stage.Restored;
                break;
        }
    }
}
