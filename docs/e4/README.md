# E4 · Visual editor prompts

Open the Alpine Engine Git root in Codex. Use the offline [prompt deck](../E4-prompts.html) or paste one short instruction below into a project thread. Each instruction loads its full task from this checkout.

## Execution

1. Review the [E1](../e1/STATUS.md), [E2](../e2/STATUS.md) and [E3](../e3/STATUS.md) handoffs. Check the implementation before starting. E4 uses the E3 scene model, the E2 chair and renderer, and E1 window and input services. Record missing inputs in the [handoff record](STATUS.md).
2. Run E4-01 through E4-07 in order. Review each diff, test result and handoff in the same working tree. You control commits. Use disposable projects for every fault test.
3. Run E4-08 on Apple Silicon macOS and Windows x64 with the same widget trial. Bring both reports to E4-09 before choosing the adapter. If a candidate fails, repeat the affected trial with the repaired or replacement adapter. Keep the document model independent.
4. Continue through E4-18. Run E4-19 on both native desktops with matching final inputs. Keep each machine’s report and original saved project separate.
5. For E4-20, take the project saved on one OS to the other OS. Preserve the source archive, its digest and the sender’s expected values. Reopen a copy there without the sender’s cache. One complete direction proves the transfer. Record a reverse run separately if available.
6. Run E4-21 even with missing evidence. The audit requires both desktops and the cross-OS reopen for Ready.

The [workspace](../engine/09-editor.md), [editing and recovery](../engine/10-editing.md), [scene identities](../engine/04-scenes.md), [content](../engine/05-content.md), [play sessions](../engine/12-play.md), [A09–A12](../engine/14-quality.md) and [roadmap](../engine/15-roadmap.md) define the scope. Use the engine’s own fixtures. World streaming and terrain tools start in E5.

## Copy one instruction at a time

### [E4-01 · Open a scene in a widget-independent document model](prompts/01-documents.md)

Open E3 scenes in a display-free editor model and keep source, preview and play state separate.

```text
Read docs/e4/prompts/01-documents.md and execute E4-01 in this repository. Follow its verification and handoff instructions.
```

### [E4-02 · Commit, undo and redo one validated edit](prompts/02-transactions.md)

Validate every target before publishing a change and undo it across documents in one step.

```text
Read docs/e4/prompts/02-transactions.md and execute E4-02 in this repository. Follow its verification and handoff instructions.
```

### [E4-03 · Recover Save All after a real interruption](prompts/03-recovery.md)

Interrupt Save All between file replacements and recover a complete set with the originals intact (A11).

```text
Read docs/e4/prompts/03-recovery.md and execute E4-03 in this repository. Follow its verification and handoff instructions.
```

### [E4-04 · Resolve external changes without overwriting local work](prompts/04-conflicts.md)

Compare saved, local and disk values and resolve conflicts without losing either edit.

```text
Read docs/e4/prompts/04-conflicts.md and execute E4-04 in this repository. Follow its verification and handoff instructions.
```

### [E4-05 · Keep asset and socket identities through a chair reimport](prompts/05-import.md)

Rename and reimport the E2 chair while preserving its asset, material and socket identities.

```text
Read docs/e4/prompts/05-import.md and execute E4-05 in this repository. Follow its verification and handoff instructions.
```

### [E4-06 · Preserve two chair overrides across rename and reparent](prompts/06-overrides.md)

Reparent a chair, reload the project and check both instances’ overrides and world poses (A09).

```text
Read docs/e4/prompts/06-overrides.md and execute E4-06 in this repository. Follow its verification and handoff instructions.
```

### [E4-07 · Build a native docking and text input trial](prompts/07-widgets.md)

Build an isolated docking, text input and viewport experiment with the existing SDL renderer.

```text
Read docs/e4/prompts/07-widgets.md and execute E4-07 in this repository. Follow its verification and handoff instructions.
```

### [E4-08 · Test the widget candidate on this desktop](prompts/08-input.md)

Test the candidate on both desktops with real typing, clipboard, keyboard navigation and display scaling.

```text
Read docs/e4/prompts/08-input.md and execute E4-08 in this repository. Follow its verification and handoff instructions.
```

### [E4-09 · Choose the widget adapter and build the docked workspace](prompts/09-workspace.md)

Choose the widget adapter from the two reports and connect the shell to a shared command registry.

```text
Read docs/e4/prompts/09-workspace.md and execute E4-09 in this repository. Follow its verification and handoff instructions.
```

### [E4-10 · Create, open and close a project safely](prompts/10-projects.md)

Create and reopen a project, check its SDK pin and handle trust and unsaved work.

```text
Read docs/e4/prompts/10-projects.md and execute E4-10 in this repository. Follow its verification and handoff instructions.
```

### [E4-11 · Render the hillside inside a resizable scene dock](prompts/11-viewport.md)

Render into a resizable dock and verify camera controls, focus and pixel mapping.

```text
Read docs/e4/prompts/11-viewport.md and execute E4-11 in this repository. Follow its verification and handoff instructions.
```

### [E4-12 · Share selection between the hierarchy and scene](prompts/12-hierarchy.md)

Share ordered selection between the tree and viewport and reject invalid parenting (A10).

```text
Read docs/e4/prompts/12-hierarchy.md and execute E4-12 in this repository. Follow its verification and handoff instructions.
```

### [E4-13 · Reject a delayed GPU pick after resize](prompts/13-picking.md)

Delay a GPU result across a resize and a newer selection, then prove it is discarded (A12).

```text
Read docs/e4/prompts/13-picking.md and execute E4-13 in this repository. Follow its verification and handoff instructions.
```

### [E4-14 · Edit typed fields without partial multi-edits](prompts/14-inspector.md)

Edit mixed values and references through schemas and reject a bad target without partial changes (A10).

```text
Read docs/e4/prompts/14-inspector.md and execute E4-14 in this repository. Follow its verification and handoff instructions.
```

### [E4-15 · Undo a complete transform drag in one step](prompts/15-gizmos.md)

Preview a drag from its starting pose and undo the entire gesture once (A10).

```text
Read docs/e4/prompts/15-gizmos.md and execute E4-15 in this repository. Follow its verification and handoff instructions.
```

### [E4-16 · Complete the chair workflow in the asset browser](prompts/16-browser.md)

Import, assign, duplicate and repair chair assets through the actual editor controls (A09).

```text
Read docs/e4/prompts/16-browser.md and execute E4-16 in this repository. Follow its verification and handoff instructions.
```

### [E4-17 · Launch the edited scene in a separate player](prompts/17-play.md)

Run a staged revision in the development player and return to the same editing session.

```text
Read docs/e4/prompts/17-play.md and execute E4-17 in this repository. Follow its verification and handoff instructions.
```

### [E4-18 · Automate the editor loop and define the transfer test](prompts/18-verification.md)

Script the editing loop and separate display-free tests from native input, graphics and timing checks.

```text
Read docs/e4/prompts/18-verification.md and execute E4-18 in this repository. Follow its verification and handoff instructions.
```

### [E4-19 · Verify the editor and save a portable chair project](prompts/19-platform.md)

Run A09–A12 on each host and save a portable chair project for the other OS.

```text
Read docs/e4/prompts/19-platform.md and execute E4-19 in this repository. Follow its verification and handoff instructions.
```

### [E4-20 · Reopen the saved chair project on the other OS](prompts/20-reopen.md)

Open the other host’s actual saved project with an empty cache and compare identities, poses and overrides.

```text
Read docs/e4/prompts/20-reopen.md and execute E4-20 in this repository. Follow its verification and handoff instructions.
```

### [E4-21 · Audit the visual editor and decide E4 readiness](prompts/21-audit.md)

Audit both desktop runs, the widget decision and the transferred project before deciding E4 readiness.

```text
Read docs/e4/prompts/21-audit.md and execute E4-21 in this repository. Follow its verification and handoff instructions.
```
