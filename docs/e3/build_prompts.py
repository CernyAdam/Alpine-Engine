"""Generate the offline deck and Markdown index for E3."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from prompt_deck import build_deck

root = Path(__file__).resolve().parent
steps = [
    ("World contracts", "Separate local handles from persistent IDs and register stable component schemas."),
    ("Chunk storage", "Recycle a slot and prove that the expired handle cannot change its new occupant (A06)."),
    ("Queries", "Cache archetype matches and apply structural commands after readers finish."),
    ("Fixed ticks", "Carry fractional time through frames and handle command retries, pauses and overload."),
    ("Scheduler", "Order six phases, run independent jobs and publish completed views safely."),
    ("Synthetic graph", "Resolve tied routes and reject stale paths when a connection closes."),
    ("Seat allocation", "Compare party order, seat winners, dispatch IDs and currency across worker counts (A07)."),
    ("Scene files", "Preserve stable references and unknown component data through scene edits."),
    ("Scene activation", "Resolve instances, update transforms and keep the previous scene on a failed load."),
    ("Checkpoint", "Restore at tick 11 with a different chunk layout and compare the continuation (A08)."),
    ("Moving carriers", "Compare the moving chairs on the E2 hillside with the same headless simulation."),
    ("Storage trial", "Exercise Arch and three owned chunk budgets on identical seeded workloads."),
    ("Verification", "Automate display-free checks and separate the full trial and native desktop runs."),
    ("Measurements", "Measure both stores on each target before making the storage decision."),
    ("ECS decision", "Apply the full-day and memory criteria, document the choice and retain one store."),
    ("Both hosts", "Run A06–A08 and the carrier scene with the selected store on both desktops."),
    ("Sign-off", "Review the decision, compare native results and record the E3 verdict."),
]
index = """# E3 · ECS and scenes prompts

Open the Alpine Engine Git root in Codex. Use the offline [prompt deck](../E3-prompts.html) or paste one short instruction below into a project thread. Each instruction loads its full task from this checkout.

## Execution

1. Review the [E1 handoff](../e1/STATUS.md) and [E2 handoff](../e2/STATUS.md). Check the actual implementation before starting. The CPU tasks can proceed with a working foundation. E3-11 needs the E2 chair and hillside for its desktop demonstration.
2. Run E3-01 through E3-13 in order in the same working tree. Review each diff, test results and [handoff record](STATUS.md). You control commits. Log missing prerequisites and revisit blocked tasks when their inputs are ready.
3. Run E3-14 on Apple Silicon macOS and Windows x64 using the same trial inputs. Bring both reports and their supporting data to E3-15. Compare the owned store with Arch, record the decision and retain one production implementation.
4. Run E3-16 on both desktops using matching final inputs and the same portable checkpoint. Keep these reports separate from the earlier storage measurements. Run E3-17 even if evidence is missing. The audit records gaps and requires both targets and the earlier milestones to pass for Ready.

The [SDK scenario](../engine/01-sdk.md), [ECS and time](../engine/03-ecs.md), [scene contracts](../engine/04-scenes.md), [A06–A08](../engine/14-quality.md) and [roadmap](../engine/15-roadmap.md) define the scope. The synthetic day and moving carriers are engine fixtures. The visual editor starts in E4.

## Copy one instruction at a time

"""

build_deck(root, "ECS and scenes", steps, index,
           "Run 14 on both hosts before choosing a store in 15. Verify the choice on both in 16.")
