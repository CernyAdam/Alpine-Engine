# E3 · ECS and scenes prompts

Open the Alpine Engine Git root in Codex. Use the offline [prompt deck](../E3-prompts.html) or paste one short instruction below into a project thread. Each instruction loads its full task from this checkout.

## Execution

1. Review the [E1 handoff](../e1/STATUS.md) and [E2 handoff](../e2/STATUS.md). Check the actual implementation before starting. The CPU tasks can proceed with a working foundation. E3-11 needs the E2 chair and hillside for its desktop demonstration.
2. Run E3-01 through E3-13 in order in the same working tree. Review each diff, test results and [handoff record](STATUS.md). You control commits. Log missing prerequisites and revisit blocked tasks when their inputs are ready.
3. Run E3-14 on Apple Silicon macOS and Windows x64 using the same trial inputs. Bring both reports and their supporting data to E3-15. Compare the owned store with Arch, record the decision and retain one production implementation.
4. Run E3-16 on both desktops using matching final inputs and the same portable checkpoint. Keep these reports separate from the earlier storage measurements. Run E3-17 even if evidence is missing. The audit records gaps and requires both targets and the earlier milestones to pass for Ready.

The [SDK scenario](../engine/01-sdk.md), [ECS and time](../engine/03-ecs.md), [scene contracts](../engine/04-scenes.md), [A06–A08](../engine/14-quality.md) and [roadmap](../engine/15-roadmap.md) define the scope. The synthetic day and moving carriers are engine fixtures. The visual editor starts in E4.

## Copy one instruction at a time

### [E3-01 · Define world identity and component schemas](prompts/01-contracts.md)

Separate local handles from persistent IDs and register stable component schemas.

```text
Read docs/e3/prompts/01-contracts.md and execute E3-01 in this repository. Follow its verification and handoff instructions.
```

### [E3-02 · Store entities in chunks and reject stale handles](prompts/02-storage.md)

Recycle a slot and prove that the expired handle cannot change its new occupant (A06).

```text
Read docs/e3/prompts/02-storage.md and execute E3-02 in this repository. Follow its verification and handoff instructions.
```

### [E3-03 · Cache queries and defer structural changes](prompts/03-queries.md)

Cache archetype matches and apply structural commands after readers finish.

```text
Read docs/e3/prompts/03-queries.md and execute E3-03 in this repository. Follow its verification and handoff instructions.
```

### [E3-04 · Drive a world session from fixed ticks](prompts/04-ticks.md)

Carry fractional time through frames and handle command retries, pauses and overload.

```text
Read docs/e3/prompts/04-ticks.md and execute E3-04 in this repository. Follow its verification and handoff instructions.
```

### [E3-05 · Schedule six phases and publish immutable views](prompts/05-scheduler.md)

Order six phases, run independent jobs and publish completed views safely.

```text
Read docs/e3/prompts/05-scheduler.md and execute E3-05 in this repository. Follow its verification and handoff instructions.
```

### [E3-06 · Route requests on a revisioned synthetic graph](prompts/06-graph.md)

Resolve tied routes and reject stale paths when a connection closes.

```text
Read docs/e3/prompts/06-graph.md and execute E3-06 in this repository. Follow its verification and handoff instructions.
```

### [E3-07 · Allocate the last seat and replay a full day](prompts/07-day.md)

Compare party order, seat winners, dispatch IDs and currency across worker counts (A07).

```text
Read docs/e3/prompts/07-day.md and execute E3-07 in this repository. Follow its verification and handoff instructions.
```

### [E3-08 · Round-trip scene IDs and component fields](prompts/08-scenes.md)

Preserve stable references and unknown component data through scene edits.

```text
Read docs/e3/prompts/08-scenes.md and execute E3-08 in this repository. Follow its verification and handoff instructions.
```

### [E3-09 · Activate a scene and preserve its hierarchy](prompts/09-activation.md)

Resolve instances, update transforms and keep the previous scene on a failed load.

```text
Read docs/e3/prompts/09-activation.md and execute E3-09 in this repository. Follow its verification and handoff instructions.
```

### [E3-10 · Reload a checkpoint into a different chunk layout](prompts/10-checkpoint.md)

Restore at tick 11 with a different chunk layout and compare the continuation (A08).

```text
Read docs/e3/prompts/10-checkpoint.md and execute E3-10 in this repository. Follow its verification and handoff instructions.
```

### [E3-11 · Move carriers across the E2 hillside](prompts/11-carriers.md)

Compare the moving chairs on the E2 hillside with the same headless simulation.

```text
Read docs/e3/prompts/11-carriers.md and execute E3-11 in this repository. Follow its verification and handoff instructions.
```

### [E3-12 · Compare the owned store with Arch](prompts/12-trial.md)

Exercise Arch and three owned chunk budgets on identical seeded workloads.

```text
Read docs/e3/prompts/12-trial.md and execute E3-12 in this repository. Follow its verification and handoff instructions.
```

### [E3-13 · Automate replay, reload and benchmark checks](prompts/13-verification.md)

Automate display-free checks and separate the full trial and native desktop runs.

```text
Read docs/e3/prompts/13-verification.md and execute E3-13 in this repository. Follow its verification and handoff instructions.
```

### [E3-14 · Measure both stores on this computer](prompts/14-measure.md)

Measure both stores on each target before making the storage decision.

```text
Read docs/e3/prompts/14-measure.md and execute E3-14 in this repository. Follow its verification and handoff instructions.
```

### [E3-15 · Choose one production ECS store](prompts/15-decision.md)

Apply the full-day and memory criteria, document the choice and retain one store.

```text
Read docs/e3/prompts/15-decision.md and execute E3-15 in this repository. Follow its verification and handoff instructions.
```

### [E3-16 · Verify the selected store and moving carriers](prompts/16-platform.md)

Run A06–A08 and the carrier scene with the selected store on both desktops.

```text
Read docs/e3/prompts/16-platform.md and execute E3-16 in this repository. Follow its verification and handoff instructions.
```

### [E3-17 · Audit determinism, persistence and E3 readiness](prompts/17-audit.md)

Review the decision, compare native results and record the E3 verdict.

```text
Read docs/e3/prompts/17-audit.md and execute E3-17 in this repository. Follow its verification and handoff instructions.
```
