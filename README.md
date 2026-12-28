# Alpine Engine

A standalone desktop 3D engine and visual editor planned for C# on .NET 10, SDL3, Windows x64 and Apple Silicon macOS. This repository owns the engine specification, SDK and tools. Ski Resort Tycoon is a separate consumer. No game checkout is required.

## Start the foundation milestone

**[Open the E1 Codex prompt deck](docs/E1-prompts.html)** in a local browser, or use the [Markdown index](docs/e1/README.md). Open this Git root as the project in Codex. Copy one full prompt at a time, beginning with E1-01. Use the same checkout and branch across sessions. Review the diff and the [handoff record](docs/e1/STATUS.md) between tasks.

The [technical plan](docs/Engine-plan.html) has 16 chapters. Start with the [charter](docs/engine/00-charter.md), [SDK layout](docs/engine/01-sdk.md), [host contract](docs/engine/02-host.md), [acceptance tests](docs/engine/14-quality.md) and [roadmap](docs/engine/15-roadmap.md). This copy is the standalone source of truth for future engine changes. The earlier bundled copy in the game repository records the original design.

## Scope of E1

The deliverable is a cleanly starting and stopping desktop host, a display-free replay scaffold, reliable window and input handling, a tested package boundary, automated checks, and evidence from both desktop platforms. GPU presentation, shaders, a full ECS, editor panels and resort logic come later. The separate game consumes a tested engine package through its own development process.

## Build and run

Install the native [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) for your machine and make `dotnet` available on `PATH`. If you installed it in `~/.dotnet` on macOS, run `export PATH="$HOME/.dotnet:$PATH"` in the current shell. The SDK pin in `global.json` selects 10.0.405 or a later stable patch in the 10.0.4xx feature band.

Run these commands from the Git root using a macOS shell or Windows PowerShell. Restore uses the standard NuGet feed for MSTest and the pinned desktop SDL packages. The tests, headless host and desktop diagnostics can run without a display. The interactive desktop launch requires a graphical session. Both hosts report the same build identity.

```text
dotnet --version
dotnet restore
dotnet restore --locked-mode
dotnet build --configuration Release --no-restore
dotnet test --configuration Release --no-build
dotnet run --project src/Alpine.Headless --configuration Release --no-build
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics
```

### Open a native window

Run the first command for an interactive window or the second for three timed cycles. Both commands work in a macOS shell and Windows PowerShell.

```text
dotnet run --project src/Alpine.Desktop --configuration Release --no-build
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --smoke-ms 750 --cycles 3
```

Look for **Alpine Engine** and the build ID in the title bar. The client area is empty at this stage. Close the window to end the interactive run. The [desktop window guide](docs/e1/desktop-window.md) covers the smoke report and what to check on each platform. The [SDL binding guide](docs/e1/sdl-binding.md) covers diagnostics, loading, prerequisites and redistribution.

### Module dependencies

An arrow points from a project to its dependency.

```text
Alpine.Headless ──> Alpine.Runtime ─> Alpine.Core ─> .NET base class library
Alpine.Desktop ──┬─> Alpine.Runtime
                 └─> Alpine.Platform.Sdl ─> SDL3-CS and native SDL3 packages
```

Both hosts read the Core assembly's informational version through Runtime. `Alpine.Tests` checks that value against the assembly metadata and verifies the headless dependency graph in the generated build manifests.

## Run the headless replay

```text
dotnet run --project src/Alpine.Headless --configuration Release --no-build -- --scenario gate --seed 41 --ticks 12 --expect docs/e1/examples/gate-reference.json
```

The [E1-04 replay guide](docs/e1/headless-replay.md) documents recorded inputs, the JSON report and the E1-09 parity fixture.

## Consume the local SDK

The [E1-02 package guide](docs/e1/package-smoke.md) shows how to pack `Alpine.Core`, verify an explicit engine lock, run the disposable consumer and restore the exact package in a separate project.

## Maintaining the documents

The numbered Markdown chapters in `docs/engine/` and prompt files in `docs/e1/prompts/` are editable. Run `python3 docs/build_plan.py` with markdown-it-py and beautifulsoup4 for the illustrated technical plan. Run `python3 docs/e1/build_prompts.py` with standard Python 3 to regenerate the prompt deck and Markdown index. Neither step needs the game repository. The static HTML files open offline, and the deck never executes a prompt.
