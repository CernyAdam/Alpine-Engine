# E2-01 · Probe the GPU and claim the desktop window

Work in the existing Alpine Engine Git root. Execute E2-01 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3.

Read docs/e1/STATUS.md, docs/e1/ACCEPTANCE.md if present, docs/e1/sdl-binding.md and docs/engine/01-sdk.md, 02-host.md, 06-render.md and 15-roadmap.md. Check E1 shutdown, native diagnostics and headless isolation using docs/e1/VERIFY.md. Distinguish missing A01/A02 observations from actual implementation failures. If a technical prerequisite fails, complete independent checks and identify the E1 repair needed before starting dependent work. Leave E1 records intact.

1. Trace DesktopWindowHost, RuntimeHost and the packaged SDL3-CS adapter. Verify the pinned managed signatures, native exports and SDL contracts for the GPU operations you need. Keep native types and pointers behind a narrow adapter. Preserve the SDL-free Core, Runtime, Headless and default test outputs.
2. Add a bounded, opt-in Desktop GPU probe on the window thread. Reuse the current window and lifecycle. Request Direct3D 12 on win-x64 and Metal on osx-arm64 with explicit shader formats. Create a device, check the selected driver, claim the window and query the swapchain format. Leave the existing display-free --diagnostics mode intact.
3. Log requested and actual driver, adapter, supported shader formats, exposed limits, validation state, pixel size and format. Label unavailable values. Reject an unexpected backend or unusable format with an actionable diagnostic and nonzero exit.
4. Track ownership through partial initialization. Release the claim before destroying the device and window. Exercise missing device, wrong driver, failed claim, cancellation and repeated cleanup using fakes.

Run the probe on the available native desktop. Document its command and actual result, including zero outstanding owned resources. If no GPU session is available, record the exact pending run. Driver enumeration alone cannot prove device creation. Leave frame submission to E2-02.

Run the baseline in docs/e2/STATUS.md, update the E2-01 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
