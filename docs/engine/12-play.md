# Play mode and diagnostics

Pressing Play must test the actual player and project modules. A preview world inside the editor is useful for materials and animation. It must never become a second implementation of game behavior.

## Session lifecycle

| State | Entry action | Permitted next step |
|---|---|---|
| Editing | Display the document world and pending validations | Validate and prepare, or edit |
| Preparing | Freeze a revision list, stage unsaved documents, check build dependencies | Build or return to Editing with linked errors |
| Launching | Start an isolated development player with a private session directory | Negotiate capabilities or report startup failure |
| Running | Display session ID, active build, tick, live selection and status | Pause, request a checkpoint, inspect or stop |
| Paused | Acknowledge exact tick, motion step and outstanding pause reasons | Single-step, issue allowed debug commands, resume or stop |
| Stopping | Flush requested captures, close diagnostic channels, wait for the owned child | Return to authoring and show a summary |
| Faulted | Preserve last events, logs, project revision and available crash artifacts | Dismiss, relaunch, or reopen a matching checkpoint |

Use a separate player window at E8. Embedding it is a later UX improvement. Launch with a session-specific save mount so experiments cannot overwrite a career save. Optionally clone a chosen save into staging. Show the difference between saved source, unsaved staged content and the running snapshot. Source edits during play create a visible divergence marker.

Stop requests graceful exit, then offers to terminate only the child for this session after a configurable timeout. Relaunch uses a new session identity. A crashed child cannot retain an editor command lock. A lost editor connection pauses a development session and offers local stop or continue. A retail player never depends on the editor.

## Control and inspection protocol

Use a private local pipe or inherited channel owned by the session. Disable the development endpoint in retail builds. Messages carry protocol version, session ID, sequence, request ID, type, target world, tick or revision, payload length and bounded typed payload. A handshake checks engine release, project build, permitted operations and content fingerprint before accepting commands. Reject incompatible major protocols and cap message sizes. Logs and captures must have bounded queues.

| Message | Semantics |
|---|---|
| Hello / Ready | Return capabilities, format versions, runtime process and scene identity |
| Subscribe | Request specific counters, entity fields or event channels at a bounded sampling rate |
| Snapshot | Return immutable values with timestamps and object generations |
| Pause / Step / Resume | Apply only at a safe barrier and acknowledge the actual resulting tick |
| Command | Validate a registered game command with expected revision. Reject duplicates and stale requests. |
| Capture | Save a bounded trace, screenshot or checkpoint to the session area and return a relative path |
| Stop | Close the current run. Commands from an old session cannot affect a new one. |

A selected entity is initially read-only. Expose a small allowlist of debug actions such as set camera, trigger test weather or advance to next event. Each goes through ordinary command validation and appears in replay history. Never expose arbitrary live memory writes. **Apply to source** is a deliberate operation limited to authorable values with stable source links. Show before and after, reject changed bases, record ordinary undo. Runtime money, generated guests and incident state are ineligible.

## Reload and extension safety

At E8 reimport textures and materials in the editor and stage the next player launch. For compatible runtime assets, an optional live reload swaps immutable handles after upload, saving the old revision until successful. Skeleton changes, component layouts, schema edits, executable code and physics changes require a clean restart initially. A failed reload must leave the previous version intact.

An engine plugin or C# project assembly can execute code with the developer's permissions. Show its origin and request trust before opening executable projects. A downloaded map, save or blueprint never authorizes loading code. The loader's assembly resolution mechanism is not a security sandbox. See [Microsoft's AssemblyLoadContext discussion](https://learn.microsoft.com/en-us/dotnet/core/dependency-loading/understanding-assemblyloadcontext). Keep import work in a separate process with narrow data access, reject untrusted native modules and support safe mode with all optional project extensions disabled.

## Profiler and console

Every event has build, session, frame, tick, subsystem, severity and correlation ID. Clicking a warning selects an asset, system or stable object, where available. Collapsing duplicates must retain first time, last time and occurrence count. Search by object, severity and subsystem. A resolved warning remains in history, visibly marked.

| View | Counters and useful actions |
|---|---|
| CPU | Per-phase exclusive time, job lanes, critical path, worker utilization and blocking. Jump to the slowest frame. |
| Graphics | Pass time if available, draw calls, visible/candidate ratio, overdraw mode, uploads and wait time. Compare an isolated view. |
| Memory | Managed allocations, collections, pooled bytes, native counters, texture and mesh residency. Group by owner and age. |
| ECS | Entity count, active chunks, query matches, structural changes, partition balance and per-system time |
| Streaming | Tile priorities, deadlines, request age, revision misses, evictions, reuploads, collision gaps and pin reason |
| Project | Named custom counters such as denied boarding, queue lengths, missed buses and unmatched transactions |
| Build | Import time per asset, dependencies, cache misses, shader variants, largest files, a diff from the preceding build |

Maintain a bounded rolling trace, for example the last ten seconds of detailed events with a byte ceiling. Freeze that window on a user marker or a frame budget violation. Export structured summaries with optional full trace and no personal paths by default. Display the profiler's own cost by comparing instrumented and low-overhead captures. Benchmark targets apply to standalone builds.

## Automated editor checks

Expose the same command registry to a local test host. Use a disposable project clone, fixed layout and deterministic input. Script create, import, transform, undo, save, reopen, build and launch. Assert document state and selection alongside screenshots. Include one real OS input run per platform to test high-DPI conversion, text composition and clipboard behavior. A mock host alone cannot prove those interactions.
