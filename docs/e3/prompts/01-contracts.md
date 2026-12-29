# E3-01 · Define world identity and component schemas

Work in the existing Alpine Engine Git root. Execute E3-01 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4.

Read docs/e1/STATUS.md, docs/e2/STATUS.md, their ACCEPTANCE.md files if present, docs/engine/00-charter.md, 01-sdk.md, 03-ecs.md and the E3 row in 15-roadmap.md. Check the existing RuntimeHost, reference replay and dependency tests. Distinguish missing platform evidence from broken prerequisites. Keep earlier records intact. Identify any missing E2 inputs for E3-11. The CPU work can proceed independently when its foundation passes.

1. Add the smallest testable Alpine.Ecs boundary to Alpine.slnx using the existing .NET settings and lock files. Keep Core on the base library. Extend the explicit dependency checks for justified edges only. Keep the simulation, Headless and default tests free of desktop, SDL, graphics, editor and game dependencies.
2. Define separate types for world identity, a local index and generation, a world-qualified reference and a persistent ID supplied by the caller. Make invalid defaults unambiguous. Specify who allocates each ID and which IDs may be serialized.
3. Register components by stable key and version with checked size, alignment, explicit serialization and field metadata for validation, migration and inspection. Cover units, defaults, ranges and reference targets where applicable. Keep keys independent of CLR names and registration order. Reject collisions with both sources named.
4. Use a tiny fixture with a value, a reference and an optional component. Instantiate two independent worlds. Keep mutable registrations, resources, events and random state isolated. Dispose one without affecting the other. Keep storage types private so E3-12 can compare implementations through the same operations.

Test reversed registration, invalid layouts, conflicting field IDs, unknown required versions, independent lifetimes and a renamed CLR type reading the original payload. Document the contract, test command and any intentional dependency changes. Leave storage selection open.

Run the baseline in docs/e3/STATUS.md, update the E3-01 row and append a dated entry with changed files, commands, results, open checks and the next action.
