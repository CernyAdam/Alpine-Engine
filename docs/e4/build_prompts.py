"""Generate the offline deck and Markdown index for E4."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from prompt_deck import build_deck

root = Path(__file__).resolve().parent
steps = [
    ("Documents", "Open E3 scenes in a display-free editor model and keep source, preview and play state separate."),
    ("Transactions", "Validate every target before publishing a change and undo it across documents in one step."),
    ("Save and recovery", "Interrupt Save All between file replacements and recover a complete set with the originals intact (A11)."),
    ("External edits", "Compare saved, local and disk values and resolve conflicts without losing either edit."),
    ("Asset import", "Rename and reimport the E2 chair while preserving its asset, material and socket identities."),
    ("Prefab overrides", "Reparent a chair, reload the project and check both instances’ overrides and world poses (A09)."),
    ("Widget trial", "Build an isolated docking, text input and viewport experiment with the existing SDL renderer."),
    ("Native input", "Test the candidate on both desktops with real typing, clipboard, keyboard navigation and display scaling."),
    ("Docked workspace", "Choose the widget adapter from the two reports and connect the shell to a shared command registry."),
    ("Project picker", "Create and reopen a project, check its SDK pin and handle trust and unsaved work."),
    ("Scene viewport", "Render into a resizable dock and verify camera controls, focus and pixel mapping."),
    ("Hierarchy", "Share ordered selection between the tree and viewport and reject invalid parenting (A10)."),
    ("Precise picking", "Delay a GPU result across a resize and a newer selection, then prove it is discarded (A12)."),
    ("Inspector", "Edit mixed values and references through schemas and reject a bad target without partial changes (A10)."),
    ("Gizmos", "Preview a drag from its starting pose and undo the entire gesture once (A10)."),
    ("Asset browser", "Import, assign, duplicate and repair chair assets through the actual editor controls (A09)."),
    ("Play launch", "Run a staged revision in the development player and return to the same editing session."),
    ("Verification", "Script the editing loop and separate display-free tests from native input, graphics and timing checks."),
    ("Both desktops", "Run A09–A12 on each host and save a portable chair project for the other OS."),
    ("Cross-OS reopen", "Open the other host’s actual saved project with an empty cache and compare identities, poses and overrides."),
    ("Sign-off", "Audit both desktop runs, the widget decision and the transferred project before deciding E4 readiness."),
]
index = """# E4 · Visual editor prompts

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

"""

build_deck(root, "Visual editor", steps, index,
           "Run 08 on both hosts before 09. Run 19 on both, then reopen one saved project on the other OS in 20.")
