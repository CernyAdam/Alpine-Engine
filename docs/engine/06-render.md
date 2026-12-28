# Rendering pipeline

Alpine owns view construction, material semantics, culling, lighting, draw lists, shader code and frame scheduling. The initial backend uses [SDL GPU](https://wiki.libsdl.org/SDL3/CategoryGPU). Establish matching results on Direct3D 12 and Metal before investing in effects or generalizing the graphics abstraction.

## Bring-up sequence

1. Probe supported shader formats, device name and limits. Request the intended driver using [SDL's device API](https://wiki.libsdl.org/SDL3/SDL_CreateGPUDevice). Log the actual selection and active validation settings. Platform acceptance runs fail if they silently use an unintended driver.
2. Render a triangle, indexed cube, textured sphere and a moving instanced group. Read back a small test texture after its fence. Verify color space, UV orientation, depth, face winding, alpha and instance indexing.
3. Draw a glTF chair under a directional sun. Rotate its parent, add a mirrored test model and compare normals and anchor positions. Exercise an editor viewport texture at a different resolution from the swapchain.
4. Add a terrain patch, shadows, fog and foliage. Validate solar direction at three elevations and the readability of shaded snow. Record frame timing with identical camera paths.
5. Increase scale after basic parity. Prove 10,000 repeated prop transforms without 10,000 managed draw submissions. Repeat with overdraw-heavy trees and animated carriers. Record CPU and GPU separately.

## Proposed frame graph

Each pass declares texture or buffer reads, writes, load and store behavior, resolution and compatible formats. Compile a stable dependency order, detect uninitialized reads, overlapping writes and cycles, and expose the graph in the editor. Begin with a fixed pass list and explicit targets. Add transient target reuse only after lifetime tests pass.

| Order | Pass | Inputs | Outputs and fallback |
|---|---|---|---|
| 1 | Extract and cull | Completed world view, camera, selected IDs | Camera-relative matrices, conservative bounds, light lists, material/mesh batches |
| 2 | Upload | Dirty mesh pages, textures, skinned poses, compact instance streams | Device buffers. Retain the previous complete revision on budget overrun. |
| 3 | Sun shadows | Visible shadow casters, light-space bounds | Stabilized cascades. Reduce range, count or resolution under GPU pressure. |
| 4 | Depth and opaque | Terrain, hard surfaces, instanced scenery and masks | Depth and linear HDR color. Add a depth prepass only if it pays for itself. |
| 5 | Sky and atmosphere | Sun, depth and horizon | Sky, aerial perspective and fog with a simpler distance fallback |
| 6 | Transparent | Windows, particles, surface effects and decals | Sorted compositing with bounded particle overdraw |
| 7 | Post-processing | HDR color and depth | Exposure, tone mapping and antialiasing into display color |
| 8 | Overlays | Route geometry, gizmos, highlights and UI | Depth-aware world markings followed by pixel-sharp text and controls |
| 9 | Present | Completed player or editor composition | Swapchain output. Skip rendering when a valid drawable is unavailable. |

Start with forward shading, one shadowed sun, ambient sky lighting and a capped nearest-light list per cell. For night villages, profile a tiled or clustered light list against the simpler implementation. Add light caching before increasing shadowed local lights. Avoid requiring ray tracing. Keep a material and scene test that passes on both reference systems using the common feature subset.

## Shader and material contract

Use one HLSL source tree with explicit vertex, fragment and optional compute entry points. Run [SDL_shadercross](https://github.com/libsdl-org/SDL_shadercross) or a validated equivalent offline. Initially evaluate DXIL for D3D12 and MSL for Metal, with a target-native Metal library build if needed. MSL translation and final Metal pipeline creation are separate steps. Test shader loading in a clean packaged player. Never assume one output binary works on both drivers.

Define resource tables per stage. Include slot, kind, array count, sampler pairing, access, uniform offsets and sizes in the cook output. Reflect and compare the compiled result against the expected schema. Enforce [SDL's stage-specific binding rules](https://wiki.libsdl.org/SDL3/SDL_CreateGPUShader), consecutive slot assignments, texture/sampler ordering and backend layout requirements. A mismatch fails the shader build with both expected and observed layouts.

Use explicit 16-byte groups for frequently updated constant data and an automated CPU/GPU known-value readback test. Define matrix transpose at a single boundary. Start with frame/view data, material constants and per-instance data in distinct blocks. Keep sampled textures, samplers and storage buffers separately declared. A pipeline cache key includes shader content IDs, variant bits, vertex layout, depth and blend state, culling, sample count and target formats. Prewarm common visible permutations during scene load. Count runtime pipeline creation spikes.

Base materials expose albedo, normal strength, metallic, roughness, ambient occlusion, emission, alpha cutoff and double-sided flags. Use linear lighting. Convert color textures on sample and output exactly once. Store feature switches as variant bits only when they materially change layout or cost. Use constants for ordinary artistic parameters. Show the variant count and reject uncontrolled combinations in CI. A missing optional texture falls back to a named neutral resource. A failed shader recompile retains the previous working material and points to the exact source line.

## Visibility and scale

Group persistent geometry by spatial cell, submesh, material and level of detail. Frustum-cull cells first, then test individuals in mixed cells. Select a detail level by projected geometric error and use hysteresis to prevent toggling. Use indirect drawing or GPU culling only after validating required backend capabilities and comparing against the CPU path. Keep a conservative CPU fallback for unsupported features.

Represent a distant chair as a lightweight transform and silhouette. A near chair gains articulated parts, passengers and contact shadows. Maintain phase along the same curve at every distance. Repeated trees use instance variation for wind, tint and scale. Synchronize wind to world position rather than instance array order. Keep cable lines legible at long zoom with screen-space thickness limits and reduce curve samples by projected error. Their precise path and clearance remain authoritative CPU data.

Choose near and far planes from the active view. Evaluate reversed depth with floating-point depth after baseline parity. Validate decals on slopes, station interiors, distant mountain silhouettes and the transition between skier and regional views. A change to depth convention requires updating picking, sky, shadow tests and debug visualizations together.

## Frame resource lifetime

Start with three reusable frame contexts, each owning transient upload space, instance lists, readback requests and a completion fence. Reuse a context after completion. If all are busy, measure the wait. Reduce optional streaming pressure before expanding buffering. A frame index alone is insufficient proof of GPU completion.

Use the window thread for command buffer acquisition, recording, [swapchain acquisition](https://wiki.libsdl.org/SDL3/SDL_WaitAndAcquireGPUSwapchainTexture) and submission. A successful acquisition may return no drawable when minimized. Finish outstanding valid commands through the appropriate submission path. Do not retain swapchain textures. Track the [submitted fence](https://wiki.libsdl.org/SDL3/SDL_SubmitGPUCommandBufferAndAcquireFence), release it once retired and never re-use the submitted command buffer. Stage readbacks asynchronously. Label delayed picks with camera, viewport and scene revisions.

Instrument frame CPU time, actual GPU duration where measurable, wait time, pass cost, pipeline changes, visible instances, material variants, triangle counts, texture residency and bytes uploaded. Where GPU timestamps are unavailable use platform profiling tools and label timing gaps. Never label CPU submission time as GPU time.
