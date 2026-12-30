using System.Runtime.InteropServices;
using SDL3;

namespace Alpine.Platform.Sdl;

public sealed partial class SdlDesktopWindow : IDesktopWindowPlatform
{
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private nint window;
    private InputModifiers modifiers;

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
        if (!SDL.SetHintWithPriority(SDL.Hints.MouseAutoCapture, "0", SDL.HintPriority.Override))
            throw Failure("SDL_SetHintWithPriority(SDL_MOUSE_AUTO_CAPTURE)");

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
        modifiers = TranslateModifiers(SDL.GetModState());
    }

    public void DestroyWindow()
    {
        RequireOwnerThread();
        SDL.DestroyWindow(window);
        window = 0;
    }

    public void ResizeWindow(int width, int height)
    {
        RequireOwnerThread();
        if (!SDL.SetWindowSize(window, width, height))
            throw Failure("SDL_SetWindowSize");
    }

    public void MinimizeWindow()
    {
        RequireOwnerThread();
        if (!SDL.MinimizeWindow(window))
            throw Failure("SDL_MinimizeWindow");
    }

    public void RestoreWindow()
    {
        RequireOwnerThread();
        if (!SDL.RestoreWindow(window))
            throw Failure("SDL_RestoreWindow");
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
            (flags & SDL.WindowFlags.InputFocus) != 0, (flags & SDL.WindowFlags.Minimized) != 0,
            SDL.GetWindowPixelDensity(window), SDL.GetWindowDisplayScale(window));
    }

    public void SetTextInput(bool enabled)
    {
        RequireOwnerThread();
        if (enabled)
        {
            if (!SDL.StartTextInput(window))
                throw Failure("SDL_StartTextInput");
        }
        else
        {
            // Stopping input also clears the active native composition.
            if (!SDL.StopTextInput(window))
                throw Failure("SDL_StopTextInput");
        }
    }

    public void SetPointerCapture(bool enabled)
    {
        RequireOwnerThread();
        // Native capture is best effort. Focus may already have changed during the event pump.
        if (enabled && SDL.GetKeyboardFocus() != window)
            return;
        if (!SDL.CaptureMouse(enabled) && enabled)
            SDL.CaptureMouse(false);
    }

    public DesktopEvent? WaitForEvent(int timeoutMilliseconds)
    {
        RequireOwnerThread();
        // The event buffer is meaningful only on a true return. A timeout is normal.
        if (!SDL.WaitEventTimeout(out var item, timeoutMilliseconds))
            return null;
        return TranslateEvent(item);
    }

    public bool TryPollEvent(out DesktopEvent? item)
    {
        RequireOwnerThread();
        var received = SDL.PollEvent(out var native);
        item = received ? TranslateEvent(native) : null;
        return received;
    }

    private DesktopEvent? TranslateEvent(SDL.Event item)
    {
        var type = (SDL.EventType)item.Type;
        var applicationChange = type switch
        {
            SDL.EventType.Quit => WindowEvent.Quit,
            SDL.EventType.WillEnterBackground or SDL.EventType.DidEnterBackground => WindowEvent.Suspended,
            SDL.EventType.DidEnterForeground => WindowEvent.Resumed,
            _ => WindowEvent.None
        };
        if (applicationChange != WindowEvent.None)
            return new WindowChanged(Stamp(0), applicationChange);

        var windowId = SDL.GetWindowID(window);
        if (windowId == 0)
            throw Failure("SDL_GetWindowID");

        if (type == SDL.EventType.DisplayContentScaleChanged && item.Display.DisplayID == SDL.GetDisplayForWindow(window))
            return new WindowChanged(Stamp(windowId), WindowEvent.DisplayScaleChanged);

        var kind = type switch
        {
            SDL.EventType.WindowCloseRequested => WindowEvent.CloseRequested,
            SDL.EventType.WindowResized => WindowEvent.Resized,
            SDL.EventType.WindowPixelSizeChanged => WindowEvent.PixelSizeChanged,
            SDL.EventType.WindowDisplayChanged => WindowEvent.DisplayChanged,
            SDL.EventType.WindowDisplayScaleChanged => WindowEvent.DisplayScaleChanged,
            SDL.EventType.WindowMinimized => WindowEvent.Minimized,
            SDL.EventType.WindowRestored => WindowEvent.Restored,
            SDL.EventType.WindowMaximized => WindowEvent.Maximized,
            SDL.EventType.WindowFocusGained => WindowEvent.FocusGained,
            SDL.EventType.WindowFocusLost => WindowEvent.FocusLost,
            _ => WindowEvent.None
        };
        if (kind != WindowEvent.None)
        {
            if (item.Window.WindowID != windowId)
                return null;
            if (kind == WindowEvent.FocusLost)
                modifiers &= InputModifiers.NumLock | InputModifiers.CapsLock | InputModifiers.ScrollLock;
            return new WindowChanged(Stamp(windowId), kind);
        }

        if (type is SDL.EventType.KeyDown or SDL.EventType.KeyUp)
            modifiers = TranslateModifiers(item.Key.Mod);

        return type switch
        {
            SDL.EventType.KeyDown or SDL.EventType.KeyUp when item.Key.WindowID == windowId =>
                new KeyInput(Stamp(windowId, item.Key.Which), (PhysicalKey)item.Key.Scancode, item.Key.Down, item.Key.Repeat),
            SDL.EventType.TextEditing when item.Edit.WindowID == windowId =>
                new TextComposition(Stamp(windowId), ReadText(item.Edit.Text), item.Edit.Start, item.Edit.Length),
            SDL.EventType.TextInput when item.Text.WindowID == windowId =>
                new TextCommit(Stamp(windowId), ReadText(item.Text.Text)),
            SDL.EventType.MouseMotion when item.Motion.WindowID == windowId =>
                new PointerMotion(Stamp(windowId, item.Motion.Which), new(item.Motion.X, item.Motion.Y),
                    new(item.Motion.XRel, item.Motion.YRel), (uint)item.Motion.State),
            SDL.EventType.MouseButtonDown or SDL.EventType.MouseButtonUp when item.Button.WindowID == windowId =>
                new PointerButton(Stamp(windowId, item.Button.Which), new(item.Button.X, item.Button.Y),
                    item.Button.Button, item.Button.Down),
            SDL.EventType.MouseWheel when item.Wheel.WindowID == windowId => TranslateWheel(),
            SDL.EventType.PinchBegin or SDL.EventType.PinchUpdate or SDL.EventType.PinchEnd
                when item.Pinch.WindowID == windowId || item.Pinch.WindowID == 0 => TranslatePinch(),
            _ => null
        };

        InputStamp Stamp(uint sourceWindow, uint device = 0) =>
            new(item.Common.Timestamp, sourceWindow, device, modifiers);

        PointerScroll TranslateWheel()
        {
            var wheel = item.Wheel;
            var direction = wheel.Direction == SDL.MouseWheelDirection.Flipped ? -1 : 1;
            return new PointerScroll(Stamp(windowId, wheel.Which), new(wheel.MouseX, wheel.MouseY),
                new(wheel.X * direction, wheel.Y * direction));
        }

        PointerPinch TranslatePinch()
        {
            var phase = type switch
            {
                SDL.EventType.PinchBegin => PinchPhase.Began,
                SDL.EventType.PinchEnd => PinchPhase.Ended,
                _ => PinchPhase.Changed
            };
            // Cocoa supplies no window ID. The single-window host only routes this while focused.
            return new PointerPinch(Stamp(item.Pinch.WindowID), phase, item.Pinch.Scale);
        }
    }

    private static string ReadText(nint utf8) => Marshal.PtrToStringUTF8(utf8) ?? string.Empty;

    private static InputModifiers TranslateModifiers(SDL.Keymod native)
    {
        var result = InputModifiers.None;
        Add(SDL.Keymod.LShift, InputModifiers.LeftShift);
        Add(SDL.Keymod.RShift, InputModifiers.RightShift);
        Add(SDL.Keymod.LCtrl, InputModifiers.LeftControl);
        Add(SDL.Keymod.RCtrl, InputModifiers.RightControl);
        Add(SDL.Keymod.LAlt, InputModifiers.LeftAlt);
        Add(SDL.Keymod.RAlt, InputModifiers.RightAlt);
        Add(SDL.Keymod.LGUI, InputModifiers.LeftSuper);
        Add(SDL.Keymod.RGUI, InputModifiers.RightSuper);
        Add(SDL.Keymod.Num, InputModifiers.NumLock);
        Add(SDL.Keymod.Caps, InputModifiers.CapsLock);
        Add(SDL.Keymod.Scroll, InputModifiers.ScrollLock);
        Add(SDL.Keymod.Mode, InputModifiers.AltGr);
        Add(SDL.Keymod.Level5, InputModifiers.Level5);
        return result;

        void Add(SDL.Keymod bit, InputModifiers mapped)
        {
            if ((native & bit) != 0)
                result |= mapped;
        }
    }

    private void RequireOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThread)
            throw new InvalidOperationException("SDL video and windows belong to the desktop main thread.");
    }

    private static WindowPlatformException Failure(string operation, string? remediation = null)
    {
        var message = SDL.GetError();
        var detail = string.IsNullOrEmpty(message) ? "SDL supplied no error detail." : message;
        return new WindowPlatformException(operation, remediation is null ? detail : $"{detail} {remediation}");
    }
}
