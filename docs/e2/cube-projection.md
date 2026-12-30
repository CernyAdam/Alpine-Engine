# Indexed cube, depth and viewport picks

Cook the matching target with the pinned offline tools, then run the Release desktop app in a native graphical session with the SDL GPU and video overrides cleared. Pass `--shader-dir <directory>` to use a different cooked shader directory. [Shader cook procedure](shader-cook.md)

```sh
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --cube
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --cube-probe
```

In `--cube`, drag with the primary pointer to orbit. Scroll or pinch to zoom. The camera clamps elevation to ±1.35 radians and distance to 3.5–28 m. Focus loss, minimize and suspend cancel the active drag. Click to emit a `cubePick` ray on stderr. Inside the inset the ray uses the inset camera projection. Elsewhere it uses the main projection. Resize invalidates the displayed viewport snapshot before the next presentation.

## Coordinate and pixel contract

- Core uses a right-handed local world in meters with +X right, +Y up, and −Z forward. `WorldTransforms.Compose` applies scale, quaternion rotation, translation, and the parent matrix in that order. System.Numerics uses row vectors. The view looks from the eye toward the orbit center with +Y up. The right-handed perspective uses a vertical field of view of `2 × atan(0.5)`, the active render target aspect ratio, and near/far distances of 0.25/64 m. The clip volume uses positive W and depth 0 through W, producing normalized depth 0 at near and 1 at far.
- `CubeFixture.UploadMatrix` packs rows of `world × view × projection` as columns of the equivalent shader transform in four `float4` registers. `CubeVS` forms clip position by weighting the columns by the vertex components. The same 80-byte vertex slot 0 layout includes a fifth `float4` tint. Pixel shading outputs linear RGBA.
- Cube faces use outward counterclockwise winding in the view convention before the top-left framebuffer conversion. The rasterizer culls back faces. A negative world determinant selects a clockwise front face. The 2 m cube uses 24 face-colored vertices and 36 unsigned 16-bit indices. The same buffers contain one reusable marker quad.
- Both passes use single-sample `B8G8R8A8Unorm` color and `D32Float` depth. Color clears to linear RGBA8 `(8,16,24,255)` and stores for the blit and readback. Depth clears to 1, tests `Less`, writes passing fragments and discards depth after each pass. The main target follows the acquired drawable size. The inset always renders at 320 × 240 and blits with nearest filtering into an upper-right rectangle sized from the drawable. At 1920 × 1080 that rectangle is `(1520,16,384,288)` in drawable pixels. On resize the replaced attachments remain referenced by each submitted frame until its fence retires.
- Screen coordinates are top-left with half-open bounds and pixel centers at integer plus 0.5. Picking maps independent logical X and Y scales through `WindowPointerTransform`, subtracts the viewport offset, then maps the displayed framebuffer pixel center into the source texture using the nearest-blit convention. It unprojects the source texel center at depths 0 and 1. The ray starts on the near plane and points into the scene. The projection rejects points outside the target or depth range and behind the eye. Picking rejects minimized or zero-size surfaces, positions outside the viewport, and stale viewport revisions.

## Fixed-pose evidence

`--cube-probe` uses eye `(4,3,7)` looking at the origin and runs for up to 120 frame attempts. It writes `summary.json` and eight PNGs under ignored `artifacts/e2-06/<operation-id>/`. Each capture downloads one full target with a 256-byte-aligned row pitch through the E2-04 path. The probe maps it after the submitting frame fence and converts padded top-left BGRA rows to RGBA.

| Case | Expected overlap pixel on both targets | Other expected samples |
|---|---|---|
| Near first | Near cube’s +Z red `(223,32,64,255)` | +X green, +Y blue, and the isolated −Z witness leaves the clear color |
| Far first | Near cube’s +Z red `(223,32,64,255)` | Same visible faces and witness result |
| Mirrored | Near cube’s +Z red `(223,32,64,255)` | World +X shows the source −X purple, +Y stays blue, and the witness leaves the clear color |
| Control | Far cube’s +Z dark red `(112,16,32,255)` | With depth and culling disabled, the far draw overwrites the overlap and the isolated −Z witness appears orange |

Depth-order evidence comes from the two competing face colors at the same pixel. The isolated witness uses the cube’s back-facing −Z indices at a separate location so it can confirm culling independently of occlusion by nearer faces. Swatches allow 2 UNORM8 values per RGBA channel.

The three points in meters are P1 `(-1.9,1.3,1.1)`, P2 `(1.6,1.5,0.9)` and P3 `(0.4,-1.7,1.1)`. The reference projects them from a scalar, double-precision camera basis derived from the fixed eye. Each point must agree with the CPU projection to 0.001 source pixel and with the centroid of its GPU marker to 0.72 source pixel, both measured as Euclidean distance. The logical-pick ray must agree with the independent ray through the selected source texel to 0.00005 m at the near plane and at 8 m of view depth. The report includes all three errors for every target and case and checks that an older viewport revision cannot pick. Require exit 0, eight passing captures, the intended GPU driver and zero outstanding owners.
