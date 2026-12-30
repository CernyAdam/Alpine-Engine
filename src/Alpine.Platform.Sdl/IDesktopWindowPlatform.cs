namespace Alpine.Platform.Sdl;

public interface IDesktopWindowPlatform
{
    void InitializeVideo(string appName, string build);
    string GetVideoDriver();
    void QuitVideo();
    void CreateWindow(string title, int width, int height);
    void DestroyWindow();
    WindowState ReadWindowState();
    DesktopEvent? WaitForEvent(int timeoutMilliseconds);
    // True means a native event was consumed. Unhandled events translate to null.
    bool TryPollEvent(out DesktopEvent? item);
    void SetTextInput(bool enabled);
    void SetPointerCapture(bool enabled);
}

public readonly record struct WindowState(
    int LogicalWidth, int LogicalHeight, int DrawableWidth, int DrawableHeight,
    bool Focused, bool Minimized, float PixelDensity = 1, float DisplayScale = 1);

public enum WindowEvent
{
    None, Quit, CloseRequested, Resized, PixelSizeChanged, DisplayChanged, DisplayScaleChanged,
    Minimized, Restored, Maximized, FocusGained, FocusLost, Suspended, Resumed
}

// Timestamp is monotonic nanoseconds since the platform event clock's start.
// Window or device ID zero means the platform did not supply it.
public readonly record struct InputStamp(
    ulong TimestampNanoseconds, uint WindowId, uint DeviceId = 0, InputModifiers Modifiers = InputModifiers.None);

[Flags]
public enum InputModifiers
{
    None = 0, LeftShift = 1 << 0, RightShift = 1 << 1, LeftControl = 1 << 2, RightControl = 1 << 3,
    LeftAlt = 1 << 4, RightAlt = 1 << 5, LeftSuper = 1 << 6, RightSuper = 1 << 7,
    NumLock = 1 << 8, CapsLock = 1 << 9, ScrollLock = 1 << 10, AltGr = 1 << 11, Level5 = 1 << 12
}

// Named bindings use USB HID keyboard positions. Other physical positions retain their numeric IDs.
public enum PhysicalKey { Unknown = 0, Space = 44, F2 = 59 }
public enum PinchPhase { Began, Changed, Ended }
public readonly record struct InputPoint(double X, double Y);

public abstract record DesktopEvent(InputStamp Stamp);
public sealed record WindowChanged(InputStamp Stamp, WindowEvent Change) : DesktopEvent(Stamp);
public abstract record DesktopInput(InputStamp Stamp) : DesktopEvent(Stamp);
public sealed record KeyInput(InputStamp Stamp, PhysicalKey Key, bool Down, bool Repeat) : DesktopInput(Stamp);
public sealed record TextComposition(InputStamp Stamp, string Text, int SelectionStart, int SelectionLength)
    : DesktopInput(Stamp);
public sealed record TextCommit(InputStamp Stamp, string Text) : DesktopInput(Stamp);
public sealed record PointerMotion(InputStamp Stamp, InputPoint Position, InputPoint Delta, uint HeldButtons)
    : DesktopInput(Stamp);
public sealed record PointerButton(InputStamp Stamp, InputPoint Position, byte Button, bool Down)
    : DesktopInput(Stamp)
{
    public const byte Primary = 1;
}
public sealed record PointerScroll(InputStamp Stamp, InputPoint Position, InputPoint Delta) : DesktopInput(Stamp);
public sealed record PointerPinch(InputStamp Stamp, PinchPhase Phase, float Scale) : DesktopInput(Stamp);

public sealed class WindowPlatformException(string operation, string message) : Exception(message)
{
    public string Operation { get; } = operation;
}
