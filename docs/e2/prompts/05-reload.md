# E2-05 · Keep the live pipeline on shader failure

Work in the existing Alpine Engine Git root. Execute E2-05 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-04 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read A04 in docs/engine/14-quality.md and the shader and lifetime contracts in docs/engine/06-render.md. Inspect the triangle path. Implement a repeatable, development-only shader replacement test without a file watcher or in-player compiler.

1. Cache pipelines by shader content IDs, variant bits, vertex layout, depth, blend, culling, sample count and target formats. Scope handles to the device generation. Count creations and cache hits. Verify a change to any relevant field cannot reuse an incompatible pipeline.
2. Stage a replacement independently. Check its reflected layout against the live material contract and construct a complete candidate before swapping at a frame boundary. Keep the prior pipeline and bindings intact on compile, layout or device failure. Retire displaced resources after the final referencing fence.
3. Build an intentionally incompatible candidate in isolated staging. Exercise the real rejection path for a changed binding slot, including the case where the offline cooker refuses publication. Capture stage, entry point, source location when available, expected and observed slot, and active pipeline identity. Never modify a user's working shader to force failure.
4. Prove the previous pipeline still draws the original pixels after rejection. Then accept a compatible color change, verify the new pixels and retire the old generation. Keep the fixture reproducible for a packaged run using prepared inputs and recorded build diagnostics.

Run managed cache and rollback tests, including a failed pipeline creation and delayed retirement. On an available native GPU run the before, rejected and accepted sequence with fenced readbacks. Record pipeline IDs, sample values, diagnostics and ownership deltas for A04. A compile error alone leaves the live rendering check pending.

Run the baseline in docs/e2/STATUS.md, update the E2-05 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
