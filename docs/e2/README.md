# E2 · Graphics prompts

Open the Alpine Engine Git root in Codex. Use the offline [prompt deck](../E2-prompts.html) or paste a short instruction below into a project thread. Each instruction loads its full task from this checkout.

## Execution

1. Review the [E1 handoff](../e1/STATUS.md) and [foundation audit prompt](../e1/prompts/10-audit.md). Check shutdown, diagnostics and the display-free replay before GPU work. Track missing native evidence separately. E2 sign-off requires a ready foundation.
2. Run E2-01 through E2-13 in order in the same working tree. Review each diff, actual checks and [handoff record](STATUS.md) before continuing. Resume a blocked step from its log. You control commits. Try the triangle on both drivers early to catch shader or layout problems.
3. Run E2-14 on each physical desktop with matching reviewed inputs. Keep each report with its own captures and summaries. Bring both reports and access to their artifacts to the audit checkout. Keep private logs and build outputs out of Git.
4. Run E2-15 even if one host is missing. The audit identifies gaps and records the SDL decision. Both native clean builds, captures, readbacks and ownership reports are required for Ready.

The [graphics plan](../engine/06-render.md), [A03–A05](../engine/14-quality.md) and [roadmap](../engine/15-roadmap.md) define the scope. E2 ends with a lit hillside, a rotating textured chair and moving instances. ECS storage, editor tools, world streaming and advanced effects come later.

## Copy one instruction at a time

### [E2-01 · Probe the GPU and claim the desktop window](prompts/01-device.md)

Check the E1 handoff and identify the actual GPU driver and swapchain format.

```text
Read docs/e2/prompts/01-device.md and execute E2-01 in this repository. Follow its verification and handoff instructions.
```

### [E2-02 · Present a clear frame and retire it safely](prompts/02-present.md)

Present clear frames, resize and retire resources after fence completion.

```text
Read docs/e2/prompts/02-present.md and execute E2-02 in this repository. Follow its verification and handoff instructions.
```

### [E2-03 · Cook and reflect HLSL for both targets](prompts/03-shaders.md)

Compile HLSL offline and compare reflected bindings with the declared layout.

```text
Read docs/e2/prompts/03-shaders.md and execute E2-03 in this repository. Follow its verification and handoff instructions.
```

### [E2-04 · Draw a triangle and verify GPU readback](prompts/04-triangle.md)

Draw a triangle and compare known pixels after GPU completion.

```text
Read docs/e2/prompts/04-triangle.md and execute E2-04 in this repository. Follow its verification and handoff instructions.
```

### [E2-05 · Keep the live pipeline on shader failure](prompts/05-reload.md)

Prove a rejected shader leaves the previous pipeline drawing correctly (A04).

```text
Read docs/e2/prompts/05-reload.md and execute E2-05 in this repository. Follow its verification and handoff instructions.
```

### [E2-06 · Project, pick and depth-test an indexed cube](prompts/06-cube.md)

Compare CPU projection, picking and GPU results for three known points.

```text
Read docs/e2/prompts/06-cube.md and execute E2-06 in this repository. Follow its verification and handoff instructions.
```

### [E2-07 · Check texture orientation and light a material sphere](prompts/07-materials.md)

Use a textured sphere and color swatches to check UVs, lighting and alpha.

```text
Read docs/e2/prompts/07-materials.md and execute E2-07 in this repository. Follow its verification and handoff instructions.
```

### [E2-08 · Cook a validated rigid GLB chair fixture](prompts/08-glb.md)

Cook an original rigid chair with known bounds, material slots and an anchor.

```text
Read docs/e2/prompts/08-glb.md and execute E2-08 in this repository. Follow its verification and handoff instructions.
```

### [E2-09 · Rotate a textured chair and verify its mirror](prompts/09-chair.md)

Check the cube, sphere and rotating chair against fixed references (A03).

```text
Read docs/e2/prompts/09-chair.md and execute E2-09 in this repository. Follow its verification and handoff instructions.
```

### [E2-10 · Light a hillside and batch moving instances](prompts/10-hillside.md)

Render a lit slope with moving instances and record the actual draw count.

```text
Read docs/e2/prompts/10-hillside.md and execute E2-10 in this repository. Follow its verification and handoff instructions.
```

### [E2-11 · Close during upload and recreate the device](prompts/11-recovery.md)

Close during upload and recover from simulated loss without stale submissions (A05).

```text
Read docs/e2/prompts/11-recovery.md and execute E2-11 in this repository. Follow its verification and handoff instructions.
```

### [E2-12 · Package both hosts and rehearse a clean launch](prompts/12-package.md)

Launch the standalone player and headless replay outside the checkout.

```text
Read docs/e2/prompts/12-package.md and execute E2-12 in this repository. Follow its verification and handoff instructions.
```

### [E2-13 · Automate graphics verification and evidence collection](prompts/13-automation.md)

Separate display-free checks from native GPU runs and retain reproducible results.

```text
Read docs/e2/prompts/13-automation.md and execute E2-13 in this repository. Follow its verification and handoff instructions.
```

### [E2-14 · Capture native graphics evidence on this computer](prompts/14-platform.md)

Run once on macOS arm64 with Metal and once on Windows x64 with Direct3D 12.

```text
Read docs/e2/prompts/14-platform.md and execute E2-14 in this repository. Follow its verification and handoff instructions.
```

### [E2-15 · Audit graphics parity and decide E2 readiness](prompts/15-audit.md)

Compare both reports, review the SDL choice and issue the graphics verdict.

```text
Read docs/e2/prompts/15-audit.md and execute E2-15 in this repository. Follow its verification and handoff instructions.
```
