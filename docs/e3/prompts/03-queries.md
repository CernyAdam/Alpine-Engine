# E3-03 · Cache queries and defer structural changes

Work in the existing Alpine Engine Git root. Execute E3-03 only. Read applicable repository instructions and docs/e3/STATUS.md. Inspect git status and relevant code. Preserve unrelated work. Do not initialize a repository, edit SkiGame, commit, push or begin E4. Verify E3-02 in the checkout. Reuse working code on reruns. If a prerequisite is missing, complete independent checks and report the blocker.

Read the storage and scheduling sections of docs/engine/03-ecs.md. Build on the location and generation checks in E3-02. Keep iteration order out of the public identity contract.

1. Match required, optional and excluded type sets. Cache matching archetypes per world and refresh on catalog changes. Resolve live chunks at iteration time. Support stable read access and exclusive writes. Make optional absence explicit and reject contradictory declarations.
2. Scope typed column access to a borrow. Prevent immediate structural mutation while readers or writers hold affected data. Detect stale access in Debug after playback. Keep transient states such as waiting and occupied as field changes.
3. Record deferred creates, destroys and component changes in private buffers. Give deferred entities buffer-local tokens. Merge using logical system and work keys with local sequence independent of thread or completion order. Resolve tokens and validate generations at a named barrier after consumers finish. Define deterministic conflict and error behavior.
4. Check that queries see the old topology until playback and the new one afterwards. Exercise movement into a new matching archetype, removal of its final row, reuse, sparse matches, conflicting edits, a stale deferred write after recycling and cancellation before playback. Track cache refreshes and structural operations.

Compare results and diagnostics against a serial reference for shuffled buffer arrivals and multiple chunk budgets. Include tests for leaked borrows, cross-world tokens and disposal with pending commands. Show that changing only values or adding rows to a known archetype leaves the query cache valid. Rerun A06.

Run the baseline in docs/e3/STATUS.md, update the E3-03 row and append a dated entry with changed files, commands, results, open checks and the next action.
