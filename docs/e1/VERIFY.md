# E1 verification

## Automated run

Open the engine Git root in a checkout with spaces in its path, such as `Alpine Engine`. Use the native .NET SDK on `PATH`. The current pin is stable 10.0.405 or a later stable 10.0.4xx patch. Run the same command in a macOS shell or Windows PowerShell.

```text
dotnet --version
dotnet run --project tools/Alpine.Verify --configuration Release
```

For a target-specific run, use the matching command. The verifier checks the OS and .NET process architectures at runtime and fails if they do not match the requested target. A supported OS must report the same native architecture for both.

```text
dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target osx-arm64
dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target win-x64
```

The runner stops at the first failure. A successful run exits 0. Failed subcommands propagate their nonzero exit codes. A timeout exits 124 and Ctrl+C exits 130. The runner bounds every child command, kills only the process it started and that process's descendants on timeout or cancellation, and bounds the cleanup wait. The SDK must be able to bootstrap the verifier before it can create a summary.

| Check | Expected observation |
|---|---|
| SDK and locked restore | The selected SDK matches `global.json`. Both the solution and package smoke tool restore using their checked-in NuGet locks. |
| Release build and tests | The solution and smoke tool build. VSTest produces TRX counters, executes at least one test, and exits 0. E1-07 supplied 51 tests. |
| Headless dependency boundary | Both dependency tests pass. They check the transitive build graph, built manifests, output and managed assembly references, including the absence of SDL and native load calls in Headless. |
| Independent package consumption | A fresh `Alpine.Core` archive is packed into temporary staging. The existing smoke tool generates and verifies its lock, restores an external `net10.0` consumer against a private feed and fresh cache, builds and runs it, and rejects four invalid lock or archive cases. |
| Replay | Three fresh Headless processes match the reference output and generated report bytes. The seed is 41 and the fixture commits 12 ticks, two events and one duplicate. The final state fingerprint is `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`. |
| Native diagnostics | Desktop `--diagnostics` loads packaged SDL 3.4.20 and reports `osx-arm64` or `win-x64` without initializing video. Other OS and process combinations report this check as skipped. |
| Interactive checks | Window launch, 100 lifecycle cycles and input diagnostics each report `skipped` with `manualOptInRequired`. |

Replay processes run from temporary storage with `DISPLAY` and `WAYLAND_DISPLAY` removed and both SDL video and audio driver variables set to unavailable values. They use `en-US`, `fr-FR` with `25,115,40` ms frames, and `ar-SA` with 1,290 ms frames. The verifier normalizes reference-file CRLFs to LF and compares all three outputs to that reference. The reference SHA-256 in the summary uses the normalized UTF-8 bytes.

Each run writes a new JSON file in ignored `artifacts/e1-verify/` with the overall result, SDK, runtime, architectures and individual `pass`, `fail` or `skipped` results. A check after an earlier failure reports `notReached`. The verifier retains test counts and fixed failure reasons in the summary. Temporary packages, raw command output and TRX logs stay out of the report. Keep build outputs and private diagnostic logs out of Git.

To verify a previously populated NuGet cache without reaching a feed, use the following. This remains a locked restore and disables remote package auditing for that run. Use the default mode for normal online validation.

```text
dotnet run --project tools/Alpine.Verify --configuration Release -- --offline-cache "<absolute package cache directory>"
```

## Interactive native desktop

Run after a passing Release build in a logged-in graphical session on physical Apple Silicon macOS or physical Windows x64. Start these commands one at a time. The verifier applies the same architecture check. Real macOS and Windows runs report SDL drivers `cocoa` and `windows` respectively.

```text
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop window
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop cycles
dotnet run --project tools/Alpine.Verify --configuration Release --no-build -- --desktop input
```

| Command | Operator action and expected observation |
|---|---|
| `window` | Confirm a visible, resizable Alpine Engine window. Resize, minimize, restore and close with the title-bar control. Repeat to prove reopen. Each run has a two-minute watchdog and expects one open and close, a normal window close or quit, and zero owned windows and video references. |
| `cycles` | Let all 100 create, pump and destroy cycles run. Each pumps for 250 ms. Expect exit 0 within three minutes and zero owned windows or video references at the end of every cycle. |
| `input` | Follow the [A02 desktop input checks](desktop-window.md#e1-09-manual-a02-checks) and close the window when done. A 12-minute watchdog bounds the session. Observe the live `inputSnapshot` and final `inputSummary`. A successful command confirms diagnostics and cleanup. Record physical input and sleep observations separately. |

Record visible behavior and display scales alongside the command results. An Intel Mac, an emulated process, a cross-published executable or a headless worker provides no Apple Silicon GUI evidence. Keep raw console diagnostics local and record missing operator observations as pending.

## Diagnose a failed run

Start with the failed check and its exit code in the summary. Run the matching command directly in a private terminal to see full diagnostics. The direct commands below omit the verifier's watchdog, so cancel them if they stall.

| Failure | Reproduction and remediation |
|---|---|
| SDK missing or mismatched | Run `dotnet --version` and `dotnet --info` from the Git root. Put the native SDK matching `global.json` on `PATH` and rerun. |
| Locked restore | Run `dotnet restore Alpine.slnx --locked-mode` and `dotnet restore tools/Alpine.PackageSmoke --locked-mode`. Check the package sources and cache. Review any intended dependency changes and regenerate locks separately before retrying. |
| Release build | Run `dotnet build Alpine.slnx --configuration Release --no-restore` and `dotnet build tools/Alpine.PackageSmoke --configuration Release --no-restore`. Fix the reported error. A clean source copy helps rule out stale build output. |
| VSTest failed or ran zero tests | Run the test command below. Ensure localhost is available for VSTest, MSTest can discover the test assembly, and the Release build contains tests. |
| Dependency or replay mismatch | Run the commands in the [replay guide](headless-replay.md). Check for a desktop/native dependency or changed fixture inputs and compare against the reviewed reference before updating it. |
| Package smoke failed | Follow the [package smoke guide](package-smoke.md). Ensure the system temporary directory is writable and outside the checkout. Verify that packing and the external consumer use the same selected SDK and that the fresh package matches its generated lock. |
| SDL probe or window failed | Run `dotnet run --project src/Alpine.Desktop --configuration Release --no-build -- --diagnostics`. Verify the native process architecture and packaged SDL. On Windows check the Visual C++ v14 x64 Redistributable. For GUI runs use the physical graphical desktop and clear any SDL video driver override from the shell. |
| Timeout or interrupted run | Inspect the failed check. Ensure feed access for restore, localhost for tests and a logged-in desktop for interactive checks. Complete the interaction within the watchdog or rerun the specific check. |

```text
dotnet test Alpine.slnx --configuration Release --no-build --logger trx --results-directory artifacts/e1-test-diagnostics -- RunConfiguration.TreatNoTestsAsError=true
```

For a targeted headless dependency diagnosis, use the same Release build.

```text
dotnet test Alpine.slnx --configuration Release --no-build --filter FullyQualifiedName~DependencyTests
```

## Match the implementation on both machines

1. Use the same reviewed Git revision in two clean, independent checkouts. Once that revision is available locally on each machine, use `git switch --detach <reviewed-sha>` in each verification checkout. Confirm with `git rev-parse HEAD` and `git status --porcelain`. A clean checkout has no porcelain output. Use the same exact SDK patch on both for the parity run.
2. If the reviewed work is still uncommitted, transfer the same reviewed source snapshot, including added files, against the same base revision. Record the dirty state and fingerprint the reviewed implementation inputs as directed by E1-09. Normalize text line endings and exclude build outputs, machine data and evidence files.
3. Run the matching `--require-target` command, then the three desktop checks. Compare the replay fingerprint and normalized reference SHA-256 across the two summaries.
4. Record machine evidence separately in `docs/e1/evidence/osx-arm64.md` and `docs/e1/evidence/win-x64.md`. Include revision, dirty state, SDK/runtime/SDL versions, physical and process architectures, OS, memory, GPU, display resolution and scale, and power mode. Include A01 launch/close/reopen, the 100-cycle ownership result, and A02 coordinates, resize/minimize/restore, focus/input cancellation, text/scroll and real sleep/resume. Leave any unobserved evidence pending. Omit machine and user identifiers, full local paths, private environment values and raw logs.

## GitHub Actions

Run [E1 Windows x64 verification](../../.github/workflows/e1-windows-x64.yml) manually from the Actions tab. It also runs on pull requests into `main` that change the workflow. It uses the SDK version pinned in `global.json` and runs the same target-specific verifier in a checkout named `Alpine Engine`. Download the `e1-verification-win-x64` artifact for the redacted summary.

GitHub lists `windows-2025` as x64 for standard hosted runners. The verifier checks the actual OS and process architectures. This workflow supplies automated evidence. Record A01 and A02 on a physical desktop as described above. [GitHub-hosted runner specifications](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)
