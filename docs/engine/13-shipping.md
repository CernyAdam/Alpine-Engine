# Persistence and distribution

Treat editor source, cooked content, runtime checkpoints and player exchanges as separate formats with separate compatibility promises. Preserve a player's fifty-hour resort even when the editor, renderer or ECS implementation changes.

## Format responsibilities

| Artifact | Authoritative data | Regeneration policy |
|---|---|---|
| Project and scene sources | Human-editable documents, IDs, dependency metadata, authoring state | Preserve unknown data. Explicit migrations with backups only. |
| Cooked package | Target resources, component pages and index | Rebuild from source and pinned tools. Reject incompatible caches. |
| Game checkpoint | Domain state, IDs, pending events, clock, dependencies and optional recovery camera | Migrate known older formats into a copy. Never require old executable code in a public save. |
| Shared map or blueprint | Approved project-specific data and compatible content references | Validate into private staging. Show any missing or incompatible requirements. |
| Trace or replay | Inputs, build ID, seeds, timings, fingerprints and diagnostic events | Diagnostic aid tied to a known build. Use checkpoints for long-term persistence. |

## Proposed binary envelope

Use a fixed little-endian prefix and a versioned chunk directory. Define layout with explicit encoders, independent of compiler struct padding. The following v1 layout is a design constraint for fixture creation.

| Header offset | Width in bytes | Field |
|---|---:|---|
| 0 | 8 | ASCII magic ALPINE01 |
| 8 | 2 | Container version |
| 10 | 2 | Kind, such as cooked resource bundle, checkpoint or exchange |
| 12 | 4 | Flags, with unknown required flags rejected |
| 16 | 8 | Directory byte offset |
| 24 | 4 | Number of directory entries |
| 28 | 4 | Entry size, initially 64 |
| 32 | 16 | Package identifier in a fixed byte order |
| 48 | 8 | Declared file length |
| 56 | 8 | Reserved, zero in v1 |

Use a 64-byte entry with 16-byte chunk ID, 4-byte type, 2-byte schema version, 1-byte codec, 1-byte flags, 8-byte offset, 8-byte stored size, 8-byte expanded size, 4-byte CRC32 of the expanded bytes and 12 reserved zero bytes. Padding between chunks belongs to neither chunk. A required manifest chunk supplies project ID, engine range, compatible game version, content dependencies, source units and any required license notices. Validate header and directory bounds before reading any payload. A checksum reports corruption and cannot establish who authored a file.

An initial exchange policy may cap a blueprint at 32 MiB expanded, a region exchange at 2 GiB expanded and any single chunk at 64 MiB with at most 65,536 chunks. Split large terrain layers spatially. Confirm limits using the actual largest supported projects. Use checked arithmetic and cumulative decompression limits independent of header claims. Reject duplicate IDs, overlaps, offsets into the header, malformed types, missing required chunks, recursive references, absurd entity counts, unknown mandatory codecs and executable payloads. Stage only validated content. Export dependencies by ID if redistributing source assets is disallowed.

## Save sequence

1. At a completed domain barrier, freeze a checkpoint token. Include active tick, motion substep, pause reasons, command deduplication state, pending schedules, random streams and stable identities. Preserve the previous simulation view while capturing.
2. Copy dirty pages or hold read leases on immutable pages. Continue writing new state to unshared pages. Track outstanding memory debt. If the save backlog grows, coalesce redundant autosaves while keeping a requested manual save visible.
3. Serialize and compress outside the rendering path. Write a temporary sibling on the same filesystem. Flush and verify the completed directory and integrity values, then use a platform-tested replace sequence retaining the previous good file.
4. Only after publication mark the slot saved. Keep rotation metadata resilient to a partially updated index. On failure report disk space, permissions or validation reason, and retain the prior save.
5. On reload, validate into a new staging world, migrate one schema step at a time, allocate stable IDs, resolve links, restore clocks and pending events, rebuild derived caches and run game invariants. Swap the active world only after success.

A game upgrade cannot depend on the layout of yesterday's archetype chunks. Register explicit serializers by component type and version. Keep compact golden files with expected counts, balances, source versions and migration results. If a reader encounters a newer required version, show the required product version and leave the file untouched. Test interruption before and after each replace, a full drive, missing optional content, a failed migration, a corrupted secondary chunk and switching operating systems.

## Export profiles

| Profile | Included | Excluded |
|---|---|---|
| Development | Validation, detailed trace, test scenes and local session controls | Public submission credentials |
| Profiling | Optimized code, fixed workloads, timing counters and separate symbols | Editor shell, normal development chatter |
| Release | Self-contained player, target-specific assets, native libraries, notices and clean preferences | Editor, debug pipe, importer, sample projects, development paths and signing secrets |

Begin with self-contained, multi-file .NET publishing per runtime identifier. Verify native resolution on clean hosts before considering trimming, single-file bundling or ahead-of-time compilation. Use [Microsoft's publishing guidance](https://learn.microsoft.com/en-us/dotnet/core/deploying/). Ship a platform-specific runtime update when servicing requires one. Avoid reliance on a system-wide development installation.

- **Windows x64.** Assemble the executable and native dependencies in an isolated staging directory. Validate runtime loading, shader cache behavior, display scaling and offline launch on a clean Windows machine. Sign distribution artifacts as appropriate to the release channel. Test paths with spaces, accents and a read-only installation directory.
- **Mac arm64.** Produce an app bundle with metadata, icon, executable, correctly located libraries and resources. Verify native architectures and dynamic linking. Test direct distribution signing and notarization following [Apple's distribution documentation](https://developer.apple.com/documentation/security/notarizing-macos-software-before-distribution). Check the downloaded build on a clean machine. Preserve saves across application replacement.
- **Both.** Separate immutable installation from per-user data. Resolve platform-standard application data and cache locations through the platform layer. Offer an open-save-folder action. Installer rollback and uninstall must preserve player-authored content. Version artifacts independently of store upload.

## Release evidence

Retain the engine revision, game revision, locked dependency files, exact compiler and shader tool versions, platform identifiers, content manifest, test logs, timings, notices and symbol bundle. Read every direct and transitive dependency license before redistribution, including bindings, codecs, fonts and source datasets. Review associated asset rights independently. Keep credentials outside the repository and reports. The engine's public licensing and distribution model is undecided. The game's single-purchase commitment stands independently.
