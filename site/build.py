#!/usr/bin/env python3
"""Builds the website (GitHub Pages) into an output folder.

Almost everything on the site comes from README.md, so the instructions only need to be kept up to
date in one place. style.css is copied as it is. index.html is both the home page and the template
for the other pages: its header, navigation and footer go on every page, and each
<!-- readme: ## Heading --> line in it is replaced by that README section.

Every other page is made from one or more README sections (see PAGES below). Links between README
sections are pointed at whichever page the section ended up on, and links to sections that aren't
on the site go to the README on GitHub. The build fails if a link inside the site points at a
heading that doesn't exist, so a renamed heading can't leave a broken link behind.

Needs pandoc. Usage: python3 site/build.py <output folder>
"""
import os
import re
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SITE = os.path.join(ROOT, "site")
REPO = "https://github.com/dark-inversion/Three-D-Velocity-Updated"

# file name, page title (also the h1 and the navigation link), description, README sections.
# A page made from one section loses that section's heading (the page title replaces it).
PAGES = [
    ("start.html", "Getting started",
     "How to start playing Three-D Velocity: the spoken tutorial, trying your controls, the practice range and your first flight.",
     ["Getting started"]),
    ("controls.html", "Controls and settings",
     "Keyboard, gamepad and flight stick controls for Three-D Velocity, and its settings.",
     ["Keyboard controls", "Gamepads and flight sticks", "Settings"]),
    ("modes.html", "Races and strike missions",
     "Race tracks, the spoken race track editor, strike missions and the mission editor in Three-D Velocity.",
     ["Race tracks and the track editor", "Strike missions and the mission editor"]),
    ("online.html", "Playing online",
     "How to play Three-D Velocity online: servers, accounts, death matches, races, co-op strikes, chat rooms, private messages and voice chat.",
     ["Playing online"]),
    ("server.html", "Hosting a server",
     "How to run a Three-D Velocity multiplayer server on Linux or Windows.",
     ["Hosting a server"]),
    ("help.html", "Troubleshooting",
     "Fixes for common problems with Three-D Velocity on Windows, Mac and Linux.",
     ["Troubleshooting"]),
]

TOPS = set()  # anchors of headings that became a page's h1

NAV = [("./", "Home and downloads", "index.html")] + [(p[0], p[1], p[0]) for p in PAGES] + \
      [(REPO, "Source code on GitHub", None)]


def slug(heading):
    """The anchor GitHub (and pandoc's gfm reader) gives a heading."""
    s = heading.strip().lower()
    s = re.sub(r"[^\w\- ]", "", s)
    return s.replace(" ", "-")


def sections(readme):
    """{heading text: (level, markdown from the heading up to the next heading of the same or higher level)}"""
    lines = readme.split("\n")
    heads = []
    in_code = False
    for i, line in enumerate(lines):
        if line.startswith("```"):
            in_code = not in_code
        m = None if in_code else re.match(r"(#{2,3}) (.+)$", line)
        if m:
            heads.append((i, len(m.group(1)), m.group(2)))
    result = {}
    for n, (i, level, text) in enumerate(heads):
        j = next((k for k, l, _ in heads[n + 1:] if l <= level), len(lines))
        result[text] = (level, "\n".join(lines[i:j]).strip() + "\n")
    return result, heads


def to_html(md, anchors, here):
    def fix(m):
        target = m.group(1)
        page = anchors.get(target)
        if page is None:
            return "](%s#%s)" % (REPO, target)  # a README section that isn't on the site
        if target in TOPS:  # the heading became the page's h1
            return "](#top)" if page == here else "](%s)" % page
        return "](#%s)" % target if page == here else "](%s#%s)" % (page, target)
    md = re.sub(r"\]\(#([^)]+)\)", fix, md)
    # Links to files in the repository point at GitHub.
    md = re.sub(r"\]\(((?:TDV|linux|mac|release-notes)/[^)]*|LICENSE|changelog\.md)\)",
                lambda m: "](%s/blob/master/%s)" % (REPO, m.group(1)), md)
    html = subprocess.run(["pandoc", "-f", "gfm", "-t", "html5", "--no-highlight"],
                          input=md, capture_output=True, text=True, check=True).stdout
    return html.replace("<th>", '<th scope="col">')


def nav_html(current):
    items = []
    for href, label, name in NAV:
        cur = ' aria-current="page"' if name == current else ""
        items.append('<li><a href="%s"%s>%s</a></li>' % (href, cur, label))
    return '<nav aria-label="Site">\n<ul>\n%s\n</ul>\n</nav>' % "\n".join(items)


def with_nav(html, current):
    return re.sub(r'<nav aria-label="Site">.*?</nav>', lambda m: nav_html(current), html, count=1, flags=re.S)


def check_links(out):
    """Every link to page.html#id inside the site must point at an id that exists."""
    ids = {}
    pages = {}
    for f in os.listdir(out):
        if f.endswith(".html"):
            with open(os.path.join(out, f), encoding="utf-8") as h:
                pages[f] = h.read()
            ids[f] = set(re.findall(r'\sid="([^"]+)"', pages[f]))
    bad = []
    for f, html in pages.items():
        for href in re.findall(r'href="([^"]+)"', html):
            if href.startswith(("http", "mailto:")) or href in ("./", "style.css"):
                continue
            page, _, frag = href.partition("#")
            page = page or f
            if page not in ids or (frag and frag not in ids[page]):
                bad.append("%s: %s" % (f, href))
    if bad:
        sys.exit("Broken links in the site:\n  " + "\n  ".join(bad))


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    shutil.copy(os.path.join(SITE, "style.css"), out)
    with open(os.path.join(ROOT, "README.md"), encoding="utf-8") as f:
        readme = f.read()
    with open(os.path.join(SITE, "index.html"), encoding="utf-8") as f:
        template = f.read()
    secs, heads = sections(readme)

    # Which page each README section and subsection lands on.
    placed = re.findall(r"<!-- readme: ## (.+?) -->", template)
    owner = {name: "index.html" for name in placed}
    for name, _, _, wanted in PAGES:
        for w in wanted:
            owner[w] = name
    anchors = {}
    current = None
    for _, level, text in heads:
        if level == 2:
            current = owner.get(text)
        if current:
            anchors[slug(text)] = current
    for name, _, _, wanted in PAGES:  # a one-section page's own heading is its h1: link to the top
        if len(wanted) == 1:
            anchors[slug(wanted[0])] = name
            TOPS.add(slug(wanted[0]))

    # Home page.
    index = with_nav(template, "index.html")
    for name in placed:
        if name not in secs:
            sys.exit("index.html asks for a README section that doesn't exist: " + name)
        index = index.replace("<!-- readme: ## %s -->" % name, to_html(secs[name][1], anchors, "index.html"))
    with open(os.path.join(out, "index.html"), "w", encoding="utf-8") as f:
        f.write(index)

    # The other pages.
    head = template[:template.index('<main id="main">') + len('<main id="main">')]
    foot = template[template.index("</main>"):]
    for name, title, description, wanted in PAGES:
        parts = []
        for w in wanted:
            if w not in secs:
                sys.exit("%s asks for a README section that doesn't exist: %s" % (name, w))
            parts.append(secs[w][1])
        md = "\n".join(parts)
        if len(wanted) == 1:  # drop the heading, and move its subsections up a level
            md = md.split("\n", 1)[1].replace("\n### ", "\n## ")
        body = to_html(md, anchors, name)
        h = re.sub(r"<title>[^<]*</title>", "<title>%s: Three-D Velocity</title>" % title, head)
        h = re.sub(r'<meta name="description" content="[^"]*">', '<meta name="description" content="%s">' % description, h)
        h = with_nav(h, name)
        with open(os.path.join(out, name), "w", encoding="utf-8") as f:
            f.write(h + '\n<h1 id="top">%s</h1>\n' % title + body + foot)

    check_links(out)
    print("Built the site in " + out)


if __name__ == "__main__":
    main()
