# Repositories and SDK

Two repositories release independently. The engine publishes a versioned SDK containing libraries, editor, tools, reference schemas, templates, sample content and notices. The game consumes that SDK through a checked-in version lock. Players receive the runtime subset.

## Proposed source layout

```text
AlpineEngine/
  global.json                    SDK pin
  Directory.Build.props          shared compiler and analyzer settings
  Directory.Packages.props       dependency versions
  src/
    Alpine.Core/                 math, IDs, clocks, diagnostics
    Alpine.Ecs/                  world, queries, jobs, change buffers
    Alpine.Content/              typed assets, reference and package readers
    Alpine.Scene/                transforms, instances, activation
    Alpine.Platform.Sdl/         window, input, audio device, file integration
    Alpine.Graphics.SdlGpu/      resource handles and device submission
    Alpine.Render/               extraction, views, passes, shaders
    Alpine.World/                streaming, height fields, curves
    Alpine.Motion/               collision facade, animation, physics adapter
    Alpine.UI/                   runtime UI, glyphs and focus
    Alpine.Runtime/              composition and host lifecycle
  editor/
    Alpine.Editor.Api/           stable contribution interfaces
    Alpine.Editor.Model/         documents, transactions, selection
    Alpine.Editor.Desktop/       docks, viewport, adapters
  tools/                         CLI, import worker, shader cooker, package builder
  native/                        optional native wrappers and benchmarks
  tests/                         unit, integration, format, replay, image and platform
  samples/GalleryWalk/
  templates/                     empty 3D, headless test, editor extension
  docs/                          specifications, decisions, migration guides

SkiGame/
  engine.lock.json
  SkiGame.alpine
  src/
    SkiGame.Domain/              C# rules, values, immutable event definitions
    SkiGame.Simulation/          components, systems, commands, migrations
    SkiGame.Client/              controls, overlays, audio and presentation
    SkiGame.Editor/              trusted project authoring extensions
  Content/                       source art, maps, material and scene documents
  tools/                         geographic compiler and scenario generator
  tests/                         recorded inputs, saves and benchmark scenes
  docs/
```

This is a destination layout. Start with Core, Ecs, Platform, Graphics and a minimal Host. Introduce assemblies when a test, deployment boundary or dependency restriction justifies the separation. Keep internal classes internal. The two products share packages and fixtures through documented artifacts.

## Allowed dependencies

| Consumer | Allowed | Build failure |
|---|---|---|
| Core | Base class library and numerics | Graphics, game assemblies, windowing or project state |
| Ecs and simulation-only host | Core, schemas, CPU assets and scheduling | Device initialization or a native graphics dependency |
| Scene, World and Content | Core and typed services, ECS only where required | Editor types, global paths to a developer checkout |
| Renderer | Extracted presentation data, content handles, device abstraction | Writing authoritative components or issuing game purchases |
| Editor model | Scene schemas, commands and asset metadata | Accessing widgets during a command or writing live game memory |
| Editor desktop | Editor model, rendering, platform and extension API | Requiring any particular game package to launch |
| Game domain | Plain .NET values and pure functions | SDL, editor API, ECS storage offsets or native resource addresses |
| Game simulation | Domain, public ECS, CPU world queries, runtime contracts | Game client, window, GPU or editor modules |
| Game extension | Project schemas, domain validators, editor API | Engine internals or shipping player dependency on the extension |

Inspect the built assembly dependency graph in CI, including transitive dependencies. Run a second test by launching the headless runner without display libraries and processing a known scenario. A dependency graph alone cannot catch an eager static initializer.

## A project from disk to running code

Proposed **project manifest**, human-edited and checked into source control. Values below are examples.

```json
{
  "schema": 1,
  "id": "sample.gallery",
  "displayName": "Gallery Walk",
  "engineLock": "engine.lock.json",
  "runtimeModule": "Gallery.Game",
  "editorModules": [],
  "entryScene": "d0444a8f-001a-4b23-adea-57d313154053",
  "roots": ["Content"],
  "targets": ["win-x64", "osx-arm64"],
  "inputMap": "Content/Controls.actions.json"
}
```

1. Open a file through the project chooser. Parse inert metadata under size limits. Resolve relative paths inside approved roots. Display the required engine release and whether the project contains code.
2. Resolve the lock. It records release ID, source revision, SDK package versions, hashes, schema support, native binaries per target, compiler and shader tool versions. Missing packages give a repair command. Never silently substitute the newest version.
3. Discover project modules in trusted development projects. Register component schemas, system declarations, game commands, editor controls and importers in stable identifier order. Reject collisions with both sources named.
4. Validate the entry scene and dependency graph. A headless run loads CPU data only. A preview instantiates a temporary view. A player activates the initial scene once required dependencies are present.
5. On exit, stop dispatch, cancel stream requests, join workers, finish or discard pending saves by policy, retire outstanding GPU submissions, then unload modules and native libraries. Report retained handles.

## SDK development and updates

Use a normal release feed or a local directory of versioned packages. Exact pins make maintenance possible without a running package service. A local development switch may use the adjacent engine checkout. Put a visible **Local engine** badge in the editor and record the actual commit and dirty status in diagnostics. Exporting a public release with this switch enabled fails.

Use semantic release numbers for the public API, separate monotonically increasing integers for each document format, and explicit compatibility ranges for content readers. A patch release fixes behavior without a required schema rewrite. A new required field needs a default or a migration. Maintain broken-format fixtures as well as successful ones.

For upgrade work, create a game branch, install the candidate SDK beside the old one, regenerate derived assets into a different cache, migrate a copy and compare the resulting manifest. Run headless replays, both platform builds, editor round trips and a real save from the previous release. Merge the lock change with its migration and benchmark report. Roll back by restoring the previous lock and corresponding source snapshot. Never downgrade a player's only save in place.

## Developer interface

The following names define a proposed CLI. They are acceptance criteria for tools to be implemented.

```text
alpine doctor --target osx-arm64
alpine new GalleryWalk --template 3d
alpine validate GalleryWalk/GalleryWalk.alpine --report out/issues.json
alpine cook SkiGame.alpine --target win-x64 --profile release
alpine run SkiGame.alpine --headless --scenario morning --seed 41 --ticks 3600
alpine benchmark SkiGame.alpine --case region --runs 5 --output out/region
alpine export GalleryWalk.alpine --target osx-arm64 --profile release
```

Commands write progress to the console and machine-readable diagnostics when requested. Use exit codes 0 success, 1 invalid input, 2 missing dependencies, 3 build or import failure, 4 failed acceptance test, 5 internal fault. Include tool version, project, operation ID and remediation with failures. A canceled operation removes only its own staging output. The editor calls the same libraries or worker protocol as the CLI.

## Public API and first integration test

A game can register components and systems without importing a graphics library. The application bootstrap owns service lifetime. Keep discovery explicit and reject duplicate schema IDs on startup. The following proposed C# API is a design sketch. It omits supporting types and implementations.

```csharp
public interface IGameModule
{
    void RegisterTypes(IComponentRegistry types);
    void RegisterSystems(ISystemPlan plan);
    void ConfigureScenario(IScenarioBuilder scenario);
}

public interface IWorldSession : IDisposable
{
    long CompletedTick { get; }
    SubmitResult Submit(in CommandEnvelope command);
    StepResult Step(int maximumTicks, CancellationToken stop);
    IViewLease AcquireLastView();
    ValueTask<CheckpointResult> SaveAsync(
        CheckpointRequest request, CancellationToken stop);
}
```

Registration is pure. System creation occurs per world, and mutable state cannot leak from one session to the next. A successful submission means the host accepted the envelope into a bounded queue. The resulting success or rejection arrives later with the command ID and committed tick. A full queue returns a retryable result. Reusing an ID with different contents is a validation failure. A cancellation during a step stops after a complete tick. A view lease pins immutable pages. Dispose it before requesting a blocking shutdown.

**Conformance scenario.** A generic fixture spawns a stopped vehicle with capacity three and four waiting test agents. At tick 10, submit one departure twice with the same ID. Step to tick 11, checkpoint, reload with different chunk sizes and step to tick 20. Require one accepted departure, three occupied slots, one waiting agent and one committed event with the original ID. Repeat with the sequence reversed between two workers, then through an editor-launched session. Compare results through the public API without reading ECS storage. The ski game builds its ticket, party and queue rules on top of this guarantee.
