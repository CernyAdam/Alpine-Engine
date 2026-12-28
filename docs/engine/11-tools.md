# Authoring tools and extensions

The engine ships a common set of tools. Each project can register its own inspectors, data validators, preview overlays and test scenarios. A mountain-specific tool should disappear when opening Gallery Walk.

## Content browser

Support folder navigation, collection tags, type search, recent items, pinned folders, grid/list modes and adjustable preview size. Each row exposes asset ID, state, source, derived size, warnings and direct dependency count. Thumbnails are generated in a controlled preview scene and cached by revision, view settings and target profile. A failed thumbnail leaves the asset usable.

Dragging a model into a scene previews a placed instance and commits once. A material dropped on geometry highlights the affected slot before acceptance. A texture dropped onto a material offers compatible inputs. Moving an asset updates its sidecar within one operation. **Find uses** follows direct and transitive references. Delete shows all affected documents, replacement choices and source-control implications. For E8 move assets to a recoverable project trash area before permanent removal. Broken required references prevent export.

## Specialist tool specifications

| Tool | E8 interactions | Validation and visible feedback | Expansion after evidence |
|---|---|---|---|
| Mesh and sockets | Orbit, frame, pivot, scale, material slots, normals, triangles, socket names and local axes | Degenerate faces, wrong units, duplicate sockets, missing normals, bounds and estimated bytes | LOD generation and collision-authoring suite |
| Materials | Scalar and color controls, texture drop zones, UV transform, preview sphere/plane/selected mesh | Show sRGB, normal mapping, transparency, binding errors, active variant and shader output | Node graph compiled to the same material contract |
| Lights and sky | Sun angle, tint, intensity, shadow range, ambient, fog and exposure | Compare light-only and final views, highlight clipped whites, show cascade boundaries | Time-of-day curves, localized probes and presets |
| Animation | Clip browser, scrub, play, loop, speed, skeleton overlay, marker track and root preview | Display missing tracks, bind pose, event IDs and mismatched rigs | Multi-track blend and state graph editor |
| Sound | Waveform, audition, loop range, attenuation radius, bus and mute | Invalid loop boundaries, stream cost and peak indicators | Mixer automation and richer environmental acoustics |
| UI preview | Switch resolution, safe area, text scale, language, focus order and theme | Bounds violations, clipped strings, missing glyphs and obscured primary actions | Drag-and-drop layout authoring with constraints |
| Terrain | Height brush, flatten, smooth, restore, mask, slope view, cross-section and tile borders | Delta volume, clipped boundaries, revision conflicts and collision status | Layer reordering, erosion recipes and procedural graph |
| Curves | Knot insertion, tangent modes, arc length, ribbon width, profile and snapping | Radius, segment length, intersections, discontinuities and missing links | Reusable cross-sections, junction authoring and procedural extrusion rules |

For E8 most of these are compact inspectors using one shared preview viewport, transport bar and validation pane. A dedicated window is justified only when the workflow cannot be completed in that space. The first release needs inspection and predictable editing. It does not need to replace a modeling application or a digital audio workstation.

## Authoring terrain at scale

A tiled authoring view loads a low-resolution overview first. Draw editable boundaries, neighboring tiles, brush extent, current source datum and pending work. Smooth strength by traveled distance so a slow machine produces the same stroke for the same path. Store resampled brush centers, pressure, falloff, affected tile revisions and the final quantized delta. The committed delta is authoritative for undo and migration.

A cross-section has a synchronized distance cursor, elevation, slope and width readout. Selecting a portion in the profile highlights the corresponding geometry. Dragging a control updates the preview and invalidates only intersecting derived layers. Offer **Compare committed** while holding a key. On release restore the preview exactly. Show a pending indicator while safety-critical collision rebuilds. Mark incompatible assets and expose a camera jump to each conflict.

## Project extension contract

A trusted extension registers a unique namespace, compatible editor API range, typed document schemas, contributions and entry point. Register once after the project opens and dispose all subscriptions at close. Maintain a list of what each extension owns. A duplicate panel ID is a startup error for that extension, with the rest of the editor remaining available.

| Contribution | Receives | May return |
|---|---|---|
| Inspector factory | Schema and read-only property view | Widgets and typed change requests |
| Viewport tool | Immutable view, logical pointer events, snapping and geometry queries | Transient drawing, cursor state and preview or commit request |
| Validator | Revisioned CPU document and dependency set | Severity, rule ID, field path, object reference, explanation and proposed repair |
| Importer | Declared source, typed settings and bounded staging context | Derived files, dependency IDs and source mapping |
| Build step | Target, read-only manifest and private output path | Declared artifacts or structured failure |
| Scenario provider | Named fixture, seed, tick range and proposed assertions | Test report and optional camera bookmarks |

Proposed extension registration, shown as pseudocode.

```text
module SkiGame.Editor
  requires EditorApi 1.x
  inspector  "ski.liftModel"      → LiftCatalogInspector
  tool       "ski.lineProfile"    → SupportAndClearanceTool
  validator  "ski.safeReturn"     → SkillReturnValidator
  importer   "ski.geoRecipe"      → OfflineMapCompiler
  scenario   "ski.ridgeClosure"   → NoonClosureFixture
```

The game extension calls the same pure validators as the shipping construction UI. Shared validators take serializable data and return reason codes. The editor renders profile warnings and jump links. The game presents player-facing language and cost alternatives. No gameplay assembly imports the editor control types.

## Worked example — opening a lift model

1. Import an original chair mesh and inspect meter scale. Assign material slots for metal, seat and canopy. Set a carrier pivot and two attachment frames.
2. Open the project-specific lift catalog inspector. Select a compatible terminal and support family. Specify seat count, allowed speed range and clearance envelope. Validate that all required sockets exist.
3. Draw a test line over a tile edge. The engine provides distance and orientation samples. The extension adds sag, towers, sweep envelopes and boarding rules. Move a tower and compare updated spans.
4. Save the model as a reusable catalog asset. Mark its compatibility set and create a thumbnail. The editor runs a CPU validator before cooking. A missing exit marker points directly to its source asset and field.
5. Launch a test session with a fixed seed. Observe a saturated queue, stop operation, adjust the fixture and repeat. Compare integer seat totals and hold the camera at the same marker for a visual comparison.
6. Reimport a remodeled chair with a renamed attachment. Require a mapping or restoration before publication. Verify no published blueprint silently loses its carrier connection.
7. Open Gallery Walk. Verify that neither the lift catalog nor any ski-specific menu item, component, default project file or worker is loaded.
