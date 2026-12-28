# Consume Alpine.Core from a local package

Use the native .NET 10 SDK selected by `global.json`. Run the following from the engine Git root in a macOS shell or Windows PowerShell. Restore the solution once if it has no build assets.

```text
dotnet restore Alpine.slnx --locked-mode
dotnet pack "src/Alpine.Core/Alpine.Core.csproj" --configuration Release --no-restore
dotnet run --project "tools/Alpine.PackageSmoke" --configuration Release -- write-lock 0.1.0-dev.1
dotnet run --project "tools/Alpine.PackageSmoke" --configuration Release -- smoke "artifacts/packages/0.1.0-dev.1/engine.lock.json"
```

The local feed is `artifacts/packages/0.1.0-dev.1/`. Its `Alpine.Core.0.1.0-dev.1.nupkg` contains the net10.0 Core library and NuGet metadata. The smoke command verifies the supplied lock, restores a new net10.0 consumer outside the checkout in a temporary path with spaces, then builds and runs it against that feed using a fresh package cache. It tests failure diagnostics for an unsupported schema, a missing version field, an unavailable exact version and a modified package copy. It rechecks the original archive's digest afterward and removes the temporary project and cache.

## Import into a separate project

Use a project targeting `net10.0`. Add the exact reference to its project file and use the public build identity in code.

```xml
<ItemGroup>
  <PackageReference Include="Alpine.Core" Version="[0.1.0-dev.1]" />
</ItemGroup>
```

```csharp
System.Console.WriteLine(Alpine.Core.BuildIdentity.InformationalVersion);
```

From the engine root, verify your lock with `dotnet run --project "tools/Alpine.PackageSmoke" --configuration Release -- verify-lock "artifacts/packages/0.1.0-dev.1/engine.lock.json"`. Then run the commands for your platform. Replace the example paths and use a new cache directory for this restore. Keep the quotes around paths with spaces. These restore commands use a local source and cache for the Core-only consumer. A project with other dependencies needs its own restore configuration for those dependencies.

### macOS

```sh
engine="/path/to/Alpine Engine"
cd "/path/to/Separate Project"
cache="$(mktemp -d "${TMPDIR:-/tmp}/Alpine packages.XXXXXX")"
dotnet restore "Consumer.csproj" --source "$engine/artifacts/packages/0.1.0-dev.1" --packages "$cache" --no-http-cache -p:NuGetAudit=false
dotnet build "Consumer.csproj" --configuration Release --no-restore
dotnet run --project "Consumer.csproj" --configuration Release --no-build
```

### Windows PowerShell

```powershell
$engine = 'C:\Dev\Alpine Engine'
Set-Location 'C:\Dev\Separate Project'
$cache = Join-Path ([System.IO.Path]::GetTempPath()) "Alpine packages $([Guid]::NewGuid())"
dotnet restore "Consumer.csproj" --source "$engine\artifacts\packages\0.1.0-dev.1" --packages "$cache" --no-http-cache -p:NuGetAudit=false
dotnet build "Consumer.csproj" --configuration Release --no-restore
dotnet run --project "Consumer.csproj" --configuration Release --no-build
```

## Regenerate the engine lock

The [checked-in example](examples/engine.lock.json) uses compatibility schema 1 and pins one package ID, exact version and SHA-256 of the entire `.nupkg`. NuGet's generated `packages.lock.json` tracks dependencies for restore. The package tool checks `engine.lock.json` explicitly before consumption.

For an intentional rebuild, run pack, `write-lock` and `smoke` as shown above. `write-lock` checks the archive's package ID and version and writes a candidate beside the local package. Package bytes can vary across builds and SDKs, so use the candidate for the exact archive generated on your machine.

Review the difference before copying the candidate over the example. `git diff --no-index` exits 1 when the files differ.

```text
git diff --no-index -- "docs/e1/examples/engine.lock.json" "artifacts/packages/0.1.0-dev.1/engine.lock.json"
```

After review, use `cp -i "artifacts/packages/0.1.0-dev.1/engine.lock.json" "docs/e1/examples/engine.lock.json"` on macOS or `Copy-Item -LiteralPath 'artifacts/packages/0.1.0-dev.1/engine.lock.json' -Destination 'docs/e1/examples/engine.lock.json' -Confirm` in PowerShell. Run `verify-lock` against the copied example to check it against the local archive.
