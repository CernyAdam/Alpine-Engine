# Large worlds and terrain

The engine must handle a tabletop scene and a 32.768 km square region with the same coordinate rules. A skier can cross a tile boundary at speed while the camera, physical contacts, signs and shadows stay aligned. A distant business continues operating when its meshes unload.

## Coordinates and ownership

Use a right-handed local frame in meters. SkiGame projects geographic coordinates to a metric east/north grid and maps them to world X = east, Y = elevation, Z = −north. Keep the datum, offsets and inverse transform with the map. Engine geometry accepts metric data only. Authoritative positions stay in doubles or an integer tile plus a local offset. Compute camera-relative positions in double precision before converting to floats.

For cell width L and world coordinate x, tile index is floor(x/L) and local x is x minus tile index times L. Use floor division for negatives. Half-open intervals assign x = 512 to tile 1 at local 0, and x = −0.01 to tile −1 at local 511.99. Store an explicit outer-boundary rule for the final sample. Validate the four corners, ±512 m and ±16,384 m, with origin shifts both directions.

| Quantity | Worked regional example |
|---|---|
| Side and area | 32,768 m each side. About 1,074 km². |
| Stream tiles | 512 m each side. 64 × 64 gives 4,096 tiles. |
| Height samples | 2 m spacing gives 256 intervals and 257 samples per tile edge including the neighbor boundary. |
| Full unique grid | 16,385² samples. At two bytes per sample this is about 512 MiB before masks or mesh data. |
| Local window | A 5 × 5 tile CPU window costs about 3.15 MiB in raw 16-bit heights including duplicated borders. It excludes collision, vegetation, mesh and textures. |
| Coarse overview | A resident 32 m grid has 1,025² samples, about 2 MiB raw. Keep conservative min/max bounds and error metadata separately. |

Quantize to a shared map-wide vertical scale and offset when 16 bits meet the declared error tolerance. For 4,000 m relief one increment is about 6.1 cm. Use high-precision local edits, stable foundation anchors and explicit structure meshes where finer detail matters. Never rescale each tile independently without guaranteeing identical border reconstruction. Evaluate a common border normal from a one-sample neighbor halo.

## Streaming state machine

```text
Unloaded → Requested → Reading → Decoded → CPU ready
                                            ├→ Collision ready
                                            └→ Upload pending → View ready
All required consumers released → Retiring → Unloaded
Any job may return Failed or Obsolete with a revision and a reason
```

Every request includes world, tile, desired resolution, content revision, priority, cancellation token and deadline. Merge matching requests. Permit different resolution requests for overview and nearby play. A completed worker publishes only if the tile generation and required dependencies still match. Retire a stale buffer after the last user has finished. A distant inspector can pin one CPU page without loading its entire visual neighborhood.

Order work by imminent collision, edited ground, active vehicle path, visible near detail, visible distant detail, then prefetch. Use separate CPU decode, transfer and GPU residency budgets. Track evictions and churn. Start with a two-ring hysteresis policy so oscillating at a border avoids repeat imports. A camera teleport cancels low-priority visual work and requests overview data immediately. It never relocates the live skier or invalidates their collision ring.

Choose prefetch distance from maximum speed × measured high-percentile load latency, plus braking margin and one patch of safety. At 35 m/s and 0.8 seconds latency this contributes 28 m before margins. If required geometry misses the deadline, hold the local controller at the last valid position and show a loading indicator. Do not let a camera cut conceal a fall through missing geometry.

## Mesh and collision agreement

Use a hierarchy of regularly sampled patches with precomputed geometric error. Refine when projected error exceeds the target, coarsen at a lower threshold. Constrain adjacent visible detail levels to one step. Use shared edge index patterns or matched border samples to eliminate cracks. Skirts may hide distant seams but must never become collision. Choose the same cell diagonal for collision, height queries and near visual triangles. On bridges and tunnels, evaluate explicit surface layers and a layer ID. A height field alone cannot represent multiple heights along the same vertical line.

A render view may have its own relative origin. Physics uses a shared local origin near the active controller. At a fixed boundary, shift bodies, joints, contact-query origins and interpolation history by the same delta. Retain world-space positions for controllers, routes, sounds and emitters. Rebuild spatial acceleration data as needed. Exercise multiple views on opposite sides of the world without forcing the physical origin to follow the secondary camera.

## Terrain edit transaction

1. Begin a revisioned draft with affected bounds, falloff, strength, brush seed and owner. Sample immutable committed terrain. Keep a sparse before-image of affected samples.
2. Preview from an overlay. Expand the affected bounds to include neighbor normals, intersecting spline spans, roads, masks and dependency zones. In game mode request a cost and return-route check from the project.
3. On commit, validate the revision set and collect every dependent change. Rebuild CPU surfaces, near visual patches and collision candidates in staging. Reconcile cross-border samples with the designated owner.
4. Publish one revision only when required collision and near visual changes are ready. Keep the previous state alive through the handoff. Delay an unsafe update or abort it without partially charging the player. A later far-LOD rebuild may follow with conservative bounds.
5. In the editor, reverse the edit using the recorded sample delta and dependency set. In a game session, use project-specific refund and salvage rules. Coalesce each pointer stroke into one command.

## Reusable curves

Store editable knots, tangents, widths and explicit break points. Bake a double-precision arc-length lookup table by adaptive subdivision using chord and tangent error limits. A vehicle uses traveled distance, not raw curve parameter. Provide stable position, tangent, frame, closest-point query and distance-to-parameter conversion. Handle duplicate knots, zero-length spans, near-vertical tangents and reversals. Construct continuous orientation by transporting the prior normal, with author-controlled roll.

The engine supplies ribbons, extrusions, frames and conservative swept envelopes. The game implements rope sag, tower options, signed grade, service speeds and passenger schedules. A 7.2-second departure interval must retain its meaning when visual subdivision changes. Compare the CPU path at 1 m intervals with visual attachments and the authored endpoint anchors.
