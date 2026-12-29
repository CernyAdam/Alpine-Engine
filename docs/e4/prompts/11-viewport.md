# E4-11 · Render the hillside inside a resizable scene dock

Work in the existing Alpine Engine Git root. Execute E4-11 only. Read applicable repository instructions and docs/e4/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E5. Verify E4-10 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/02-host.md, 04-scenes.md, 06-render.md and 09-editor.md. Verify the E2 camera, chair and device lifecycle, the E3 hillside scene and the E4-09 renderer integration. Use the current authoring document to drive the scene view without advancing a play world.

1. Extract immutable preview data and draw the textured chair, support and hillside to a color and depth target sized for the dock. Composite its texture in the UI with correct orientation, color and clipping. Draw bounded placeholders with issue links for missing previews. Keep render state and lifetime rules from the widget trial.
2. Support perspective and orthographic cameras, orbit, pan, zoom, frame selection, reset and temporary maximize. Offer mouse, trackpad and keyboard equivalents. Respect modal and text focus, capture one gesture at a time and cancel on focus loss. Keep camera state personal and recover from invalid values.
3. Expose one versioned mapping from logical panel content coordinates to physical target pixels and rays. Include panel offsets, DPI, render scale, origin, clipping and bounds. Update camera and viewport revisions on change. Reject outside and zero-size input. Reuse this mapping for picking and gizmos.
4. Coalesce reallocations on docking and resize. Suspend draws while minimized. Retire old targets after the final consumer and fence. Invalidate stale submissions on device recreation and preserve unsaved edits.

Compare three independent non-collinear world markers with projected pixels and inverse rays. Cover translated docks, fractional scaling, Retina, distinct target and window sizes, border clicks, maximize and restore. Run CPU math tests and available native draws. Retain marker errors, captures and resource counts. Confirm camera navigation alone leaves source and history untouched.

Run the baseline in docs/e4/STATUS.md, update the E4-11 row and append a dated entry with changed files, commands, results, open checks and the next action.
