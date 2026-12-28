# E1-06 desktop window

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

The timed mode prints one JSON report on stdout. For a full three-cycle run, expect `exitReason: "timedOut"`, `opened: 3`, `closed: 3`, `exitCode: 0` and both `outstandingOwnedHandles` fields equal to zero. `lastWindow` contains the last observed logical dimensions, drawable dimensions, keyboard focus and minimized state. `elapsedMilliseconds` measures wall time across startup, pumping and shutdown. Tests that launch this process should enforce an external timeout to guard against a stalled native call.

The ownership counts track windows and SDL video subsystem references acquired by the host. The resolved SDL library stays loaded for the life of the process under the E1-05 binding contract. Measure process memory independently with an OS tool such as `/usr/bin/time -l` on macOS. A dummy video driver can exercise the code path, while native evidence requires the platform driver and a graphical session.

## Run the display-free tests

```text
dotnet test Alpine.slnx --configuration Release --no-build
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
```

The default test suite uses a fake platform for lifecycle and timeout checks. The native window commands above are opt-in. The 100-cycle acceptance run belongs to E1-09.
