# Delivery and fallback

Build the engine and game in one sequence. Each engine milestone produces something the resort can use and a test that can run independently. The intent is a working internal engine with a capable editor, a first resort loop and a second sample. A commercial-quality full-scale game follows additional gates.

## Milestones and estimates

Estimates are focused developer-weeks at roughly 25–30 hours per week for a solo developer with coding assistance, regular access to both systems and limited prior engine experience. Add only the rows in this table to estimate E1–E8. The separate Ski Resort Tycoon roadmap already includes them. Milestones are sequenced by dependency. A failure moves downstream dates.

| Gate | Weeks | Build and demonstrate | Required exit evidence |
|---|---:|---|---|
| E1 · Foundation | 3–5 | Paired repositories, .NET hosts, SDK locks, window, high-DPI input, basic diagnostics and CI | Two desktop launches, one display-free replay scaffold, clean shutdown and initial machine records |
| E2 · Graphics | 5–8 | SDL GPU bring-up, HLSL pipeline, GLB subset, lit hillside, textured rotating chair and instances | D3D12 and Metal captures from clean builds, readback checks, device ownership report |
| E3 · ECS and scenes | 3–5 | Storage comparison, fixed-step scheduler, scene IDs, serialization, moving carriers and synthetic graph | Document the ECS choice. Compare serial and parallel seat allocations and save round trip. |
| E4 · Visual editor | 5–8 | Project picker, docked scene viewport, selection, hierarchy, inspector, asset browser, save, undo and play launch | Edit a chair on one OS and reopen on the other. Crash recovery and high-DPI tests pass. |
| E5 · World technology | 5–9 | Tile streaming, editable heights, origin handling, ribbons, collision queries and world LOD | One continuous region, successful terrain edit at a boundary and moving chair attachments without seam drift |
| E6 · Rendering quality | 4–8 | Sun shadows, sky, fog, snow, vegetation, mesh LODs, animation, profiling and basic material tools | Inspect the same showcase slope from the overview, a carrier and skier height. Capture costs and inspect low settings. |
| E7 · Game integration | 5–9 | Live skier, basic audio and UI, guest loop, one priced attraction, project-specific tools, session commands and checkpoint | Draw, validate, build, charge, ride, descend, pause and restore on both targets |
| E8 · Stabilization | 3–6 | Standalone packages, Gallery Walk, fixes, limited API documentation, region fixture and measurements | Two independent projects exported on both platforms. Report scale results and remaining G1b risks. |

**Total E1–E8:** 33–58 focused weeks, approximately 825–1,740 hours across the stated weekly rates. At 30 focused hours per week the range is 990–1,740 hours. These are preliminary estimates. E8 is an internal milestone. G1b adds 12–24 focused weeks for multi-winter economics, performance corrections, content and playtesting. Full production also requires ongoing engine maintenance.

## First ten work sessions

The [E1 prompt sequence](../E1-prompts.html) expands foundation work into individual Codex tasks. Its numbering is separate from this broader ten-session sketch. The project already has its own checkout. Never initialize another Git repository here. E1 proves package consumption in an isolated external test project. The ski game adopts the tested pin from its own repository.

| Session | Smallest useful change | Verify before continuing |
|---|---|---|
| 1 | Record target machines, toolchains and platform assumptions. Create engine and game solutions and dependency policy. | Fresh checkouts build minimal tests without global project paths. |
| 2 | Publish a local core package and consume it by exact version in the game. | A missing version fails with a useful message. An override is visible. |
| 3 | Add structured logging, monotonic clock, host lifecycle and a no-window entry point. | Headless invocation emits a fixture result and exits with the expected status. |
| 4 | Choose a candidate SDL binding and pin the native pair. Open a resizable desktop window. | Two OS launches report the expected process architecture and input events. |
| 5 | Capture input contexts, logical-to-pixel conversion and focus handling. | Trackpad and mouse reach the same targets after a DPI change. |
| 6 | Probe the GPU device and create the presentation loop. | Minimize and restore safely. Persist the actual backend and texture format. |
| 7 | Compile a small HLSL shader offline, reflect its slots and submit a colored triangle. | A target-specific result on both machines and a failed shader diagnostic. |
| 8 | Add matrices, camera orbit, a depth surface and indexed drawing. | Three known world points agree with screen picks and reference projection. |
| 9 | Render a small procedural hillside and a repeated test object. | A fixed camera produces comparable captures and stable counters on both platforms. |
| 10 | Package both hosts, rehearse a clean install and log first risk findings. | Record setup time, dependency footprint and next decision. Repeat incomplete work before scaling. |

Each session covers a work package and may take several days. Sessions 6–10 preview the [E2 graphics prompts](../E2-prompts.html). Complete E1 shutdown and diagnostic checks before adding more advanced systems. Run E2-14 on Apple Silicon and Windows x64, then compare both reports in E2-15.

The [E3 ECS and scenes prompts](../E3-prompts.html) use a synthetic day to check who gets the last seat across worker counts and after a reload. Measure the owned store and Arch on each host in E3-14, document the choice in E3-15 and verify the selected store on both desktops before the E3-17 audit.

The [E4 visual editor prompts](../E4-prompts.html) start with documents, undo and crash recovery. Test docking, text input and display scaling on both hosts in E4-08 before selecting the widget adapter in E4-09. Run A09–A12 in the finished editor on both desktops in E4-19. Reopen the saved chair project on the other OS in E4-20 and compare the evidence in E4-21.

## Ownership budget

The owner accepts roughly 6–12 months of **additional** effort for reusable technology. Separate shared work, game work and engine-only work in the time log. A game needs terrain and routing in either case. Count reusable editor infrastructure, custom graphics maintenance and multi-project support separately. Review the cost of the same feature with a conventional host before labeling its whole duration as overhead.

At a nominal 30 hours per week, six months is about 780 hours and twelve months about 1,560. Track actual calendar time and actual hours independently. At the six-month overhead review, compare delivered benefits and predicted remaining effort. If the upper allowance is likely to be exceeded, freeze optional editor expansion and present the tradeoff between continuing, reducing generic scope and changing host. No automatic architecture switch.

## Decisions that must be earned

| Decision | Deadline | Evidence and response |
|---|---|---|
| SDL binding and driver | E2 | Clean launch, GPU calls, shader layouts, resize and packaging on both hosts. Replace a narrow binding before changing the whole renderer. |
| ECS storage | E3 | Full-day and microbenchmark report from [ECS and time](03-ecs.md). Choose one store and retire duplicate production paths. |
| Editor widgets | E4 | Typing, docking, high-DPI, viewport state restoration and keyboard access. Keep the document layer if replacing the wrapper. |
| Physics adapter | E5 | Shapes, streaming, origin shifts, callback lifetime and native packages. Keep a working CPU height query independent of the solver. |
| First-party C++ | Any gate after a profile | Require a documented bottleneck, managed baseline, identical fixtures and measured net benefit on both targets. |
| Regional fidelity | E6–G1b | Reduce far detail and effects first. Protect continuous geography, foreground input, accounting and guest continuity. |
| Reuse | E8 | Gallery Walk builds without resort dependencies. Fix leaked domain types before adding new editor systems. |

## Escalation and fallback

If the renderer repeatedly fails platform parity, the editor cannot safely round-trip projects or the overhead forecast exceeds the accepted range, reproduce the smallest failing case. Timebox a repair experiment to two focused weeks. Record its impact on compatibility, iteration time, cost and game progress. Stop building unrelated features during the experiment. A missed performance estimate alone does not establish that a new host would be faster.

If the problem persists, run a small Godot .NET adapter trial. Load a known C# domain snapshot, convert the same chair mesh and terrain samples, display one synchronized moving carrier, accept a construction command and export both targets. Check the specific Godot/.NET compatibility at that time using the [desktop C# guide](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html). Compare the same camera path and workload. Do not maintain two production renderers in parallel.

**Expected to transfer:** domain rules, fixed-point money, CPU geometry, graph algorithms, stable IDs, input recordings, source GLBs, test fixtures and most authoring schema definitions. **Requires adaptation:** C# target/runtime compatibility, ECS presentation bridge, physics integration, imported materials, game UI and coordinate mapping. **Likely replacement:** SDL GPU submission, native editor docking and device-specific shader pipelines. Present evidence and costs for an owner decision before changing direction.

## Definition of a completed gate

Archive the source revision pair, tool manifests, test output, timing report, one short reproduction recipe, visual captures where applicable, outstanding defects and exact next risk. A gate stays open when a required platform has never run it. Do not equate compilation with playability, or mark a target measured from a design estimate. Owner review of tradeoffs belongs at material scope changes. Routine implementation details remain the developer’s responsibility.
