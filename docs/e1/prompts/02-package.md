# E1-02 · Prove independent package consumption

Work in the existing Alpine Engine Git root. Execute E1-02 only. Read applicable repository instructions and docs/e1/STATUS.md, then inspect git status and relevant files. Preserve unrelated work. Stay in the engine repository except for isolated temporary build tests and approved toolchain setup. Do not create a nested repository, edit SkiGame, commit, push or begin E2. Check E1-01 prerequisites in the code before proceeding. Reuse working implementations on reruns. If a required prerequisite is missing, report the exact blocker and complete independent checks.

Read docs/engine/01-sdk.md. Use the E1-01 solution and verified SDK. Establish a real local SDK consumption path before extending the framework.

1. Make Alpine.Core packable with a deterministic package ID and explicit development version. Keep tooling and tests out of the runtime package. Never publish to a network feed. Build to a local ignored artifact directory with version-specific output.
2. Add a repeatable smoke test that creates a disposable external net10.0 consumer in a temporary directory with spaces, outside the source tree. It must reference the exact Alpine.Core package version, call the public build identity API, compile and run without a ProjectReference or sibling checkout. Isolate NuGet sources and package cache for this check so an old global package cannot mask a missing package. Preserve the user's NuGet configuration.
3. Define a tiny versioned engine.lock.json example and a tested reader for this proof. Include the requested package ID, exact version, artifact digest and compatibility schema. Keep this explicit engine lock distinct from NuGet's generated dependency lock. Reject an unknown schema, a wrong artifact and a missing version with actionable diagnostics. No silent newest-version fallback. If enabling a local source override, label it in diagnostics and reject it for a release check. Do not design a remote registry.
4. Document how a separate project can import the local package. Include commands for macOS and Windows, path quoting and how to regenerate the example safely. This disposable consumer represents the game-side integration boundary. Leave the actual game checkout untouched.

Acceptance: run the existing suite, pack locally, run the fresh consumer, then exercise the missing-version and mismatched-digest cases. Verify failures leave the original package intact. Run the entire smoke procedure twice and record the results and paths relative to the repository.

Update the E1-02 row and append a compact entry to docs/e1/STATUS.md with what changed, actual commands and results, remaining platform checks and the next prompt. Report blockers honestly. Finish with the files changed and the next action.
