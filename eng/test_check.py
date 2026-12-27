"""Run with python eng/test_check.py or unittest discovery."""
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

if __package__:
    from . import check
else:
    import check


class WorktreeInputs(unittest.TestCase):
    def test_deleted_source_is_not_checked_but_links_to_it_still_fail(self):
        with TemporaryDirectory() as folder, patch.object(check, "ROOT", Path(folder)):
            (check.ROOT / ".git").touch()
            doc = check.ROOT / "plan.md"
            doc.write_text("[role](old.cs)", encoding="utf-8")
            paths = b"plan.md\x00old.cs\x00"
            with patch.object(check.subprocess, "check_output", return_value=paths):
                files = check.source_files()
            self.assertEqual([doc], files)
            self.assertIn("Missing link target", next(check.check_tree(files)))


class DocumentationLinks(unittest.TestCase):
    def errors(self, body, **others):
        with TemporaryDirectory() as folder, patch.object(check, "ROOT", Path(folder)):
            sources = []
            for name, text in {"docs/start.md": body, **others}.items():
                path = check.ROOT / name
                path.parent.mkdir(exist_ok=True, parents=True)
                path.write_text(text, encoding="utf-8")
                sources.append(path)
            return list(check.check_tree(sources))

    def test_local_links_with_titles_queries_and_encoded_fragments(self):
        body = """# 开始
[这里](#开始) [root](../) [guide](../User%20Guide.md?v=1#%E9%85%8D%E7%BD%AE-v2 "Guide")
[again](<../User Guide.md#配置-v2-1>) [code](../code.py#L2)
[manual]: ../User%20Guide.md#api-v1
[![preview](diagram(1).png)](<../Manual (2).md> "More")
"""
        files = {
            "User Guide.md": "## 配置 `V2`\n## 配置 V2\n\nAPI-v1\n---\n",
            "docs/diagram(1).png": "",
            "Manual (2).md": "",
            "code.py": "",
        }
        self.assertEqual([], self.errors(body, **files))

    def test_renamed_heading_and_missing_files_report_original_lines(self):
        body = """# Start
[old](more.md#old) [same page](#start-1)
[![image](absent.png)](old.md)
[ref]: Missing.md
<a href="MORE.md">case</a>
"""
        errors = self.errors(body, **{"docs/more.md": "# New"})
        self.assertEqual([
            "docs/start.md:2: Missing Markdown anchor: more.md#old",
            "docs/start.md:2: Missing Markdown anchor: #start-1",
            "docs/start.md:3: Missing link target: absent.png",
            "docs/start.md:3: Missing link target: old.md",
            "docs/start.md:4: Missing link target: Missing.md",
            "docs/start.md:5: Missing link target: MORE.md",
        ], errors)

    def test_examples_are_neither_links_nor_headings(self):
        body = """`[inline](bad.md)` and `` `[nested](bad.md)` ``
    [indented](bad.md)
````markdown
```
# Fake
[example](bad.md)
````
> ~~~
> [quoted](bad.md)
> ~~~
```[inline](bad.md)``` [real](#fake)
"""
        self.assertEqual(["docs/start.md:11: Missing Markdown anchor: #fake"], self.errors(body))

    def test_heading_text_uses_code_content_and_link_labels(self):
        body = """## [Build](#build-a--b) `A--B` ##
## `[label](sample.md)`
[literal](#labelsamplemd)
"""
        self.assertEqual([], self.errors(body))

    def test_offsite_urls_are_ignored(self):
        body = "[web](https://invalid.example/#x) [a](//invalid.example) [b](mailto:hi@example.org)"
        self.assertEqual([], self.errors(body))

    def test_invalid_local_paths_and_escapes(self):
        cases = {
            "Link leaves repository": ["../../a", "%2e%2e/%2E%2E/a", r"..\..\a"],
            "Absolute local path": ["/tmp/a", r"D:\work\a", "C:/work/a", r"\\host\a",
                                    "file:///tmp/a", "%2Ftmp/a", "D%3A%5Cwork%5Ca"],
            "Invalid URL encoding": ["bad%zz", "bad%ff", "#%E9"],
        }
        for reason, links in cases.items():
            for link in links:
                with self.subTest(link=link):
                    self.assertEqual([f"docs/start.md:1: {reason}: {link}"], self.errors(f"[x]({link})"))


if __name__ == "__main__":
    unittest.main()
