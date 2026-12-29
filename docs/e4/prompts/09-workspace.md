# E4-09 · Choose the widget adapter and build the docked workspace

Work in the existing Alpine Engine Git root. Execute E4-09 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5.

Read docs/e4/WIDGET-TRIAL.md, both E4-08 reports and their supporting artifacts, docs/engine/09-editor.md, the workspace schematic in docs/workspace.html and the decision table in docs/engine/15-roadmap.md. Verify the E4-01 and E4-02 boundaries. If evidence is incomplete, work on independent command and layout tests and leave adapter selection Blocked.

1. Write docs/e4/WIDGET-DECISION.md. Compare exact versions, packaging, text composition, clipboard, keyboard access, docking, high DPI and renderer state on both targets. Adopt a candidate only after all required checks pass. On failure, identify a narrow adapter repair or replacement and affected reruns. Preserve the document model.
2. Connect the chosen adapter to editor/Alpine.Editor.Desktop in Alpine.slnx. Pin dependencies, locks and notices. Compose one native window with menu, toolbar, hierarchy, scene viewport, inspector, lower dock and status line. Follow the proposed 1440 × 900 layout and adapt it at 1280 × 720. Keep unfinished actions disabled with a reason.
3. Share stable command IDs, contexts, eligibility, execution and feedback across menus, palette, toolbar and automation. Route modal, text, captured tool, viewport and application input in order. Support configurable Ctrl or Command shortcuts, keyboard focus, command search and Escape. Expose one testable path to E4-02 commands.
4. Save personal layouts by panel ID and monitor configuration outside source. Support temporary viewport maximization, revealing hidden panels and reset from menu and search. Clamp invalid bounds, recover a corrupt layout and keep a placeholder for an unavailable panel.

Run command precedence, disabled action, layout round-trip, removed monitor and missing panel tests. On the available desktop verify the integrated renderer markers and close with no outstanding ownership. Check transitive assembly and native output manifests for widget leakage. Record any changes from the trial that require fresh evidence.

Run the baseline in docs/e4/STATUS.md, update the E4-09 row and append a dated entry with changed files, commands, results, open checks and the next action.
