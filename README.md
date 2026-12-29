# Alpine Engine

A standalone desktop 3D engine and visual editor planned for C# on .NET 10, SDL3, Windows x64 and Apple Silicon macOS. This repository owns the engine specification, SDK and tools. Ski Resort Tycoon is a separate consumer. No game checkout is required.

## Codex prompts

Open this Git root as the project in Codex and open a prompt deck in a local browser. Copy one prompt at a time. Use the same checkout and branch across sessions. Review the diff, test results and handoff record between tasks.

| Milestone | Prompt deck | Markdown | Handoff |
|---|---|---|---|
| E1 · Foundation | [10 prompts](docs/E1-prompts.html) | [Run instructions](docs/e1/README.md) | [E1 status](docs/e1/STATUS.md) |
| E2 · Graphics | [15 prompts](docs/E2-prompts.html) | [Run instructions](docs/e2/README.md) | [E2 status](docs/e2/STATUS.md) |
| E3 · ECS and scenes | [17 prompts](docs/E3-prompts.html) | [Run instructions](docs/e3/README.md) | [E3 status](docs/e3/STATUS.md) |
| E4 · Visual editor | [21 prompts](docs/E4-prompts.html) | [Run instructions](docs/e4/README.md) | [E4 status](docs/e4/STATUS.md) |

Start with E1-01 in a new project. For graphics, review the E1 handoff and begin with [E2-01](docs/e2/prompts/01-device.md). The sequence goes from an SDL GPU probe to a lit hillside with a rotating textured chair and moving instances. Run E2-14 on both Metal and Direct3D 12 before the E2-15 audit.

For ECS and scenes, review the E2 handoff and begin with [E3-01](docs/e3/prompts/01-contracts.md). Compare serial and parallel seat allocations, reload a checkpoint with a different chunk layout and drive the E2 chairs from committed simulation ticks. Run E3-14 on both hosts before choosing a store in E3-15, then verify the selected store on both hosts in E3-16.

For the visual editor, review the E3 handoff and begin with [E4-01](docs/e4/prompts/01-documents.md). Test the widget adapter on both desktops in E4-08 before choosing it in E4-09. Run the finished editor on both hosts in E4-19, reopen one saved chair project on the other OS in E4-20 and audit the evidence in E4-21.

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

Edit prompts in `docs/e1/prompts/`, `docs/e2/prompts/`, `docs/e3/prompts/` or `docs/e4/prompts/` and chapters in `docs/engine/`. Each prompt builder uses standard Python 3 and the shared `docs/deck.template.html` to regenerate its offline deck and Markdown index. The plan builder also needs markdown-it-py and beautifulsoup4.

```text
python3 docs/e1/build_prompts.py
python3 docs/e2/build_prompts.py
python3 docs/e3/build_prompts.py
python3 docs/e4/build_prompts.py
python3 docs/build_plan.py
```

The decks only display and copy prompts. Regeneration leaves handoff records and evidence intact.
