# E2-09 · Rotate a textured chair and verify its mirror

Work in the existing Alpine Engine Git root. Execute E2-09 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-08 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read A03 in docs/engine/14-quality.md and the chair checks in docs/engine/06-render.md. Use the actual E2-08 cooked fixture and E2-07 material path. Keep the demo inside the engine's test content.

1. Load and validate the cooked revision and dependencies. Upload shared geometry and textures once. Bind submeshes to their recorded slots. Fail the acceptance run on missing required data, incompatible schema, unintended fallback or failed upload. Never substitute a primitive for the chair.
2. Rotate the parent under a fixed directional sun. Provide an interactive preview and exact poses at recorded simulation ticks, independent of presentation rate. Render a mirrored copy and a nonuniform scale case. Correct winding, normal transforms and tangent handedness. Keep back-face culling active for single-sided geometry.
3. Compute independent reference positions for named anchors at multiple angles. Compare CPU world positions, projected markers and the rendered result. Check asymmetric texture orientation, a front-facing lit surface, an occluded sample and mirrored lighting. Include a second viewport size.
4. Assemble a repeatable A03 run for the cube, material sphere and chair. Record fixture hashes, camera, light, pose, resolution, color encoding, named sample locations and predeclared tolerances. Retain lossless captures and numeric results per fixture, target and pose. Use stable interior pixels or regions to avoid raster-edge ambiguity.

Run managed transform, missing-content and slot tests. On the available GPU run all three fixtures, verify winding, color swatches, UVs, alpha and depth ordering and show that a wrong anchor or swapped swatch fails. Report observed errors separately from visual observations. Keep both native A03 reports for E2-14.

Run the baseline in docs/e2/STATUS.md, update the E2-09 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
