# Benchmarks and acceptance

A claim about speed must name the scene, hardware, settings, build, seed, measurement window and percentile. The targets in this chapter are proposals. There is no measured engine build yet.

## Reproducible protocol

Use the game’s release fixtures listed below as integration loads. Initially select a 16 GB Apple Silicon laptop and a Windows gaming PC with 16 GB system memory and a mainstream discrete GPU. Record exact models, GPU memory, power mode, OS, drivers and display scaling at E1. Capture one plugged-in run and a sustained thermal run on the laptop. Never infer support for all hardware in a family from one machine.

1. Publish an optimized standalone profiling build for each target with the same project content and compatible shader variants. Start at 1920 × 1080 internal resolution, medium settings, fixed render scale, no frame cap for throughput capture. Also log a paced run to check visible presentation.
2. Run one cold start with empty derived graphics caches and one warm start. Separate startup from steady play. Save shader and upload stalls individually so successful warm samples do not hide first-use problems.
3. Warm up for 30 seconds. Replay a recorded sequence of camera positions, commands and weather for 180 seconds, five runs per target and scenario. For a live ski test, include a complete descent if longer. Run a separate 30-minute stress loop for thermal and leak analysis.
4. Sort frame durations. Report median, 95th and 99th percentiles and worst frame by run. For percentile p use sorted rank ceiling(p × count), one-based. Record median run and worst run. Derive average FPS from completed frames divided by duration. Keep pauses and loading windows explicitly labeled.
5. Reject runs with a missing command, invalid asset fallback, unintended graphics backend, changed seed, wrong clock or fewer than expected guests. Record simulation debt, total trips and settlement counts. Higher FPS from dropping work is a correctness failure.
6. Retain the five summaries, a trace of the worst repeatable spike, screenshots at fixed markers and the exact reproduction command. Compare against the last accepted release on the same machine. Investigate regressions above 10% or any missed product gate.

## Workload matrix

| Fixture | Reproduction | Proposed acceptance |
|---|---|---|
| Empty host | Launch, idle, resize, minimize, switch monitor and close 100 times | No unreleased ownership records or stuck input |
| Gallery Walk | Traverse the doors, activate a switch, save, reload, finish and export | No dependency on resort packages. Both builds pass the same assertions. |
| Teaching slope | Two lifts, 300 visitors, 20 facilities, drag a spline and rotate | 60 fps target. Feedback on a typical edit within 100 ms. |
| Busy village | 25 lifts, 8,000 active guests and 250 facilities during lunch | p95 frame time below 33 ms and sustained normal game speed |
| Full region | Continuous 32.768 km square, 120 lifts, 40,000 concurrent people in parties, three rivals and 1,200 facilities | 30 fps target and p95 below 40 ms at 1080p. Sustain normal management time. |
| Live ski | Busy station, forest, heavy snow, moving carriers and a seam crossing | 60 fps target and p95 below 22 ms on recommended hardware. No missing collision or sudden camera jump. |
| Service failure | Close three trunk connections affecting 10,000 people | Stop new boarding on the next tick. Reroute or assign a safe fallback within 30 game seconds. |
| Persistence | Twenty-winter regional checkpoint with a mid-ride recovery | Autosave capture pause at most 100 ms and load below 30 s on the target SSD |
| Editor | Open a 10,000-object hierarchy, filter, inspect, undo a 100-object move and reimport an asset | Target p95 under 100 ms for selection changes. No partial edits or loss of user input during an import. |

## Frame and memory budgets

A 60 fps target permits about 16.67 ms between presented frames. CPU and GPU can overlap. A proposed main-thread budget is 4 ms simulation integration, 3 ms input and UI, 5 ms view preparation and 4.67 ms for uploads, submission and variance. Measure simulation workers separately. To sustain 60 domain ticks per second a complete tick averages at most 16.67 ms of elapsed time. At 240 ticks per second it averages only 4.17 ms. These are throughput ceilings, distinct from the main-thread integration slice. Permit reduced effective fast-forward when overloaded.

The game targets **under 6 decimal GB** on the 16 GB unified-memory machine. Budget 5,600 MiB (about 5.87 GB) for the full region. Track shared allocations once by stable allocation ID and verify process footprint independently. Dedicated VRAM and system memory require separate reports on Windows.

| Owner | Initial MiB | First response to overrun |
|---|---:|---|
| Runtime, heaps, ECS, graph and history | 900 | Bound logs, release departed parties and profile large buffers |
| Terrain, masks and collision | 850 | Tighten distant CPU residency and defer noncritical layers |
| Textures, atlases and materials | 1,500 | Bias distant mip levels and stream optional layers |
| Meshes, instances and animation | 650 | Share immutable geometry and cap high-detail poses |
| Render targets, shadows and upload buffers | 650 | Reduce optional targets, shadow distance and upload backlog |
| Audio, UI, native services | 250 | Limit decoded long clips and transient UI surfaces |
| Save, streaming spikes and reserve | 800 | Throttle concurrent cook or checkpoint tasks and release stale generations |
| **Total** | **5,600** | Trigger an investigation before a sustained breach |

Budget attribution is a hypothesis, especially for driver overhead. Must-pass tests protect guest totals, object identity, readability, input latency and safe movement. Degradation order is secondary effects, distant shadows, texture detail, far vegetation, then requested simulation acceleration. Record actual settings and every quality change.

## Engine test inventory

| ID | Fixture and invariant | Earliest gate |
|---|---|---|
| A01 | Clean Windows and Apple Silicon hosts open and close successfully. Headless runs require no window. | E1 |
| A02 | Lost focus, high DPI and suspend produce no stuck key, phantom click or elapsed-time burst. | E1 |
| A03 | Cube, material sphere and chair produce the expected winding, color swatches, UVs and depth ordering. | E2 |
| A04 | Rejected shader layout leaves the previous pipeline live and identifies the mismatched slot. | E2 |
| A05 | Close during an upload and recreate the device. No invalid handle is submitted. | E2 |
| A06 | Destroy, recycle and access an expired entity handle. The new occupant remains unchanged. | E3 |
| A07 | Run the same day with one worker and several. Party order, dispatch IDs and currency totals agree. | E3 |
| A08 | Load a fixture into a different chunk configuration. Compare persistent references and field values. | E3 |
| A09 | Rename a model, reimport sockets and reparent an instance. Keep the two distinct overrides and world pose. | E4 |
| A10 | An invalid multi-edit or hierarchy cycle changes zero objects. A valid drag is undone once. | E4 |
| A11 | Crash between two file replacements. Recover an entire consistent document set and keep the original copy. | E4 |
| A12 | Select through a delayed GPU pick after resizing. A stale result cannot override a more recent selection. | E4 |
| A13 | Cross signed tile boundaries, edit a four-way corner and undo. Ground, normals, ray, collision and anchor agree. | E5 |
| A14 | Teleport the editor camera away from a live player. Collision residency and position remain correct. | E5 |
| A15 | Recook an identical scene and compare manifests. Edit one image and record precise invalidation. | E5 |
| A16 | Repeat regional view and descent camera paths through a rebase. No visible snap or level gap. | E6 |
| A17 | Compare near and far animation of the same machinery. Position and event counts agree. | E6 |
| A18 | Stop and restart play after a child crash. Open source documents and user saves remain unchanged. | E7 |
| A19 | Latch emergency pause during a live descent and reload. Resume only after all pause reasons clear. | E7 |
| A20 | Invalidate one extension. Safe mode opens remaining documents and preserves unknown data. | E7 |
| A21 | Force a truncated checkpoint, unavailable content and an interrupted replacement. Reject safely and retain the prior good slot. | E7 |
| A22 | Generate Gallery Walk without the game repository and export for both platforms. Inspect assembly and asset dependencies. | E8 |
| A23 | Profile cold and warm packages with no development tools installed. Verify dependency licenses and runtime binaries. | E8 |
| A24 | Repeat the regional test after changing the engine package. Record both revisions, diagnostics and the migration report. | E8 |

Run fast unit, schema, dependency and replay tests per change. Run import sweeps and platform builds nightly when practical. Run machine-dependent timings on dedicated, identified hosts. E8 requires a recorded full regional result with a remediation list. G1b requires the four game proofs and full baseline targets. Ship only after the later production content passes again.
