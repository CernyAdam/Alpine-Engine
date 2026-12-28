# Motion, audio and game UI

A game module should be able to request a capsule sweep, play a footstep, animate a door and display a prompt through public services. Each request carries explicit ownership and a world or session identifier. The headless host resolves gameplay consequences without a display or audio device.

## Physics adapter

Begin with engine-owned ray, height, overlap and sweep contracts. Evaluate [Jolt Physics](https://github.com/jrouwe/JoltPhysics) and a [C# binding candidate](https://github.com/amerkoleci/JoltPhysicsSharp) against both desktop targets. Check packaging, collision callback lifetime, character sweeps, height fields, shape replacement during streaming, relative origin shifts and behavior under cancellation. A compatible build on one machine does not settle this choice.

| Primitive | Contract | Initial conformance test |
|---|---|---|
| Ray | Origin, normalized direction, distance, layer mask and ignored handles | Hit nearest valid triangle and return world distance, normal, material and stable owner |
| Sweep | Shape, pose, motion vector and collision filter | Prevent a fast skier from passing through a thin closed gate |
| Overlap | Shape, pose and bounded output range | Detect a trigger on entry once, including after reload |
| Body | Static, dynamic, kinematic or sensor, with owner and layer | Moving platform carries a rider, leaves the trigger and releases the rider cleanly |
| Contact | Pair, points, relative motion, material and phase | Deliver begin, stay and end once per game-facing transition |

Keep the engine transform authoritative for static and kinematic objects. The physics world owns dynamic poses during a fixed step. Synchronize dynamic results back to ECS once and interpolate for display. Rebuild static shapes in staging and swap them between steps. Never update transforms recursively from a collision callback. Enqueue copied event values and dispatch at the next safe barrier. Use layer filters to exclude decorative instances and avoid thousands of unnecessary rigid bodies.

For the first player controller use a capsule or a small set of probes, controlled acceleration, slope projection, braking and swept collision. The ski game supplies snow grip, turn behavior, fall recovery and two-ski contact visuals. Gallery Walk uses the same queries with a walking controller, step height and door sensor. Sample moving-platform motion in platform space, preserve exit velocity and test at varied render rates. On missing geometry freeze safely and resume from a valid contact.

## Animation pipeline

Import joint parents, inverse bind matrices, named clips, sampling tracks and optional event markers. Validate parent ordering, duplicate joint names, missing targets and maximum supported influences. Maintain bind pose as a regression asset. Start with linear translation/scale interpolation, normalized quaternion interpolation and clip crossfades. Give gameplay code explicit control over looping, playback rate and root motion extraction.

A state contains clip ID, normalized phase, transition duration and blend weights. Preserve transition progress across save if it affects game behavior. Motion driven by a route remains authoritative. Match an unloading animation to a departure event instead of triggering a paid boarding on a visual frame. Skip visual work for distant objects while maintaining time. When they reappear, seek to the correct phase without replaying missed sound or reward events.

For nearby characters, sample local poses on worker jobs, evaluate parents before children, apply optional contact adjustments and upload a bounded set of joint matrices. Reduce updates for medium-distance characters. Far characters can use simple rigid representations or impostors. A followed visitor retains a valid camera and an attachment frame. For machinery, drive joints and sockets from a timeline linked to traveled distance. Test that a stopped line freezes the carrier and wheel positions together.

## Audio service

Adopt a platform audio device through the host adapter. Keep the mixer independent of game business time. Initial settings are 48 kHz internal mixing, stereo output and a tunable voice budget. Measure actual buffer latency and underrun counts on both platforms. Decode small repeated effects ahead of time. Stream long ambience or original music through bounded queues. Maintain a silent fallback with equivalent event bookkeeping.

- A sound command contains a stable event ID, resource key, start time, bus, optional entity, gain and spatial mode. Deduplicate one-shot commands on replay and restore loops from logical state.
- Separate UI, ambience, machinery, voices, effects and music buses. Support mute, volume, ducking, dynamic range presets, captions and pause behavior. Preserve user settings independently of a project save.
- Rank voices by importance, listener distance and audibility. A critical alert always has a visual counterpart. Cull a far motor or merge a crowd bed before dropping a nearby safety cue.
- Listeners follow the active camera. Rebase emitter and listener positions consistently. Smooth perspective switches between overhead view and cabin. Do not fast-forward audible pitch with the management clock.
- For E8, support ordinary WAV assets, loop points, attenuation, simple occlusion and fades. A second codec, environmental reverb and advanced mixing are separate decisions. Never require audio assets or libraries in a pure accounting test.

## Shipping UI

Use a lightweight runtime UI layer with a retained tree for layout, input and accessibility, then batch generated quads and glyphs through the renderer. The editor can use an immediate-mode widget library independently. The player must launch without desktop editor libraries.

| Concern | Initial contract |
|---|---|
| Layout | Logical points, safe areas, anchors, padding, minimum and maximum size, vertical/horizontal flow, clipping and scroll containers |
| Controls | Text, icon, button, toggle, slider, text field, menu, list, panel, tooltip, dialog and viewport overlay |
| Text | Font fallback, shaping through a validated text library, glyph atlas, wrapping, ellipsis, localization keys, locale-aware numbers and plural rules |
| Bindings | Read immutable view models. A control submits an intention with the expected world revision and waits for acknowledgment. |
| Navigation | Explicit focus rings, keyboard traversal, pointer capture, remappable actions, accessible labels and Escape behavior |
| Performance | Invalidate affected subtrees on change. Virtualize long data lists. Cache static glyph runs and batch adjacent draws by texture, clip and blend mode. |

The initial resort HUD contains clock controls, money, build entry, current selection, a numeric estimate and alerts. Support 80–180% scaling. At small resolutions collapse panels into tabs. Keep the primary action, current cost and cancel visible. Test on a laptop with a trackpad, long translated text, missing glyphs, muted audio and color removed. Scrolling a panel must never move the camera below it.

## Reusable navigation

Offer typed directed graph storage, immutable revision snapshots, filtered reachability, shortest-path search and bulk reverse searches. The caller owns eligibility and edge costs. Use nonnegative cost units, deterministic tie-breaking and a bounded search result with complete, unreachable, stale and deferred states. Stale paths must be checked before traversal. An asynchronous response carries graph revision, request ID and caller generation. A path returned to a deleted entity is discarded.

Gallery Walk tests an opening and closing door link. The ski game adds ticket permissions, reserved capacity, closing times, abilities, fallback routes and emergency policies. Keep high-frequency local avoidance visual where possible. Use simulation occupancy for actual congestion so graphics settings cannot change admission.
