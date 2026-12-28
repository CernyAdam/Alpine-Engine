"""Generate offline reading and copy tools for the E1 Markdown prompts."""
from pathlib import Path
import json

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
prompts = []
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
files = sorted((root / "prompts").glob("*.md"))
assert len(files) == len(steps)
for i, (file, (phase, detail)) in enumerate(zip(files, steps), 1):
    task = f"E1-{i:02d}"
    text = file.read_text(encoding="utf-8").strip()
    heading, body = text.split("\n\n", 1)
    assert heading.startswith(f"# {task} · ") and f"Execute {task} only" in body
    title = heading.split(" · ", 1)[1]
    command = f"Read docs/e1/prompts/{file.name} and execute {task} in this repository. Follow its verification and handoff instructions."
    prompts.append(dict(task=task, title=title, phase=phase, detail=detail,
                        file=f"e1/prompts/{file.name}", full=heading[2:]+"\n\n"+body, command=command))
    index += f"### [{task} · {title}](prompts/{file.name})\n\n{detail}\n\n```text\n{command}\n```\n\n"
(root / "README.md").write_text(index.rstrip()+"\n",encoding="utf-8")
template = (root / "deck.template.html").read_text(encoding="utf-8")
payload = json.dumps(prompts,ensure_ascii=False).replace("</","<\\/")
(root.parent / "E1-prompts.html").write_text(template.replace("/*DATA*/",payload),encoding="utf-8")
print("Generated",len(prompts),"E1 prompts.")
