"""Generate offline reading and copy tools for the E1 Markdown prompts."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from prompt_deck import build_deck

root = Path(__file__).resolve().parent
steps = [
    ("Workspace", "Check .NET 10 and create the smallest buildable solution."),
    ("SDK", "Prove a separate project can use a pinned local package."),
    ("Runtime", "Own startup, shutdown, pause behavior and structured logs."),
    ("Headless", "Replay a fixture without opening a window or loading SDL."),
    ("Platform", "Verify a native SDL3 pair and keep it behind one adapter."),
    ("Window", "Open, resize and close a desktop window reliably."),
    ("Input", "Handle high DPI, focus changes and clock discontinuities."),
    ("Automation", "Run the checks together and document them for both targets."),
    ("Both hosts", "Repeat on Mac and Windows with identical implementation inputs."),
    ("Sign-off", "Review both native reports and issue a readiness verdict."),
]
index = """# E1 · Foundation prompts

Open this repository at the level containing the root README and .git in Codex. The local [prompt deck](../E1-prompts.html) has a copy button for every step. You can also paste one of the short instructions below into a fresh Codex thread in this project. They point at full instructions inside the checkout.

## Execution

1. Start with E1-01. Run tasks sequentially in the same working tree. A fresh thread per prompt is fine. Review the diff, actual test results and [STATUS.md](STATUS.md) before continuing. These prompts leave Git commits under your control.
2. If a task is blocked, fix its prerequisite and rerun that task. If you have already made progress, ask Codex to resume from the handoff record and preserve working code. Do not start a parallel second copy of the same step.
3. After E1-08 make the reviewed implementation available in both checkouts. Run E1-09 once natively on each platform. Collect both reports under docs/e1/evidence/ in the checkout used for E1-10 and reconcile the two E1-09 rows. Keep this folder free of host identifiers and private logs.
4. Run E1-10 even if a host is unavailable to get a precise gap report. The native evidence must be complete before declaring the milestone ready. See [A01 and A02](../engine/14-quality.md) and [the roadmap](../engine/15-roadmap.md).

E1 ends with a working native window and a tested headless host. Graphics initialization, shader compilation, a first triangle and 3D rendering belong to E2. The independent package smoke test stands in for game-side adoption during this engine milestone.

## Copy one instruction at a time

"""

build_deck(root, "Foundation", steps, index,
           "Run 09 on both systems. Compare both reports in 10.")
