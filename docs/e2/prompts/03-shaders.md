# E2-03 · Cook and reflect HLSL for both targets

Work in the existing Alpine Engine Git root. Execute E2-03 only. Read applicable repository instructions and docs/e2/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E3. Verify E2-02 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the shader contract in docs/engine/06-render.md, the tool and artifact rules in docs/engine/05-content.md and the capabilities reported by E2-01. Build an offline tool under tools/ and a small HLSL source tree for the first colored triangle.

1. Evaluate SDL_shadercross or a validated equivalent against the pinned SDL version and official stage binding rules. Record exact versions, provenance, licenses, target profiles and setup commands. Start with DXIL for D3D12 and MSL for Metal. Document any native Metal library step separately. Keep build tools out of the player and ordinary headless tests.
2. Define explicit vertex and fragment entry points and a small known-value uniform. Describe expected per-stage bindings, slot sequences, resource kinds, counts, sampler pairs, access and uniform byte offsets and sizes. Align frequently updated constants in 16-byte groups. Include a test shader that exercises sampled resources.
3. Reflect the actual compiled output or a verified intermediate with an explicit target mapping. Compare against the declared schema. Fail on missing, extra or mismatched bindings. Identify source, entry, stage, target, slot and expected versus observed values. Do not generate both sides from the same declaration.
4. Emit target-specific artifacts and a versioned manifest keyed by source, includes, options, layout, tool versions and target. Stage outputs in ignored storage and publish only a complete successful set. Preserve the last good set on errors.

Run two clean cooks per available target, compare normalized same-target outputs and test bad syntax, a changed slot, wrong uniform offset and a missing tool. Report the artifacts actually produced and reproduction commands. Record native shader loading separately in E2-04. Translation alone cannot establish Metal pipeline compatibility.

Run the baseline in docs/e2/STATUS.md, update the E2-03 row and append a dated entry with changed files, commands, results and any missing native checks. Finish with the next action.
