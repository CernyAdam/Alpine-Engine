# E4-07 · Build a native docking and text input trial

Work in the existing Alpine Engine Git root. Execute E4-07 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5.

Read docs/engine/02-host.md, 06-render.md, 09-editor.md and the editor widgets decision in 15-roadmap.md. Check E1 input, E2 presentation, offscreen textures and resource retirement. Review the E4-06 handoff. This experiment can proceed independently of document fixtures when the platform and renderer work.

1. Evaluate Dear ImGui, its SDL3 and SDL GPU examples and Hexa.NET.ImGui against the pinned engine packages. Verify current upstream information, actual versions, docking support, licenses, native binaries and ABI on each available target. Isolate the candidate behind a small adapter in an opt-in trial. Pin trial dependencies and locks. Keep widget types and native modules out of the model, Headless and player.
2. Build one resizable native window with a docked tree, text field, keyboard-accessible action and scene texture. Redock, hide and restore panels. Use the existing SDL event path for composition, committed text, selection, clipboard, pointer capture and focus changes. Separate shortcuts from text input.
3. Render a known offscreen scene and a reference draw after the widgets. Compare markers with and without UI drawing to catch leaked scissor, viewport, pipeline, blend, depth and resource bindings. Rebuild fonts for actual display scale. Exercise different texture and swapchain sizes and retire replaced resources behind fences.
4. Write docs/e4/WIDGET-TRIAL.md with exact build and launch commands for both hosts, fixed text samples including accents and composition, clipboard and keyboard steps, dock layouts, scaling changes, marker values, numeric tolerances and explicit failure criteria. Document how to retry with another adapter while retaining the same trial.

Run available managed checks and a local smoke test. Show that a bad marker, doubled text commit or missing native dependency fails with diagnostics. Record gaps for E4-08 and keep the production wrapper decision open.

Run the baseline in docs/e4/STATUS.md, update the E4-07 row and append a dated entry with changed files, commands, results, open checks and the next action.
