# E2-10 hillside and instanced cubes

Run from the engine Git root on an Apple Silicon or Windows x64 desktop. Use the native .NET SDK, the pinned [target shader cook](shader-cook.md) and the [E2-08 chair bundle](rigid-cook.md). The native collector clears SDL video and GPU overrides and requires Metal on macOS and Direct3D 12 on Windows. The desktop modes also accept `--shader-dir <target-directory>`. The preview and small probe accept `--chair-bundle <file>`.

## macOS arm64

```sh
dxc=artifacts/e2-03/toolchain/dxc-macos/MacOS/bin/dxc
spirv_cross=artifacts/e2-03/toolchain/spirv-cross-build/spirv-cross
python3 tools/Alpine.ShaderCook/cook.py --target osx-arm64 --dxc "$dxc" --spirv-cross "$spirv_cross"
python3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
python3 tools/Alpine.A03/run.py
python3 tools/Alpine.Hillside/run.py
```

## Windows x64

```powershell
$dxc = 'artifacts/e2-03/toolchain/dxc-windows/bin/x64/dxc.exe'
py -3 tools/Alpine.ShaderCook/cook.py --target win-x64 --dxc $dxc
py -3 tools/Alpine.RigidCook/cook.py content/fixtures/chair/chair.asset.json
dotnet restore Alpine.slnx --locked-mode
dotnet build Alpine.slnx --configuration Release --no-restore
py -3 tools/Alpine.A03/run.py
py -3 tools/Alpine.Hillside/run.py
```

## Preview and capture controls

Use `dotnet run --project src/Alpine.Desktop -c Release --no-build -- --hillside` for the preview. Focus the window to advance the existing 60 Hz simulation clock. The chair rotates one degree per tick, the cubes follow 96-tick loops, and the camera follows the 64-tick orbit below. Resize to change the letterboxed presentation size. Close the window or press Ctrl+C in the terminal to exit.

Use `--hillside-probe` in place of `--hillside` to capture the fixed sequence once. The collector runs that command twice and compares the seed, shader and bundle revisions, workload, observed regions and lossless pixels on the same host. Each native run retains its PNGs and summary under `artifacts/e2-10/hillside/<target>/<operation-id>/`. The two-run index and native logs are under `artifacts/e2-10/verification/small/<target>/<run-id>/`. Keep both evidence sets for E2-14.

## Scene and sample contract

The hillside uses seed `0xA17E10` and a 41 × 40 grid spaced 0.6 m apart. Grid X spans −12 to +12 m and Z spans −10.2 to +13.2 m. The seeded phase is `(seed % 1024) * 2π / 1024`. The height function returns meters.

```text
0.16(z + 2) + 0.88 sin(0.30x + phase) sin(0.31(z + 3))
+ 0.43 cos(0.48z − 0.25x + phase) + 1.15 exp(−(x − 5)²/26 − (z − 7)²/32)
```

Each cell yields two upward-wound triangles. Centered height differences at ±0.01 m give the smooth normals and tangents. UVs repeat every 2 m. The report records the mesh extrema, 1,640 vertices and 9,360 indices. The snow, actual cooked chair and cubes share the A03 directional sun and ambient RGB. The chair is scaled by 1.4 and spins about its authored parent at X = −2.6, Z = 1.1 m. The amber cube at X = 1.7, Z = −3.2 m provides a foreground reference.

Each fixed capture renders to a 960 × 544 BGRA8 UNORM target with the A03 material shader's sRGB output encoding and D32Float depth. The normalized PNG stores top-left RGBA8 sRGB. Each region is 3 × 3 pixels. The sky sample is exact, the three snow samples allow six codes per channel, and the two chair fabric, nine ID caps and foreground depth regions allow four. CPU projection determines the center of each patch from its world position. In the depth control, the cyan witness moves 2.2 m toward the camera along the same ray and covers the amber sample. In the regular views it sits 2.2 m behind the amber cube and is drawn last.

All small-scene views use orthographic projection and +Y up, with 0.25 m and 64 m near and far planes. The look-at center is (0.25, 2.45, 3) m. The front eye is (0.25, 7.1, −11) m and the high eye is (−1.6, 8.6, −11) m. The vertical spans are 9.5 m and 10.1 m. The orbit uses a horizontal radius of 14 m. At phase `2π * (tick % 64) / 64`, its yaw is `0.17 * sin(phase)` radians from −Z toward +X and its height above the center is `4.65 + 0.45 * sin(2 * phase)` m. It uses the front span.

| Marker | Tick | Camera and exercise |
|---|---:|---|
| `fixed-front` | 0 | Front eye, ascending IDs |
| `fixed-reordered` | 0 | Front eye, descending IDs, identical RGBA and PNG |
| `fixed-moving` | 16 | Front eye, descending IDs, all nine sampled positions move |
| `fixed-high` | 0 | High eye |
| `fixed-depth-control` | 0 | Front eye, cyan witness in front |
| `orbit-east` | 16 | Positive orbit yaw |
| `orbit-center` | 32 | Zero orbit yaw, descending IDs |
| `orbit-west` | 48 | Negative orbit yaw |

The cube IDs 00 through 08 carry red, cyan, violet, yellow, green, magenta, blue, orange and teal linear tints, respectively. Their phases and placements are keyed by ID. The tenth candidate, ID 09, remains outside the view. Packed records contain float4 translation plus positive uniform scale, and float4 tint. The first 32-byte record is offscreen poison. Each cap and side material range traverses the same visible stream in batches of 4, 4 and 1, at byte offsets 32, 160 and 288. SDL binds a byte offset on the per-instance vertex stream and submits indexed draws with `first_instance = 0`.

Each small marker expects 10 candidates, 9 visible props, 11 indexed draws including 6 instanced draws, 3,312 triangles, 3 pipeline binds including the first bind and 320 streamed upload bytes including the poison record. Static chair, snow and depth witnesses contribute to draw and triangle counts. The report records static mesh and texture staging separately from per-marker instance transfers. Counts exclude uniform pushes and the final presentation blit. Candidate visibility is conservative CPU frustum visibility for props. The fenced regions verify the resulting image and depth.

## Separate stress grid

After the small scene passes, use `python3 tools/Alpine.Hillside/run.py --stress` on macOS or `py -3 tools/Alpine.Hillside/run.py --stress` on Windows. Use the desktop `--hillside-stress` mode for an individual run. Evidence goes under `artifacts/e2-10/stress/` and `artifacts/e2-10/verification/stress/`.

The overhead camera views a 100 × 100 grid of cubes spaced 0.2 m apart from (0, 26, 0) m, looking at the origin with +Z up and a 21 m orthographic span. The 1,024 × 1,024 capture checks the caps at IDs 0, 1, 255, 256, 257, 511, 512, 8191, 8192, 9984 and 9999. Each material uses 40 draws, with 39 batches of 256 instances and a tail of 16. The workload is 10,000 visible transforms, 80 actual managed calls to SDL indexed draws, 120,000 triangles, one pipeline bind and 320,032 uploaded bytes. Treat these numbers as fixture and submission checks for this mode. Performance acceptance follows the native parity audit.

## Timing and ownership

The report records CPU command recording after drawable acquisition through the blit recording, explicit CPU fence waits per marker and per run, and CPU elapsed time from the end of recording until readback completion. The last measurement includes queueing, present, polling and CPU readback work. The pinned SDL GPU binding supplies no GPU timestamps, so `gpuMilliseconds` is null. Native validation availability is recorded separately from SDL GPU debug mode. Frame-resource peaks are owned handle counts, reported through each marker's fence and for the complete run. Timing, wait counts, presentation counts during upload and peak concurrency can vary with scheduling. The two-run comparison uses workload and image evidence.
