using SDL3;

namespace Alpine.Platform.Sdl;

public sealed class SdlDesktopWindow : IDesktopWindowPlatform
{
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private nint window;

    public void InitializeVideo(string appName, string build)
    {
        RequireOwnerThread();
        var probe = SdlPlatform.Probe();
        if (probe.Error is not null)
            throw new WindowPlatformException("SDL native probe", $"{probe.Error} for {probe.Target} ({probe.ExpectedLibrary ?? "no packaged library"}). {probe.Remediation}");

        // The managed apphost reaches Main directly, without SDL_main.
        SDL.SetMainReady();
        // SDL accepts a null application identifier.
        if (!SDL.SetAppMetadata(appName, build, null!))
            throw Failure("SDL_SetAppMetadata");

        // Console.CancelKeyPress owns Ctrl+C and only requests cancellation.
        if (!SDL.SetHintWithPriority(SDL.Hints.NoSignalHandlers, "1", SDL.HintPriority.Override))
            throw Failure("SDL_SetHintWithPriority");

        // On failure SDL unwinds its own partial subsystem initialization.
        if (!SDL.InitSubSystem(SDL.InitFlags.Video))
            throw Failure("SDL_InitSubSystem(SDL_INIT_VIDEO)");
    }

    public string GetVideoDriver()
    {
        RequireOwnerThread();
        return SDL.GetCurrentVideoDriver() ?? throw Failure("SDL_GetCurrentVideoDriver");
    }

    public void QuitVideo()
    {
        RequireOwnerThread();
        SDL.QuitSubSystem(SDL.InitFlags.Video);
    }

    public void CreateWindow(string title, int width, int height)
    {
        RequireOwnerThread();
        window = SDL.CreateWindow(title, width, height,
            SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity);
        if (window == 0)
            throw Failure("SDL_CreateWindow");
    }

    public void DestroyWindow()
    {
        RequireOwnerThread();
        SDL.DestroyWindow(window);
        window = 0;
    }

    public WindowState ReadWindowState()
    {
        RequireOwnerThread();
        if (!SDL.GetWindowSize(window, out var width, out var height))
            throw Failure("SDL_GetWindowSize");
        if (!SDL.GetWindowSizeInPixels(window, out var pixelWidth, out var pixelHeight))
            throw Failure("SDL_GetWindowSizeInPixels");

        var flags = SDL.GetWindowFlags(window);
        return new WindowState(width, height, pixelWidth, pixelHeight,
            (flags & SDL.WindowFlags.InputFocus) != 0, (flags & SDL.WindowFlags.Minimized) != 0);
    }

    public WindowEvent WaitForEvent(int timeoutMilliseconds)
    {
        RequireOwnerThread();
        // The event buffer is meaningful only on a true return. A timeout is normal.
        if (!SDL.WaitEventTimeout(out var item, timeoutMilliseconds))
            return WindowEvent.None;

        var type = (SDL.EventType)item.Type;
        if (type == SDL.EventType.Quit)
            return WindowEvent.Quit;

        var kind = type switch
        {
            SDL.EventType.WindowCloseRequested => WindowEvent.CloseRequested,
            SDL.EventType.WindowResized => WindowEvent.Resized,
            SDL.EventType.WindowPixelSizeChanged => WindowEvent.PixelSizeChanged,
            SDL.EventType.WindowMinimized => WindowEvent.Minimized,
            SDL.EventType.WindowRestored => WindowEvent.Restored,
            SDL.EventType.WindowFocusGained => WindowEvent.FocusGained,
            SDL.EventType.WindowFocusLost => WindowEvent.FocusLost,
            _ => WindowEvent.None
        };
        if (kind == WindowEvent.None)
            return kind;

        var windowId = SDL.GetWindowID(window);
        if (windowId == 0)
            throw Failure("SDL_GetWindowID");

        return item.Window.WindowID == windowId ? kind : WindowEvent.None;
    }

    private void RequireOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThread)
            throw new InvalidOperationException("SDL video and windows belong to the desktop main thread.");
    }

    private static WindowPlatformException Failure(string operation)
    {
        var message = SDL.GetError();
        return new WindowPlatformException(operation,
            string.IsNullOrEmpty(message) ? "SDL supplied no error detail." : message);
    }
}
