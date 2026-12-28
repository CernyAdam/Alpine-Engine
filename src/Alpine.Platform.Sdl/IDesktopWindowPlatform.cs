namespace Alpine.Platform.Sdl;

public interface IDesktopWindowPlatform
{
    void InitializeVideo(string appName, string build);
    string GetVideoDriver();
    void QuitVideo();
    void CreateWindow(string title, int width, int height);
    void DestroyWindow();
    WindowState ReadWindowState();
    WindowEvent WaitForEvent(int timeoutMilliseconds);
}

public readonly record struct WindowState(
    int LogicalWidth, int LogicalHeight, int DrawableWidth, int DrawableHeight,
    bool Focused, bool Minimized);

public enum WindowEvent
{
    None, Quit, CloseRequested, Resized, PixelSizeChanged, Minimized, Restored, FocusGained, FocusLost
}

public sealed class WindowPlatformException(string operation, string message) : Exception(message)
{
    public string Operation { get; } = operation;
}
