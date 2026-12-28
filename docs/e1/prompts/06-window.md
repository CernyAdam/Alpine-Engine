# E1-06 · Launch and retire a native window

Work in the existing Alpine Engine Git root. Execute E1-06 only. Read applicable repository instructions and docs/e1/STATUS.md, then inspect git status and relevant files. Preserve unrelated work. Stay in the engine repository except for isolated temporary build tests and approved toolchain setup. Do not create a nested repository, edit SkiGame, commit, push or begin E2. Check E1-05 prerequisites in the code before proceeding. Reuse working implementations on reruns. If a required prerequisite is missing, report the exact blocker and complete independent checks.

Read docs/engine/02-host.md and A01 in 14-quality.md. Use the already selected SDL3 adapter and runtime lifecycle. Build an observable window host with no graphics pipeline.

1. Initialize SDL video on the owning main thread, create one high-pixel-density resizable window with the engine name and build ID, and pump SDL events on that same thread. Honor native close, explicit quit, resize, minimize, restore and orderly cancellation. Use the binding's verified SDL3 semantics. Avoid busy polling while idle or minimized. No GPU device, shaders, game logic or editor yet.
2. Expose a desktop-only smoke mode with a bounded lifetime and configurable repeated create/pump/destroy cycles. Report real open/close counts, elapsed wall time, logical and drawable sizes, focus state and outstanding owned handles. Guard tests against hangs. Measure resources owned by the application separately from process memory. Keep the default interactive mode open until a user closes it.
3. Ensure window disposal precedes video subsystem shutdown. Exercise partial initialization and failed window creation, repeated shutdown, cancellation and natural quit with a fake adapter. Verify SDL failures produce useful diagnostics without masking the original failure. Isolate real-window tests from default headless CI.
4. Run a small real smoke session on the available interactive desktop if allowed. If GUI access is missing, keep the platform evidence pending with the exact launch command. A dummy video backend cannot count as a real native desktop. Leave the 100-cycle acceptance run for E1-09.

Acceptance: run existing tests and the display-free replay. Add lifecycle and bounded smoke tests. Provide commands for interactive and timed modes on both platforms. Report results for each verified path and one explicit inventory of any unverified paths. Document how to confirm a successful launch when the empty client area has no renderer.

Update the E1-06 row and append a compact entry to docs/e1/STATUS.md with what changed, actual commands and results, remaining platform checks and the next prompt. Report blockers honestly. Finish with the files changed and the next action.
