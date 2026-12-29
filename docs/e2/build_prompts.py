"""Generate offline reading and copy tools for the E2 Markdown prompts."""
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from prompt_deck import build_deck

root = Path(__file__).resolve().parent
steps = [
    ("Device", "Check the E1 handoff and identify the actual GPU driver and swapchain format."),
    ("Presentation", "Present clear frames, resize and retire resources after fence completion."),
    ("Shaders", "Compile HLSL offline and compare reflected bindings with the declared layout."),
    ("Triangle", "Draw a triangle and compare known pixels after GPU completion."),
    ("Shader reload", "Prove a rejected shader leaves the previous pipeline drawing correctly (A04)."),
    ("Camera and cube", "Compare CPU projection, picking and GPU results for three known points."),
    ("Materials", "Use a textured sphere and color swatches to check UVs, lighting and alpha."),
    ("GLB import", "Cook an original rigid chair with known bounds, material slots and an anchor."),
    ("Chair", "Check the cube, sphere and rotating chair against fixed references (A03)."),
    ("Hillside", "Render a lit slope with moving instances and record the actual draw count."),
    ("Device recovery", "Close during upload and recover from simulated loss without stale submissions (A05)."),
    ("Packaging", "Launch the standalone player and headless replay outside the checkout."),
    ("Verification", "Separate display-free checks from native GPU runs and retain reproducible results."),
    ("Both hosts", "Run once on macOS arm64 with Metal and once on Windows x64 with Direct3D 12."),
    ("Sign-off", "Compare both reports, review the SDL choice and issue the graphics verdict."),
]
index = """# E2 · Graphics prompts

Open the Alpine Engine Git root in Codex. Use the offline [prompt deck](../E2-prompts.html) or paste a short instruction below into a project thread. Each instruction loads its full task from this checkout.

## Execution

1. Review the [E1 handoff](../e1/STATUS.md) and [foundation audit prompt](../e1/prompts/10-audit.md). Check shutdown, diagnostics and the display-free replay before GPU work. Track missing native evidence separately. E2 sign-off requires a ready foundation.
2. Run E2-01 through E2-13 in order in the same working tree. Review each diff, actual checks and [handoff record](STATUS.md) before continuing. Resume a blocked step from its log. You control commits. Try the triangle on both drivers early to catch shader or layout problems.
3. Run E2-14 on each physical desktop with matching reviewed inputs. Keep each report with its own captures and summaries. Bring both reports and access to their artifacts to the audit checkout. Keep private logs and build outputs out of Git.
4. Run E2-15 even if one host is missing. The audit identifies gaps and records the SDL decision. Both native clean builds, captures, readbacks and ownership reports are required for Ready.

The [graphics plan](../engine/06-render.md), [A03–A05](../engine/14-quality.md) and [roadmap](../engine/15-roadmap.md) define the scope. E2 ends with a lit hillside, a rotating textured chair and moving instances. ECS storage, editor tools, world streaming and advanced effects come later.

## Copy one instruction at a time

"""

build_deck(root, "Graphics", steps, index,
           "Run 14 on Metal and Direct3D 12. Compare both reports in 15.")
