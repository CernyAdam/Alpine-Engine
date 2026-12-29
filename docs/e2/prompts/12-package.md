# E2-12 · Package both hosts and rehearse a clean launch

Work in the existing Alpine Engine Git root. Execute E2-12 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-11 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read docs/engine/01-sdk.md, 05-content.md and the export profiles in 13-shipping.md. Inspect the E1 SDL resolver and package smoke test. Build a repeatable, local E2 verification package for win-x64 and osx-arm64. Keep the existing Alpine.Core consumer check separate.

1. Add a scripted Release build from locked inputs and empty project-owned staging. Cook the selected target's shaders and fixture content. Publish Alpine.Desktop and Alpine.Headless as separate self-contained, multi-file outputs per RID. Use fresh ignored directories and leave prior good outputs intact. Never clean a user-wide cache.
2. Stage app-local SDL, matching shader artifacts, cooked content, bounded acceptance modes and required notices with Desktop. Resolve paths from the installed application. Exclude source imports, build tools, game files and private paths. Verify that Headless remains free of SDL, graphics assets and display requirements.
3. Produce an inventory with revision, build identity, SDK, runtime, native dependencies, shader and importer versions, target, content hashes, sizes and redistribution prerequisites. Check native architectures and dependency resolution. Document Windows runtime requirements and macOS resource layout. Leave signing, distribution and release publishing out of scope.
4. Launch from a path with spaces and accents outside the checkout, using an unrelated working directory and writable per-run output. Rehearse offline with no SDK, shader tool, source asset or development path required. Test missing and wrong-target shaders and damaged content in disposable package copies. Preserve the good package.

Run the packaged replay against the E1 reference and the packaged desktop probe, A03–A05 and hillside on the available native host where possible. Record cold and warm starts, setup time, package footprint, dependency failures and exact commands. Separate cross-publish, isolation on a development machine and a real clean-host launch. Document the remaining checks for E2-13 and E2-14.

Run the baseline in docs/e2/STATUS.md, update the E2-12 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
