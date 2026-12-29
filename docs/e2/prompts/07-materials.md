# E2-07 · Check texture orientation and light a material sphere

Work in the existing Alpine Engine Git root. Execute E2-07 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-06 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/05-content.md and the shader and material contract in docs/engine/06-render.md. Continue A03 in docs/engine/14-quality.md. Build the small material path needed for the sphere and chair.

1. Generate a UV sphere with checked normals, tangents, winding, indices and seam handling. Create an original asymmetric calibration texture with labeled corners, known midtones, transparent and opaque regions. Include a flat calibration surface for precise samples.
2. Stage texture uploads through the frame contexts. Validate dimensions, pitches, byte counts, mip levels and sampler pairing. Retain staging data until completion. Handle replacement or early close without exposing a half-uploaded texture.
3. Implement a small forward pass with a directional sun and ambient term. Decode sRGB color once, keep scalar and normal data linear, and encode the displayed result once. Define the supported metallic/roughness inputs, base color factor, cutoff and sidedness. Bind named neutral resources for absent optional maps. Reject unsupported required inputs explicitly.
4. Use fixed views and light directions to isolate UV flips, channel swaps, double conversion, incorrect alpha masking, wrong culling and bad normals. Define independent expected swatches in the correct color space, plus lit and unlit sample regions. Keep ordinary material values in constants and record variant and pipeline counts.

Test upload validation, invalid texture bounds, a missing optional map and a failed replacement. Run GPU readback where available and demonstrate that a deliberately flipped texture or wrong gamma expectation fails. Retain the cube checks. Document exact capture commands, sample coordinates, tolerances, observed colors and remaining A03 coverage.

Run the baseline in docs/e2/STATUS.md, update the E2-07 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
