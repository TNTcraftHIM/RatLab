"""Exercise the real offline catalogue without writing generated files."""
from collections import Counter
import csv
import json
import re
import unittest
from unittest.mock import patch

import budget
import build


class CatalogueTests(unittest.TestCase):
    def setUp(self):
        data = budget.HERE / "data"
        self.roles = budget.load_json(data / "abilities.json")
        self.ideas = budget.load_json(data / "ideas.json")
        self.effects = budget.load_json(data / "effects.json")
        self.types = self.effects["types"]
        self.by_id = {role["id"]: role for role in self.roles}
        self.moves = {m["id"]: m for role in self.roles for m in role["moves"]}
        self.move = self.by_id["trickster"]["moves"][0]

    def validate(self):
        budget.validate(self.roles, self.ideas, self.effects)

    def reject(self, record, field, *values):
        for value in values:
            with self.subTest(field=field, value=value), patch.dict(record, {field: value}):
                with self.assertRaises(ValueError):
                    self.validate()

    def test_loader_rejects_duplicate_keys_at_any_depth_and_non_finite_numbers(self):
        for data in ('{"a":1,"a":2}', r'[{"groups":{"free":[],"\u0066ree":[]}}]',
                     '{"F":1,"F":1}', 'NaN', '-Infinity', 'Infinity', '1e400'):
            with self.subTest(data=data), patch.object(budget.Path, "read_text", return_value=data):
                with self.assertRaises(ValueError):
                    budget.load_json("test.json")

    def test_embedded_json_round_trips_without_closing_the_script(self):
        self.move["intent"] = '中文 "</script><p>\n& __EFFECTS__ __SCORE_CODE__ __VERSION__'
        self.types["point"]["rule"] = "</SCRIPT> __ABILITIES__"
        with patch.object(budget, "load_json", return_value=self.effects):
            page = budget.render_budget(self.roles, self.ideas)
        self.assertIn("__VERSION__", page)
        source = (budget.HERE / "score.js").read_text(encoding="utf-8")
        self.assertTrue(source.strip())
        self.assertIn(source, page)
        for variable, expected in (("catalogue", self.roles), ("model", self.effects)):
            declaration = re.search(rf"^\s*const {variable}\s*=\s*", page, re.M)
            self.assertIsNotNone(declaration)
            start = declaration.end()
            decoded, end = json.JSONDecoder().raw_decode(page, start)
            self.assertNotIn("<", page[start:end])
            self.assertNotIn("__VERSION__", page[start:end])
            self.assertEqual(decoded, expected)

    def test_missing_or_repeated_template_slots_are_an_error(self):
        read = budget.Path.read_text

        def read_template(path, **kwargs):
            return altered if path == budget.HERE / "balance.html" else read(path, **kwargs)

        template = "__ABILITIES__ __EFFECTS__ __SCORE_CODE__"
        for token in template.split():
            for replacement in ("", token * 2):
                altered = template.replace(token, replacement)
                with self.subTest(token=token, replacement=replacement), patch.object(
                        budget.Path, "read_text", read_template):
                    with self.assertRaisesRegex(ValueError, token):
                        budget.render_budget(self.roles, self.ideas)

    def test_non_finite_metadata_cannot_escape_into_json(self):
        self.move["sample"] = float("nan")
        with self.assertRaises(ValueError):
            budget.render_budget(self.roles, self.ideas)

    def test_unique_ids_and_action_ownership(self):
        fighter = self.by_id["fighter"]
        first, second = fighter["moves"]
        # Keep both action IDs valid so only the duplicate role can fail.
        listen = self.by_id["listen"]
        with patch.dict(listen["moves"][0], id="scarecrow.ping", resourceKey="self.scarecrow.ping"):
            self.reject(listen, "id", "scarecrow")
        with patch.dict(second, resourceKey=first["resourceKey"]):
            self.reject(second, "id", first["id"])
        self.reject(second, "id", "scout.escape", "fighter.", "fighter.a.b")
        self.reject(fighter, "moves", [first])

    def test_drawable_role_ids_match_the_game(self):
        source = (budget.HERE.parent / "src/RatLab.Advanced/Rules/JobDraw.cs").read_text(encoding="utf-8")
        for kind, enum in (("rat", "Job"), ("style", "ChefStyle")):
            # None fills unassigned seats and has no ability card.
            drawn = {name.lower() for name in re.findall(rf"\b{enum}\.(\w+)", source) if name != "None"}
            self.assertEqual({r["id"] for r in self.roles if r["kind"] == kind}, drawn)

    def test_drawable_styles_must_cover_the_whole_menu_once(self):
        source = budget.HERE.parent / "src/RatLab.Advanced/Rules/JobDraw.cs"
        read = budget.Path.read_text
        code = read(source, encoding="utf-8")
        index = build.settings_index()
        for key in budget.chef_styles(code):
            self.assertIn("[Chef] " + key, index)
        token = "ChefStyle.Listen,"
        for replacement in ("", token * 2):
            def altered(path, **kwargs):
                return code.replace(token, replacement) if path == source else read(path, **kwargs)

            with self.subTest(replacement=replacement), patch.object(budget.Path, "read_text", altered):
                with self.assertRaisesRegex(ValueError, "Missing or duplicate chef styles"):
                    self.validate()

    def test_draw_restrictions_are_shared_by_roster_and_rotation(self):
        jobs = {i["name"]: i["job"] for i in self.ideas if "job" in i}
        self.assertEqual(len(jobs), 10)
        self.assertEqual({name for name, job in jobs.items() if job["group"] == "先锋"},
                         {"欺诈师", "格斗家", "傀儡师", "大力士"})
        self.assertEqual({name for name, job in jobs.items() if job["group"] == "支援"},
                         {"通灵师", "萨满", "魔术师"})
        self.assertEqual({name for name, job in jobs.items() if job.get("repeatable")},
                         {"侦察员", "欺诈师", "飞鼠"})
        self.assertEqual({name for name, job in jobs.items() if job.get("needsTeammate")},
                         {"魔术师", "傀儡师"})

    def test_rotation_uses_the_current_skills_cage_permission(self):
        allowed = {i["name"] for i in self.ideas if i.get("job", {}).get("inCage")}
        self.assertEqual(allowed, {"通灵师", "魔术师"})
        rules = (budget.HERE.parent / "src/RatLab.Advanced/Rules/SkillRules.cs").read_text(encoding="utf-8")
        self.assertEqual({self.by_id[key.lower()]["name"] for key in re.findall(r"\bJob\.(\w+)", rules)}, allowed)

    def test_mole_is_recruited_only_and_has_its_own_report(self):
        ally, = [idea for idea in self.ideas if idea.get("chefAlly")]
        self.assertEqual(ally["name"], "内鬼鼠")
        self.assertEqual(self.by_id["mole"]["kind"], "ally")
        self.assertTrue({"job", "chefStyle", "chefTool"}.isdisjoint(ally))
        self.reject(ally, "chefAlly", False, "true", 1)
        self.reject(ally, "job", {"group": "游侠", "repeatable": True})
        self.reject(ally, "chefStyle", True)
        self.reject(self.by_id["mole"], "id", "shepherd", "other")
        recruit = self.moves["shepherd.recruit"]
        report = self.moves["mole.report"]
        self.assertEqual((recruit["budget"]["F"], report["budget"]["F"]), (0, 1))
        self.assertIn("check_replacement", recruit["groups"]["gate"])
        for move in (recruit, report):
            self.assertIn("分值不含本次体验版的报点加速", move["reason"])
        self.assertEqual(set(recruit["groups"]) - budget.ZERO, {"recruit", "fed"})
        self.assertEqual(set(report["groups"]) - budget.ZERO, {"point"})
        self.assertEqual(report["groups"]["pay"], ["spend_report", "reduce_report"])
        self.assertNotEqual(recruit["resourceKey"], report["resourceKey"])

    def test_new_actions_link_to_their_trigger_and_effect(self):
        for key, file, methods in (
            ("puppeteer", "Puppet", {"CanPay", "Available", "TryStart", "Tick", "Follow", "TryCatch", "Grabbed", "Release"}),
            ("puppeteer", "PuppetView", {"Follow", "Emote"}),
            ("puppeteer", "Movement", {"Control"}),
            ("puppeteer", "PuppetLook", {"Tick", "Hat", "Hide"}),
            ("shepherd", "Shepherd", {"Begin", "HasTeammate", "Down", "Tick"}),
            ("shepherd", "MoleResult", {"AnyOpponent", "AccountedFor", "Bonus"}),
            ("mole", "MoleVision", {"TryRead", "TryCreate", "Seen"}),
            ("mole", "Shepherd", {"Report", "FinishMeal"}),
            ("listen", "Listening", {"Begin", "Follow", "Resolve"}),
            ("listen", "Rules/Listen", {"CanFollow"}),
            ("listen", "Movement", {"Rooted"}),
            ("listen", "ChefSkills", {"Begin"}),
            ("bowler", "Bowling", {"Ready", "PollAim", "Preview", "CancelAim", "Begin", "Release", "First", "Splash", "Finish"}),
            ("bowler", "BowlingPoison", {"Throw", "Hit"}),
            ("strongman.rush", "Strongman", {"Eat", "Charge"}),
            ("strongman.rush", "StrongRush", {"Begin", "Tick", "Move", "InterruptSwap"}),
            ("strongman.tug", "Jobs", {"Use"}),
            ("strongman.tug", "Strongman", {"Pull"}),
            ("strongman.tug", "Tug", {"Try", "Apply", "Before"}),
            ("strongman.tug", "Rules/RushPull", {"Step"}),
            ("scarecrow", "Sentry", {"Watch", "Visible", "Tick", "Write"}),
            ("scarecrow", "StandIn", {"Alert"}),
            ("scarecrow", "NativeHud", {"Sentry"}),
            ("hunter", "Hunt", {"Begin", "Count", "Tick", "SpendSprint", "Reset"}),
            ("hunter", "TrailView", {"Sample", "Draw"}),
            ("hunter", "Rules/TrailRules", {"Following"}),
            ("hunter", "ChefMovement", {"Before"}),
            ("trap", "TrapSnare", {"Trigger", "Pressed", "FinishReset", "FinishHelp"}),
            ("trap", "TrapPreview", {"Draw", "Mark"}),
            ("trap", "TrapView", {"Apply", "Follow"}),
            ("trap", "Rules/SnareRules", {"Sample"}),
            ("cage", "CageMove", {"OfferBody", "TryMove"}),
        ):
            with self.subTest(role=key):
                if "." in key:
                    move = self.moves[key]
                else:
                    move, = self.by_id[key]["moves"]
                sources = {atom["source"] for atom in move["atoms"]}
                self.assertTrue({f"src/RatLab.Advanced/{file}.cs#{method}" for method in methods} <= sources)
                self.assertEqual(move["resourceKey"], "self." + move["id"])

    def test_role_names_cannot_move_to_another_id_in_the_same_team(self):
        first, other = self.by_id["trickster"], self.by_id["puppeteer"]
        first["name"], other["name"] = other["name"], first["name"]
        with self.assertRaisesRegex(ValueError, "game label"):
            self.validate()

    def test_names_and_duties_match_the_guide(self):
        for key in ("scout", "listen", "breath", "cage"):
            role = self.by_id[key]
            with self.subTest(role=key):
                self.reject(role, "name", "未收录")
                self.reject(role, "duty", "先锋")
        self.ideas.append(next(idea for idea in self.ideas if "job" in idea))
        with self.assertRaises(ValueError):
            budget.validate(self.roles, self.ideas)

    def test_incomplete_role_records_fail_before_counting_names(self):
        rat = next(i for i in self.ideas if "job" in i)
        self.reject(rat, "job", None, {}, {"group": []})
        self.reject(rat, "name", [], " ")
        self.reject(next(i for i in self.ideas if i.get("chefStyle")), "chefStyle", 1, "true")
        self.reject(next(i for i in self.ideas if "chefTool" in i), "chefTool", [])

    def test_each_action_has_a_personal_resource(self):
        actions = [action for role in self.roles for action in role["moves"]]
        for action in actions:
            with self.subTest(action=action["id"]):
                self.assertNotIn("sharedGroup", action)
                self.assertTrue(action["resourceKey"].startswith("self."))
                self.reject(action, "resourceKey", "team." + action["id"])
        self.assertEqual(len({a["resourceKey"] for a in actions}), len(actions) - 1)
        self.reject(self.by_id["glider"]["moves"][0], "resourceKey", "self.glider.glide")

    def test_fighter_actions_use_one_personal_timer(self):
        for move in self.by_id["fighter"]["moves"]:
            self.assertEqual(move["resourceKey"], "self.fighter")
            self.reject(move, "resourceKey", "self." + move["id"])

    def test_single_tug_and_charge_have_independent_intervals(self):
        strong = self.by_id["strongman"]
        rush, tug = strong["moves"]
        self.assertEqual([rush["id"], tug["id"]], ["strongman.rush", "strongman.tug"])
        self.assertNotEqual(tug["resourceKey"], rush["resourceKey"])
        self.reject(tug, "resourceKey", rush["resourceKey"])
        self.reject(strong, "moves", [rush], [tug])
        self.assertEqual(tug["groups"].keys() - budget.ZERO, {"tug"})
        self.assertEqual(tug["groups"]["tug"], ["pull_sideways", "slow_stride", "turn_chef"])
        self.assertEqual(tug["groups"]["pay"], ["spend_tug"])
        self.assertEqual({c["used"] for c in tug["cases"] if not c["results"]}, {False, True})
        with patch.dict(tug["budget"], F=0):
            self.validate()
            self.assertEqual(rush["budget"]["F"], 2)

    def test_fighter_frequency_is_shared_and_the_escape_window_only_affects_access(self):
        moves = {m["id"]: m["budget"] for m in self.by_id["fighter"]["moves"]}
        escape = moves["fighter.escape"]
        self.assertEqual(escape["A"], 0)
        self.assertEqual(moves["fighter.stamina"]["F"], 1)  # 45 s is in the 16–45 s band.
        self.assertEqual(escape["F"], 1)
        self.reject(escape, "F", 0, 2)

    def test_sprint_saving_and_forced_drops_are_separate_effects(self):
        ops = {m["id"]: {a["op"] for a in m["atoms"]} for r in self.roles for m in r["moves"]}
        self.assertEqual({key for key in ops if "preserve_stamina" in ops[key]}, {"fighter.stamina", "fighter.escape"})
        self.assertEqual(ops["shaman.thunder"], {"release_rat", "drop_item"})
        self.assertTrue({"show_outline", "show_objectives"} <= ops["scout.scan"])
        self.assertIn("reset_fall_distance", ops["glider.glide"])
        self.assertTrue({"mirror_pose", "move_double", "accelerate"} <= ops["trickster.decoy"])

    def test_every_operation_has_one_owner_even_when_method_names_differ(self):
        self.validate()
        for move in self.moves.values():
            atoms = move["atoms"]
            for i, atom in enumerate(atoms):
                with self.subTest(action=move["id"], removed=atom["op"]):
                    with self.assertRaises(ValueError):
                        budget.check_groups(dict(move, atoms=atoms[:i] + atoms[i + 1:]), self.types)
        scout = self.moves["scout.scan"]
        first, second, *_ = scout["atoms"]
        self.reject(scout, "atoms", scout["atoms"] + [dict(first, source=second["source"])],
                    scout["atoms"] + [dict(first, op="outline_copy")])
        groups = scout["groups"]
        self.reject(groups, "track", [], "show_outline", [None], ["missing_op"],
                    ["show_outline", "show_outline"], ["show_outline", "show_objectives"])
        self.reject(scout, "groups", None, {}, [], dict(groups, unknown=["show_outline"]))

    def test_positive_results_are_local_unique_and_covered(self):
        scout = self.moves["scout.scan"]
        both = next(c for c in scout["cases"] if len(c["results"]) == 2)
        one = next(c for c in scout["cases"] if len(c["results"]) == 1)
        self.reject(both, "results", None, "point", [["point"]], ["point", "point"],
                    ["missing"], ["decoy"], ["pay"], ["process"])
        self.reject(both, "used", False, 1, "true", None)
        self.reject(both, "name", " ", one["name"])
        self.reject(scout, "cases", [], {}, [None], [one],
                    [{"name": "缺少状态", "results": []}], [dict(both, points=2)])
        for field in ("purpose", "baseline", "reason"):
            self.reject(scout, field, " ", None)

    def test_empty_results_preserve_the_difference_between_miss_and_rejection(self):
        report = self.moves["mole.report"]
        self.assertEqual({case["used"] for case in report["cases"] if not case["results"]}, {False, True})
        thunder = self.moves["shaman.thunder"]
        self.assertCountEqual([(case["used"], case["results"]) for case in thunder["cases"]],
                              [(True, ["free"]), (True, ["drop"]), (True, [])])

    def test_second_strike_requires_a_first_hit_and_extends_the_same_timer(self):
        ping = self.moves["listen.ping"]
        self.assertEqual(ping["groups"]["tell"], ["warn_targets", "warn_follow"])
        self.assertEqual(ping["groups"]["point"], ["snapshot", "show_marker", "refresh_point"])
        self.assertEqual(ping["groups"]["risk"], ["extend_cooldown"])
        self.assertEqual(ping["groups"]["pay"], ["spend_ping"])
        self.assertEqual(ping["groups"]["root"], ["root_rat"])
        self.assertCountEqual([(c["used"], c["results"], c.get("noRisk", False)) for c in ping["cases"]], [
            (True, ["point", "root"], False), (True, ["point"], True),
            (True, ["point"], False), (True, [], True)])
        self.reject(ping["cases"][0], "results", ["root"])
        self.reject(ping["cases"][0], "noRisk", True)

    def test_bowling_aim_is_private_and_only_poison_spends_a_dose(self):
        throw = self.moves["bowler.throw"]
        self.assertTrue({"preview_aim", "show_range", "cancel_aim", "lock_aim"} <= set(throw["groups"]["process"]))
        self.assertNotIn("tell", throw["groups"])
        self.assertEqual(throw["groups"]["pay"], ["spend_dose"])
        self.assertIn("check_flight", throw["groups"]["gate"])
        self.assertIn("投掷无冷却", throw["cost"])
        self.assertEqual({c["name"]: c["used"] for c in throw["cases"] if not c["results"]}, {
            "已投出但未命中": True, "瞄准取消或出手受阻": False, "起手无合格投掷物": False})

    def test_escape_with_a_live_teammate_and_a_corpse_have_different_costs_and_outcomes(self):
        move = self.moves["puppeteer.mask"]
        self.assertEqual(move["budget"]["F"], 1)
        self.assertGreater(move["budget"]["C"], 0)
        self.assertEqual(move["groups"]["pay"], ["pay_hunger", "start_cooldown", "drain_hunger"])
        self.assertEqual(move["groups"]["pose"], ["wear_shell", "borrow_hat", "hide_shell"])
        sources = {a["op"]: a["source"] for a in move["atoms"]}
        self.assertEqual(sources["start_cooldown"], "src/RatLab.Advanced/Rules/Cooldowns.cs#TryUse")
        self.assertEqual(sources["release_early"], "src/RatLab.Advanced/Jobs.cs#Use")
        self.assertIn("release_early", move["groups"]["process"])
        self.assertEqual(move["groups"]["risk"], ["block_control", "block_emote"])
        self.assertEqual(move["groups"]["redirect"], ["catch_teammate"])
        self.assertEqual(move["groups"]["shield"], ["catch_corpse"])
        self.assertNotIn("free", move["groups"])
        self.assertCountEqual([(c["used"], c["results"]) for c in move["cases"]], [
            (True, ["pose", "redirect"]), (True, ["pose", "shield"]), (True, ["pose"]), (False, [])])

    def test_mutually_exclusive_results_cannot_be_scored_together(self):
        for move_id, results in (("shaman.thunder", ["free", "drop"]),
                                 ("strongman.rush", ["lunge", "shove", "toss"]),
                                 ("puppeteer.mask", ["pose", "redirect", "shield"]),
                                 ("bowler.throw", ["stun", "poison"]),
                                 ("bowler.throw", ["stun", "passenger", "poison"]),
                                 ("glider.glide", ["climb", "kick"]),
                                 ("glider.glide", ["glide", "fall", "kick"])):
            move = self.moves[move_id]
            conflict = {"name": "不可能同时成立", "results": results, "used": True}
            with self.subTest(move=move_id, results=results), patch.dict(move, cases=move["cases"] + [conflict]):
                with self.assertRaisesRegex(ValueError, "Mutually exclusive"):
                    self.validate()
        glide = self.moves["glider.glide"]
        self.assertIn({"climb", "fall"}, [set(c["results"]) for c in glide["cases"]])
        for step in (["kick", "fall"], ["fall"]):
            invalid = {"name": "不满足重计落差条件", "results": step, "used": True}
            self.reject(glide, "cases", glide["cases"] + [invalid])
        throw = self.moves["bowler.throw"]
        invalid = {"name": "被投活鼠独自眩晕", "results": ["passenger"], "used": True}
        self.reject(throw, "cases", throw["cases"] + [invalid])

    def test_hunt_advantage_requires_tracks_but_drains_can_happen_across_the_map(self):
        hunt = self.moves["hunter.hunt"]
        branches = [(case["used"], frozenset(case["results"])) for case in hunt["cases"]]
        expected = [(True, frozenset(traces + costs))
                    for traces in ([], ["trail"], ["trail", "push"])
                    for costs in ([], ["hunger"], ["fatigue"], ["hunger", "fatigue"])]
        self.assertCountEqual(branches, expected + [(False, frozenset())])
        invalid = {"name": "看不见脚印仍加速", "used": True, "results": ["push", "hunger"]}
        self.reject(hunt, "cases", hunt["cases"] + [invalid])

    def test_rush_and_traps_do_not_add_grab_protection_or_duplicate_stock_stun(self):
        for key, groups in (("strongman.rush", {"lunge", "shove", "toss"}),
                            ("trap.set", {"cry", "rearm"})):
            move = self.moves[key]
            self.assertEqual(move["groups"].keys() - budget.ZERO, groups)
            self.assertEqual({case["used"] for case in move["cases"] if not case["results"]}, {True, False})
        self.assertEqual(self.moves["trap.set"]["groups"]["cry"], ["play_cry"])
        self.assertIn("sync_injury", self.moves["trap.set"]["groups"]["process"])
        self.assertIn("mark_ground", self.moves["trap.set"]["groups"]["tell"])

    def test_catalogue_separates_stock_queries_from_plugin_sources(self):
        root = budget.HERE.parent / "src"
        for status, project in (("进阶", "RatLab.Advanced"), ("QoL", "RatLab.QoL")):
            symbols = {}
            for file in (root / project).rglob("*.cs"):
                code = file.read_text(encoding="utf-8")
                for name in re.findall(r"\b(?:class|struct)\s+(\w+)", code):
                    symbols.setdefault(name, set()).update(re.findall(r"\b\w+\b", code))
            for idea in self.ideas:
                if idea["status"] != status:
                    continue
                module, _, references = idea["source"].partition(" / ")
                self.assertEqual(module, project)
                for ref in references.split(" · "):
                    owner, _, symbol = ref.partition(".")
                    self.assertIn(symbol, symbols.get(owner, set()), ref)

    def test_expanded_tasks_have_separate_cards_and_match_the_live_selection(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        draw = (advanced / "ServiceTask.cs").read_text(encoding="utf-8")
        cards = {idea["name"]: idea for idea in self.ideas if "扩展任务池" in idea.get("title", "")}
        offers = re.findall(r"\bOffer\((\w+),\s*\(pool & GoalPool\.(\w+)\) != 0 && ServiceGoals\.(\w+)\(\)\)", draw)
        self.assertCountEqual(offers, [("Ovens", "Ovens", "CanCook"), ("Toilets", "Toilets", "CanClog"),
                                       ("Doors", "Doors", "CanUseDoors")])
        ids = [task for task, _, _ in offers]
        plugin = (advanced / "Plugin.cs").read_text(encoding="utf-8")
        self.assertIn("ServiceTask.Draw(game, _settings.AllowedGoals)", plugin)
        options = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        with (advanced / "Text/settings.tsv").open(encoding="utf-8-sig") as stream:
            settings = {r["key"]: r["Chinese (Simplified)"] for r in csv.DictReader(stream, delimiter="\t")}
        with (advanced / "Text/tasks.tsv").open(encoding="utf-8-sig") as stream:
            labels = {r["key"]: r["Chinese (Simplified)"] for r in csv.DictReader(stream, delimiter="\t")}
        names = {task: labels[task.lower() + ".short"].split("0/2")[0].rstrip(" ·")
                 for task in ids if task != "Toilets"}
        progress = (advanced / "Rules/TaskProgress.cs").read_text(encoding="utf-8")
        each = int(re.search(r"\bPerToilet\s*=\s*(\d+)", progress)[1])
        seconds = int(re.search(r"\bDoorSeconds\s*=\s*(\d+)", progress)[1])
        names["Toilets"] = labels["toilets.plan"].split(" · ")[0].format(0, 0, each)
        self.assertEqual(set(cards), set(names.values()))
        for task, name in names.items():
            card = cards[name]
            self.assertEqual(card["title"], settings["pool." + task.lower()] + " · 扩展任务池")
            self.assertIn(f"_{task.lower()}.Enabled ? GoalPool.{task} : GoalPool.None", options)
            self.assertEqual(card["status"], "进阶")
            self.assertIn("ServiceTask.Draw", card["source"])
        self.assertIn(f"连续保持 {seconds} 秒", cards[names["Doors"]]["play"])
        self.assertIn(f"共 {2 * each} 团", cards[names["Toilets"]]["play"])
        self.assertIn("同时运转", cards[names["Ovens"]]["play"])

    def test_intro_lock_and_food_values_follow_game_defaults(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        options = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        intro = (advanced / "RoleIntro.cs").read_text(encoding="utf-8")
        shepherd = (advanced / "Shepherd.cs").read_text(encoding="utf-8")
        seconds = int(re.search(r"\bDefaultGoalLockSeconds\s*=\s*(\d+)", options)[1])
        duration = int(re.search(r"Time\.unscaledTime\s*\+\s*(\d+)f", intro)[1])
        meal = int(re.search(r"\bMealReduction\s*=\s*(\d+)", shepherd)[1])
        self.assertIn(f"自动显示 {duration} 秒，无需确认", (budget.HERE / "template.html").read_text(encoding="utf-8"))
        lock = next(i for i in self.ideas if i["name"] == "任务锁定")
        self.assertIn("默认关闭", lock["play"])
        self.assertIn(f"默认锁定 {seconds} 秒", lock["play"])
        self.assertIn(f"每 {meal}% 饱食度缩短 1 秒报点冷却", self.moves["mole.report"]["cost"])

    def test_sentry_warning_and_recall_use_separate_defaults(self):
        src = budget.HERE.parent / "src/RatLab.Advanced"
        sentry = (src / "Sentry.cs").read_text(encoding="utf-8")
        rules = (src / "Rules/Tuning.cs").read_text(encoding="utf-8")
        watch = int(re.search(r"\bDefaultWatchTenths\s*=\s*(\d+)", sentry)[1]) / 10
        recall = int(re.search(r"\bRecallWindupTenths\s*=\s*(\d+)", rules)[1]) / 10
        move = self.moves["scarecrow.double"]
        effects = {atom["op"]: atom["effect"] for atom in move["atoms"]}
        self.assertIn(f"连续看见同一只自由鼠 {watch:g} 秒", move["trigger"])
        self.assertIn(f"报警前等待默认 {watch:g} 秒", effects["watch_mouse"])
        self.assertIn(f"读条 {recall:g} 秒", effects["begin_recall"])
        self.assertNotIn("WatchTenths", rules)

    def test_charge_price_and_pull_cost_match_the_host_defaults(self):
        defaults = (budget.HERE.parent / "src/RatLab.Advanced/Rules/Tuning.cs").read_text(encoding="utf-8")
        strong = next(r for r in self.ideas if r["name"] == "大力士")
        page = (budget.HERE / "template.html").read_text(encoding="utf-8")
        for key, control in (("PullCost", "pullCost"), ("StrongTugs", "strongTugs")):
            value = re.search(rf"^\s*{key}\s*=\s*(\d+),", defaults, re.M)[1]
            self.assertRegex(page, rf'<input id="{control}"[^>]*value="{value}"')
        cap = re.search(r"\bMaxPower\s*=\s*(\d+)", defaults)[1]
        self.assertIn(f'id="tugEstimate" data-cap="{cap}"', page)
        for key, name, action in (("StrongCost", "冲锋", "rush"), ("PullCost", "拉扯", "tug")):
            points = re.search(rf"^\s*{key}\s*=\s*(\d+),", defaults, re.M)[1]
            self.assertIn(f"{name}" + ("每次" if action == "tug" else "") + f"花 {points} 点", strong["job"]["effect"])
            self.assertIn(f"{points} 点", self.moves["strongman." + action]["cost"])

    def test_setting_paths_match_the_44_independently_tested_game_bindings(self):
        root = budget.HERE.parent
        probe = (root / "tests/RatLab.Smoke/PanelSettingsScenarios.cs").read_text(encoding="utf-8")
        with (root / "src/RatLab.Advanced/Text/settings.tsv").open(encoding="utf-8-sig") as stream:
            labels = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        index = build.settings_index()
        home = "房间规则 → 进阶对抗 → "
        pages = {"厨师通用": home + "厨师通用"}
        for array, group, section in (("RatPages", "老鼠职业", "Rats"), ("ChefPages", "厨师流派", "Chef")):
            rows = probe.split("[] " + array + " =", 1)[1].split("};", 1)[0]
            for role, key in re.findall(r'\("([^"]+)", "(\w+)"\)', rows):
                pages[role] = home + group + " → " + role
                self.assertTrue(index[f"[{section}] {key}"].startswith(pages[role] + "（右侧开关"))
        self.assertEqual(len(pages), 17)
        rows = re.findall(r'new\("([^"]+)", (?:nameof\(Tuning\.(\w+)\)|"(\w+)"), "([^"]+)",', probe)
        self.assertEqual(len(rows), 44)
        self.assertEqual(len({synced or host for _, synced, host, _ in rows}), 44)
        for role, synced, host, label in rows:
            key = f"[Skills] {synced}" if synced else f"[Match] {host}"
            self.assertEqual(index[key].split(" · ")[0], pages[role] + " → " + labels[label])
        self.assertEqual(Counter(path.split(" → ")[1] for path in index.values()),
                         {"进阶对抗": 79, "地图玩法": 4, "房间与救援": 3})
        self.assertEqual(len(set(index.values())), len(index))
        self.assertEqual(index["[Match] Enabled"], home + "启用进阶对抗")
        self.assertEqual(index["[Chef] QuickCarry"], home + "厨师通用 → 大房抱鼠加速")
        self.assertIn("地图与任务 → 任务锁定（秒）", index["[Match] GoalLockSeconds"])

    def test_qol_paths_match_real_bindings_and_room_limits(self):
        src = budget.HERE.parent / "src/RatLab.QoL"
        plugin = (src / "Plugin.cs").read_text(encoding="utf-8")
        size = (src / "RoomSize.cs").read_text(encoding="utf-8")
        teams = (src / "Rules/Teams.cs").read_text(encoding="utf-8")
        with (src / "Text/qol.tsv").open(encoding="utf-8-sig") as stream:
            labels = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        index = build.settings_index()
        home = "房间规则 → " + labels["page.qol"] + " → "
        self.assertIn('Panel.RegisterOptions(Id, Copy, "page.qol", Draw, versusOnly: false)', plugin)
        self.assertLess(plugin.index("RoomSize.Draw(panel)"), plugin.index("if (!panel.Versus)"))
        bindings = re.findall(r'(_\w+) = [cC]onfig.Bind\("(\w+)", "(\w+)", (\S+),', size + plugin)
        self.assertEqual(len(bindings), 3)
        for field, section, key, default in bindings:
            if field == "_seats":
                self.assertEqual(default, "Teams.DefaultSeats")
                caption = re.search(r'panel.Step\(Plugin.Copy\["([^"]+)"\]', size)[1]
            else:
                self.assertEqual(default, "false")
                caption = re.search(rf'panel.Toggle\(Copy\["([^"]+)"\], {field}\.Value\)', plugin)[1]
            self.assertEqual(index[f"[{section}] {key}"], home + labels[caption])
        limits = dict(re.findall(r'const int (\w+)Seats = (\d+);', teams))
        self.assertIn(f"默认 {limits['Default']}，可调至 {limits['Min']}–{limits['Max']} 人",
                      (budget.HERE / "template.html").read_text(encoding="utf-8"))

    def test_map_groups_and_optional_rooms_have_distinct_paths_and_defaults(self):
        root = budget.HERE.parent
        host = (root / "src/RatLab.Advanced/Settings/HostOptions.cs").read_text(encoding="utf-8")
        index = build.settings_index()
        self.assertIn("bool initial = true", host)
        groups = (("随机任务点", "Shuffle", "map", ("Walls", "Equipment", "Safe")),
                  ("扩展任务池", "Goal", "pool", ("Ovens", "Toilets", "Doors")))
        for parent, prefix, label, keys in groups:
            path = "房间规则 → 进阶对抗 → 地图与任务 → " + parent + " → "
            self.assertEqual(sum(value.startswith(path) for value in index.values()), 3)
            for item in keys:
                self.assertTrue(index[f"[Match] {prefix}{item}"].startswith(path))
                self.assertIn(f'_{item.lower()} = new Option(config, "Match", "{prefix}{item}", "{label}.{item.lower()}");', host)
        rooms = root / "extensions/RatLab.Rooms"
        plugin = (rooms / "RoomsPlugin.cs").read_text(encoding="utf-8")
        with (rooms / "Text/rooms.tsv").open(encoding="utf-8-sig") as stream:
            captions = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        for name, field, default, count in (("Modes", "Mode", "Restaurant", 4), ("Shortcuts", "Room", "0", 3),
                                            ("Drawings", "Drawing", "0", 5), ("Layouts", "Layout", "0", 7)):
            self.assertIn(f'Config.Bind("Match", "{field}", {default},', plugin)
            choices = re.findall(r'"(rooms\.[^"]+)"', plugin.split("[] " + name + " = {", 1)[1].split("};", 1)[0])
            self.assertEqual(len(choices), count)
            path = index[f"[Match] {field}"]
            self.assertTrue(path.startswith("房间规则 → 地图玩法 → 地图模式 → "))
            for number, choice in enumerate(choices):
                self.assertIn(f"{number} {captions[choice]}", path)
        self.assertIn('Select(panel, _drawing, "rooms.drawing", Drawings)', plugin)
        self.assertIn("拼房挑战 → 拼房地图", index["[Match] Drawing"])
        self.assertIn("4 " + captions["rooms.host-drawing"], index["[Match] Drawing"])
        self.assertIn(build.HOST_MAP, index["[Match] Drawing"])
        plan = (rooms / "RemixPlan.cs").read_text(encoding="utf-8")
        self.assertIn("choice == 0 ? candidate % (Layouts - 1) : choice - 1", plan)

    def test_host_map_instructions_match_the_path_and_size_accepted_by_rooms(self):
        rooms = budget.HERE.parent / "extensions/RatLab.Rooms"
        templates = (rooms / "RoomTemplates.cs").read_text(encoding="utf-8")
        sync = (rooms / "RoomSync.cs").read_text(encoding="utf-8")
        self.assertIn("BepInEx.Paths.ConfigPath", sync)
        self.assertIn('TryRead(seed, "Practice", Path.Combine(configRoot, "RatLab")', templates)
        self.assertIn('Path.Combine(root, "Layouts")', templates)
        self.assertIn('Path.Combine(directory, name + ".room")', templates)
        self.assertEqual(build.HOST_MAP, "BepInEx/config/RatLab/Layouts/Practice.room")
        limit = re.search(r"\bMaxBytes\s*=\s*(\d+);", templates)[1]
        self.assertIn(f"最多 {limit} 字节", (budget.HERE / "template.html").read_text(encoding="utf-8"))

    def test_host_only_distances_and_times_are_not_counted_as_synced_skill_fields(self):
        src = budget.HERE.parent / "src/RatLab.Advanced"
        tuning = (src / "Rules/Tuning.cs").read_text(encoding="utf-8")
        settings = (src / "Settings/SkillOptions.cs").read_text(encoding="utf-8")
        self.assertEqual(len(re.findall(r"\bpublic byte \w+;", tuning)), 41)
        for key in ("WatchTenths", "ThrowStunTenths", "ShoveTenths"):
            self.assertNotIn(key, tuning)
            self.assertIn(f"nameof(Plugin.{key})", settings)
        for file, field, move, op, unit in (
            ("RushRules", "DefaultShoveTenths", "strongman.rush", "push_chef", "米"),
            ("BowlingRules", "DefaultStunTenths", "bowler.throw", "stun_target", "秒"),
            ("BowlingRules", "DefaultStunTenths", "bowler.throw", "stun_passenger", "秒"),
        ):
            rules = (src / "Rules" / f"{file}.cs").read_text(encoding="utf-8")
            amount = int(re.search(rf"\b{field}\s*=\s*(\d+)", rules)[1]) / 10
            effect = next(a["effect"] for a in self.moves[move]["atoms"] if a["op"] == op)
            self.assertIn(f"{amount:g} {unit}", effect)

    def test_hunt_defaults_and_drain_cap_match_the_room_rules(self):
        rules = budget.HERE.parent / "src/RatLab.Advanced/Rules"
        tuning = (rules / "Tuning.cs").read_text(encoding="utf-8")
        hunt = (rules / "HuntRules.cs").read_text(encoding="utf-8")
        seconds = int(re.search(r"\bHuntSeconds\s*=\s*(\d+)", tuning)[1])
        pressure = int(re.search(r"\bHuntPressure\s*=\s*(\d+)", tuning)[1])
        cap = int(re.search(r"\bMaxTier\s*=\s*(\d+)", hunt)[1])
        action = self.moves["hunter.hunt"]
        self.assertIn(f"默认追猎 {seconds} 秒", action["trigger"])
        for atom in action["atoms"]:
            if atom["op"] in {"drain_food", "drain_sprint"}:
                self.assertIn(f"每档追加 {pressure}%，最多 {cap * pressure}%", atom["effect"])

    def test_exemption_requires_a_real_risk_and_a_valid_branch(self):
        move = self.moves["scarecrow.double"]
        exempt = next(c for c in move["cases"] if c.get("noRisk"))
        self.reject(exempt, "noRisk", 1, "false", None)
        self.reject(exempt, "results", [])
        self.reject(self.moves["mole.report"]["cases"][0], "noRisk", True)

    def test_a_later_step_needs_its_in_game_precondition(self):
        for key, required in (("fighter.escape", {"free", "disarm"}), ("medium.project", {"remote"})):
            for case in self.moves[key]["cases"]:
                if case["results"]:
                    self.assertTrue(required <= set(case["results"]), (key, case["name"]))

    def test_only_skipping_an_optional_second_step_skips_its_risk(self):
        skipped = [(key, c["name"]) for key, m in self.moves.items() for c in m["cases"] if c.get("noRisk")]
        self.assertCountEqual(skipped, [("scarecrow.double", "只放稻草人"),
                                        ("scarecrow.double", "稻草人报警，未折返"),
                                        ("listen.ping", "首声命中，未追加"), ("listen.ping", "首声落空")])

    def test_effects_must_be_used_and_match_the_mechanism(self):
        self.reject(self.types, "unused", self.types["point"])
        self.reject(self.types["decoy"], "mechanism", "控制", "不存在", None)
        self.reject(self.types["gate"], "mechanism", "控制")
        self.reject(self.move, "mechanisms", ["信息与误导"])
        self.reject(self.effects, "types", {}, [], {k: v for k, v in self.types.items() if k != "decoy"})
        for field in ("name", "rule"):
            self.reject(self.types["push"], field, " ", None)

    def test_only_the_six_non_scoring_groups_can_have_zero_points(self):
        zero = {"gate", "process", "pay", "risk", "tell", "rotation"}
        self.assertEqual({k for k, t in self.types.items() if t["points"] == 0}, zero)
        for key in zero:
            self.reject(self.types[key], "points", 1, False)
        self.reject(self.types["decoy"], "points", -1, 0, 6, True, 2.0, "2")
        for key in self.types.keys() - zero:
            for points in range(1, 6):
                with self.subTest(effect=key, points=points), patch.dict(self.types[key], points=points):
                    budget.check_effects(self.effects)

    def test_budget_parameters_are_valid_numbers(self):
        ref = self.effects["reference"]
        self.reject(self.effects, "reference", {}, [], dict(ref, unknown=7))
        self.reject(ref, "rat", -1, 0, True, 8.0, "8")
        self.reject(self.effects, "extraLimit", -1, False, 2.0, "2")

    def test_wildcard_is_one_rotating_skill_not_a_sum_of_other_roles(self):
        wildcard = self.by_id["wildcard"]
        self.assertEqual(wildcard["duty"], "游侠")
        self.assertEqual(len(wildcard["moves"]), 1)
        move = wildcard["moves"][0]
        self.assertEqual(move["resourceKey"], "self.wildcard.rotate")
        self.assertEqual({a["op"] for a in move["atoms"]}, {"draw_skill", "rotate_skill", "show_skill", "check_cage"})
        self.assertIs(move["delegates"], True)
        self.assertNotIn("budget", move)
        self.reject(move, "budget", None, self.move["budget"])
        self.reject(move, "delegates", False, "true", 1)
        self.reject(move["cases"][0], "used", True)
        self.reject(self.move, "delegates", True)
        self.reject(wildcard, "moves", wildcard["moves"] + [self.move])

    def test_glide_and_projection_include_their_optional_branches(self):
        controls = {role["id"]: {a["op"] for a in role["moves"][0]["atoms"]} for role in self.roles}
        self.assertTrue({"kick_wall", "spend_kick", "climb_wall", "spend_climb"} <= controls["glider"])
        self.assertTrue({"choose_vessel", "inhabit_body", "keep_reserve"} <= controls["medium"])

    def test_recall_is_part_of_the_existing_scarecrow_action(self):
        moves = self.by_id["scarecrow"]["moves"]
        self.assertEqual(len(moves), 1)
        self.assertEqual(moves[0]["resourceKey"], "self.scarecrow.double")
        effects = {atom["op"]: atom["source"] for atom in moves[0]["atoms"]}
        for effect, method in (("begin_recall", "Begin"), ("check_landing", "Tick"), ("return_to_double", "Apply")):
            self.assertEqual(effects[effect], "src/RatLab.Advanced/Recall.cs#" + method)
        self.assertEqual(effects["warn_landing"], "src/RatLab.Advanced/FieldEffects.cs#LateUpdate")
        sentry = moves[0]
        self.assertEqual(sentry["groups"]["alarm"], ["watch_mouse", "show_alarm"])
        self.assertEqual(set(sentry["groups"]["tell"]), {"warn_mouse", "red_eyes", "warn_landing"})
        self.assertEqual(sentry["groups"].keys() - budget.ZERO, {"alarm", "decoy", "return"})
        branches = [(c["used"], "alarm" in c["results"], "return" in c["results"], c.get("noRisk", False))
                    for c in sentry["cases"]]
        expected = [(True, alarm, landed, skipped) for alarm in (True, False)
                    for landed, skipped in ((True, False), (False, False), (False, True))]
        self.assertCountEqual(branches, expected + [(False, False, False, False)])
        self.reject(sentry["cases"][0], "results", ["alarm"], ["return"], ["alarm", "return"])
        self.reject(sentry["cases"][0], "noRisk", True)

    def test_glide_keeps_horizontal_and_sprint_acceleration_in_one_action(self):
        glide, = self.by_id["glider"]["moves"]
        sources = {a["op"]: a["source"] for a in glide["atoms"]}
        self.assertEqual(sources["accelerate"], "src/RatLab.Advanced/Movement.cs#Glide")
        self.assertEqual(sources["boost_sprint"], "src/RatLab.Advanced/Rules/Flight.cs#GlideStep")

    def test_cloak_hides_the_chef_and_prevents_interaction_until_visible(self):
        move, = self.by_id["cloak"]["moves"]
        self.assertEqual(move["resourceKey"], "self.cloak.hide")
        effects = {a["op"]: a["source"].removeprefix("src/RatLab.Advanced/") for a in move["atoms"]}
        self.assertEqual(effects["toggle_cloak"], "Rules/CloakRules.cs#Toggle")
        self.assertEqual(effects["fade_body"], "Rules/CloakRules.cs#Opacity")
        self.assertEqual(effects["slow_transition"], "Rules/CloakRules.cs#SpeedPercent")
        self.assertEqual(effects["boost_hidden"], "ChefMovement.cs#Before")
        self.assertIn("slow_transition", move["groups"]["risk"])
        self.assertEqual(move["groups"]["push"], ["boost_hidden"])
        self.reject(move, "cases", move["cases"] + [{"name": "显形后继续加速", "results": ["push"], "used": True}])
        self.assertEqual(effects["position_bells"], "CloakSound.cs#Apply")
        self.assertEqual(effects["block_grab"], "CloakGuard.cs#Grab")
        self.assertEqual(effects["block_pickup"], "CloakGuard.cs#PickUp")
        self.assertEqual(effects["block_interactions"], "CloakGuard.cs#PrepareInteractions")
        self.assertEqual(effects["block_breath"], "Stealth.cs#Tick")
        self.assertEqual(effects["scout_counter"], "ScoutVision.cs#Show")
        self.assertEqual(effects["reveal_on_use"], "LocalView.cs#ActionPressed")
        self.assertEqual(effects["start_cooldown"], "Rules/CloakRules.cs#Tick")
        self.assertIn("scout_counter", move["groups"]["tell"])
        self.assertTrue({"mute_footsteps", "mute_proximity", "suppress_scare", "hide_flashlight"} <= effects.keys())
        self.assertTrue({"hide_proximity", "hide_outline", "show_outline"}.isdisjoint(effects))

    def test_cloak_and_mole_recruitment_are_distinct_in_the_team_planner(self):
        styles = [idea for idea in self.ideas if idea.get("chefStyle")]
        self.assertEqual([idea["name"] for idea in styles if idea.get("noCooldown")], ["投掷手"])
        self.assertEqual([idea["name"] for idea in styles if idea.get("revealCooldown") == 8], ["隐行者"])
        self.assertEqual([idea["name"] for idea in styles if idea.get("recruitsMole")], ["牧羊人"])
        self.assertEqual({i["name"]: i["minRats"] for i in styles if "minRats" in i}, {"牧羊人": 2})
        cloak, = self.by_id["cloak"]["moves"]
        self.assertEqual(cloak["budget"]["F"], 2)
        self.assertIn("完全显形后冷却 8 秒", cloak["cost"])
        self.assertIn("使用键", cloak["trigger"])

    def test_integer_scales_are_closed_and_complete(self):
        scores = self.move["budget"]
        for key in "AFRC":
            self.reject(scores, key, -1, 3, True, 1.0, "1")
            for edge in (0, 2):
                with patch.dict(scores, {key: edge}):
                    self.validate()
        self.reject(self.move, "budget", {}, dict(scores, P=3, B=2), dict(scores, unknown=1), list(scores))

    def test_mechanisms_tags_and_effects_are_distinct(self):
        self.reject(self.move, "mechanisms", ["未知"], ["控制", "控制"])
        self.reject(self.move, "tags", [], [" "], ["冲刺", "冲刺"])
        atom = self.move["atoms"][0]
        self.reject(self.move, "atoms", [], [atom, atom.copy()])
        self.reject(atom, "effect", " ")
        self.reject(atom, "op", "spawn double", "spawn__double")

    def test_source_must_be_an_existing_method_in_the_declared_file(self):
        self.reject(self.move["atoms"][0], "source",
                    "src/RatLab.Advanced/Rules/Balance.cs#BoostSeconds",  # constant
                    "src/RatLab.Advanced/Movement.cs#Play",                  # another class
                    "src/RatLab.Advanced/Missing.cs#Play",
                    "src/RatLab.Advanced/../RatLab.Advanced/FieldEffects.cs#Play")


if __name__ == "__main__":
    unittest.main()
