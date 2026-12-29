# Engine charter

Alpine Engine is the working name for a reusable desktop 3D engine and visual editor. Success means that a developer can build a mountain resort and an unrelated exploration game with the same installed tools, then ship both without the editor. The first customer is Ski Resort Tycoon, developed in a separate repository.

> **The integrated demonstration.** On a Mac, import a chair model, place it on a hillside and animate its travel along a curve. Save the scene. Open it on Windows, move one support, undo the move and run the game. A headless run of the same project must be able to account for every seated rider without opening a window.

## Implementation prompts

Start with the [E1 foundation prompts](../E1-prompts.html) for the window, input, diagnostics and headless host. The [E2 graphics prompts](../E2-prompts.html) pick up at the GPU probe and finish with a review of Metal and Direct3D 12 captures. The [E3 ECS and scenes prompts](../E3-prompts.html) connect the simulation to the hillside, test save and reload, and compare storage implementations.

The [E4 visual editor prompts](../E4-prompts.html) take a chair from import through editing, undo, save and Play. The final checks include recovering an interrupted save and reopening the edited project on the other desktop OS. Each session has a deliverable, required checks and a handoff.

## Read by task

| Goal | Start here | Evidence to look for |
|---|---|---|
| Decide what to build this week | [Delivery and fallback](15-roadmap.md) | First ten sessions, dependencies, explicit stop conditions |
| Set up the engine and game | [Repository and SDK](01-sdk.md), [platform host](02-host.md) | A new project builds from pinned inputs on both platforms |
| Run a simulation | [ECS and time](03-ecs.md), [scene and prefab contracts](04-scenes.md) | Deterministic results without graphics |
| Draw a large world | [Content pipeline](05-content.md), [renderer](06-render.md), [terrain](07-world.md) | Identical anchors, continuous terrain, bounded memory |
| Make the world playable | [Interaction and media](08-gameplay.md) | Stable motion, readable UI, positional audio |
| Build the visual editor | [Workspace](09-editor.md), [editing](10-editing.md), [specialist tools](11-tools.md), [play and extensions](12-play.md) | An asset goes from import to a recoverable, tested scene |
| Ship and maintain | [Packaging](13-shipping.md), [quality gates](14-quality.md) | Reproducible releases, migrations, benchmark evidence |

## Decision record

| Status | Commitment | Reason and boundary |
|---|---|---|
| Approved | General-purpose standalone runtime and custom editor | Reuse across genres is a goal in its own right. Source ownership extends to the rendering architecture, editing behavior and project model. |
| Approved | C# and .NET 10 LTS first | Keep the engine, editor, game and test code in one primary language. Existing native dependencies are allowed. First-party C++ requires profiling evidence. |
| Approved | SDL3 and SDL GPU as initial platform foundation | Own graphics features and shaders while using a common device API. Prove Direct3D 12 and Metal early. |
| Approved | Data-oriented entity component system from the first prototype | Keep game logic independent of presentation. Run the same systems in a headless process. |
| Approved | Windows and macOS, with regular access to both | Test both from week one. Start with Windows x64 and macOS arm64. Additional architectures need their own evidence. |
| Approved | Separate repositories and a second sample | The runtime must have no dependency on the resort. Pin known-good release pairs. |
| Approved | Keep a Godot fallback | Retain portable data and domain tests. Changing the primary host requires a new decision. |
| To validate | ECS storage, SDL binding, editor widget binding, physics adapter, shader tools | Select with small parity tests and recorded build results. No specific library version is certified here. |
| Proposed | Formats, extension API, timings, memory ceilings, sample design and schedules | These are implementation targets. All command examples and APIs are designs for future code. |

## Three deliverables

**Runtime.** A self-contained desktop player, a headless runner and a versioned set of C# packages. A game registers its systems and content through a project entry point. Runtime functionality must work on a computer with no editor or SDK installed.

**Editor.** A desktop application that opens multiple independent projects, edits structured data, runs project-specific validators and launches isolated player sessions. Keep editor widgets separate from the UI a shipping game displays. A developer can extend tools without modifying the engine checkout.

**Build tools.** A command-line importer, cooker, validator, benchmark runner and exporter shared with the editor. Cooking transforms editable source assets into validated runtime resources. A button and its equivalent command must produce the same content manifest from identical inputs.

## First release boundary

E8, the internal engine milestone, requires a working loop in the game and a separate small sample. It needs one window per editor, dockable panels, one active scene document with external references, reliable undo, a prefabricated-object workflow, camera and light controls, glTF import, a limited material model, basic animation, terrain, collision, audio, play, inspection and packaging. Authoring productivity matters as much as the demo.

Defer a visual programming language, graph-based shader authoring, full animation state-machine editor, arbitrary nested prefab variants, collaborative editing, network replication, marketplace, mobile, consoles, ray tracing and proprietary physics solvers. These are future choices. No part of the resort's commercial plan relies on selling the engine or charging for its updates.

## Reuse test

Build **Gallery Walk**, a proposed two-room architectural exploration sample. It uses a freely movable first-person camera, a pressure plate, an animated door, spatial audio, a local light, a pickup counter, a small overlay and one checkpoint. A scene reload must restore the door and counter. Allow at most five focused days from the E8 budget to build its content.

Generate it from the generic project template on one machine. Use a clean engine installation on the other to edit the door hinge, run the checkpoint test and export the player. Remove the resort checkout from the build environment. An assembly reference, file path, project setting, content ID or plugin requirement pointing to the resort fails the test. The mountain sample alone cannot prove this property.

## Keeping the boundary intact

A feature belongs in the engine when it is generic, has an independent test and can be named without a resort concept. A spline evaluator qualifies. Cable sag rules, vehicle spacing, lift finance and rescue access stay with the game. A generic terrain brush can be shared. Calculating the cost of clearing protected woodland stays with the game.

Document a project-specific need first. Promote an implementation after a second caller demonstrates the shared contract. Keep both examples in regression tests. This rule protects a solo developer from designing unused frameworks in advance.
