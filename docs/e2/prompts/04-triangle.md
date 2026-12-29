# E2-04 · Draw a triangle and verify GPU readback

Work in the existing Alpine Engine Git root. Execute E2-04 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-03 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/06-render.md. Trace the E2-02 frame contexts and E2-03 manifest. Produce the first colored triangle in a bounded Desktop mode with a useful failure report.

1. Load only matching target artifacts, validate their identity and stage layouts, create the shaders and pipeline and draw the triangle on the selected backend. Include a deterministic color constant with distinct components to expose packing errors. Keep the shader compiler outside the player.
2. Use an owned, copyable offscreen color target for the probe. Show the rendered result in the window and transfer test pixels to a download buffer. Track format, channel order, row pitch, orientation, color encoding, frame ID and device generation. Read or reuse the buffer only after its fence signals.
3. Define fixed interior and background sample coordinates away from triangle edges. Compute independent expected colors and alpha from the known inputs. Specify tolerances in the comparison space before measuring. Save dimensions, expected and actual samples, maximum error and a lossless capture under ignored artifacts. Label a timeout, stale result or empty capture as failure.
4. Test row padding, channel conversion, delayed completion, wrong-target shaders, incorrect uniform bytes and an intentionally wrong color expectation. Require a nonzero result and a useful pixel or binding diagnostic on failure.

Run the native triangle and readback where available. Give the same short recipe for an early run on the other target. Record evidence by actual driver and inspect any divergence before building more drawing features. Leave missing GPU results pending. Verify that closing during a queued readback retires all owners.

Run the baseline in docs/e2/STATUS.md, update the E2-04 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
