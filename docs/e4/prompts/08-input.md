# E4-08 · Test the widget candidate on this desktop

Work in the existing Alpine Engine Git root. Execute E4-08 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5.

Run once on physical Apple Silicon macOS with Metal and once on physical Windows x64 with Direct3D 12. Test only the available computer. Read docs/e4/WIDGET-TRIAL.md, docs/engine/09-editor.md and the widget decision in 15-roadmap.md. Verify E4-07. Use the same candidate, trial inputs and thresholds on both hosts. Leave implementation, locks and fixtures unchanged.

1. Record OS, CPU and process architecture, SDK, GPU, actual driver, native module versions, display settings, input devices, revision, local changes and input digests. Build clean Release binaries. Confirm the trial loads the intended native packages without an unrelated local installation.
2. Use real OS text input to type and edit the specified sample, compose and cancel, then commit once. Copy and paste only a test string in a disposable session. Check caret, selection, accents, shortcut precedence and focus loss. Navigate controls, invoke an action and dismiss a modal using only the keyboard.
3. Dock, resize, collapse, reopen and restore the panels. Change display scale or move between displays where available. Test Retina with a trackpad on Mac and scaled Windows with a mouse. Compare logical and physical bounds, font clarity, clipping and visible target centers before and after the change. Check minimize and restore.
4. Compare the reference scene and post-widget draw with the declared marker values. Check rendering after a layout change, repeated font rebuild and shutdown. Retain lossless captures, sample errors, event counts and ownership totals in ignored storage.

Separate direct observations from synthetic checks. Mark missing operator interaction or equipment explicitly. A cross-build cannot establish native input behavior. Identify the first failing step and a minimal reproduction for E4-07. Leave the choice to E4-09.

Write only this host’s tracked report in docs/e4/evidence/widgets-osx-arm64.md or widgets-win-x64.md, update E4-08-Mac or E4-08-Win and append a dated entry to docs/e4/STATUS.md. Include commands, results, artifact digests, gaps and next action. Preserve the other host’s record.
