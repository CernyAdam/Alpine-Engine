# Editor workspace

The editor is a reusable visual application for developing games. Its core unit of work is a durable edit to a document. Its first usability target is for a developer to create, inspect, play, change and ship a small 3D scene without editing its raw JSON.

## Workspace at a glance

The desktop schematic below maps the default workspace. In the HTML edition, select a region to read its responsibilities. This is a specification mockup.

[Open the interactive workspace schematic](../Engine-plan.html#09-editor-0)

## Default arrangement

Use a single native window with a docked interface initially. Evaluate [Dear ImGui](https://github.com/ocornut/imgui), its [SDL3 and SDL GPU examples](https://github.com/ocornut/imgui/wiki/Getting-Started) and [Hexa.NET.ImGui](https://github.com/HexaEngine/Hexa.NET.ImGui). Validate Apple Silicon and Windows native packages, docking, high-DPI fonts, clipboard, text composition, renderer state restoration and keyboard navigation before committing to the wrapper. Keep editor commands and documents independent of widget code.

At 1440 × 900 logical points propose a 32-point menu, 42-point toolbar, 24-point status bar, 235-point hierarchy, 310-point inspector and 215-point bottom dock. Let the viewport take the remainder. At 1280 × 720, collapse the bottom dock on demand and share a side panel between hierarchy and inspector. Focusing the viewport maximizes it temporarily. Keep a reset-layout command in both menu and command search.

| Region | Purpose | Important failure and recovery |
|---|---|---|
| Project chooser | Recent projects, new template, locate directory, pinned SDK, compatibility and trust | Missing SDK shows the exact release and repair action. Untrusted project opens metadata-only. |
| Menu and command search | File, Edit, Create, Assets, Scene, Build, Tools, Window and Help | Disabled command explains unmet preconditions. Search can reveal a hidden panel. |
| Toolbar | Selection, transform, coordinate space, pivot, snap, play, pause, step and stop | Tool conflict offers commit, cancel or return to the captured tool. |
| Hierarchy | Active scene, nested objects, visibility, lock, search and component filters | Duplicate names show full paths. An attempted parenting cycle changes nothing. |
| Viewport | Perspective and orthographic editing, overlays, navigation, gizmos and picking | Missing content has bounded placeholders and an issue link. Reset view recovers from invalid camera values. |
| Inspector | Selection summary, component groups, mixed values, references, overrides, reset and validation | Invalid input stays visible with units and an explanation. An invalid edit cannot silently update the object. |
| Content browser | Folders, type and tag filters, thumbnails, references, reimport and creation | A stale resource shows the last valid preview and import error. |
| Lower tools | Console, tasks, profiler, timeline, dependencies and build report | Errors link to the originating object or source file. Background work can be canceled where safe. |
| Status | Active project, branch if known, dirty state, tasks, target, time and memory | Local engine overrides and play-world selection remain visible across layouts. |

Persist personal layouts by panel type ID and monitor configuration in per-user storage. Include Layout, Materials, Animation and Performance presets. Validate restored bounds. A missing plugin panel becomes a recoverable placeholder. Personal camera bookmarks and shortcuts stay outside source scenes. Shared bookmarks require an explicit save to a project document.

## Project and document flow

1. **New.** Select empty 3D, test harness or Gallery Walk. Choose directory and stable project ID. Show created files and targets. Refuse to overwrite an unrelated project. Stage a complete template before installing it.
2. **Open.** Parse the manifest, check toolchain and trust, show import progress and activate the last safe scene. Allow partial inspection while noncritical previews build. Required import failures block Play with a list of fixes.
3. **Work.** Keep one active scene document at E8. Allow independent material and prefab documents with a visible scope path. Each has a dirty revision, saved revision, undo history and recovery journal. Switching a tab never commits an invalid control implicitly.
4. **Save.** Validate fields, normalize serialization, compare the last-known disk generation and stage a replacement. Preserve unknown components. Mark clean only after durable publication. Save All lists every changed document and any cross-document operation.
5. **Close.** Show unsaved documents, active imports and running play sessions. Save selected, discard selected or cancel. Cancel returns to the previous focus. A suspended import can resume from valid cached results.

## Input and command model

Each action has a stable command ID, label, icon, contexts, shortcut, eligibility predicate, execute handler and result message. Expose the same action through menu, palette, context menu, toolbar and automation. Keep shortcuts configurable. Default to Ctrl on Windows and Command on macOS for application actions. OS and text-entry shortcuts take precedence.

| Action | Default | Scope |
|---|---|---|
| Search commands | Ctrl/Cmd + Shift + P | Entire editor |
| Save, Save All | Ctrl/Cmd + S, Ctrl/Cmd + Shift + S | Current document, all dirty documents |
| Undo, redo, duplicate | Ctrl/Cmd + Z, Ctrl/Cmd + Shift + Z, Ctrl/Cmd + D | Active document and its transaction history |
| Select, move, rotate, scale | Q, W, E, R | Focused edit viewport outside navigation mode |
| Frame selection, maximize view | F, Shift + Space | Focused viewport |
| Play or stop, pause, single-step | F5, F6, F7 | Session, with clickable controls for laptop keyboards |
| Cancel | Escape | Nearest active capture, then modal, then tool |
| Orbit, pan, zoom | Alt/Option-drag, Shift + Alt/Option-drag, scroll or pinch | Viewport, including trackpad alternatives |

Maintain distinct modes for scene editing, prefab isolation, asset preview, active play and paused inspection. Style the viewport border, title and status text accordingly. Playing a scene must never redirect Save to the runtime world. A panel pinned to an asset stays pinned when scene selection changes.

## Usability gates

Have a new user create a project, import a mesh, assign a material, duplicate and align it, save, run, stop and reopen. Watch for irreversible confusion about selection, focus or play state. Aim for completion in ten minutes using only inline hints. Repeat on a Mac trackpad and on a Windows machine with display scaling. Simulate a missing monitor, a corrupt layout, a lost plugin and a crash during Save All. Verify a working recovery path without hand-editing configuration files.
