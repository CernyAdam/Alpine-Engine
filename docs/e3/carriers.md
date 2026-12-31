# E3-11 hillside carrier sample

Run from the engine Git root after the [locked Release build](STATUS.md#recording-a-run). The native modes use the [E2 target shader cook](../e2/shader-cook.md) and [cooked chair](../e2/rigid-cook.md). Desktop accepts `--shader-dir <target-directory>` and `--chair-bundle <file>`.

```sh
dotnet run --project src/Alpine.Headless -c Release --no-build -- --carriers
dotnet run --project src/Alpine.Headless -c Release --no-build -- --carriers --checkpoint artifacts/e3-11/headless-mid-ride.alpine
dotnet run --project src/Alpine.Desktop -c Release --no-build -- --carriers
python3 tools/Alpine.Carriers/run.py
```

The Headless modes print their reports as JSON. Set up any requested checkpoint's parent directory before launching. Desktop preview advances at four committed ticks per second while the window clock runs. Close the window or press Ctrl+C to exit. Use `--carriers-probe` for one bounded run with fenced PNG readbacks. The Python collector runs both Headless modes and the Desktop probe. On Windows, use `py -3` for the collector. It requires Metal on Apple Silicon and Direct3D 12 on Windows x64, and records the actual driver and comparison under `artifacts/e3-11/`.

## Fixture version 1

The sample uses seed 41011 and three chairs with persistent IDs ending in 1. The first GUID field identifies carriers 1, 2 and 3 and riders 101 through 104. Carrier state uses integer path distance in meters. On a moving tick, advance each distance by one, wrapping at 24 m. The distances at tick 1 are 0, 8 and 16 m. All three chairs keep a fixed upright orientation and a scale of 0.8. Their origins follow a level loop at Y = 2.4 m.

| Distance `d` in meters | X | Z |
|---|---:|---:|
| 0 through 7 | `d - 4` | 0 |
| 8 through 11 | 4 | `d - 8` |
| 12 through 19 | `16 - d` | 4 |
| 20 through 23 | −4 | `24 - d` |

The ingress commands stop travel before allocation on ticks 6 through 9 and reopen it at tick 10. A moving carrier reaching distance 0 alights its rider, boards the first eligible queued rider if present and records a numbered departure. Queue order is arrival tick followed by persistent ID. Riders 101 and 102 arrive on tick 1, rider 103 on tick 5 and rider 104 on tick 7. Each arrival contributes 21 credits to the rider ledger, and each boarding moves 7 credits to the station. The allocation phase commits in persistent ID order. The expected departure ticks are 1, 13, 21 and 29. At tick 29 carrier 1 alights rider 101 and boards rider 104.

The [managed sample](../../samples/Carriers/) runs in both entry points. Publication copies carrier distance and rider identity into immutable completed tick views. The extractor pairs adjacent samples by persistent carrier ID within a revision. It uses the newest assignment, places births at the newest carrier pose, and omits removals. A missing adjacent tick or a revision change uses the latest pose. Every occupied Grip follows the displayed carrier transform, including a rider who just boarded. Interpolation only affects the display. The cooked chair's common Body transform is applied to the mesh once, then the E2 instance stream supplies the uniform scale and translation. The cooked Grip composes with the same Body and instance transform. Desktop uses E2's terrain, front and high cameras, material light, per-material indexed batches and frame fences.

## Fixed captures

Origin positions are listed for carriers 1, 2 and 3 as X/Z pairs in meters. All captures use the E2 front camera except the two labeled high. The approach blend uses a display fraction of 0.5 between ticks 3 and 4.

| Marker | Tick | Origin X/Z pairs | Exercise |
|---|---:|---|---|
| `departure` | 1 | (−4, 0), (4, 0), (0, 4) | Rider 101 boards carrier 1 |
| `approach-blend` | 4 | (−1.5, 0), (4, 2.5), (−2.5, 4) | Adjacent-sample interpolation |
| `midpoint` | 5 | (0, 0), (4, 4), (−4, 4) | Midpoint of first span |
| `stop-start` | 6 | (0, 0), (4, 4), (−4, 4) | Stopped pose and occupied Grip |
| `stop-hold` | 9 | (0, 0), (4, 4), (−4, 4) | Same pixels after a separate 750 ms clock pause at tick 6 |
| `resumed` | 10 | (1, 0), (3, 4), (−4, 3) | Committed movement resumes |
| `save-mid-ride` | 11 | (2, 0), (2, 4), (−4, 2) | Checkpoint with rider 101 aboard |
| `after-reload` | 12 | (3, 0), (1, 4), (−4, 1) | High camera after resize and reload with a 64 KiB layout and reversed entity slots |
| `next-dispatch` | 13 | (4, 0), (0, 4), (−4, 0) | Carrier 3 takes rider 102 |
| `loop-midpoint` | 17 | (4, 4), (−4, 4), (0, 0) | High camera and the slow reader takes its lease |
| `third-dispatch` | 22 | (−1, 4), (−3, 0), (4, 1) | Carrier 2 assigned rider 103 at tick 21 while the latest published view was still tick 18 |
| `before-wrap` | 28 | (−4, 1), (3, 0), (1, 4) | Carrier 1 approaches the station |
| `wraparound` | 29 | (−4, 0), (4, 0), (0, 4) | Carrier 1 alights rider 101 and boards rider 104 |

At tick 11 the checkpoint stores the carrier ECS components, queue cursor, closure state, next departure sequence, journal and clock through the E3-10 format. The replay changes the chunk budget from 16 to 64 KiB and reverses the slot order from `[0, 1, 2]` to `[2, 1, 0]`. The prior session's view stays readable while its lease is held. During travel, a lease taken at tick 17 prevents publication at ticks 19 through 21. The native run also blocks the window thread for at least 100 ms in this exercise. Tick 21 still commits departure 3. Tick 22 snaps to its committed pose after the reader releases. Closing keeps a completed view and a fenced readback outstanding across the start of teardown. The report records their retirement after shutdown.

The independent world-space oracle uses the tabulated origins and E2's authored rest positions for Body and Grip. Position, Body and occupied Grip translations each allow 0.00001 m Euclidean error. Every 960 × 544 native capture samples three identity-tinted fabric swatches and projects each occupied Grip into an independent image-space reference. Fabric allows four code values per channel. The magenta Grip centroid allows 0.85 px, and the total matching pixel count must be explained by the expected sockets. The three stopped captures must have identical normalized pixels. Each marker checks 4 indexed draws including 3 instanced draws, 3 pipeline binds, and 3,302 to 3,306 triangles. The streamed instance data is 128 to 192 bytes as occupancy rises from one to three.

The live sample shares the committed-view ring and the persistent identity conventions with the scene activation work. The sample's authored path and queue live in code. The scene-document and activation cases retain their separate fixtures in the full managed baseline. The E2 A03, hillside and stress collectors still exercise their original thresholds and workloads.
