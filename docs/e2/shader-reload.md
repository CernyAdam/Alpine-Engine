# A04 shader replacement fixture

Use `--triangle-reload` on an Apple Silicon macOS or physical Windows x64 desktop in a logged-in graphical session. Clear SDL GPU and video driver overrides. This is an opt-in development exercise for the triangle renderer. The player reads the prepared shader sets and a recorded cooker diagnostic. Shader compilation runs offline during fixture preparation. [Shader tool setup](shader-cook.md#install-and-cook)

## Prepare the target inputs

Run from the Git root with Python 3.11 or newer and the pinned DXC on `PATH`. The macOS target also needs the pinned SPIRV-Cross. Pass `--dxc` and `--spirv-cross` if the tools are installed elsewhere.

```text
python3 tools/Alpine.ShaderCook/prepare_reload.py --target osx-arm64
python3 tools/Alpine.ShaderCook/prepare_reload.py --target win-x64
```

Prepare the target you intend to run. The script prints the fixture directory on its final line. It copies the repository's shader tree into isolated staging and cooks a baseline. It changes the staged `TriangleColor` register from `b0` to `b1` and asks the production cooker to build it. Preparation requires the compiler reflection to identify slot 1 and verifies that the refusal preserves the baseline pointer and every installed payload. The report in `rejected.json` includes the reflection layer, HLSL location, stage, entry point and both slots. The script then cooks a compatible fragment shader that exchanges red and blue in the output and checks the same material layout.

## Run and compare

```text
dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --triangle-reload <fixture-directory>
```

For a published Desktop app, copy the complete fixture directory alongside the package and pass it to the app with `--triangle-reload <fixture-directory>`. Run in a writable working directory. The fixture contains `before/`, `accepted/` and `rejected.json`. The two shader directories contain the target's cooked payloads and manifests. The run writes `summary.json` and three PNG captures under `artifacts/e2-05/<operation-id>/` relative to its working directory.

Expect exit 0 and a `triangleSummary` with `passed: true`. Confirm `metal` or `direct3d12` for the target. The original and rejected captures must use the same device generation, pipeline identity and complete pixel bytes. The rejection reports fragment entry `TrianglePS` at `triangle.hlsl:3:34`, with `TriangleColor` expected at slot 0 and observed at slot 1. The accepted capture uses a new pipeline on the same device, with these linear RGBA samples within two byte values per channel.

| Sample | Before and rejected | Accepted |
|---|---|---|
| Upper interior | `(36, 135, 54, 223)` | `(54, 135, 36, 223)` |
| Lower-left interior | `(155, 55, 53, 223)` | `(53, 55, 155, 223)` |
| Lower-right interior | `(31, 57, 94, 223)` | `(94, 57, 31, 223)` |
| Each background sample | `(8, 16, 24, 255)` | `(8, 16, 24, 255)` |

Check the cache totals and `retirements` in the summary. Expect two successful pipeline creations and two retirements, with zero live cache entries and zero outstanding owners at exit. The old pipeline's last referencing frame should be the rejected capture's frame on an uninterrupted surface. Each draw holds its own reference until its frame fence completes. The managed tests cover cache hits, all key fields, a staged manifest with a changed slot, a failed candidate device allocation and delayed retirement.
