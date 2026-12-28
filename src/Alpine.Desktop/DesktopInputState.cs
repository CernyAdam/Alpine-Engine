using Alpine.Platform.Sdl;

namespace Alpine.Desktop;

internal enum DesktopActionKind { Shortcut, Click, Scroll, Zoom, ComposeText, CommitText, CancelComposition }
internal readonly record struct DesktopAction(
    DesktopActionKind Kind, InputStamp Stamp, DesktopInput? Input = null, PointerCoordinates? Position = null);

internal sealed class DesktopInputState(IDesktopWindowPlatform platform, bool diagnosticControls)
{
    private const double DragDistanceSquared = 4 * 4;
    private const InputModifiers LockModifiers = InputModifiers.CapsLock | InputModifiers.NumLock | InputModifiers.ScrollLock;
    private readonly HashSet<(uint Device, PhysicalKey Key)> pressedKeys = [];
    private readonly HashSet<uint> heldShortcuts = [];
    private PointerButton? capture;
    private bool dragged;
    private bool pinching;
    private bool composing;
    private bool textFocusRequested;
    private bool acceptingInput;

    public InputPoint? LogicalPointer { get; private set; }
    public bool HasCapture => capture is not null;
    public int HeldShortcuts => heldShortcuts.Count;
    public bool TextFocused { get; private set; }
    public long Clicks { get; private set; }
    public long PointerDowns { get; private set; }
    public long PointerUps { get; private set; }
    public long IgnoredPointerUps { get; private set; }
    public long CaptureCancellations { get; private set; }
    public long Shortcuts { get; private set; }
    public long KeyRepeats { get; private set; }
    public long Scrolls { get; private set; }
    public long PinchUpdates { get; private set; }
    public long Compositions { get; private set; }
    public long TextCommits { get; private set; }
    public long CompositionCancellations { get; private set; }

    public DesktopAction? SetAcceptingInput(bool enabled, InputStamp stamp)
    {
        acceptingInput = enabled;
        if (enabled)
        {
            RefreshTextFocus();
            return null;
        }

        pressedKeys.Clear();
        heldShortcuts.Clear();
        pinching = false;
        if (capture is not null)
        {
            CaptureCancellations++;
            ReleaseCapture();
        }
        return RefreshTextFocus(stamp);
    }

    public DesktopAction? Handle(DesktopInput input, WindowPointerTransform transform)
    {
        if (input is PointerButton { Button: PointerButton.Primary } button)
        {
            LogicalPointer = button.Position;
            if (button.Down)
                PointerDowns++;
            else
                PointerUps++;

            return HandleButton(button, transform.Map(button.Position));
        }

        if (!acceptingInput)
            return null;

        switch (input)
        {
            case KeyInput key:
                return HandleKey(key);
            case TextComposition composition when TextFocused:
                composing = composition.Text.Length != 0;
                Compositions++;
                return new(DesktopActionKind.ComposeText, input.Stamp, input);
            case TextCommit when TextFocused:
                composing = false;
                TextCommits++;
                return new(DesktopActionKind.CommitText, input.Stamp, input);
            case PointerMotion motion:
                LogicalPointer = motion.Position;
                if (capture?.Stamp.DeviceId == motion.Stamp.DeviceId && capture.Stamp.WindowId == motion.Stamp.WindowId)
                    dragged |= MovedBeyondClick(motion.Position, capture.Position);
                break;
            case PointerButton other:
                LogicalPointer = other.Position;
                break;
            case PointerScroll scroll:
                LogicalPointer = scroll.Position;
                if (transform.Map(scroll.Position) is { } position)
                {
                    Scrolls++;
                    return new(DesktopActionKind.Scroll, input.Stamp, input, position);
                }
                break;
            case PointerPinch pinch:
                return HandlePinch(pinch);
        }
        return null;
    }

    private DesktopAction? HandleKey(KeyInput key)
    {
        var device = key.Stamp.DeviceId;
        if (!key.Down)
        {
            pressedKeys.Remove((device, key.Key));
            if (key.Key == PhysicalKey.Space)
                heldShortcuts.Remove(device);
            return null;
        }

        if (key.Repeat)
        {
            KeyRepeats++;
            return null;
        }
        if (!pressedKeys.Add((device, key.Key)) || (key.Stamp.Modifiers & ~LockModifiers) != 0)
            return null;

        if (diagnosticControls && key.Key == PhysicalKey.F2)
        {
            textFocusRequested = !textFocusRequested;
            return RefreshTextFocus(key.Stamp);
        }
        if (TextFocused || key.Key != PhysicalKey.Space)
            return null;

        heldShortcuts.Add(device);
        Shortcuts++;
        return new(DesktopActionKind.Shortcut, key.Stamp, key);
    }

    private DesktopAction? RefreshTextFocus(InputStamp stamp = default)
    {
        var focused = acceptingInput && textFocusRequested;
        if (TextFocused == focused)
            return null;

        platform.SetTextInput(focused);
        TextFocused = focused;
        heldShortcuts.Clear();
        if (!focused && composing)
        {
            composing = false;
            CompositionCancellations++;
            return new(DesktopActionKind.CancelComposition, stamp);
        }
        return null;
    }

    private DesktopAction? HandleButton(PointerButton button, PointerCoordinates? position)
    {
        if (button.Down)
        {
            if (acceptingInput && capture is null && position.HasValue)
            {
                capture = button;
                dragged = false;
                platform.SetPointerCapture(true);
            }
            return null;
        }

        if (capture is not { } press || press.Stamp.DeviceId != button.Stamp.DeviceId ||
            press.Stamp.WindowId != button.Stamp.WindowId)
        {
            IgnoredPointerUps++;
            return null;
        }

        ReleaseCapture();
        if (!acceptingInput || !position.HasValue || dragged || MovedBeyondClick(button.Position, press.Position))
            return null;

        Clicks++;
        return new(DesktopActionKind.Click, button.Stamp, button, position);
    }

    private DesktopAction? HandlePinch(PointerPinch pinch)
    {
        if (pinch.Phase == PinchPhase.Began)
            pinching = true;
        else if (pinch.Phase == PinchPhase.Ended)
            pinching = false;
        else if (pinching && float.IsFinite(pinch.Scale) && pinch.Scale > 0)
        {
            PinchUpdates++;
            return new(DesktopActionKind.Zoom, pinch.Stamp, pinch);
        }
        return null;
    }

    private void ReleaseCapture()
    {
        capture = null;
        platform.SetPointerCapture(false);
    }

    private static bool MovedBeyondClick(InputPoint point, InputPoint origin)
    {
        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;
        return dx * dx + dy * dy >= DragDistanceSquared;
    }
}
