# Material sphere and texture calibration

Run from the Alpine Engine Git root in a native graphical session. Use the matching cooked shader set from the [offline shader guide](shader-cook.md). The default directory is `artifacts/shaders/<target>`. Pass `--shader-dir <target-directory>` to select a different set. The probe writes an sRGB-tagged source chart, fenced PNG captures and `summary.json` under ignored `artifacts/e2-07/<operation-id>/`.

On macOS, clear any SDL GPU and video overrides and run:

```sh
env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --cube-probe
env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe
env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe --exercise flipped-texture
env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe --exercise wrong-gamma
env -u SDL_GPU_DRIVER -u SDL_VIDEO_DRIVER -u SDL_VIDEODRIVER dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe --exercise close-during-upload
```

On Windows x64, clear the same overrides in the native PowerShell session and use the cooked DXIL:

```powershell
Remove-Item Env:SDL_GPU_DRIVER, Env:SDL_VIDEO_DRIVER, Env:SDL_VIDEODRIVER -ErrorAction SilentlyContinue
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --cube-probe
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe --exercise flipped-texture
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe --exercise wrong-gamma
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --material-probe --exercise close-during-upload
```

The cube, normal material run and queued-close exercise should exit 0. The two negative controls should exit 1 with swatch errors and zero outstanding owners. Require the actual `metal` or `direct3d12` driver. The normal material run takes 120 frame attempts and captures three fixed views. The close exercise queues a window close after the upload frame is submitted. The report must show a pending upload at shutdown, zero published textures and zero captures.

## Geometry and material contract

- The sphere has 48 longitude intervals, 24 latitude intervals, 1,225 vertices and 2,208 nondegenerate outward-facing triangles with 16-bit indices. UV0 starts at the top for V and at the back seam for U. The seam duplicates U=0 and U=1 with identical positions, normals and tangents. Pole triangles omit the degenerate half of each band cell. Tangent W is −1 because V increases downward. The material vertex layout is 48 bytes and contains position, normal, tangent and UV0.
- The vertex stage packs clip, inverse-transpose normal and world tangent transforms in ten consecutive `float4` values at slot 0. The fragment stage uses three `float4` light values at slot 0 and four `float4` material values at slot 1. The cooked manifest names and reflects all five texture/sampler pairs on MSL and DXIL. A reflected mismatch or unsupported required input fails with a diagnostic.
- Materials take a linear RGBA base factor, scalar metallic and roughness factors, normal strength, occlusion strength, RGB emission factor, alpha cutoff and sidedness. The forward pass combines one directional light, diffuse color reduced by metallic, a roughness-controlled Blinn highlight, ambient modulated by occlusion, and emission. `Opaque` ignores alpha. `Mask` keeps a fragment when texture alpha times factor alpha is at least the cutoff. Surviving fragments write alpha 1. Double-sided surfaces draw both windings and reverse the shading normal on the back. Supported samplers are nearest/clamp and linear/repeat. Blend alpha, UV sets other than UV0, incompatible map encodings and unknown required features are rejected.
- Sampled base and emission RGB decode from sRGB in the texture unit. Alpha, normal, metallic, roughness and occlusion stay linear. The shader encodes RGB once before writing the `B8G8R8A8Unorm` color target. Presentation blits into an ordinary UNORM swapchain. The capture normalizes BGRA to top-left RGBA and writes sRGB PNGs. The depth target is `D32Float`, cleared to 1 with a `Less` test.
- The run prewarms one shader variant and two pipelines for back-face culling and double-sided rasterization. Nine indexed draws use the same shader pair. Base, cutoff, surface inputs and lighting remain constants.

| Slot | Texture semantics | Named fallback |
|---|---|---|
| 0 | sRGB base RGB and linear alpha, multiplied by the RGBA factor | `NeutralBaseWhiteSrgb` |
| 1 | Linear XYZ tangent normal, strength on X and Y | `NeutralNormalPositiveZ` |
| 2 | Linear G roughness and B metallic, multiplied by their factors | `NeutralMetalRoughWhite` |
| 3 | Linear R occlusion, mixed with 1 by the strength | `NeutralOcclusionWhite` |
| 4 | sRGB emission RGB, multiplied by its linear factor | `NeutralEmissionWhiteSrgb` |

The upload accepts complete RGBA8 mip levels from level 0, with dimensions up to 4096 per axis. It checks each level's bounds, contiguous index, pitch and exact byte count. Source padding is removed and mip offsets are 512-byte aligned. The pinned Metal backend derives upload row pitch from the copy width. SDL handles additional Direct3D 12 row alignment on hardware that requires it. [Pinned Metal uploader](https://github.com/edwardgushchin/SDL/blob/f00dc919ca35b9756316e86c4777392de442f9b2/src/gpu/metal/SDL_gpu_metal.m#L1668-L1693) · [SDL transfer contract](https://wiki.libsdl.org/SDL3/SDL_GPUTextureTransferInfo)

The frame context owns the transfer allocation until its fence retires. An upload candidate publishes only after successful fenced completion. Draws hold frame references to the current complete revision. A failed stage or submission discards its candidate, and close disallows publication before draining pending work. The native run attempts a linear replacement for the live sRGB chart and checks that revision 1 still draws. Managed tests also inject staging allocation failure after texture creation, discard a candidate from an invalid submission, and retire a successful replacement after the old draw references complete.

## Capture reference

All coordinates are zero-based in the 512 × 352 offscreen target, with origin at the upper-left and samples taken at pixel centers. The flat chart begins at (24, 24), spans 192 × 192 pixels and maps top-left UV (0, 0) to the top-left texel. Its original 64 × 64 art has TL, TR, BL and BR glyphs, three distinct opaque corner colors, a midtone block, and three bottom-right alpha values (0, 64 and 160 of 255). The minified quad tests an authored 32 × 32 mip with a separate teal color.

The view looks along −Z with +Y up, and the sphere has screen center (356, 130) and radius 94 pixels. The two sun directions are normalized from (3, 2, 4) and (−3, 2, 4). The independent reference intersects sample rays with the analytic sphere, evaluates lighting in linear RGB, and encodes the expected sRGB values. The unlit reference uses literal authored values and encoded linear-factor swatches. Per-channel tolerances are 2 codes for unlit and clear swatches and 4 for lit swatches. The lit tolerance accounts for mesh faceting, normal quantization and backend arithmetic.

### Apple M3 Metal observations · 2026-12-30

The normal capture set is `artifacts/e2-07/0b146c33309040ec8a28194b70f2329a/`. All 15 unlit swatches matched exactly. The 16 lit and clear swatches were within one RGBA8 code per channel. The final column in the unlit table gives both expected and observed color.

| Unlit witness | Pixel | Expected and observed RGBA8 |
|---|---|---|
| Top left | (81, 81) | `(194, 55, 100, 255)` |
| Top right | (184, 81) | `(24, 179, 128, 255)` |
| Bottom left | (81, 184) | `(75, 103, 219, 255)` |
| Bottom right cutout | (183, 183) | `(8, 16, 24, 255)` |
| Transparent texel | (195, 188) | `(8, 16, 24, 255)` |
| Linear alpha above cutoff | (170, 170) | `(56, 140, 196, 255)` |
| Corner label | (34, 34) | `(255, 255, 255, 255)` |
| Midtone | (120, 120) | `(128, 96, 160, 255)` |
| Opaque ignores alpha | (76, 294) | `(210, 155, 38, 255)` |
| Factor below cutoff | (109, 263) | `(8, 16, 24, 255)` |
| Culled back | (190, 275) | `(8, 16, 24, 255)` |
| Two sided back | (250, 275) | `(137, 188, 225, 255)` |
| Linear base factor | (308, 275) | `(137, 188, 225, 255)` |
| Authored mip 1 | (431, 273) | `(35, 206, 151, 255)` |
| Sphere midtone | (320, 121) | `(128, 96, 160, 255)` |

| Lit witness | Pixel | Sun right expected → observed | Sun left expected → observed |
|---|---|---|---|
| Sphere left edge | (273, 121) | `(75, 18, 44, 255)` → `(75, 18, 44, 255)` | `(181, 57, 99, 255)` → `(181, 57, 99, 255)` |
| Sphere left midtone | (320, 121) | `(99, 76, 130, 255)` → `(99, 77, 130, 255)` | `(130, 104, 163, 255)` → `(130, 103, 163, 255)` |
| Sphere right midtone | (390, 121) | `(129, 103, 163, 255)` → `(129, 103, 163, 255)` | `(99, 77, 131, 255)` → `(99, 77, 130, 255)` |
| Sphere right edge | (438, 121) | `(33, 170, 125, 255)` → `(33, 170, 125, 255)` | `(4, 76, 59, 255)` → `(4, 76, 59, 255)` |
| Front light | (308, 275) | `(124, 170, 207, 255)` → `(125, 170, 207, 255)` | `(124, 170, 207, 255)` → `(124, 170, 207, 255)` |
| Back ambient | (250, 275) | `(51, 80, 108, 255)` → `(51, 80, 108, 255)` | `(51, 80, 108, 255)` → `(51, 80, 108, 255)` |
| Linear maps and emission | (370, 275) | `(120, 120, 165, 255)` → `(120, 120, 165, 255)` | `(95, 84, 137, 255)` → `(95, 84, 137, 255)` |
| Culled back | (190, 275) | `(8, 16, 24, 255)` → `(8, 16, 24, 255)` | `(8, 16, 24, 255)` → `(8, 16, 24, 255)` |

With the texture rows reversed, the upper-left sample returned (75, 103, 219, 255) against (194, 55, 100, 255), and the bottom-right cutout returned opaque green. The flipped texture failed 12 samples, with a maximum channel error of 186. With the incorrect linear-byte expectation at (120, 120), the observed sRGB midtone was (128, 96, 160, 255) against (55, 30, 90, 255), a maximum error of 73. Both controls completed native captures before reporting failure.

The E2-06 cube still passes its eight Metal captures, including depth order and mirrored winding. A03 still needs the rigid GLB chair, rotated parent, mirrored chair shading and anchor checks on Metal, plus the full native Direct3D 12 comparison. The E2-07 close case covers pending upload retirement. Device-loss recovery and recreation still belong to A05. [Cube readback](cube-projection.md) · [A03 and A05](../engine/14-quality.md)
