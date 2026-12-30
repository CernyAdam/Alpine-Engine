# Native triangle and fenced readback

Run on a logged-in Apple Silicon macOS or physical Windows x64 desktop with the native .NET SDK on `PATH` and SDL GPU and video driver overrides cleared. Cook the local target with the pinned offline tools first. The default probe reads the `current.json` in `artifacts/shaders/osx-arm64` or `artifacts/shaders/win-x64`. Use `--shader-dir <directory>` to point to a matching target directory elsewhere. [Shader cook instructions](shader-cook.md#install-and-cook)

Run the same commands from the Git root on each target.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise close-after-queue
```

Both runs must exit 0. Check the actual driver in the `triangleSummary` record. Expect `metal` on macOS and `direct3d12` on Windows. The standard run shows the triangle for up to 120 frame attempts. The close exercise posts an SDL close request immediately after submitting the first frame with the download. Check for `windowClosed`, `readbackPendingAtStop: true`, a passing capture and zero outstanding owners. Each run writes an operation-specific `summary.json` and, when there are pixels, `triangle.png` under ignored `artifacts/e2-04/`. Retain both files with the driver, adapter and validation mode. Compare the samples between drivers and investigate any difference before moving on to more drawing features.

Run the intentional failures with the same build.

```text
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise wrong-uniform
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle --exercise wrong-expectation
```

Both must exit 1 with a pixel coordinate, expected and actual RGBA, and the maximum error in the summary. The first swaps the two 16-byte `TriangleColor` members while keeping the binding size valid. The second keeps the uploaded bytes and changes only the expected red channel of the upper sample. For the wrong-target check, point `--shader-dir` to the other target's cooked directory. Require exit 1 with an expected and observed target diagnostic before shader creation.

## Pixel contract

The probe draws three vertices into a single-sample 300 × 180 `B8G8R8A8Unorm` color target without blending. The same image is blitted into the window with its aspect ratio preserved. The first submitted drawable frame requests one full offscreen download at byte offset 0 with a 1,280-byte stride. Each 1,200-byte image row has 80 padding bytes. The buffer belongs to this device session, with the readback tied to its submitting frame ID and device generation. The CPU maps it after the corresponding fence signals. A CPU fence wait has a five-second timeout. Failed and unconfirmed submissions discard the CPU readback. [SDL transfer layout](https://wiki.libsdl.org/SDL3/SDL_GPUTextureTransferInfo), [SDL download and fence contract](https://wiki.libsdl.org/SDL3/SDL_DownloadFromGPUTexture)

The decoder reads top-left BGRA rows, skips the padding and records linear RGBA with straight alpha. The PNG preserves all four channels and marks the RGB encoding as linear. The comparison allows **2 byte values per channel** in linear UNORM8 RGBA, including alpha. The CPU evaluates the known clip-space triangle at each pixel center, interpolates the vertex colors, applies the intended tint and bias independently of the uploaded bytes, and quantizes to UNORM8. The clear input is `(0.03125, 0.0625, 0.09375, 1)`.

| Sample | Pixel (x, y) | Expected RGBA |
|---|---|---|
| Upper interior | (148, 48) | (36, 135, 54, 223) |
| Lower-left interior | (77, 132) | (155, 55, 53, 223) |
| Lower-right interior | (222, 130) | (31, 57, 94, 223) |
| Top background | (25, 30) | (8, 16, 24, 255) |
| Bottom background | (270, 166) | (8, 16, 24, 255) |

An empty or stale capture, fence timeout, shader mismatch, or out-of-tolerance channel fails the run. Review the error and ownership counts in the summary. [E2 handoff record](STATUS.md)
