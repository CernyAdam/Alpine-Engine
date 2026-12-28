# E1 handoff record

This is the implementation record for Codex sessions. Keep results factual. The offline prompt deck only helps select and copy tasks. It does not update this file.

| Task | State | Evidence or blocker |
|---|---|---|
| E1-01 | Passed | macOS arm64, SDK 10.0.405, 2 tests passed and both bootstrap hosts exited 0 |
| E1-02 | Passed | macOS arm64, local Alpine.Core package and isolated net10.0 consumer passed twice, including lock rejection checks |
| E1-03 | Passed | macOS arm64, 16 tests passed, both hosts exited 0 with JSON Lines on stderr, fresh package smoke passed |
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

### E1-02 · 2026-12-28

- Tested uncommitted E1-02 changes over `e648c71` on macOS 27.3.1 arm64 with SDK 10.0.405 and runtime 10.0.16. Core packs as `Alpine.Core` version `0.1.0-dev.1` and exposes that version through `BuildIdentity.InformationalVersion`, followed by the source revision. Added the schema 1 [engine lock example](examples/engine.lock.json), the standalone `tools/Alpine.PackageSmoke/` reader and consumer checks, and the [local package guide](package-smoke.md).
- `dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false` restored all five projects from the existing package cache. `dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false` succeeded with 0 warnings and 0 errors. `dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false` passed 2 of 2 with 0 skipped after allowing the VSTest localhost listener. Both bootstrap hosts exited 0.
- Built the package tool in Release and ran the following sequence twice from the Git root.

  ```sh
  dotnet build src/Alpine.Core/Alpine.Core.csproj --configuration Release --no-restore -t:Rebuild -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet pack src/Alpine.Core/Alpine.Core.csproj --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet run --project tools/Alpine.PackageSmoke --configuration Release --no-build -- write-lock 0.1.0-dev.1
  dotnet run --project tools/Alpine.PackageSmoke --configuration Release --no-build -- smoke "artifacts/packages/0.1.0-dev.1/engine.lock.json"
  ```

- Both runs produced `artifacts/packages/0.1.0-dev.1/Alpine.Core.0.1.0-dev.1.nupkg`. Archive inspection showed `lib/net10.0/Alpine.Core.dll` and NuGet metadata only. Each external consumer restored from the local feed into a fresh cache, built with 0 warnings and 0 errors, and printed `0.1.0-dev.1+e648c71006c586ae79adac0c204f1e01c88e2d59`. Both runs rejected schema 2, an absent version field, the unavailable exact version `0.0.0-missing` and a modified archive copy.
- Original SHA-256 stayed `398371bcbdbcfdbf6284d486bb19df7c7ce3353f850163d7470370407f92daa1` throughout run 1 and `a4f75de70e0ebec3dec02b06ae4de5b36a2fe3011b8b01260f06065178dfac87` throughout run 2. The user NuGet configuration digest matched before and after the two runs. `dotnet run --project tools/Alpine.PackageSmoke --configuration Release --no-build -- verify-lock "docs/e1/examples/engine.lock.json"` verified the example against run 2's archive. The guide's macOS import also restored, built and ran in a separate temporary project.
- Native Windows x64 package and PowerShell checks remain pending. Next prompt is [E1-03 · Implement lifecycle, clocks and diagnostics](prompts/03-runtime.md).

### E1-03 · 2026-12-28

- Tested uncommitted E1-03 changes over `6c82b0e` on macOS 27.3.1 arm64 with SDK 10.0.405 and runtime 10.0.16. Both entry points now use `RuntimeHost` through `RuntimeBootstrap`. The host runs ordered service initialization, reverse cleanup and real-time or explicit ticks. The fixed-step clock accepts an injected monotonic `TimeProvider`, retains fractional time and outstanding ticks, and supports independent pause leases and deliberate rebasing. Diagnostics use operation-scoped bounded history and JSON Lines on stderr.
- Ran the following commands from the Git root with the installed SDK on `PATH`.

  ```sh
  export PATH="$HOME/.dotnet:$PATH"
  dotnet restore Alpine.slnx --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build Alpine.slnx --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  dotnet test Alpine.slnx --configuration Release --no-build -m:1 -nr:false
  env -u DISPLAY -u WAYLAND_DISPLAY dotnet run --project src/Alpine.Headless --configuration Release --no-build
  env -u DISPLAY -u WAYLAND_DISPLAY dotnet run --project src/Alpine.Desktop --configuration Release --no-build
  python3 docs/build_plan.py
  git diff --check
  ```

- Locked restore reported all projects up to date. Release build reported 0 warnings and 0 errors. VSTest initially reported `SocketException (13): Permission denied` on its local listener. The same test command with localhost access reported 16 passed, 0 failed and 0 skipped. The cases cover fractional accumulation, slow-frame debt, overlapping pauses, declared suspend, cancellation and repeated disposal, injected failures at each service and clock startup stage, and overlapping sessions. Both hosts exited 0 with empty stdout and four stderr JSON records in order, `initializing`, `running`, `stopping` and `disposed`. Both reported build `0.1.0-dev.1+6c82b0e7b91f9a0a4dcd2f8806e0dfc695b9bda0`. The plan generator reported 16 chapters and 31 tables. `git diff --check` exited 0.
- Packed and tested a fresh archive in an isolated temporary directory using the E1-02 tool.

  ```sh
  dotnet restore tools/Alpine.PackageSmoke/Alpine.PackageSmoke.csproj --locked-mode --source "$HOME/.nuget/packages" -p:NuGetAudit=false -m:1 -nr:false
  dotnet build tools/Alpine.PackageSmoke/Alpine.PackageSmoke.csproj --configuration Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
  smoke_root="$(mktemp -d "${TMPDIR:-/tmp}/Alpine E1-03.XXXXXX")"
  trap 'rm -rf -- "$smoke_root"' EXIT
  cp Alpine.slnx global.json "$smoke_root/"
  dotnet pack src/Alpine.Core/Alpine.Core.csproj --configuration Release --no-build --no-restore -m:1 -nr:false -p:PackageOutputPath="$smoke_root/artifacts/packages/0.1.0-dev.1"
  smoke_tool="$PWD/tools/Alpine.PackageSmoke/bin/Release/net10.0/Alpine.PackageSmoke.dll"
  (
    cd "$smoke_root"
    dotnet "$smoke_tool" write-lock 0.1.0-dev.1
    dotnet "$smoke_tool" smoke "artifacts/packages/0.1.0-dev.1/engine.lock.json"
  )
  dotnet "$smoke_tool" verify-lock "docs/e1/examples/engine.lock.json"
  ```

- Package tool and external consumer builds reported 0 warnings and 0 errors. Pack created `Alpine.Core.0.1.0-dev.1.nupkg` and printed its existing missing-readme advisory. The isolated `net10.0` consumer restored, built and printed `0.1.0-dev.1+6c82b0e7b91f9a0a4dcd2f8806e0dfc695b9bda0`. The smoke tool rejected schema 2, a missing version field, an unavailable exact version and an altered archive. The fresh package digest remained `2a5631acec512ac745d1c2a1cf718ea199db1609cede07c703eb25aae9277ba1` through the rejection checks. The checked-in example still verified against the existing local archive.
- Native Windows x64 runtime and package checks remain pending. Native focus and sleep/resume checks on both desktop platforms follow SDL window integration. Next prompt is [E1-04 · Build the headless replay scaffold](prompts/04-headless.md).
