# E1 desktop window and input

Restore and build the Release configuration using the native .NET 10 SDK. Run from the Git root in a logged-in graphical session with SDL's normal platform driver. On Windows, check the Visual C++ runtime prerequisite if the native library fails to load. [SDL binding guide](sdl-binding.md)

## macOS Apple Silicon

```sh
dotnet run --project src/Alpine.Desktop --configuration Release --no-build
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 750 --cycles 3
```

Use the red close button to check window close or Command-Q to check application quit. Use the yellow button and Dock to check minimize and restore.

## Windows x64

```powershell
dotnet run --project src/Alpine.Desktop --configuration Release --no-build
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 750 --cycles 3
```

Use the title-bar close button or Alt+F4 to check window close. Use the minimize button and taskbar to check minimize and restore.

## Confirm the launch

- Look for a resizable native window titled **Alpine Engine — <build ID>**. The client area is empty because this host has no renderer.
- Check stderr for `windowOpened`, the platform driver (`cocoa` or `windows`), and the logical and drawable dimensions. Drag an edge and minimize and restore the window. Look for corresponding `windowChanged` records. The event names describe the notifications, and the dimensions and flags describe SDL's current state when sampled.
- The default launch stays open until close, application quit or cancellation. Ctrl+C in the launching terminal requests cancellation. A clean run ends with `windowCycleEnded`, equal open and close counts, and zero outstanding window and video references.

## Read the timed report

`--smoke-ms` accepts 1–60,000 milliseconds per window. `--cycles` accepts 1–100 cycles and defaults to one. Each cycle starts video, opens and pumps one window, destroys it, and shuts down video. Close, quit or cancellation ends the run early. Startup, pump and cleanup failures exit 1 and record their stage and any SDL error on stderr.

The timed mode prints one JSON report on stdout. For a full three-cycle run, expect `exitReason: "timedOut"`, `opened: 3`, `closed: 3`, `exitCode: 0` and both `outstandingOwnedHandles` fields equal to zero. `lastWindow` contains the last observed logical dimensions, drawable dimensions, pixel density, UI display scale, keyboard focus and minimized state. `elapsedMilliseconds` measures wall time across startup, pumping and shutdown. Tests that launch this process should enforce an external timeout to guard against a stalled native call.

The ownership counts track windows and SDL video subsystem references acquired by the host. The resolved SDL library stays loaded for the life of the process under the E1-05 binding contract. Measure process memory independently with an OS tool such as `/usr/bin/time -l` on macOS. A dummy video driver can exercise the code path, while native evidence requires the platform driver and a graphical session.

## Run the display-free tests

```text
dotnet test Alpine.slnx --configuration Release --no-build
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
```

The default test suite uses a fake platform for lifecycle and timeout checks. The native window commands above are opt-in. The 100-cycle acceptance run belongs to E1-09.

## Input diagnostics

Run this command on either native platform from the Git root. Append `--smoke-ms 10000` for a ten-second run.

```text
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --input-diagnostics
```

The window remains empty. Read `inputSnapshot` and `inputSummary` JSON records on stderr. Each window emits an initial snapshot and up to 239 more at intervals of at least 250 ms, followed by a summary on exit. Counters start over for each window. F2 toggles the diagnostic text target. Space fires one shortcut per physical press when the target is off. While it is on, Space can contribute to `textCommits`. The counters for composition and commit record event counts. Typed content and physical key identifiers stay out of the diagnostics.

`pointerLogical` is the latest client-area position in native window coordinates. `pointerPixels` uses each axis's drawable-to-logical size ratio. Both spaces use top-left origins. For a viewport, the transform subtracts its framebuffer-pixel origin after scaling and accepts points within its half-open bounds. The left and top edges are included. The right and bottom edges are excluded. Floor the resulting coordinates when indexing pixels. A minimized or empty surface has no valid pixel position. Pixel density and UI display scale are reported separately from the conversion. Windows commonly reports a 1× drawable ratio even at a higher UI display scale. [SDL high DPI behavior](https://wiki.libsdl.org/SDL3/README-highdpi)

The primary pointer captures from press to release or cancellation. A movement of at least four logical units cancels click eligibility. A valid press and release produce one click. The host clears held shortcuts, pointer capture and active composition when focus or surface availability is lost. After cancellation an unmatched primary release increments `ignoredPointerUps`. SDL supplies modifiers on each key event. For pointer and text records, the adapter carries the latest keyboard modifiers in queue order. Cocoa reports trackpad pinch events without a window ID, so the single-window host accepts these only while it can receive input. [SDL 3.4.20 Cocoa gesture handling](https://github.com/libsdl-org/SDL/blob/release-3.4.20/src/video/cocoa/SDL_cocoawindow.m)

The desktop tick loop holds independent pauses for focus loss, minimize and explicit suspend. SDL's application background and foreground events can signal explicit suspend and resume. Native desktop sleep detection uses OS clocks because SDL provides no portable desktop sleep event. The host uses an awake-only clock so sleep time contributes zero ticks. When the difference between the OS clocks that include and exclude sleep increases by at least 50 ms, the host rebases unsampled time and cancels input before handling the next event. `detectedSleeps` counts those observations. An awake stall accrues normal tick debt. The empty E1 tick loop resumes when its pauses clear. Game-level resume confirmation belongs to the gameplay session. [SDL application events](https://wiki.libsdl.org/SDL3/SDL_EventType) [macOS clock behavior](https://developer.apple.com/documentation/kernel/mach) [Windows interrupt time](https://learn.microsoft.com/en-us/windows/desktop/SysInfo/interrupt-time)

## E1-09 manual A02 checks

1. **Coordinates and scaling.** Move the pointer near all four client-area corners and across the center. For each axis compare the reported pixel position with the logical position times the reported drawable/logical ratio. Resize rapidly, minimize, and restore. Verify a null pixel position while minimized and updated dimensions on restore. On Windows, test 125%, 150% and 200% UI scaling where those settings or displays are already available. Move the window between differently scaled displays if possible and verify that UI scale changes never multiply the pointer a second time. Record the actual scales tested on each host.
2. **Click and application switching.** Press Space and hold it while switching away with Command-Tab or Alt-Tab. Release it and return. Confirm `heldShortcuts` is zero and a new Space press increments `shortcuts` once. Hold the primary button, drag inside the window, switch away and release. Confirm `captureCancellations` increases, `hasCapture` clears, and `clicks` stays unchanged until a fresh click. Repeat across minimize and restore. Single-click inside the restored window and check that `clicks` increases by exactly one. The OS may swallow the stale release, in which case `ignoredPointerUps` need not change.
3. **Text and trackpad.** Press F2 and check `textFocused`. Type a space and a few non-sensitive characters. If an IME is already available, begin composing, commit once, then start a second composition and switch away to cancel. Check the composition, commit and cancellation counters as applicable, and confirm `shortcuts` did not increase while typing. Press F2 again and check that one Space press yields one shortcut. Try mouse-wheel or two-finger scrolling and check `scrolls`. Pinch in and out on the trackpad and check `pinchUpdates` when the platform driver delivers pinch events. Record the hardware, gesture observations and any unavailable input path.
4. **Sleep and wake.** Use an untimed diagnostic launch and record `completedTicks` and `outstandingTicks` immediately before ordinary system sleep and after wake. Confirm `detectedSleeps` increases for a detected sleep and the tick totals exclude the sleeping interval. Focus or minimize pauses should persist until their own reasons clear. Use an operator-observed sleep cycle during E1-09. Leave system settings alone and record the check as pending if the host cannot supply that observation.
