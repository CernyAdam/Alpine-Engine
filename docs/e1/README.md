# E1 · Foundation prompts

Open this repository at the level containing the root README and .git in Codex. The local [prompt deck](../E1-prompts.html) has a copy button for every step. You can also paste one of the short instructions below into a fresh Codex thread in this project. They point at full instructions inside the checkout.

## Execution

1. Start with E1-01. Run tasks sequentially in the same working tree. A fresh thread per prompt is fine. Review the diff, actual test results and [STATUS.md](STATUS.md) before continuing. These prompts leave Git commits under your control.
2. If a task is blocked, fix its prerequisite and rerun that task. If you have already made progress, ask Codex to resume from the handoff record and preserve working code. Do not start a parallel second copy of the same step.
3. After E1-08 make the reviewed implementation available in both checkouts. Run E1-09 once natively on each platform. Collect both reports under docs/e1/evidence/ in the checkout used for E1-10 and reconcile the two E1-09 rows. Keep this folder free of host identifiers and private logs.
4. Run E1-10 even if a host is unavailable to get a precise gap report. The native evidence must be complete before declaring the milestone ready. See [A01 and A02](../engine/14-quality.md) and [the roadmap](../engine/15-roadmap.md).

E1 ends with a working native window and a tested headless host. Graphics initialization, shader compilation, a first triangle and 3D rendering belong to E2. The independent package smoke test stands in for game-side adoption during this engine milestone.

## Copy one instruction at a time

### [E1-01 · Bootstrap the .NET workspace](prompts/01-toolchain.md)

Check .NET 10 and create the smallest buildable solution.

```text
Read docs/e1/prompts/01-toolchain.md and execute E1-01 in this repository. Follow its verification and handoff instructions.
```

### [E1-02 · Prove independent package consumption](prompts/02-package.md)

Prove a separate project can use a pinned local package.

```text
Read docs/e1/prompts/02-package.md and execute E1-02 in this repository. Follow its verification and handoff instructions.
```

### [E1-03 · Implement lifecycle, clocks and diagnostics](prompts/03-runtime.md)

Own startup, shutdown, pause behavior and structured logs.

```text
Read docs/e1/prompts/03-runtime.md and execute E1-03 in this repository. Follow its verification and handoff instructions.
```

### [E1-04 · Build the headless replay scaffold](prompts/04-headless.md)

Replay a fixture without opening a window or loading SDL.

```text
Read docs/e1/prompts/04-headless.md and execute E1-04 in this repository. Follow its verification and handoff instructions.
```

### [E1-05 · Isolate SDL3 and verify native loading](prompts/05-binding.md)

Verify a native SDL3 pair and keep it behind one adapter.

```text
Read docs/e1/prompts/05-binding.md and execute E1-05 in this repository. Follow its verification and handoff instructions.
```

### [E1-06 · Launch and retire a native window](prompts/06-window.md)

Open, resize and close a desktop window reliably.

```text
Read docs/e1/prompts/06-window.md and execute E1-06 in this repository. Follow its verification and handoff instructions.
```

### [E1-07 · Handle input, high DPI and suspension](prompts/07-input.md)

Handle high DPI, focus changes and clock discontinuities.

```text
Read docs/e1/prompts/07-input.md and execute E1-07 in this repository. Follow its verification and handoff instructions.
```

### [E1-08 · Automate the foundation checks](prompts/08-automation.md)

Run the checks together and document them for both targets.

```text
Read docs/e1/prompts/08-automation.md and execute E1-08 in this repository. Follow its verification and handoff instructions.
```

### [E1-09 · Collect native evidence on this computer](prompts/09-platform.md)

Repeat on Mac and Windows with identical implementation inputs.

```text
Read docs/e1/prompts/09-platform.md and execute E1-09 in this repository. Follow its verification and handoff instructions.
```

### [E1-10 · Audit the foundation and decide readiness](prompts/10-audit.md)

Review both native reports and issue a readiness verdict.

```text
Read docs/e1/prompts/10-audit.md and execute E1-10 in this repository. Follow its verification and handoff instructions.
```
