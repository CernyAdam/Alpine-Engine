# E1-05 SDL3 binding and native loading

## Package selection

`ppy.SDL3-CS` `2026.1217.0` is a stable NuGet version label. Its generated constants target SDL `3.5.0`, its native submodule is `b733aef37d2f4f48d201a2a98603160dde8b797e`, and its arm64 dylib identifies itself as `SDL-3.5.0-b733aef`. The archive has both requested RIDs, and its MIT binding uses Cdecl imports against `SDL3`. SDL classifies an odd minor version as development. The inspected 2026 ppy tags all target `3.5.0`, which rules out those bundled pairs for this step. [NuGet metadata](https://www.nuget.org/packages/ppy.SDL3-CS/2026.1217.0), [pinned ppy source](https://github.com/ppy/SDL3-CS/tree/7c27c24b61aabb66062cda8f0f948c34eea85b49), [SDL versioning policy](https://wiki.libsdl.org/SDL3/README-versions).

Use the matching `3.4.20` packages from Eduard Gushchin's SDL3-CS. The wrapper has a `net10.0` assembly. The release manifest pins the SDL fork at `f00dc919ca35b9756316e86c4777392de442f9b2` and sets the build revision to `SDL-3.4.20-release-3.4.20`. Both inspected binaries contain that revision. This package set gives Alpine one managed binding with prebuilt libraries from the same release line. [Managed package](https://www.nuget.org/packages/SDL3-CS/3.4.20), [release manifest](https://github.com/edwardgushchin/SDL3-CS/blob/f439bbaee9dd1a1ca7546b3c5453c88bad9c376c/.github/release-tools/release-manifest.json), [SDL 3.4.20 release](https://github.com/libsdl-org/SDL/releases/tag/release-3.4.20).

| Target | NuGet asset | Evidence |
|---|---|---|
| `osx-arm64` | [`SDL3-CS.MacOS`](https://www.nuget.org/packages/SDL3-CS.MacOS/3.4.20) `runtimes/osx-arm64/native/libSDL3.dylib` | Mach-O arm64. Native process loaded the packaged dylib and reported `3.4.20`. |
| `win-x64` | [`SDL3-CS.Windows`](https://www.nuget.org/packages/SDL3-CS.Windows/3.4.20) `runtimes/win-x64/native/SDL3.dll` | PE32+ x86-64. Export and import tables inspected. Native Windows load and ABI execution are pending. |

## Loading and diagnostics

`Alpine.Platform.Sdl` owns the package references and all SDL calls. Desktop composes the adapter. The headless host and test project have separate managed dependency graphs. NuGet locks record the exact three versions and package content hashes.

The adapter passes an absolute path to the OS loader and gives that handle to .NET's resolver for the binding's `SDL3` imports. It checks `runtimes/<rid>/native` under the application base directory first, then accepts the app-local layout used by RID-specific builds and publishes. The handle lives for the process because .NET caches resolved entry points. The probe checks the OS and process architectures and calls `SDL_GetVersion` before any SDL initialization. Advance the managed packages, native packages, version check and lock files together after verifying both targets. [SDL version probe](https://wiki.libsdl.org/SDL3/SDL_GetVersion), [.NET native loading](https://learn.microsoft.com/en-us/dotnet/standard/native-interop/native-library-loading), [NuGet native asset layout](https://learn.microsoft.com/en-us/nuget/create-packages/native-files-in-net-packages).

Run from the repository root with the native .NET 10 SDK. These commands work in a macOS shell or Windows PowerShell.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet test Alpine.slnx --configuration Release --no-build
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics --simulate-sdl-load-failure
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --replay docs/e1/examples/gate-reference.json --expect docs/e1/examples/gate-reference.json
```

The probe writes one JSON record to stderr. Success exits `0` with `nativeVersion` equal to `expectedNativeVersion`. An unsupported OS or process architecture, failed load, missing version entry point or wrong version exits `1` with an error and remediation. The simulated failure injects a throwing loader and leaves installed files intact. If `SDL3.dll` is present and fails to load on Windows, check the Microsoft Visual C++ v14 x64 Redistributable. The inspected DLL imports `VCRUNTIME140.dll` and Universal CRT API sets. [Microsoft runtime downloads](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist?view=msvc-170).

## ABI and device bring-up

The binding imports `SDL_GetVersion` as a Cdecl `int` return. The window and event entry points, including `SDL_InitSubSystem`, `SDL_QuitSubSystem`, `SDL_CreateWindow`, `SDL_DestroyWindow`, both window size functions, `SDL_PollEvent` and `SDL_WaitEventTimeout`, are exported by both target binaries. The polling and waiting wrappers marshal the C `bool` return as one byte. [Pinned binding source](https://github.com/edwardgushchin/SDL3-CS/tree/f439bbaee9dd1a1ca7546b3c5453c88bad9c376c/SDL3-CS/SDL), [SDL poll contract](https://wiki.libsdl.org/SDL3/SDL_PollEvent), [SDL timed wait contract](https://wiki.libsdl.org/SDL3/SDL_WaitEventTimeout).

The exact package source headers and the `net10.0` wrapper agreed on these sizes and offsets on macOS arm64. A temporary managed probe also round-tripped a registered user event using both polling and timed waiting with only SDL's events subsystem initialized. [Pinned native event header](https://github.com/edwardgushchin/SDL/blob/f00dc919ca35b9756316e86c4777392de442f9b2/include/SDL3/SDL_events.h), [SDL event union](https://wiki.libsdl.org/SDL3/SDL_Event).

| Type | Bytes | Checked offsets in bytes |
|---|---:|---|
| `SDL_Event` | 128 | Discriminator and event variants at `0`, native alignment `8` |
| `SDL_CommonEvent` | 16 | Timestamp `8` |
| `SDL_WindowEvent` | 32 | Timestamp `8`, window ID `16`, data `20` and `24` |
| `SDL_KeyboardEvent` | 40 | Timestamp `8`, down `36`, repeat `37` |
| `SDL_MouseMotionEvent` | 48 | Timestamp `8`, x `28` |
| `SDL_MouseWheelEvent` | 56 | Timestamp `8`, mouse x `36` |
| `SDL_UserEvent` | 40 | Data pointers `24` and `32` |

E1-06 can use the main-thread poll and timed-wait path. The selected binding's `EventFilter` delegate declares Cdecl with a managed `bool` return and omits explicit one-byte return marshaling. Verify the callback ABI separately before using it. [Pinned callback declaration](https://github.com/edwardgushchin/SDL3-CS/blob/f439bbaee9dd1a1ca7546b3c5453c88bad9c376c/SDL3-CS/SDL/Input%20Events/events/Callbacks.cs).

Both native export tables and the managed surface cover GPU enumeration, shader-format and driver queries, device creation and destruction, window claiming, shaders and pipelines, command buffers, swapchain acquisition and submission fences. The macOS driver list returned `metal` and `vulkan` without creating a device. The Windows DLL contains the `direct3d12` driver name. D3D12 runtime discovery, shader compatibility and both device runs belong to E2. [SDL GPU API](https://wiki.libsdl.org/SDL3/CategoryGPU), [SDL device creation](https://wiki.libsdl.org/SDL3/SDL_CreateGPUDevice).

## Redistribution

The selected wrapper and SDL use zlib-style terms. Preserve the wrapper `LICENSE` and native `licenses/SDL/LICENSE.txt` from the exact NuGet versions with redistributed SDL artifacts. Preserve notices in redistributed source, identify modified source as such and retain the original attribution. If shipping Microsoft's runtime rather than listing it as an installation prerequisite, follow Microsoft's separate redistribution terms. [Wrapper license](https://github.com/edwardgushchin/SDL3-CS/blob/f439bbaee9dd1a1ca7546b3c5453c88bad9c376c/LICENSE), [native SDL license](https://github.com/edwardgushchin/SDL/blob/f00dc919ca35b9756316e86c4777392de442f9b2/LICENSE.txt), [Microsoft redistribution terms](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files).
