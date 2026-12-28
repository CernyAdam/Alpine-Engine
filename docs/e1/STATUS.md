# E1 handoff record

This is the implementation record for Codex sessions. Keep results factual. The offline prompt deck only helps select and copy tasks. It does not update this file.

| Task | State | Evidence or blocker |
|---|---|---|
| E1-01 | Passed | macOS arm64, SDK 10.0.405, 2 tests passed and both bootstrap hosts exited 0 |
| E1-02 | Pending | Package boundary |
| E1-03 | Pending | Lifecycle and time |
| E1-04 | Pending | Display-free replay |
| E1-05 | Pending | SDL binding and native loading |
| E1-06 | Pending | Desktop window and shutdown |
| E1-07 | Pending | Input and high DPI |
| E1-08 | Pending | Verification and CI |
| E1-09-Mac | Pending | Native Apple Silicon run |
| E1-09-Win | Pending | Native Windows x64 run |
| E1-10 | Pending | Acceptance audit |

## Session log

For each run append task ID, date, revision and any uncommitted changes under test, platform, SDK, changed interfaces, commands, observed results, missing checks and next action. Use Pending, In progress, Blocked or Passed. An implementation step may pass its local tests with explicit deferred native checks. E1-09 and E1-10 require actual evidence for their stated scope.

For E1-09 store each machine report in its own file. Merge both reports on the reviewed code revision before the final audit. In the case of changes, indicate the earliest affected task and rerun its dependent checks. Do not copy hostnames, user names, full local paths, private environment values or secrets into the record.

### E1-01 · 2026-12-28

- Tested uncommitted E1-01 changes over `2375c32` on macOS 27.3.1 with a native arm64 shell and Apple Git 2.54.0. No SDK or ancestor SDK pin was present. Microsoft's `dotnet-install.sh` installed the arm64 SDK in `~/.dotnet`. `dotnet --info`, `dotnet --list-sdks` and `dotnet --version` confirmed SDK 10.0.405 and runtime 10.0.16. The SDK pin allows later stable 10.0.4xx patches.
- Added `Alpine.slnx`, four `net10.0` production projects, a MSTest project, shared build and package settings, and NuGet lock files. Both hosts report `Alpine.Core.BuildIdentity.InformationalVersion` through `Alpine.Runtime.RuntimeInfo`.
- `dotnet restore` and `dotnet restore --locked-mode` restored all five projects. `dotnet build --configuration Release --no-restore` succeeded with 0 warnings and 0 errors. `dotnet test --configuration Release --no-build` passed 2 of 2 tests with 0 skipped.
- `dotnet run --project src/Alpine.Headless --configuration Release --no-build` and `dotnet run --project src/Alpine.Desktop --configuration Release --no-build` each printed the bootstrap version and exited 0 with display environment variables unset. Both launches also passed in a temporary source copy with no game checkout. In that copy, adding a direct Headless-to-Core reference caused the dependency test to fail as expected.
- Windows x64 verification remains pending. Window startup is scheduled for E1-06. Next prompt is [E1-02 · Prove independent package consumption](prompts/02-package.md).
