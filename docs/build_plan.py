"""Generate the standalone engine reading edition and verify internal links."""
from pathlib import Path
from html import escape
from math import sin, exp
from urllib.parse import urlsplit

from bs4 import BeautifulSoup
from markdown_it import MarkdownIt

ROOT = Path(__file__).resolve().parent
FILES = {"engine": "Engine-plan.html"}
DECKS = {
    "E1-prompts.html": "E1 · Foundation",
    "E2-prompts.html": "E2 · Graphics",
    "E3-prompts.html": "E3 · ECS and scenes",
    "E4-prompts.html": "E4 · Visual editor",
}
MD = MarkdownIt("commonmark", {"html": False}).enable("table")


def read(name):
    return (ROOT / name).read_text(encoding="utf-8")


STYLE = read("reader.css")
SCRIPT = """
const chapters=[...document.querySelectorAll('article')],links=[...document.querySelectorAll('nav a')];
let index=-1;
function track(){
 const current=Math.max(0,chapters.findLastIndex(e=>e.getBoundingClientRect().top<=100));
 if(current===index)return;
 index=current;
 links.forEach((a,j)=>{
  a.classList.toggle('active',j===index);
  if(j===index)a.setAttribute('aria-current','location');
  else a.removeAttribute('aria-current');
 });
 const aside=document.querySelector('aside'),link=links[index];
 if(getComputedStyle(aside).position==='sticky'){
  const rect=link.getBoundingClientRect(),box=aside.getBoundingClientRect();
  if(rect.bottom>box.bottom||rect.top<box.top)aside.scrollTop+=rect.top-box.top-box.height/2;
 }
}
addEventListener('scroll',track,{passive:true});
addEventListener('load',track);track()
"""


def terrain_header():
    """An isometric height grid for the engine edition."""
    def sample(x, z):
        h = 98 * exp(-((x - 11)**2 + (z - 9)**2) / 19)
        h += 58 * exp(-((x - 19)**2 + (z - 14)**2) / 21)
        h += 6 * sin((x + z) / 2)
        return f"{388 + (x-z)*17},{113 + (x+z-16)*5-h:.1f}"

    grid = []
    for z in range(25):
        for line in ([sample(x, z) for x in range(25)], [sample(z, x) for x in range(25)]):
            grid.append('<polyline points="' + ' '.join(line) + '"/>')
    return ('<svg viewBox="0 0 680 240" fill="none" stroke="#7ee1d2" stroke-width="1" '
            'aria-hidden="true">' + ''.join(grid) + '</svg>')


def chapter(path, index):
    slug = path.stem
    doc = BeautifulSoup(MD.render(path.read_text(encoding="utf-8")), "html.parser")
    for a in doc.find_all("a", href=True):
        url = urlsplit(a["href"])
        if url.path.startswith("../") and url.path[3:] in DECKS:
            a["href"] = a["href"][3:]
            continue
        if url.scheme or not url.path.endswith(".md"):
            continue
        target = (path.parent / url.path).resolve()
        if not target.is_file() or target.parent.parent != ROOT:
            raise ValueError(f"{path.name} references {target}")
        prefix = "" if path.parent == target.parent else FILES[target.parent.name]
        a["href"] = prefix + "#" + target.stem
    title = escape(doc.h1.get_text())
    nav = f'<a href="#{slug}"><span>{index:02d}</span> {title}</a>'
    toc = []
    for j, h in enumerate(doc.find_all("h2")):
        h["id"] = f"{slug}-{j}"
        toc.append(f'<a href="#{h["id"]}">{escape(h.get_text())}</a>')
        h.wrap(doc.new_tag("a", attrs={"class": "link", "href": "#" + h["id"]}))
    if len(toc) >= 3:
        toc_html = '<details><summary>In this chapter</summary><div class="inpage">'
        toc_html += ''.join(toc) + '</div></details>'
        doc.h1.find_next_sibling("p").insert_after(BeautifulSoup(toc_html, "html.parser"))
    for table in doc.select("table"):
        table.wrap(doc.new_tag("div", attrs={"class": "scroll"}))
    html = str(doc)
    if slug == "09-editor":
        html = html.replace(
            '<p><a href="../Engine-plan.html#09-editor-0">Open the interactive workspace schematic</a></p>',
            read("workspace.html")
        )
        if 'class="wire"' not in html:
            raise ValueError("Missing editor workspace")
    return nav, f'<article id="{slug}"><div class="meta">Chapter {index:02d}</div>{html}</article>'


def edition(section):
    pages = sorted((ROOT / section).glob("[0-9][0-9]-*.md"))
    nav, sections = zip(*(chapter(p, i) for i, p in enumerate(pages)))
    title = "Alpine Engine"
    kicker = "Engine &amp; editor &nbsp; / &nbsp; Technical plan 01"
    subtitle = "A reusable C# runtime and visual editor for Windows and macOS."
    links = ''.join(f'<a class="companion" href="{file}">{label} prompts ↗</a>'
                    for file, label in DECKS.items())
    header = terrain_header()
    return f"""<!doctype html>
<html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title} · {kicker.split(' &nbsp;')[0]}</title><style>{STYLE}</style></head>
<body class="{section}"><header>{header}
<div class="wrap"><div class="kicker">{kicker}</div><h1>{title}</h1>
<p>{subtitle}</p></div></header>
<div class="wrap layout"><aside>{links}<div class="meta">Contents</div>
<nav aria-label="Chapters">{''.join(nav)}</nav>
<p class="sub">Use ⌘F or Ctrl+F to search all chapters.</p></aside>
<main id="content">{''.join(sections)}</main></div>
<script>{SCRIPT}</script></body></html>"""


def validate(editions):
    docs = {name: BeautifulSoup(src, "html.parser") for name, src in editions.items()}
    for name, doc in docs.items():
        ids = [tag["id"] for tag in doc.select("[id]")]
        if len(set(ids)) != len(ids):
            raise ValueError(f"Duplicate anchor in {name}")
        for a in doc.select("a[href]"):
            url = urlsplit(a["href"])
            if url.scheme == "https":
                continue
            if url.path in DECKS:
                if not (ROOT / url.path).is_file():
                    raise ValueError(f"Missing prompt deck {url.path}")
                continue
            target = docs[url.path or name]
            if url.fragment and target.find(id=url.fragment) is None:
                raise ValueError(f"Bad link from {name} to {a['href']}")
        for table in doc.select("table"):
            n = len(table.select("th"))
            if any(len(row.select("td")) != n for row in table.select("tbody tr")):
                raise ValueError(f"Table columns in {name}")
        print(name, len(doc.select("article")), "chapters,", len(doc.select("table")), "tables")


if __name__ == "__main__":
    editions = {name: edition(section) for section, name in FILES.items()}
    validate(editions)
    for name, src in editions.items():
        (ROOT / name).write_text(src, encoding="utf-8")
