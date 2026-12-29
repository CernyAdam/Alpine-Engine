# E4-13 · Reject a delayed GPU pick after resize

Work in the existing Alpine Engine Git root. Execute E4-13 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-12 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read A12 in docs/engine/14-quality.md, picking in 10-editing.md and GPU ownership in 06-render.md. Reuse E4-11 coordinate mapping and E4-12 selection. Keep the CPU hit responsive while precise results are pending.

1. Add a depth-tested integer ID pass for precise picking. Use a frame-local immutable table of stable source and instance references with generation checks. Reserve a clear value for no hit. Match camera, clipping, visibility, selection filters, pixel origin and depth conventions with the displayed frame.
2. Stage bounded asynchronous readbacks after a fence. Pin each request’s table and resources until safe retirement. Record project, document, scene revision, object generation, camera and viewport revisions, selection revision and request sequence. Distinguish the request’s own provisional CPU update from a newer selection.
3. Accept a result only when its entire context is still current. Discard older clicks, old sessions, invalid generations and superseded selections without changing the inspector or active item. Handle cancellation, device loss and queue saturation without blocking the window thread.
4. For A12 click chair A, hold the actual completed readback before delivery, resize or redock, then select B through the hierarchy. Release A and prove B remains active. Independently test resize alone and a newer click without resize. Include a current valid GPU hit that corrects a deliberately imprecise CPU hit so dropping every result fails the test.

Run deterministic out-of-order tests for a camera change, deletion and ID reuse, a cleared selection, scene swap and shutdown in flight. On an available native GPU record the ID sample, mapped pixel, revisions, issue and delivery order, rejection reason and final visible selection. Keep simulated and physical A12 evidence separate.

Run the baseline in docs/e4/STATUS.md, update the E4-13 row and append a dated entry with changed files, commands, results, open checks and the next action.
