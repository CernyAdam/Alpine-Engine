# A03 native cube, material sphere and chair

Run from the engine Git root on an Apple Silicon or Windows x64 desktop. Use the native .NET SDK, the [target shader cook](shader-cook.md), and the [E2-08 rigid fixture](rigid-cook.md).

```sh
python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
dotnet build Alpine.slnx -c Release
python3 tools/Alpine.A03/run.py
```

The runner writes a fresh directory under `artifacts/e2-09/a03/<target>/<run-id>/`. Keep the whole directory for E2-14. Its index identifies each native summary, fixture inputs and lossless PNGs by digest. Each summary records the device, shader revision, resource counts, named reference samples and observations. The physical Metal and Direct3D 12 runs accumulate independently. The [cube contract](cube-projection.md) and [material contract](material-readback.md) define their cameras, fixed poses, lights, color encodings and tolerances.

## Chair preview and capture contract

Run `dotnet run --project src/Alpine.Desktop -c Release --no-build -- --chair` to see the upholstered seat and metal frame turn together under a fixed sun. Close the window to exit. The preview uses the host's 60 Hz simulation tick at one degree per tick. The capture mode evaluates the same pose function directly at ticks 0, 24 and 336. Each pose has a 768 × 432 and a 544 × 320 offscreen view. Both modes accept `--chair-bundle <file>` and `--shader-dir <target-directory>`.

- The expected manifest SHA-256 is `3961cba9083564942724e36c1f2c28e2900f2afada9bd4219653984302921d74`. The loader verifies every declared dependency against this manifest in one open bundle. The geometry buffers and authored textures are shared across both instances. The material shader uses its five named neutral textures for absent inputs. Only the alloy slot uses the neutral base color.
- Compose the authored node transforms, rotate about world +Y, then apply instance scale and translation. The regular chair has scale (1,1,1) and X offset +1.13 m. The mirrored chair has scale (−1.15,0.9,0.72) in world axes and X offset −1.13 m. Its negative determinant reverses the rasterizer front face and tangent sign. Both pipelines cull back faces.
- The orthographic eye is (0,2.4,−6) m, the center is (0,1.2,0), up is +Y, the vertical span is 2.9 m and near/far are 0.1/16 m. The sun points toward normalized (3,2,−4) at intensity 0.82. Ambient linear RGB is (0.13,0.16,0.2). The shader encodes linear lighting to sRGB once on a BGRA8 UNORM target. The PNG stores top-left RGBA8 sRGB. D32Float depth clears to 1 and compares Less.
- Body and Grip rest-world coordinates are (−0.25,0.375,0.125) and (−0.375,2.25,0.4375) m. Scalar rotation, scale and orthographic projection supply their independent references. Compare world positions to **0.00001 m**, CPU projection to **0.001 px** and the centroid of each 6 × 6 GPU glyph to **0.72 px**. The glyph is displaced toward the orthographic eye along its view ray to keep it visible.
- Four backrest samples lie on the front plane at body-local z = 0.25 m, x = ±0.36 and y = 0.64 or 0.34. Positive X is the chart's left side. The upright alloy sample is at (−0.125,1.45,0.25). The scalar reference shades the authored chart codes and alloy factors with the independently transformed tangent frame. Expected and observed RGBA8 may differ by at most **4 codes per channel**. A green depth witness drawn last, 0.8 m behind the top-left fabric sample along the view ray, must be hidden. The same checks apply to both instances and resolutions.
- The negative run shifts only the independent Grip rest X to −0.29 m. It must exit 1 with failed Grip comparisons in all six captures, passing Body comparisons and matching fabric and alloy swatches. A startup error cannot satisfy the control.
