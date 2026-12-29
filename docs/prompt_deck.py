"""Build the offline HTML and Markdown index from one milestone's prompt files."""
import json
from html import escape
from pathlib import Path


def build_deck(root, topic, steps, index, guide):
    milestone = root.name.upper()
    files = sorted((root / "prompts").glob("*.md"))
    if len(files) != len(steps):
        raise ValueError(f"{milestone} has {len(files)} prompts for {len(steps)} steps")

    prompts = []
    for i, (file, (phase, detail)) in enumerate(zip(files, steps), 1):
        task = f"{milestone}-{i:02d}"
        text = file.read_text(encoding="utf-8").strip()
        heading, body = text.split("\n\n", 1)
        if (not file.name.startswith(f"{i:02d}-") or not heading.startswith(f"# {task} · ")
                or f"Execute {task} only" not in body):
            raise ValueError(f"Expected {task} in {file.name}")
        title = heading.split(" · ", 1)[1]
        source = f"{root.name}/prompts/{file.name}"
        command = (f"Read docs/{source} and execute {task} in this repository. "
                   "Follow its verification and handoff instructions.")
        prompts.append(dict(task=task, title=title, phase=phase, detail=detail,
                            file=source, full=text[2:], command=command))
        index += f"### [{task} · {title}](prompts/{file.name})\n\n{detail}\n\n```text\n{command}\n```\n\n"

    template = Path(__file__).with_name("deck.template.html").read_text(encoding="utf-8")
    page = (template.replace("{{milestone}}", escape(milestone))
            .replace("{{folder}}", escape(root.name))
            .replace("{{topic}}", escape(topic))
            .replace("{{guide}}", escape(guide)))
    payload = json.dumps(prompts, ensure_ascii=False).replace("</", "<\\/")
    (root / "README.md").write_text(index.rstrip() + "\n", encoding="utf-8")
    (root.parent / f"{milestone}-prompts.html").write_text(page.replace("/*DATA*/", payload), encoding="utf-8")
    print("Generated", len(prompts), milestone, "prompts.")
