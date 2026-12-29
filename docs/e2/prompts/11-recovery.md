# E2-11 · Close during upload and recreate the device

Work in the existing Alpine Engine Git root. Execute E2-11 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-10 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the device removal and ownership rules in docs/engine/02-host.md, frame lifetime in docs/engine/06-render.md and A05 in docs/engine/14-quality.md. Use the textured showcase and current device ledger.

1. Add deterministic, opt-in fault injection at a controlled upload boundary. Exercise normal close during an outstanding upload separately from simulated device loss and recovery. Trace the upload, command buffer, fence state and device generation at injection. Distinguish queued CPU work from submitted GPU work. Never force an OS driver reset.
2. On close, stop new work, settle valid submissions under SDL's lifetime rules, release in dependency order and exit without reopening. On loss, invalidate the old generation, discard stale completions and prevent old handles from reaching native submission. Avoid waiting indefinitely for a lost device. Preserve CPU content and camera state.
3. Attempt one ordered recreation on the owner thread. Recheck backend and formats, rebuild resources from known cooked inputs and verify a fresh frame against the original samples. If recreation fails, give a restart diagnostic, exit nonzero and leave Headless usable. No retry loop.
4. Report per-generation acquired, retired, invalidated and outstanding resources by type, rejected stale uses, actual invalid submissions and shutdown time. Account separately for objects retired by device teardown. Never zero the ledger to simulate release.

Use fakes to delay uploads, deliver stale completions after slot reuse, fail recreation and repeat shutdown. Run the bounded close and recovery scenarios with native resources where available. Require zero invalid submissions, no outstanding owners and a correct post-recovery readback. Record what was simulated and what the GPU actually completed. If the intended overlap was missed, mark the case unobserved and rerun with a controlled barrier.

Run the baseline in docs/e2/STATUS.md, update the E2-11 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
