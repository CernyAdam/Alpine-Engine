# E1-09 Windows x64 hosted automation evidence

Run date: 2026-12-29. Hosted automation: **Passed**. Physical desktop gate: **Blocked**.

## Source and environment

| Item | Observed |
|---|---|
| Run | GitHub Actions run `52597721464`, job `162755295394`, triggered by pull request `#1`. The job reported success and uploaded the `e1-verification-win-x64` summary. |
| Source | PR head `892e5448b8f16d1b951d8f1dc0d1bf66205c4cea`, base `6095578593a1e8ac2e35a3e35477eba799b2e489`, and PR merge checkout `1fbb85b693d6e0674596a16993c61f6d6d7ed410`. Engine sources, solution and project settings, locks, verifier, tests, and replay fixture match the reviewed macOS implementation at `08c87571984007d409bb1e4d1e0bb27629f7f611`. |
| Working tree | The workflow checked out the PR merge revision and ran from `Alpine Engine`. The job did not capture porcelain status. |
| OS and architecture | GitHub-hosted `windows-2025` virtual machine. The verifier reported Windows, X64 OS and X64 .NET process, with expected and observed target `win-x64`. |
| Toolchain | .NET SDK 10.0.405, .NET runtime 10.0.16, and packaged SDL 3.4.20. The SDK and runtime versions match the macOS run. |
| Physical environment | Physical CPU and memory, GPU, monitor resolution and scale, and power mode await the physical desktop run. |

## E1-08 automated verification

The workflow confirmed the exact SDK pin with `dotnet --version` before invoking the verifier.

```powershell
dotnet --version
dotnet run --project tools/Alpine.Verify --configuration Release -- --require-target win-x64
```

The downloaded summary reported exit 0 with successful temporary directory cleanup.

| Check | Expected | Observed |
|---|---|---|
| Locked restore, Release build and test discovery | Both restores and builds succeed with all tests discovered. | Passed. 51 of 51 tests executed and passed, with 0 failed and 0 skipped. |
| Headless dependency boundary | Both dependency tests pass. | Both passed. |
| Independent package consumption | A fresh `Alpine.Core` archive restores, builds, and runs in an isolated external consumer. Four invalid lock or archive cases are rejected. | Passed for version 0.1.0-dev.1, including all four rejection cases. |
| Headless replay | Three display-free processes and the saved report match the reference bytes. | All matched at seed 41 and 12 completed ticks. The final state fingerprint and normalized reference SHA-256 both match macOS. |
| Native SDL diagnostic | X64 Windows process loads packaged SDL 3.4.20. | Passed. |
| Desktop modes | The hosted automation run skips interactive checks. | `desktop-window`, `desktop-cycles`, and `desktop-input` each reported `manualOptInRequired`. |

- Final state fingerprint: `394b269be44158959cfcc67d432fbde345075b2fcd14bd305a790e690925b93d`
- Normalized reference SHA-256: `4113b85c190a5349d945fd971d8f3a85e817509f26b44559bbcc1df7aa3513a7`

## Handoff

The Windows side of E1-09 remains **Blocked** until a physical Windows x64 desktop is available. Repeat target-specific automation and record A01 launch, close and reopen and the 100-cycle ownership result. Record A02 scaling, focus and input cancellation, text and scrolling, and observed sleep and wake on that host. Use the same reviewed engine inputs and SDK patch. [Verification guide](../VERIFY.md#interactive-native-desktop)
