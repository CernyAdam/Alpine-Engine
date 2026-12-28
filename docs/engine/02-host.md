# Platform and native code

The minimum useful host can open a high-DPI window, identify its graphics device, draw a frame, accept input, survive sleep and close without leaked handles. The same game module must run in a second host without an input or graphics device.

## Hosts and startup

| Host | Owns | Excluded |
|---|---|---|
| Headless | Clock, ECS, rules, CPU assets, replay log, diagnostics | GPU, audio, user interface and display server |
| Player | Headless services plus window, input, renderer, physics, audio and game UI | Editor panels, build tools and raw source import |
| Editor | Authoring world, documents, asset database, viewport, command history and child supervision | Mutation of live game state outside a validated session command |
| Workers | Dedicated import or build task, read-only inputs, private staging area | Editing source documents and directly publishing a player save |

Read the project and app version first. Create an operation log before loading native modules. Probe runtime architecture, native dependency versions and the requested device. Initialize the minimum required service set for the host. A failed initialization unwinds in reverse order. A lost audio device degrades to a silent output with a reconnect action. A missing graphics device produces a diagnostic with backend, adapter, shader formats and error. The headless player must still run.

Use .NET 10 LTS at inception. Pin the tested feature band and patch in the tool manifest and keep security servicing current. Microsoft's [support table](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core) lists support through November 14, 2028. Plan a supported-runtime upgrade rehearsal at least six months before that date. Expect a long-lived project to cross runtime generations.

### Managed runtime session

Both entry points use a single-use `Alpine.Runtime.RuntimeHost`. Give each host its own clock, diagnostics and service instances. Register prerequisites before their dependents. `Start` enters `Initializing` and returns true when the host reaches `Running`. A failing initializer cleans up its own partial work. The host enters `Stopping`, disposes successful stages in reverse order and reaches `Disposed`, even when a stage throws during disposal. Call `Stop` or `Dispose` repeatedly as needed. Startup, tick and cleanup failures set exit code 1. Normal completion and cooperative cancellation use 0.

Drive the session and its clock from one owner thread. A token can request cancellation from any thread. The host checks it between startup stages and at tick boundaries, so a running tick completes before shutdown. `AdvanceFrame` spends at most the configured number of fixed ticks, retaining whole-tick debt and the fractional remainder. `AdvanceTicks` runs an explicit count without sampling elapsed wall time. Both methods number ticks from 1 and count them after the callback returns successfully.

The clock takes a monotonic `TimeProvider`, a fixed tick rate and a positive rational time scale configured per session. `Pause` returns a lease for the caller's pause reason. Hold separate leases for focus loss and other reasons, and release only the lease owned by the caller. Releasing the last lease resumes accrual from the current timestamp. After a declared interruption, call `RebaseWallTime` before the next sample to exclude the unsampled gap while retaining previously earned ticks and fractional time. Rebase leaves active pauses in effect.

Each session records severity, subsystem, event, build, operation ID and UTC time in a bounded history, with tick or startup stage when applicable. The bootstrap writes JSON Lines to stderr and reserves stdout for results. Failure messages use fixed text and stage numbers so exception details stay out of the log.

## Device and input contract

Start by evaluating [ppy.SDL3-CS](https://www.nuget.org/packages/ppy.SDL3-CS) against the SDL release selected for the project. Verify GPU API coverage, library loading, symbol availability, struct layout, event sizes, callbacks and redistribution on each target. Keep the binding in platform assemblies. If a necessary symbol is missing, isolate a small binding or change bindings before committing editor and game code to it.

| Event | Decision | Test |
|---|---|---|
| Window creation | Record logical points and drawable pixels separately. Persist a safe monitor-independent layout. | On Retina and Windows scaling, picking an icon selects its visible center. |
| Resize, display change | Stage new size, pause viewport allocations until drawable size is positive, invalidate projection and picking buffers. | Drag between displays and restore from minimized state during rendering. |
| Focus change | Release mouse capture, clear held actions and pause local controls. Game policy decides clock suspension. | Alt-tab during carving, then return without stuck acceleration. |
| Sleep or debugger break | Reset monotonic time baseline. Prompt before resuming the game. | A ten-minute interruption does not advance tickets or weather. |
| Device removal | Preserve authoring state and last complete save. Invalidate GPU handle generations. Try ordered recreation once, then offer restart. | Force a simulated loss during texture upload. No reuse of an old texture handle. |
| Multiple input devices | Bind physical actions separately from localized text. Respect composition and text editing. | A space in a name must never pause the game. Pinch direction and scroll sensitivity are configurable. |

Convert events to timestamped logical actions. Route them through modal dialog, focused widget, active tool capture, viewport and application shortcuts in that order. One consumer owns a gesture until completion or cancel. Preserve pointer position, button state, modifiers, coordinate space and source window in a frame input record. Map gestures to mouse and keyboard equivalents. Text composition belongs to the text service, separate from physical shortcut keys.

## Threading and frame ownership

Keep the window and GPU submission loop on the main OS thread initially. SDL's [swapchain acquisition contract](https://wiki.libsdl.org/SDL3/SDL_WaitAndAcquireGPUSwapchainTexture) requires the window-creation thread. Each [command buffer](https://wiki.libsdl.org/SDL3/SDL_AcquireGPUCommandBuffer) stays on its acquiring thread through submission. A background worker may prepare immutable draw data or decode assets. It cannot reach into live UI, issue arbitrary device commands or hold the simulation at a file read.

- **Main thread** consumes OS events, prepares editor and player input, takes a completed view, records GPU work and presents. Never wait here for a pathfinding job whose input depends on the next frame.
- **Simulation coordinator** advances ordered phases and delegates disjoint work. It publishes committed snapshots through a bounded ring. The main thread can display the previous completed state. Committed events remain in the journal even if an intermediate visual frame is skipped.
- **Workers** use bounded queues for CPU jobs, prioritized streaming and background compilation. Reserve execution capacity for the OS, audio and render submission. Measure worker counts on both targets. Jobs cannot block on children scheduled to the same exhausted pool.
- **Audio callback** reads prepared sample blocks and compact commands. If data arrives late, fade to silence and count the underrun. No logging, file access or managed allocations on the real-time path.

Use cancellation tokens for operations and generation counters for object validity. Cancellation requests stop future work. They do not prove that outstanding readers have stopped. Retire a buffer only after the last reader or fence releases it. Capture queue depth, oldest request age, stalls and dropped visual updates in the profiler.

## C# memory discipline

Use value types for frequently iterated components, stable resource handles, pooled lists for temporary work and fixed-size spans for batch operations. Pre-size common scene and query capacities. Avoid allocations per guest, frame or entity during steady movement. Use memory diagnostics to find actual allocation call sites. Do not retain a span across a structural mutation, an asynchronous suspension or a handoff to another owner.

Each owned native resource has one lifetime authority, a generation and a debug label. Dispose explicitly on its owning thread. Late finalization may record a leak or request deferred disposal but must never execute GPU work on the finalizer thread. Keep an allocation ledger for mapped native memory, GPU buffers, source pages, textures and managed heaps. Budget high-water marks as well as steady use.

## Introducing a C++ module

Keep a C# reference implementation. First verify the algorithm, data layout and batching. Require repeatable evidence that a specific operation threatens a product gate. A proposed admission rule is at least 20% lower end-to-end time for that stage and a material improvement to the affected product budget, including copies and synchronization. A complex native dependency with a smaller gain needs a recorded reason. Re-run the same fixtures on both targets.

Expose a narrow versioned C ABI behind a managed adapter. Use fixed-width scalars and explicit buffer counts, alignment, strides, ownership and error codes. Never throw an exception across the ABI. Every allocation is released by its originating allocator. Prefer caller-owned buffers and a size query. Use source-generated bindings where practical following [Microsoft's interop guidance](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/best-practices).

```text
GeometryBatch v1
  input     read-only positions, segment ranges, options, expected layout version
  output    caller-owned vertex and index spans, written counts, bounds, status
  failure   BadLayout | OutputTooSmall | InvalidGeometry | InternalError
  lifetime  pointers valid for the duration of this synchronous call only
```

Build first-party native modules with CMake and a recorded C++20 toolchain. Test layout, missing libraries, wrong versions, zero-length inputs, oversized counts and partial output. Keep the C# path usable for diagnostics and compare it against the native path in CI. Native physics and SDL bindings are third-party integrations, separate from a decision to rewrite a managed algorithm.
