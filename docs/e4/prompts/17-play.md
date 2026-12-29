# E4-17 · Launch the edited scene in a separate player

Work in the existing Alpine Engine Git root. Execute E4-17 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-16 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/12-play.md, the conformance scenario in 01-sdk.md and the host boundaries in 02-host.md. Verify E3-10 and E3-11, the E4-03 journal and E4-10 trust checks. Use the real development player and the chair project from E4-16. Keep runtime behavior in the existing player and simulation.

1. Connect Play, Pause, Step and Stop to the toolbar, command registry and F5–F7. Flush recovery data, freeze validated project revisions, stage unsaved documents privately and prepare required content. Block startup with linked fixes for missing assets, trust, lock or validation failures. Keep saved files untouched and display saved, staged and current revisions.
2. Start a child with its own window, fresh session ID, private directory and isolated save mount. Negotiate version, build, scene, content fingerprint and allowed operations on a private local channel. Bound messages, queues and startup time. Reject wrong sessions and duplicate or stale controls. Keep the development channel and editor dependencies out of retail outputs.
3. Show preparing, launching, running, paused, stopping and faulted states. Acknowledge actual simulation ticks at barriers. Single-step exactly once. Keep live inspection read-only and Save directed at source. Mark edits made after launch as divergent. Stop gracefully, offer bounded termination of only this session’s child and release all locks on exit.
4. Launch the SDK capacity-three fixture through the editor. Submit the same departure twice at tick 10, checkpoint at 11, restore under a different layout and compare through tick 20 with Headless. Expect three occupied slots, one waiting, one accepted departure and one event with the original ID. Compare via public APIs.

Test an unsaved chair change visible in Play, pause, step, resume, stop and relaunch. Check staging failure, an invalid handshake, child exit and a late reply from the old session. Compare source bytes, undo history, selection, unrelated saves and child ownership before and after. Keep full E7 session acceptance separate.

Run the baseline in docs/e4/STATUS.md, update the E4-17 row and append a dated entry with changed files, commands, results, open checks and the next action.
