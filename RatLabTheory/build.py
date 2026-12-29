"""发布 RatLabTheory 的单文件读本。源文也可直接作为 Markdown 阅读。"""
import argparse
import html
import re
from pathlib import Path

import markdown


ROOT = Path(__file__).resolve().parent
WIDGETS = ("door", "intel", "swap", "card")


def assemble():
    paper = (ROOT / "paper.md").read_text(encoding="utf-8")
    template = (ROOT / "reader.html.in").read_text(encoding="utf-8")
    nav, index, pages, seen = [], [], [], []
    sections = re.split(r"^## ([^\n]+)\n", paper, flags=re.M)
    for part, section in zip(sections[1::2], sections[2::2]):
        chapters = re.split(r"^### ([^\n]+)\n", section, flags=re.M)
        if chapters[0].strip() or len(chapters) < 3:
            raise ValueError(f"分篇须直接接章节标题：{part}")
        group = html.escape(part.strip())
        start = len(nav)
        for heading, body in zip(chapters[1::2], chapters[2::2]):
            number, title = heading.split(maxsplit=1)
            if number != f"{len(nav):02d}":
                raise ValueError(f"章号应从 00 连续递增，遇到 {heading}")
            slug = "ch" + number
            title = html.escape(title.strip())
            nav.append(f'<a href="#{slug}"><span>{number}</span>{title}</a>')
            # Markdown 里表格和文字本身包含足够信息。互动部分离线加载，印刷时使用静态对照。
            section_html = markdown.markdown(
                re.sub(r"^#### ", "### ", body, flags=re.M),
                extensions=["tables", "sane_lists"],
            )
            for key in WIDGETS:
                mark = f"<!-- lab {key} -->"
                if mark in section_html:
                    seen.extend([key] * section_html.count(mark))
                    label = "worksheet" if key == "card" else "experiment"
                    widget = (ROOT / "labs" / f"{key}.html").read_text(encoding="utf-8")
                    section_html = section_html.replace(mark, f'<figure class="{label}">{widget}</figure>')
            pages.append(
                f'<section class="chapter" id="{slug}" data-part="{group}">'
                f'<header class="eyebrow"><span>{number}</span>{group}</header>'
                f'<h2>{title}</h2>\n{section_html}\n</section>'
            )
        index.append(f'<div class="toc-part"><h2>{group}</h2>{"".join(nav[start:])}</div>')
    if not nav or sorted(seen) != sorted(WIDGETS) or paper.count("<!-- lab ") != len(seen):
        raise ValueError("请检查章节和各实验的嵌入位置")
    for slot, items in (("@@PAGES@@", pages), ("@@NAV@@", nav), ("@@INDEX@@", index)):
        if template.count(slot) != 1:
            raise ValueError(f"请保留一个 {slot} 插入点")
        template = template.replace(slot, "\n".join(items))
    return template


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=ROOT / ".artifacts")
    args = parser.parse_args()
    document = assemble()
    args.out.mkdir(parents=True, exist_ok=True)
    target = args.out / "RatLabTheory.html"
    target.write_text(document, encoding="utf-8")
    print(target)
