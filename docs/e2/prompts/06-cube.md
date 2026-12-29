# E2-06 · Project, pick and depth-test an indexed cube

Work in the existing Alpine Engine Git root. Execute E2-06 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-05 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the transform contract in docs/engine/04-scenes.md, the coordinate rules in 07-world.md, docs/engine/06-render.md and A03 in docs/engine/14-quality.md. Reuse WindowPointerTransform and the triangle readback path.

1. Document and test a right-handed world in meters with +X right, +Y up and −Z forward. Compose System.Numerics row-vector transforms as scale, rotation, translation, then parent. Define view, projection, depth range, front face and screen origin. Convert to shader matrix conventions at one upload boundary.
2. Upload indexed cube geometry with recognizable face colors. Add a depth target and draw overlapping objects in both orders. Verify the nearer surface wins and a known back face is culled. Use explicit target sizes, formats, clears and stores. Retire resized attachments through their owning fences.
3. Add a bounded orbit camera with drag, zoom and a fixed pose for tests. Honor focus cancellation and independent logical and drawable sizes. Render to a second viewport texture at a different resolution and aspect ratio. Display it in a known rectangle without building editor UI.
4. Choose three visible non-collinear world points with independent reference projections. Compare CPU screen coordinates, GPU marker positions and rays from logical pointer picks. Account for viewport offset, pixel centers and scaling. Define numeric tolerances and reject points outside the viewport or behind the camera.

Run projection and inverse tests at multiple scales and aspect ratios. Exercise minimized and restored sizes, a stale viewport revision and mirrored winding. Capture fixed-pose color and depth-order probes on the available GPU. Report the three point errors, visible faces and nearest surface for both draw orders. Keep the sphere and chair portions of A03 open.

Run the baseline in docs/e2/STATUS.md, update the E2-06 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
