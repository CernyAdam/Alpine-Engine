# E2-02 · Present a clear frame and retire it safely

Work in the existing Alpine Engine Git root. Execute E2-02 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-01 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/02-host.md and the frame lifetime section of docs/engine/06-render.md. Inspect the E2-01 probe, DesktopWindowHost.Pump and the existing fake window tests. Confirm command buffer and swapchain rules against the pinned SDL version.

1. Add an opt-in render loop with interactive and bounded modes. Clear to a recognizable color and present without shaders. Pump events between frames. Preserve the E1 fixed clock, cancellation, focus, sleep and input behavior. Avoid both the idle event delay on every rendered frame and a busy loop while minimized.
2. Acquire, record and finish each command buffer on the window thread. Distinguish a failed acquisition from a successful call with no drawable. Complete valid pending work through the SDL-permitted path. Never retain a swapchain texture or reuse a submitted command buffer.
3. Track three reusable frame contexts with submission fences, transient allocations and pending readbacks. Reuse resources only after completion, release each fence once and measure waits. Label each owned resource by kind, generation and owner. Report creations, retirements, peaks and outstanding counts.
4. Handle minimized, zero-size, resized and restored windows. Refresh drawable dimensions and format before rendering again. Drain valid work in order on exit, preserving the original failure if cleanup also fails.

Test delayed fences across more than three submissions, no drawable, resize storms, submission failure, close and cancellation with a fake backend. Run a bounded native clear test where available. Record presented and skipped frames, waits, resize and restore behavior, and final ownership. A loop with no presented frames cannot pass the native check.

Run the baseline in docs/e2/STATUS.md, update the E2-02 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
