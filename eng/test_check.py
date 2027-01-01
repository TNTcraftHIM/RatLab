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
    def test_export_skips_local_build_trees_even_when_its_parent_is_an_artifact(self):
        with TemporaryDirectory() as folder, patch.object(check, "ROOT", Path(folder) / ".artifacts" / "source"):
            for name in (".ratlab-local/run", "plugin/obj", "bin", "guide/node_modules", "src"):
                target = check.ROOT / name
                target.mkdir(parents=True)
                (target / "probe.md").write_text("test", encoding="utf-8")
            self.assertEqual([check.ROOT / "src/probe.md"], check.source_files())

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


class ProjectGraph(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.solution = self.root / "RatLab.slnx"
        self.qol = self.root / "src/RatLab.QoL/RatLab.QoL.csproj"
        for source in (check.ROOT / "RatLab.slnx", *check.ROOT.glob("src/*/*.csproj"),
                       *check.ROOT.glob("tests/*/*.csproj")):
            target = self.root / source.relative_to(check.ROOT)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(source.read_bytes())

    def errors(self, omit=None):
        with patch.object(check, "ROOT", self.root):
            files = (p for p in self.root.rglob("*") if p.is_file() and p.name != omit)
            return list(check.check_graph(files))

    def test_api_reference_uses_the_project_path_on_both_platforms(self):
        self.assertEqual([], self.errors())
        valid = r"..\RatLab.API\RatLab.API.csproj"
        for path in (valid, "../absent/RatLab.API.csproj", "../ratlab.api/RatLab.API.csproj"):
            with self.subTest(path=path):
                self.qol.write_text(f'<Project><ProjectReference Include="{path}" /></Project>', encoding="utf-8")
                if path == valid:
                    self.assertEqual([], self.errors())
                else:
                    self.assertIn("RatLab.QoL.csproj", "\n".join(self.errors()))

    def test_rooms_depends_only_on_the_api_and_maploader_is_retired(self):
        self.assertEqual([], self.errors())
        loader = self.root / "extensions/RatLab.MapLoader/RatLab.MapLoader.csproj"
        rooms = self.root / "extensions/RatLab.Rooms/RatLab.Rooms.csproj"
        api = "../../src/RatLab.API/RatLab.API.csproj"
        snapshot = r"..\RatLab.MapLoader\RatLab.MapLoader.csproj"

        def reference(project, paths):
            project.parent.mkdir(parents=True, exist_ok=True)
            project.write_text(f'<Project><ProjectReference Include="{paths}" /></Project>', encoding="utf-8")

        reference(rooms, api)
        self.assertEqual([], self.errors())
        for extra in (snapshot, "../../src/RatLab.Advanced/RatLab.Advanced.csproj"):
            with self.subTest(reference=extra):
                reference(rooms, f"{api};{extra}")
                self.assertIn(rooms.name, "\n".join(self.errors()))
        reference(rooms, api)
        reference(loader, api)
        self.assertIn(loader.name, "\n".join(self.errors()))

    def test_plugin_cannot_embed_peer_implementation_or_reference_it_as_a_dll(self):
        api = self.root / "src/RatLab.API/RatLab.API.csproj"
        practice = self.root / "extensions/Practice/RatLab.Practice.csproj"
        practice.parent.mkdir(parents=True)
        practice.write_text('<Project><Compile Include="../../src/RatLab.API/Capture.cs" /></Project>', encoding="utf-8")
        room = self.root / "extensions/TestRoom/RatLab.TestRoom.csproj"
        room.parent.mkdir(parents=True)
        room.write_text('<Project><Import Project="../Practice/SinglePlayer.props" />'
                        '<Compile Include="../Practice/*.cs" /></Project>', encoding="utf-8")
        local = '<Compile Include="../Shared/Common.cs" /><Reference Include="$(Managed)/UnityEngine.UI.dll" />'
        api.write_text(f"<Project>{local}</Project>", encoding="utf-8")
        self.assertEqual([], self.errors())
        for item in (r'<Compile Include="Local.cs;..\RatLab.Config\NativePanel.cs" />',
                     '<Compile Include="$(RatLabRoot)src/RatLab.Advanced/Rules/*.cs" />',
                     '<Compile Include="../../extensions/TestRoom/*.cs" />',
                     '<Import Project="$(RatLabRoot)extensions/Practice/SinglePlayer.props" />',
                     '<Reference Include="$(Managed)/SokLoc.dll;$(Plugins)/RatLab.Rooms.dll" />',
                     '<Reference Include="RatLab.Practice, Version=1.0.0.0" />',
                     '<Reference Include="RatLab.TestRoom" />'):
            with self.subTest(item=item):
                api.write_text(f"<Project>{local}{item}</Project>", encoding="utf-8")
                self.assertIn(api.name, "\n".join(self.errors()))

    def test_assembly_hint_paths_follow_the_same_module_boundaries_as_include(self):
        original = self.qol.read_text(encoding="utf-8")
        for name, allowed in (("UnityEngine.UI", True), ("RatLab.API", True),
                              ("RatLab.Rooms", False), ("RatLab.MapLoader", False),
                              ("RatLab.Practice", False), ("RatLab.TestRoom", False)):
            hint = rf"$(Libs)\{name}.dll"
            for ref in (f'<Reference Include="$(Lib)" HintPath="{hint}" />',
                        f'<Reference Include="$(Lib)"><HintPath>{hint}</HintPath></Reference>'):
                with self.subTest(reference=ref):
                    item = f"<PropertyGroup><Lib>{name}</Lib></PropertyGroup><ItemGroup>{ref}</ItemGroup>"
                    self.qol.write_text(original.replace("</Project>", item + "</Project>"), encoding="utf-8")
                    if allowed:
                        self.assertEqual([], self.errors())
                    else:
                        self.assertIn(hint, "\n".join(self.errors()))

    def test_solution_and_projects_must_be_in_the_source_inventory(self):
        for name in ("RatLab.slnx", "RatLab.Config.csproj", "RatLab.ContractCheck.csproj"):
            with self.subTest(name=name):
                self.assertIn(name, "\n".join(self.errors(omit=name)))

    def test_same_named_project_in_another_directory_is_not_a_module(self):
        copy = self.root / "src/Other/RatLab.QoL.csproj"
        copy.parent.mkdir()
        copy.write_bytes(self.qol.read_bytes())
        self.assertIn("src/Other/RatLab.QoL.csproj", "\n".join(self.errors()))

    def test_solution_includes_each_required_project_once_and_no_local_probe(self):
        original = self.solution.read_text(encoding="utf-8")
        config = '<Project Path="src/RatLab.Config/RatLab.Config.csproj" />'
        probe = '<Project Path="tests/RatLab.LocalPair/RatLab.LocalPair.csproj" />'
        for replacement in ("", config + config, config + probe):
            with self.subTest(replacement=replacement):
                self.solution.write_text(original.replace(config, replacement), encoding="utf-8")
                self.assertIn("RatLab.slnx", "\n".join(self.errors()))


class SkillMetadata(unittest.TestCase):
    metadata = "---\nname: ratlab-test\ndescription: 核对交付件。\n---\n\n检查内容。\n"
    prompt = '  default_prompt: "检查 C# 时使用 $ratlab-test 核对交付件。"'

    def errors(self, metadata=metadata, prompt=prompt):
        with TemporaryDirectory() as folder, patch.object(check, "ROOT", Path(folder)):
            skill = check.ROOT / ".agents/skills/ratlab-test"
            (skill / "agents").mkdir(parents=True)
            (skill / "SKILL.md").write_text(metadata, encoding="utf-8")
            (skill / "agents/openai.yaml").write_text(f"interface:\n{prompt}\n", encoding="utf-8")
            return list(check.check_skills())

    def test_description_closing_marker_and_instructions_are_required(self):
        self.assertEqual([], self.errors())
        for text in (self.metadata.replace("核对交付件。", "  "), self.metadata.replace("核对交付件。", '""'),
                     self.metadata.replace("\n---\n", "\n"), self.metadata.replace("检查内容。", "  ")):
            with self.subTest(text=text):
                self.assertEqual(["Invalid skill metadata: ratlab-test"], self.errors(metadata=text))

    def test_prompt_must_name_the_skill_outside_comments(self):
        for line in ('  # default_prompt: "$ratlab-test"', '  default_prompt: "测试" # $ratlab-test',
                     '  display_name: "$ratlab-test"', '  default_prompt: "$ratlab-test-extra"'):
            with self.subTest(line=line):
                self.assertEqual(["Invalid default prompt: ratlab-test"], self.errors(prompt=line))


class NumberSources(unittest.TestCase):
    def test_a_renamed_constant_or_a_deleted_file_is_reported(self):
        code = {"src/RatLab.Advanced/Rules/Aim.cs": "const float Reach = 1f;"}
        row = "| 射程 | `Rules/Aim.cs Reach` | 房主 |\n"
        self.assertEqual([], list(check.check_numbers(row, code)))
        self.assertEqual(["docs/research/numbers.md:1: src/RatLab.Advanced/Rules/Aim.cs has no Range"],
                         list(check.check_numbers(row.replace("Reach", "Range"), code)))
        self.assertEqual(["docs/research/numbers.md:1: Missing source: src/RatLab.Advanced/Rules/Gone.cs"],
                         list(check.check_numbers(row.replace("Aim", "Gone"), code)))

    def test_a_matching_filename_elsewhere_cannot_hide_a_move(self):
        code = {"src/RatLab.Advanced/Rats/Scout.cs": "Minimum"}
        row = "| 侦察员 | `Scout.cs Minimum` |"
        self.assertEqual(["docs/research/numbers.md:1: Missing source: src/RatLab.Advanced/Scout.cs"],
                         list(check.check_numbers(row, code)))

    def test_every_symbol_in_a_sibling_project_is_checked(self):
        code = {"src/RatLab.QoL/Rules/Teams.cs": "DefaultSeats MaxSeats"}
        row = "| 人数 | `../RatLab.QoL/Rules/Teams.cs DefaultSeats MaxSeats` |"
        self.assertEqual([], list(check.check_numbers(row, code)))
        self.assertEqual(["docs/research/numbers.md:1: src/RatLab.QoL/Rules/Teams.cs has no Seats"],
                         list(check.check_numbers(row.replace("MaxSeats", "Seats"), code)))

    def test_map_paths_start_in_rooms_only_for_that_section(self):
        code = {"extensions/RatLab.Rooms/Storm.cs": "Time", "extensions/Practice/RoomPlan.cs": "Step",
                "src/RatLab.Advanced/Storm.cs": "Delay"}
        rows = ("## 地图\n| 房间 | `Storm.cs Time` `../Practice/RoomPlan.cs Step` |\n"
                "## 房规\n| 延时 | `Storm.cs Delay` |")
        self.assertEqual([], list(check.check_numbers(rows, code)))
        self.assertEqual(["docs/research/numbers.md:2: extensions/RatLab.Rooms/Storm.cs has no Delay"],
                         list(check.check_numbers(rows.replace("Time", "Delay"), code)))

    def test_code_column_requires_a_file_and_symbols_for_each_reference(self):
        table = "| 名称和数值 | 代码 | 依据 |\n| --- | --- | --- |\n"
        code = {"src/RatLab.Advanced/Aim.cs": "Reach"}
        for source in ("`Reach`", "`Aim.cs`", "`Aim.cs Reach` `Range`", ""):
            with self.subTest(source=source):
                row = f"| 射程 | {source} | `Reach` |"
                self.assertEqual(["docs/research/numbers.md:3: Expected `file.cs symbol` in code column"],
                                 list(check.check_numbers(table + row, code)))
        self.assertEqual([], list(check.check_numbers(table + "| 射程 | `Aim.cs Reach` | `Reach` |", code)))

    def test_distance_notes_match_dotted_symbols_literally(self):
        row = "| 距离 | 使用 `Reach.cs bounds.extents.x`，单位是米 |"
        code = {"src/RatLab.Advanced/Reach.cs": "bounds.extents.y; other.extents.x;"}
        self.assertEqual(["docs/research/numbers.md:1: src/RatLab.Advanced/Reach.cs has no bounds.extents.x"],
                         list(check.check_numbers(row, code)))


class OpenItems(unittest.TestCase):
    TABLE = "| 编号 | 场景 | 做到什么算完 |\n| --- | --- | --- |\n"

    def errors(self, body):
        return [error.split(": ", 1)[1] for error in check.check_ledger(body)]

    def test_numbers_are_unique_across_tables(self):
        body = f"{self.TABLE}| T1 | 换图 | 灯光恢复 |\n\n## 旧版\n\n{self.TABLE}| T1 | 送笼 | 仍是 ×2 |\n"
        self.assertEqual(["Duplicate item number: T1"], self.errors(body))

    def test_an_item_without_a_finish_line_is_rejected(self):
        self.assertEqual(["Incomplete item: T1"], self.errors(f"{self.TABLE}| T1 | 换图 | |\n"))
        self.assertEqual(["Incomplete item: T1"], self.errors(f"{self.TABLE}| T1 | 换图 |\n"))
        self.assertEqual(["Missing column 做到什么算完"], self.errors("| 编号 | 场景 |\n| --- | --- |\n| T1 | 换图 |\n"))

    def test_blank_numbers_and_indented_rows_are_still_items(self):
        self.assertEqual(["Invalid item number:", "Incomplete item:"],
                         [error.strip() for error in self.errors(f"{self.TABLE}| | 换图 | 灯光恢复 |\n")])
        body = f"{self.TABLE}| T1 | 换图 | 灯光恢复 |\n | T1 | 送笼 | 仍是 ×2 |\n"
        self.assertEqual(["Duplicate item number: T1"], self.errors(body))

    def test_only_the_line_under_the_header_is_a_separator(self):
        self.assertEqual(["Invalid item number: -"], self.errors(f"{self.TABLE}| - | - | - |\n"))
        self.assertEqual(["Invalid item number:", "Incomplete item:"],
                         [error.strip() for error in self.errors(f"{self.TABLE}|\n")])

    def test_a_blank_line_does_not_hide_the_items_after_it(self):
        body = f"{self.TABLE}| T1 | 换图 | 灯光恢复 |\n\n| T2 | 送笼 | |\n"
        self.assertEqual(["Item outside its table: T2"], self.errors(body))

    def test_an_escaped_pipe_stays_inside_its_cell(self):
        self.assertEqual([], self.errors(f"{self.TABLE}| T1 | 换图 | 灯光 \\| 音效 |\n"))

    def test_entries_must_be_readable(self):
        with TemporaryDirectory() as folder, patch.object(check, "ROOT", Path(folder)):
            (Path(folder) / "docs").mkdir()
            (Path(folder) / "docs/status.md").write_bytes(b"\xff\xfe")
            self.assertEqual(["Missing, empty or unreadable: AGENTS.md", "Missing, empty or unreadable: docs/status.md"],
                             list(check.check_entries()))
            (Path(folder) / "docs/status.md").write_text("# 状态\n", encoding="utf-8")
            # Carriage returns count too: 33,000 bytes on disk, 22,000 after newline conversion.
            (Path(folder) / "AGENTS.md").write_bytes(b"x\r\n" * 11_000)
            self.assertEqual(["AGENTS.md exceeds the default 32 KiB that Codex loads"], list(check.check_entries()))

    def test_finished_marks_are_not_numbers(self):
        self.assertEqual(["Invalid item number: ~~T1~~"], self.errors(f"{self.TABLE}| ~~T1~~ | 换图 | 灯光恢复 |\n"))

    def test_other_tables_and_valid_items_pass(self):
        body = f"| 现在的基线 | 值 |\n| --- | --- |\n| 游戏 | |\n\n{self.TABLE}| T1 | 换图 | 灯光恢复 |\n| T2 | 送笼 | 仍是 ×2 |\n"
        self.assertEqual([], self.errors(body))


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

    def test_a_written_id_is_an_anchor_beside_the_heading_text(self):
        body = """## <a id="scout" href="#scout"><img src="start.md" alt="icon"></a>&nbsp;Look out
[both](#scout) [ways](#look-out) [neither](#icon) `<a id="fake">` [code](#fake)
"""
        self.assertEqual(["docs/start.md:2: Missing Markdown anchor: #icon",
                          "docs/start.md:2: Missing Markdown anchor: #fake"], self.errors(body))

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
