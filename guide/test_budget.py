"""Exercise the real offline catalogue without writing generated files."""
from collections import Counter
import csv
import json
import re
import unittest
from unittest.mock import patch

import budget
import build
from role_cards import source_value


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
        for kind, enum, folder in (("rat", "Job", "Rats"), ("style", "ChefStyle", "Chefs")):
            # None fills unassigned seats and has no ability card.
            drawn = {name.lower() for name in re.findall(rf"\b{enum}\.(\w+)", source) if name != "None"}
            drawn |= {name for name, (place, _) in budget.own_roles().items() if place == folder}
            self.assertEqual({r["id"] for r in self.roles if r["kind"] == kind}, drawn)

    def test_drawable_styles_must_cover_the_whole_menu_once(self):
        source = budget.HERE.parent / "src/RatLab.Advanced/Rules/JobDraw.cs"
        read = budget.Path.read_text
        code = read(source, encoding="utf-8")
        index = build.settings_index()
        for key in budget.chef_styles(code):
            self.assertIn(self.switch("Chef", key), index)
        token = "ChefStyle.Listen,"
        for replacement in ("", token * 2):
            def altered(path, **kwargs):
                return code.replace(token, replacement) if path == source else read(path, **kwargs)

            with self.subTest(replacement=replacement), patch.object(budget.Path, "read_text", altered):
                with self.assertRaisesRegex(ValueError, "Missing or duplicate chef styles"):
                    self.validate()

    def test_all_styles_start_enabled_and_the_duel_has_two_independent_results(self):
        styles = [idea for idea in self.ideas if idea.get("chefStyle")]
        self.assertTrue(all(s.get("enabledByDefault", True) for s in styles))
        self.assertEqual(len(styles), 8)
        self.reject(next(s for s in styles if s["name"] == "枪手"), "enabledByDefault", 0, "false", None)
        draw = (budget.HERE.parent / "src/RatLab.Advanced/Rules/JobDraw.cs").read_text(encoding="utf-8")
        self.assertIn("EnabledByDefault(ChefStyle style) => StyleRats.ContainsKey(style)", draw)
        move = self.moves["gunslinger.duel"]
        self.assertEqual(move["groups"]["pay"], ["start_cooldown"])
        self.assertEqual(move["groups"]["drop"], ["drop_item"])
        self.assertEqual(move["groups"]["ammo"], ["give_round"])
        supply = (budget.HERE.parent / "src/RatLab.Advanced/DuelSupply.cs").read_text(encoding="utf-8")
        rounds = int(re.search(r"\bRewardRounds\s*=\s*(\d+)", supply)[1])
        reward = next(a["effect"] for a in move["atoms"] if a["op"] == "give_round")
        self.assertIn(f"命中赢得 {rounds} 发普通子弹", reward)
        self.assertIn(f"命中赢得 {rounds} 发普通子弹", move["trigger"])
        self.assertCountEqual(move["groups"]["risk"], ["drop_gun", "stun_chef", "block_control"])
        self.assertCountEqual([(c["used"], c["results"]) for c in move["cases"]], [
            (True, ["drop", "ammo"]), (True, ["ammo"]), (True, ["drop"]), (True, []), (False, [])])
        self.reject(move["cases"][-1], "results", ["drop"], ["ammo"])

    def test_duel_dodge_speed_and_cover(self):
        speed = float(source_value("Rules/DuelState.cs", r"\bRatSpeed\s*=\s*([\d.]+)f;"))
        duel = self.moves["gunslinger.duel"]
        dodge = next(a["effect"] for a in duel["atoms"] if a["op"] == "dodge")
        self.assertIn(f"水平目标速度为 {speed} 米/秒", dodge)
        self.assertIn(f"目标移速为 {speed} 米/秒", duel["counter"])
        self.assertRegex(duel["counter"], r"从中央长桌下钻过.*两侧的桶和箱子")

    def test_gun_recall_keeps_the_pistol_and_uses_its_own_timer(self):
        duel, recall = self.by_id["gunslinger"]["moves"]
        self.assertEqual((duel["id"], recall["id"]), ("gunslinger.duel", "gunslinger.recall"))
        self.assertNotEqual(duel["resourceKey"], recall["resourceKey"])
        self.assertEqual(set(recall["groups"]) - budget.ZERO, {"retrieve"})
        self.assertEqual(recall["groups"]["pay"], ["spend_recall"])
        self.assertEqual([(c["used"], c["results"]) for c in recall["cases"]],
                         [(True, ["retrieve"]), (False, [])])
        self.assertEqual(recall["budget"]["F"], 0)
        tuning = (budget.HERE.parent / "src/RatLab.Advanced/Rules/Tuning.cs").read_text(encoding="utf-8")
        values = {key: int(n) for key, n in re.findall(r"\b(GunRecallCd\w*)\s*=\s*(\d+)", tuning)}
        self.assertEqual(values, {"GunRecallCd": 90})
        self.assertRegex(tuning, r"\bGunRecallCd\s*=\s*new\(30,\s*180\)")
        gun = next(item for item in self.ideas if item["name"] == "枪手")
        self.assertEqual(gun["recallCooldown"], values["GunRecallCd"])
        self.assertIn(f"默认 {gun['recallCooldown']} 秒", recall["cost"])
        self.reject(recall["cases"][0], "results", ["ammo"], ["retrieve", "ammo"])

    def test_draw_restrictions_are_shared_by_roster_and_rotation(self):
        jobs = {i["name"]: i["job"] for i in self.ideas if "job" in i}
        self.assertEqual(len(jobs), 11)
        self.assertEqual({name for name, job in jobs.items() if job["group"] == "游侠"},
                         {"侦察员", "飞鼠", "百变鼠", "幽影"})
        self.assertEqual({name for name, job in jobs.items() if job["group"] == "先锋"},
                         {"欺诈师", "格斗家", "傀儡师"})
        self.assertEqual({name for name, job in jobs.items() if job["group"] == "支援"},
                         {"通灵师", "萨满", "魔术师", "塔罗师"})
        self.assertEqual({name for name, job in jobs.items() if job.get("repeatable")},
                         {"侦察员", "欺诈师", "飞鼠"})
        self.assertEqual({name for name, job in jobs.items() if job.get("needsTeammate")},
                         {"魔术师", "傀儡师"})
        self.assertTrue(all(job.get("enabledByDefault", True) for job in jobs.values()))
        self.reject(jobs["幽影"], "enabledByDefault", 0, "false", None)
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        draw = (advanced / "Rules/JobDraw.cs").read_text(encoding="utf-8")
        self.assertIn("EnabledByDefault(Job job) => Cards.ContainsKey(job)", draw)
        rules = budget.draw_rules(draw)
        self.assertEqual({self.by_id[key]["name"] for key, (_, repeatable) in rules.items() if repeatable},
                         {name for name, job in jobs.items() if job.get("repeatable")})
        self.assertEqual({self.by_id[key]["name"]: rats for key, (rats, _) in rules.items() if rats > 1},
                         {"牧羊人": 3, **{name: 2 for name, job in jobs.items() if job.get("needsTeammate")}})
        self.assertIn("enabled ??= EnabledByDefault", draw)
        deck = (advanced / "Rules/RotationDeck.cs").read_text(encoding="utf-8")
        self.assertIn("enabled ??= JobDraw.EnabledByDefault", deck)

    def test_rotation_uses_the_current_skills_cage_permission(self):
        allowed = {i["name"] for i in self.ideas if i.get("job", {}).get("inCage")}
        self.assertEqual(allowed, {"通灵师", "魔术师", "塔罗师"})
        rules = (budget.HERE.parent / "src/RatLab.Advanced/Rules/SkillRules.cs").read_text(encoding="utf-8")
        self.assertEqual({self.by_id[key.lower()]["name"] for key in re.findall(r"\bJob\.(\w+)", rules)}, allowed)

    def test_mole_is_recruited_only_and_has_its_own_report(self):
        ally, = [idea for idea in self.ideas if idea.get("chefAlly")]
        self.assertEqual(ally["name"], "内鬼")
        self.assertEqual(self.by_id["mole"]["kind"], "ally")
        self.assertTrue({"job", "chefStyle", "chefTool"}.isdisjoint(ally))
        self.reject(ally, "chefAlly", False, "true", 1)
        self.reject(ally, "job", {"group": "游侠", "repeatable": True})
        self.reject(ally, "chefStyle", True)
        self.reject(self.by_id["mole"], "id", "shepherd", "other")
        recruit = self.moves["shepherd.recruit"]
        report = self.moves["mole.report"]
        self.assertEqual((recruit["budget"]["F"], report["budget"]["F"]), (2, 1))
        self.assertIn("check_replacement", recruit["groups"]["gate"])
        for move in (recruit, report):
            self.assertIn("报点传送单独计算", move["reason"])
        self.assertEqual(set(recruit["groups"]) - budget.ZERO, {"recruit"})
        self.assertNotIn("fed", self.types)
        self.assertIn("策反后仍抱着鼠，按 E 才放下", recruit["cost"])
        self.assertIn("换人不重置，内鬼死亡立即清零", report["cost"])
        self.assertEqual(set(report["groups"]) - budget.ZERO, {"point"})
        self.assertEqual(report["groups"]["pay"], ["spend_report", "reduce_report", "reset_report"])
        self.assertNotEqual(recruit["resourceKey"], report["resourceKey"])
        jump = self.moves["shepherd.jump"]
        self.assertEqual(jump["resourceKey"], "self.shepherd.jump")
        self.assertEqual(jump["budget"]["F"], report["budget"]["F"])
        self.assertEqual(jump["groups"]["jump"], ["move_chef"])
        self.assertEqual([c["used"] for c in jump["cases"]], [True, False, False])
        self.assertIn("持枪或拿普通物品也能传送，抱鼠时不能传送", jump["trigger"])
        self.assertIn("正抱着鼠", jump["cases"][2]["name"])
        shepherd = next(idea for idea in self.ideas if idea["name"] == "牧羊人")
        self.assertIn("持枪或拿普通物品也能传送，抱鼠时不能传送", shepherd["play"])
        self.assertIn("只有空手在地面朝固定报点前进才加速 25%", shepherd["play"])
        self.assertNotIn("空手按左 Shift 传送", shepherd["practice"])
        self.assertIn("可在原时限内重试", jump["cost"])
        self.assertIn("内鬼不移动，叼着的物品也不掉落", jump["cost"])
        self.assertIn("内鬼不移动，叼着的物品也不掉落", report["counter"])

    def test_new_actions_link_to_their_trigger_and_effect(self):
        for key, file, methods in (
            ("trickster", "FieldEffects", {"TryDecoy", "Play", "CopyBowls"}),
            ("trickster", "DecoyGroup", {"Follow"}),
            ("scout.alert", "ScoutAlert", {"Visible", "Draw"}),
            ("puppeteer", "Puppet", {"CanPay", "Available", "ControlMatches", "FindTarget", "TryStart", "Tick", "Follow", "TryCatch", "Grabbed", "BoostUntil", "Release"}),
            ("puppeteer", "PuppetView", {"Follow", "Emote"}),
            ("puppeteer", "Movement", {"Control", "Before"}),
            ("puppeteer", "NativeHud", {"DrawEffects"}),
            ("medium", "Rules/Reservoir", {"End", "Wait"}),
            ("medium", "ScoutVision", {"Show", "DrawVessels"}),
            ("medium", "Projection.Target", {"CanInhabit", "Destination"}),
            ("puppeteer", "PuppetLook", {"Tick", "Hat", "Hide"}),
            ("puppeteer", "PropPickup", {"Eligible", "TryTransfer", "Drop"}),
            ("puppeteer", "PropLook", {"Tick"}),
            ("puppeteer", "PropInteraction", {"Blocked"}),
            ("puppeteer", "Puppet.Prop", {"BowlLifted"}),
            ("shepherd.recruit", "Shepherd", {"Begin", "HasTeammate", "CanChangeOwner", "Tick"}),
            ("shepherd.recruit", "MoleResult", {"AnyOpponent", "AccountedFor", "Bonus"}),
            ("shepherd.jump", "ShepherdJump", {"Mark", "Open", "Try", "Land"}),
            ("shepherd.jump", "ShepherdLanding", {"Try"}),
            ("mole", "MoleVision", {"TryRead", "TryCreate", "Seen"}),
            ("mole", "Shepherd", {"Report", "Eat", "StateChanged"}),
            ("listen", "Listening", {"Begin", "Follow", "Resolve"}),
            ("listen", "Rules/Listen", {"Footstep", "CanFollow"}),
            ("listen", "Movement", {"Rooted"}),
            ("listen", "ChefSkills", {"Begin"}),
            ("scarecrow", "Sentry", {"Watch", "Visible", "Tick", "Write"}),
            ("scarecrow", "StandIn", {"Alert"}),
            ("scarecrow", "Patrol", {"Tick"}),
            ("scarecrow", "BreathAudio", {"Distance", "UpdateWarden"}),
            ("scarecrow", "NativeHud", {"Sentry"}),
            ("hunter", "LocalView", {"CanInspectTrail"}),
            ("hunter", "Hunt", {"Begin", "Interact", "Draw", "Report", "Count", "Tick", "SpendSprint", "Reset"}),
            ("hunter", "TrailView", {"Sample", "Draw"}),
            ("hunter", "Rules/TrailRules", {"AnalysisScore", "Following", "TryReport"}),
            ("hunter", "ChefMovement", {"Before"}),
            ("gunslinger.duel", "ChefSkills", {"Challenge", "Begin"}),
            ("gunslinger.duel", "Jobs", {"Use"}),
            ("gunslinger.duel", "Movement", {"RunDuel", "Control"}),
            ("gunslinger.duel", "DuelAim", {"TryRequest", "Resolve"}),
            ("gunslinger.duel", "DuelGuard", {"CanEnter", "Release"}),
            ("gunslinger.duel", "Duel", {"CanChallenge", "Begin", "Fire", "Tick", "Finish", "Stunned", "Reset"}),
            ("gunslinger.duel", "DuelGun", {"Begin", "Fire", "Disarm"}),
            ("gunslinger.duel", "DuelSupply", {"Grant", "Reward"}),
            ("gunslinger.duel", "AwaySign", {"Show"}),
            ("gunslinger.duel", "DuelView", {"Receive", "Leave"}),
            ("gunslinger.recall", "Duel", {"CanRecall"}),
            ("gunslinger.recall", "ChefSkills", {"RecallGun"}),
            ("gunslinger.recall", "DuelSupply", {"Grant"}),
            ("gunslinger.recall", "Rules/ChefCooldown", {"SpendGunRecall"}),
            ("trap", "TrapSnare", {"Trigger", "Pressed", "FinishReset", "FinishHelp", "OfferCarryReset", "ObserveStun", "Injure"}),
            ("trap", "TrapPreview", {"Draw", "Mark"}),
            ("trap", "TrapView", {"Apply", "Follow"}),
            ("trap", "CaughtTrap", {"Answer"}),
            ("poison", "PoisonAlarm", {"PickedUp", "Show"}),
            ("wisp", "Rules/WispRules", {"Strength", "Opacity", "Step"}),
            ("wisp", "InteractionTimer", {"Observe"}),
            ("wisp", "Rats/Wisp", {"Reading", "Opacity"}),
            ("wisp", "WispVisual", {"Apply"}),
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

    def test_struggle_is_available_without_awarding_a_fighter_escape(self):
        burst, escape = self.by_id["fighter"]["moves"]
        self.assertEqual([burst["id"], escape["id"]], ["fighter.stamina", "fighter.escape"])
        self.assertEqual(escape["groups"].keys() - budget.ZERO, {"free", "disarm", "stamina"})
        self.assertEqual(escape["groups"]["gate"], ["check_escape", "count_press"])
        self.assertEqual(escape["groups"]["process"], ["shake", "reset_progress"])
        self.assertEqual({c["name"] for c in escape["cases"] if not c["used"]},
                         {"未按满就被送笼", "技能冷却或免疫中"})
        sources = {a["op"]: a["source"] for a in escape["atoms"]}
        self.assertEqual(sources["check_escape"], "src/RatLab.Advanced/Jobs.cs#TugFree")
        self.assertEqual(sources["shake"], "src/RatLab.Advanced/Tug.cs#Try")
        self.assertEqual(sources["count_press"], "src/RatLab.Advanced/Rules/Struggle.cs#RecordPress")
        self.assertEqual(sources["reset_progress"], "src/RatLab.Advanced/Jobs.cs#EndStruggle")
        self.assertEqual(sources["release_rat"], "src/RatLab.API/Capture.cs#TryEscape")
        self.reject(escape["cases"][2], "results", ["free"], ["stamina"])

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

    def test_each_chef_style_has_its_own_scored_outcomes(self):
        outcomes = {role["name"]: {group for move in role["moves"] for group in move["groups"]} - budget.ZERO
                    for role in self.roles if role["kind"] == "style"}
        self.assertEqual(outcomes, {
            "循声者": {"point", "root"}, "守望者": {"decoy", "alarm", "return"},
            "隐行者": {"conceal", "push"}, "牧羊人": {"recruit", "jump"},
            "追猎者": {"trail", "point", "push", "hunger", "fatigue"},
            "枪手": {"drop", "ammo", "retrieve"}, "放逐者": {"banish", "drop", "penalty"},
            "赌徒": {"drop", "catch"},
        })

    def test_role_settings_match_the_budget_tables(self):
        tuning = (budget.HERE.parent / "src/RatLab.Advanced/Rules/Tuning.cs").read_text(encoding="utf-8")
        model = (budget.HERE.parent / "docs/ability-model.md").read_text(encoding="utf-8")
        paths = build.settings_index()
        for role, fields in (("塔罗师", ("TarotCooldown",)),
                             ("赌徒", ("GambleRange", "GambleSeconds", "GambleCooldown"))):
            for key in fields:
                with self.subTest(setting=key):
                    value = re.search(rf"\b{key}\s*=\s*(\d+)", tuning)[1]
                    lo, hi = re.search(rf"\b{key}\s*=\s*new\((\d+),\s*(\d+)\)", tuning).groups()
                    name = paths[f"[Skills] {key}"].split(" → ")[-1].removesuffix("（秒）").removesuffix("（米）")
                    self.assertIn(f"| {role} | {name} | `{key}` | {value} | {lo}～{hi} |", model)

    def test_one_tarot_draw_has_only_one_positive_effect(self):
        draw = self.moves["tarot.draw"]
        self.assertEqual(set(draw["groups"]) - budget.ZERO, {"refill", "share"})
        self.assertEqual(draw["groups"]["refill"], ["sun", "wheel_up"])
        self.assertEqual(draw["groups"]["risk"], ["moon", "wheel_down", "tower"])
        self.reject(draw["cases"][0], "results", ["refill", "share"])
        self.assertIn("世界、教皇、死神和天使各 2%，愚者 4%，太阳和月亮各 6%，命运之轮正位 12%、逆位 10%，高塔和恶魔各 3%，倒吊人 8%，魔术师 16%，恋人和星星各 12%", draw["trigger"])
        effects = {atom["op"]: atom["effect"] for atom in draw["atoms"]}
        self.assertIn("在笼内外都能开门", effects["hierophant"])
        self.assertIn("没有搭档时补抽", effects["lovers"])
        self.assertIn("其余 14 张中等概率", effects["fool"])
        self.assertIn("无人可救时补抽", effects["angel"])
        self.assertTrue({"death", "devil", "world", "hanged_man", "magician", "star", "hierophant", "angel"}
                        <= set(draw["groups"]["process"]))

    def test_tarot_draw_weights_are_distinct_from_the_fools_disguise(self):
        rules = (build.ADVANCED / "Rules/TarotRules.cs").read_text(encoding="utf-8")
        self.assertIn("CardAt(pick(100))", rules)
        tickets = {}
        for first, last, name in re.findall(
                r"(?:>= )?(\d+)(?: or | and <= )(\d+) => TarotCard\.(\w+),", rules):
            for number in range(int(first), int(last) + 1):
                self.assertNotIn(number, tickets)
                tickets[number] = name
        self.assertEqual(set(tickets), set(range(100)))
        weights = Counter(tickets.values())
        self.assertEqual(weights, {"Hierophant": 2, "World": 2, "Death": 2, "Angel": 2, "Fool": 4,
                                   "Sun": 6, "Moon": 6, "WheelUp": 12, "WheelDown": 10, "Tower": 3,
                                   "Devil": 3, "HangedMan": 8, "Magician": 16, "Lovers": 12, "Star": 12})
        self.assertEqual({name.lower() for name in weights},
                         {key.split(".")[0] for key in build.translations("tarot.tsv") if key.endswith(".name")})
        self.assertIn("pick(100) < odds[TarotCard.Angel] ? TarotCard.Angel : TarotCard.Fool", rules)
        self.assertIn("pick((int)Last - 1)", rules)
        odds = (build.ADVANCED / "Rules/TarotOdds.cs").read_text(encoding="utf-8")
        self.assertIn("excluded |= 1 << (int)TarotCard.Fool", odds)
        self.assertIn("remaining == 0 ? TarotCard.None", odds)
        self.assertIn("没有有效牌时不出牌，不扣冷却", self.moves["tarot.draw"]["cost"])
        self.assertIn("操控幽灵按 F 抽一次", self.moves["tarot.draw"]["reason"])

    def test_lifting_a_bowl_and_actually_grabbing_the_rat_are_separate(self):
        action = self.moves["gambler.guess"]
        self.assertEqual(action["groups"]["catch"], ["grab_rat"])
        self.assertEqual(action["groups"]["risk"], ["commit_guess"])
        self.assertIn("只揭对碗不计抓持", action["reason"])
        self.assertIn("逃脱", action["cases"][3]["name"])
        self.assertEqual(action["cases"][3]["results"], [])
        chase = source_value("Rules/GambleRules.cs", r"\bChaseSeconds\s*=\s*([.\d]+)")
        self.assertIn(f"{chase} 秒内再按 E 抓鼠", action["trigger"])
        for label in build.translations("settings.tsv")["chef.gambler"]:
            self.assertIn(chase, label)

    def test_escape_with_a_live_teammate_and_a_corpse_have_different_costs_and_outcomes(self):
        move = self.moves["puppeteer.mask"]
        self.assertEqual(move["budget"]["F"], 1)
        self.assertGreater(move["budget"]["C"], 0)
        self.assertEqual(move["groups"]["pay"], ["pay_hunger", "start_cooldown", "drain_hunger"])
        self.assertEqual(move["groups"]["pose"], ["wear_shell", "borrow_hat", "hide_shell", "wear_prop"])
        sources = {a["op"]: a["source"] for a in move["atoms"]}
        self.assertEqual(sources["start_cooldown"], "src/RatLab.Advanced/Rules/Cooldowns.cs#TryUse")
        self.assertEqual(sources["release_early"], "src/RatLab.Advanced/Jobs.cs#Use")
        self.assertIn("release_early", move["groups"]["process"])
        self.assertEqual(move["groups"]["risk"], ["drop_item", "block_control", "block_emote", "block_prop"])
        self.assertIn("choose_prop", move["groups"]["gate"])
        self.assertIn("drop_prop", move["groups"]["process"])
        self.assertEqual(move["groups"]["redirect"], ["catch_teammate"])
        self.assertIn("check_shell", move["groups"]["gate"])
        self.assertIn("可以带走昏迷的队友，不会解除眩晕，也不会治伤", move["trigger"])
        self.assertEqual(move["groups"]["shield"], ["catch_corpse", "transfer_prop"])
        self.assertEqual(move["groups"]["push"], ["escape_boost", "lift_bowl"])
        self.assertIn("confirm_grab", move["groups"]["gate"])
        self.assertIn("show_escape", move["groups"]["tell"])
        self.assertNotIn("free", move["groups"])
        self.assertCountEqual([(c["used"], c["results"]) for c in move["cases"]], [
            (True, ["pose", "redirect", "push"]), (True, ["pose", "shield", "push"]),
            (True, ["pose", "redirect"]), (True, ["pose", "shield"]),
            (True, ["pose", "shield", "push"]), (True, ["pose", "shield"]),
            (True, ["pose"]), (False, [])])
        unmask = {"name": "主动解除就加速", "used": True, "results": ["pose", "push"]}
        self.reject(move, "cases", move["cases"] + [unmask])
        balance = (budget.HERE.parent / "src/RatLab.Advanced/Rules/Balance.cs").read_text(encoding="utf-8")
        seconds = int(re.search(r"\bPuppetBoostSeconds\s*=\s*(\d+)f", balance)[1])
        percent = int(re.search(r"\bPuppetBoostPercent\s*=\s*(\d+)", balance)[1])
        self.assertIn(f"{seconds} 秒脱身加速，当前水平推力提高 {percent}%", move["trigger"])

    def test_dropped_items_are_a_risk_only_when_the_move_succeeds(self):
        for key, source, owner in (
            ("magician.swap", "Swap.cs#Exchange", "双方"),
            ("puppeteer.mask", "Puppet.cs#TryStart", "队友"),
        ):
            move = self.moves[key]
            with self.subTest(move=key):
                self.assertIn("drop_item", move["groups"]["risk"])
                drop, = [a for a in move["atoms"] if a["op"] == "drop_item"]
                self.assertEqual(drop["source"], "src/RatLab.Advanced/" + source)
                self.assertRegex(drop["effect"], f"成功.*{owner}.*原地")

    def test_mutually_exclusive_results_cannot_be_scored_together(self):
        for move_id, results in (("shaman.thunder", ["free", "drop"]),
                                 ("puppeteer.mask", ["pose", "redirect", "shield"]),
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

    def test_hunt_analysis_and_boost_require_tracks_but_drains_can_happen_across_the_map(self):
        hunt = self.moves["hunter.hunt"]
        branches = [(case["used"], frozenset(case["results"])) for case in hunt["cases"]]
        expected = [(True, frozenset(traces + costs))
                    for traces in ([], ["trail"], ["trail", "push"], ["trail", "point"], ["trail", "point", "push"])
                    for costs in ([], ["hunger"], ["fatigue"], ["hunger", "fatigue"])]
        self.assertCountEqual(branches, expected + [(False, frozenset())])
        for result in ("push", "point"):
            invalid = {"name": "无脚印也能循迹或分析", "used": True, "results": [result, "hunger"]}
            self.reject(hunt, "cases", hunt["cases"] + [invalid])

    def test_traps_do_not_add_grab_protection_or_duplicate_stock_stun(self):
        move = self.moves["trap.set"]
        self.assertEqual(move["groups"].keys() - budget.ZERO, {"cry", "rearm"})
        self.assertEqual({case["used"] for case in move["cases"] if not case["results"]}, {True, False})
        self.assertEqual(move["groups"]["cry"], ["play_cry"])
        self.assertTrue({"trigger_trap", "record_injury", "sync_injury", "treat_injury"} <= set(move["groups"]["process"]))
        self.assertIn("mark_ground", move["groups"]["tell"])
        self.assertTrue({"offer_carry_reset", "check_stun"} <= set(move["groups"]["gate"]))

    def test_wisp_and_bait_each_add_only_one_visual_result(self):
        wisp = self.moves["wisp.fade"]
        self.assertEqual(wisp["groups"].keys() - budget.ZERO, {"pose"})
        self.assertEqual(wisp["groups"]["pose"], ["fade_body"])
        rules = (budget.HERE.parent / "src/RatLab.Advanced/Rules/WispRules.cs").read_text(encoding="utf-8")
        role = (budget.HERE.parent / "src/RatLab.Advanced/Rats/Wisp.cs").read_text(encoding="utf-8")
        opacity = int(re.search(r'"opacity", initial: (\d+)', role)[1]) / 100
        self.assertIn("RoleRuntime.Number(Job.Wisp, Resting)", role)
        reveal = float(re.search(r"\bRevealSeconds\s*=\s*([.\d]+)f", rules)[1])
        fade = float(re.search(r"\bFadeSeconds\s*=\s*([.\d]+)f", rules)[1])
        for text in (wisp["trigger"], (budget.HERE / "template.html").read_text(encoding="utf-8")):
            self.assertIn(f"完全显形需 {reveal:g} 秒，反向需 {fade:g} 秒", text)
        self.assertIn("check_hold", wisp["groups"]["gate"])
        self.assertIn("hold_reveal", wisp["groups"]["process"])
        power = float(re.search(r"\bSpeedPower\s*=\s*([.\d]+)", rules)[1])
        start = float(re.search(r"\bActionStart\s*=\s*([.\d]+)f", rules)[1])
        pace = float(re.search(r"\bQuietPace\s*=\s*([.\d]+)f", rules)[1])
        # 原版走路 1.2 米/秒，冲刺 1.68 米/秒。
        walk, floor = 1.2 / 1.68, opacity ** 0.5
        shown = lambda strength: f"{(floor + (1 - floor) * strength) ** 2:.0%}"
        examples = "、".join(shown(start + (1 - start) * p / 100) for p in (25, 50, 75))
        self.assertIn(f"开始约 {shown(start)}，进度到 25%、50%、75% 时分别约为 {examples}", wisp["trigger"])
        self.assertIn("smooth_visibility", wisp["groups"]["process"])
        self.assertIn({"name": "长按推酒瓶，读完时完全显形", "results": [], "used": False}, wisp["cases"])
        for text in (wisp["trigger"], (budget.HERE / "template.html").read_text(encoding="utf-8")):
            self.assertIn(f"{opacity:.0%}", text)
            self.assertIn(f"走路 {shown(walk ** power)}", text)
            self.assertIn(shown((walk * pace) ** power), text)
        alert = self.moves["poison.alert"]
        self.assertEqual(alert["groups"].keys() - budget.ZERO, {"point"})
        self.assertEqual(alert["groups"]["point"], ["mark_pickup", "show_alert"])
        self.assertEqual({case["used"] for case in alert["cases"] if not case["results"]}, {True, False})

    def test_poison_and_trap_alerts_are_independent_of_the_bait_timer(self):
        poison = self.moves["poison.alert"]
        seconds = float(source_value("PoisonGuard.cs", r"const float Seconds\s*=\s*([\d.]+)f;"))
        self.assertEqual(seconds, 0.8)
        settings = {idea["name"]: idea["play"] for idea in self.ideas if idea["name"] in ("毒饵警报", "鼠夹与受伤")}
        self.assertIn("毒饵警报和快速下药默认开启，可分别关闭", poison["trigger"])
        self.assertIn("原版下药需 3 秒", poison["cost"])
        self.assertIn(f"全员同版且开启「快速下药」后，按住左键 {seconds:g} 秒", poison["cost"])
        self.assertIn("每份毒饵只报一次", poison["cost"])
        self.assertIn("只开警报，下药仍需 3 秒", settings["毒饵警报"])
        self.assertIn("只开快速下药不会触发毒饵警报", settings["毒饵警报"])
        labels = build.translations("settings.tsv")
        self.assertEqual(labels["host.fast-poison"], ("快速下药", "Quick poisoning"))
        for note in labels["map.fast-poison"]:
            self.assertIn("0.8", note)
            self.assertIn("3", note)
        page = (budget.HERE / "template.html").read_text(encoding="utf-8")
        self.assertIn("快速下药（Quick poisoning）", page)
        self.assertIn(f"全员同版且开启后，按住左键 {seconds:g} 秒下药。其他情况沿用原版的 3 秒", page)
        self.assertIn("只开快速下药不会触发毒饵警报", page)
        self.assertIn("鼠和杂物触发时提示相同", settings["鼠夹与受伤"])
        for group, item in (("actions", "Poisonable"), ("inputs", "Interact_LMB"),
                            ("goals", "Poisonable.PoisonFoodServerRpc"), ("items", "rat_poison")):
            with self.subTest(item=item):
                entry = next(row for row in build.load(group) if row["id"] == item)
                self.assertRegex(entry["detail"], r"原版.*3 秒")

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
        offers = re.findall(r"\bOffer\((\w+),\s*\(pool & GoalPool\.(\w+)\) != 0 && [^;]*?(\w+\.\w+)\(\w*\)\)", draw)
        self.assertCountEqual(offers, [("Ovens", "Ovens", "ServiceGoals.CanCook"),
                                       ("Toilets", "Toilets", "ServiceGoals.CanClog"),
                                       ("Heist", "Heist", "ServiceHeist.TryPrepare"),
                                       ("Relight", "Relight", "RelightTask.TryPrepare"),
                                       ("Doors", "Doors", "ServiceGoals.CanUseDoors"),
                                       ("Candles", "Candles", "TableCandles.TryPrepare"),
                                       ("Pour", "Pour", "ServicePour.TryPrepare"),
                                       ("Sinks", "Sinks", "ServiceSinks.TryPrepare")])
        # Isolated trials also exercise retired offers. Only the production draw feeds the guide.
        self.assertIn("DrawCore(game, pool & (GoalPool.All | GoalPool.Priority), false)", " ".join(draw.split()))
        ids = re.search(r"\bAll\s*=\s*([^,]+),", draw)[1].split(" | ")
        self.assertCountEqual(ids, ["Ovens", "Toilets", "Heist", "Relight"])
        self.assertTrue(set(ids) <= {task for task, _, _ in offers})
        plugin = (advanced / "Plugin.cs").read_text(encoding="utf-8")
        self.assertIn("ServiceTask.Draw(game, _settings.AllowedGoals | (_settings.GoalPriority ? GoalPool.Priority : GoalPool.None))",
                      " ".join(plugin.split()))
        options = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        with (advanced / "Text/settings.tsv").open(encoding="utf-8-sig") as stream:
            settings = {r["key"]: r["Chinese (Simplified)"] for r in csv.DictReader(stream, delimiter="\t")}
        with (advanced / "Text/tasks.tsv").open(encoding="utf-8-sig") as stream:
            labels = {r["key"]: r["Chinese (Simplified)"] for r in csv.DictReader(stream, delimiter="\t")}
        names = {task: labels[task.lower() + ".short"].split("0/2")[0].rstrip(" ·")
                 for task in ids if task not in ("Toilets", "Relight")}
        names["Relight"] = labels["relight.plan"].split(" · ")[0]
        progress = (advanced / "Rules/TaskProgress.cs").read_text(encoding="utf-8")
        each = int(re.search(r"\bPerToilet\s*=\s*(\d+)", progress)[1])
        names["Toilets"] = labels["toilets.plan"].split(" · ")[0].format(0, 0, each)
        self.assertEqual(set(cards), set(names.values()))
        for task, name in names.items():
            card = cards[name]
            self.assertEqual(card["title"], settings["pool." + task.lower()] + " · 扩展任务池")
            self.assertIn(f"_{task.lower()}.Enabled ? GoalPool.{task} : GoalPool.None", options)
            self.assertEqual(card["status"], "进阶")
            self.assertIn("ServiceTask.Draw", card["source"])
        self.assertIn(f"共 {2 * each} 团", cards[names["Toilets"]]["play"])
        self.assertIn("同时运转", cards[names["Ovens"]]["play"])
        self.assertIn("两件同时在窝里才算完成", cards[names["Heist"]]["play"])
        relight = (advanced / "Relight.cs").read_text(encoding="utf-8")
        self.assertIn("game.ChosenGoalsContains(GameGoal.ExtinguishCandles)", relight)
        self.assertIn("game.ChosenGoals.Count <= game.GoalCountVar.Value", relight)
        self.assertIn("RelightTask.TryPrepare(game)", draw)
        self.assertIn("叼打火机点回这两支", cards[names["Relight"]]["play"])
        self.assertIn("第二支吹灭时厨师会收到位置警报", cards[names["Relight"]]["play"])
        self.assertIn(f"{{0}}/{len(ids)}", settings["map.goals"])
        for retired in ("Doors", "Candles", "Pour", "Sinks"):
            self.assertNotIn(f"GoalPool.{retired}", options)
            self.assertNotIn(f"pool.{retired.lower()}", settings)

    def test_intro_lock_and_food_values_follow_game_defaults(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        options = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        intro = (advanced / "RoleIntro.cs").read_text(encoding="utf-8")
        shepherd = (advanced / "Shepherd.cs").read_text(encoding="utf-8")
        seconds = int(re.search(r"\bDefaultGoalLockSeconds\s*=\s*(\d+)", options)[1])
        duration = int(re.search(r"Time\.unscaledTime\s*\+\s*(\d+)f", intro)[1])
        tuning = (advanced / "Rules/Tuning.cs").read_text(encoding="utf-8")
        meal = int(re.search(r"\bMoleFood\s*=\s*(\d+)", tuning)[1])
        window = int(re.search(r"\bMoleSwapTenths\s*=\s*(\d+)", tuning)[1]) / 10
        jump = (advanced / "ShepherdJump.cs").read_text(encoding="utf-8")
        self.assertIn("Tuning.Current.MoleSwapTenths / 10f", jump)
        self.assertIn("Math.Max(3f, Math.Max(Seconds, Listen.MarkerSeconds))", jump)
        self.assertIn(f"默认有 {window:g} 秒", self.moves["shepherd.jump"]["trigger"])
        self.assertIn("Tuning.Current.MoleFood", shepherd)
        self.assertIn(f"自动显示 {duration} 秒，无需确认", (budget.HERE / "template.html").read_text(encoding="utf-8"))
        lock = next(i for i in self.ideas if i["name"] == "任务锁定")
        self.assertIn("默认关闭", lock["play"])
        self.assertIn(f"7 只鼠时的锁定时长，默认 {seconds} 秒", lock["play"])
        for text in (lock["play"], (budget.HERE / "template.html").read_text(encoding="utf-8")):
            self.assertIn("1、7、15 只鼠分别锁定 27、30、34 秒", text)
            self.assertIn("1/60", text)
        self.assertIn(f"每 {meal}% 饱食度缩短 1 秒报点冷却", self.moves["mole.report"]["cost"])

    def test_scout_alert_has_no_reserve_and_cannot_be_priced_as_a_scan(self):
        scan, alert = self.by_id["scout"]["moves"]
        self.assertEqual(alert["id"], "scout.alert")
        self.assertNotEqual(scan["resourceKey"], alert["resourceKey"])
        self.assertEqual(alert["budget"]["F"], 2)
        self.assertEqual(alert["groups"]["direction"], ["light_edge"])
        self.assertEqual(set(alert["groups"]) - budget.ZERO, {"direction"})
        self.assertNotIn("pay", alert["groups"])
        self.reject(alert, "resourceKey", scan["resourceKey"])
        self.reject(alert["cases"][0], "results", ["track"], ["point"])

    def test_scout_examples_distinguish_reuse_from_refill_delay(self):
        rules = budget.HERE.parent / "src/RatLab.Advanced/Rules"
        tuning = (rules / "Tuning.cs").read_text(encoding="utf-8")
        meter = (rules / "Reservoir.cs").read_text(encoding="utf-8")
        minimum = float(re.search(r"\bScoutMinimum\s*=\s*([\d.]+)f", meter)[1])
        values = dict(re.findall(r"^\s*(Scout\w*)\s*=\s*(\d+),", tuning, re.M))
        full, rest, rate = (int(values[k]) for k in ("Scout", "ScoutRest", "ScoutRecharge"))
        self.assertEqual((full, minimum, rest, rate), (4, 1.5, 6, 6))
        remaining = full - 2 * minimum
        self.assertGreaterEqual(full - minimum, minimum)
        self.assertTrue(0 < remaining < minimum)
        note = next(i["counter"] for i in self.ideas if i["name"] == "侦察员")
        for text in (note, self.moves["scout.scan"]["cost"]):
            self.assertIn(f"每次至少扣 {minimum:g} 秒。收起后还剩至少 {minimum:g} 秒储备，就能立即再开", text)
            self.assertIn(f"最后一次收起 {rest} 秒后开始回充，每 {rate} 秒补 1 秒", text)
        self.assertIn(f"还剩 {remaining:g} 秒，等 {rest + (minimum - remaining) * rate:g} 秒可再开", note)
        self.assertIn(f"耗尽后要等 {rest + minimum * rate:g} 秒", note)
        self.assertIn(f"耗尽后等 {minimum * rate:g} 秒可再开", note)
        scan = self.moves["scout.scan"]
        self.assertIn(f"{rest} + {minimum} × {rate} = {rest + minimum * rate:g} 秒", scan["reason"])
        self.assertEqual(scan["budget"]["F"], 2)

    def test_spirit_zero_refill_delay_does_not_grant_instant_reserve(self):
        rules = budget.HERE.parent / "src/RatLab.Advanced/Rules"
        meter = (rules / "Reservoir.cs").read_text(encoding="utf-8")
        tuning = (rules / "Tuning.cs").read_text(encoding="utf-8")
        minimum, spend = map(int, re.search(r"Spirit\(\) => new\(Balance.SpiritSeconds, (\d+)f, (\d+)f", meter).groups())
        self.assertEqual((minimum, spend), (4, 3))
        self.assertIn("Active || _stored >= _minStart", meter)
        values = dict(re.findall(r"^\s*(Spirit\w*)\s*=\s*(\d+),", tuning, re.M))
        full, rest, rate = (int(values[k]) for k in ("Spirit", "SpiritRest", "SpiritRecharge"))
        self.assertEqual((full, rest, rate), (16, 0, 3))
        note = next(i["counter"] for i in self.ideas if i["name"] == "通灵师")
        self.assertIn(f"默认满储备 {full} 秒", note)
        self.assertIn(f"只剩 {minimum - 1} 秒时，等 {rest + rate} 秒就能再开", note)
        move = self.moves["medium.project"]
        self.assertIn("reuse_spirit", move["groups"]["gate"])
        self.assertEqual(move["groups"]["home"], ["show_outline", "show_vessels"])
        self.assertIn("check_vessel", move["groups"]["gate"])
        self.assertIn("紫色是原身，青绿色是可借的鼠尸", move["trigger"])
        self.assertEqual(move["budget"]["F"], 2)
        self.assertIn(f"{rest} + {minimum} × {rate} = {rest + minimum * rate} 秒", move["reason"])
        for text in (note, move["cost"], (budget.HERE / "template.html").read_text(encoding="utf-8")):
            self.assertIn(f"每次至少扣 {spend} 秒。归位后剩余至少 {minimum} 秒就能立即再开", text)
            self.assertIn(f"回充等待默认 {rest} 秒，归位后立即开始回充，每 {rate} 秒补 1 秒", text)

    def test_medium_revival_is_separate_from_active_projection(self):
        hud = build.translations("hud.tsv")
        self.assertEqual(hud["meter.afterlife"][0], "借尸还魂")
        self.assertEqual(hud["spirit.seek"][0], "靠近另一只鼠的尸体")
        self.assertEqual(hud["spirit.rise"][0].format("G"), "按 G 还魂")
        for key in ("meter.afterlife", "spirit.seek", "spirit.rise"):
            zh, en = hud[key]
            self.assertTrue(zh and en)
            for label in (zh, en):
                self.assertEqual(label.count("{0}"), int(key == "spirit.rise"))
        self.assertIn("死后还魂不计入这次发动", self.moves["medium.project"]["reason"])
        settings = build.translations("settings.tsv")
        self.assertRegex(settings["job.medium"][0], r"首次死亡.*法阵.*天使.*失效")
        self.assertRegex(settings["chef.cage-hunger"][0], r"归位或生前借尸(?:保留次数|不清零)")
        self.assertIn("被天使救回", self.moves["medium.project"]["counter"])

    def test_both_refill_delays_accept_zero_and_the_hud_distinguishes_time_to_ready(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        rules = (advanced / "Rules/Tuning.cs").read_text(encoding="utf-8")
        for field in ("ScoutRest", "SpiritRest"):
            self.assertRegex(rules, rf"\b{field}\s*=\s*new\(0,\s*60\)")
        with (advanced / "Text/hud.tsv").open(encoding="utf-8-sig") as stream:
            hud = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        guide = " ".join((budget.HERE / "template.html").read_text(encoding="utf-8").split())
        self.assertIn("两项都可调 0～60 秒", guide)
        self.assertIn("设为 0 秒时，收招后立即开始回充", guide)
        for key, args in (("meter.recharge-wait", (6, 9)), ("meter.wait", (3,))):
            self.assertIn(" ".join(hud[key].format(*args).split()), guide)

    def test_echo_warning_listening_root_and_mark_use_separate_room_defaults(self):
        tuning = (budget.HERE.parent / "src/RatLab.Advanced/Rules/Tuning.cs").read_text(encoding="utf-8")
        defaults = {key: int(n) for key, n in re.findall(r"^\s*(\w+)\s*=\s*(\d+),", tuning, re.M)}
        warning, scan, root, mark = (defaults[k] / 10 for k in (
            "WarningTenths", "ListenScanTenths", "ListenRootTenths", "EchoTenths"))
        self.assertEqual((warning, scan, root, mark), (0.5, 2.5, 1.2, 1.5))
        echo = next(idea for idea in self.ideas if idea["name"] == "循声者")
        move = self.moves["listen.ping"]
        for text in (echo["play"], move["trigger"]):
            self.assertIn(f"预警 {warning:g} 秒，随后监听 {scan:g} 秒", text)
            self.assertIn(f"定身 {root:g} 秒", text)
        self.assertIn(f"每次标记原地保留 {mark:g} 秒", echo["play"])
        atoms = {atom["op"]: atom["effect"] for atom in move["atoms"]}
        self.assertIn(f"监听 {scan:g} 秒", atoms["listen_ground"])
        self.assertIn(f"定身 {root:g} 秒", atoms["root_rat"])
        self.assertIn(f"限制自主移动 {root:g} 秒", self.types["root"]["rule"])
        for key in ("show_marker", "refresh_point"):
            self.assertIn(f"{mark:g} 秒", atoms[key])

    def test_balance_update_is_on_the_top_page_and_only_restores_fourteen_sliders(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        options = (advanced / "Settings/SkillOptions.cs").read_text(encoding="utf-8")
        reset = re.findall(r"_values\.(\w+)\s*=\s*n,\s*(?:10,\s*)?rebalanced:\s*true", options)
        self.assertCountEqual(reset, [
            "WarningTenths", "ListenScanTenths", "EchoTenths", "ListenRootTenths",
            "ScoutRest", "GlideCost", "GlideDescentTenths", "Spirit", "SpiritRest", "SpiritRecharge", "Scarecrow",
            "GambleSeconds", "FighterTugs", "DuelStunTenths"])
        with (advanced / "Text/settings.tsv").open(encoding="utf-8-sig") as stream:
            labels = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        self.assertEqual(labels["skill.rebalance"], f"应用本版平衡（{len(reset)} 项）")
        self.assertEqual(labels["skill.rebalance-current"], f"已采用本版平衡（{len(reset)} 项）")
        english = build.translations("settings.tsv")
        self.assertEqual(english["skill.rebalance"][1], f"Apply balance ({len(reset)} values)")
        for name in ("presses to escape", "stun on loss"):
            self.assertIn(name, english["skill.rebalance-scope"][1].lower())
        host = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        draw = host.split("void Draw(Panel panel)", 1)[1].split("\n    }", 1)[0]
        self.assertEqual(host.count("_skills.BalanceUpdate(panel);"), 1)
        self.assertLess(draw.index("_skills.BalanceUpdate(panel);"), draw.index("panel.Note("))
        self.assertIn('panel.Note(Text.Label("skill.rebalance-current"))', options)
        self.assertIn('panel.Button(Text["skill.rebalance"])', options)
        tuning = (advanced / "Rules/Tuning.cs").read_text(encoding="utf-8")
        self.assertLess(set(reset), set(re.findall(r"\bpublic byte (\w+);", tuning)))
        seconds = int(re.search(r"\bGambleSeconds\s*=\s*(\d+)", tuning)[1])
        presses = int(re.search(r"\bFighterTugs\s*=\s*(\d+)", tuning)[1])
        stun = int(re.search(r"\bDuelStunTenths\s*=\s*(\d+)", tuning)[1]) / 10
        self.assertEqual((presses, stun), (8, 1.5))
        self.assertIn(f"{presses} 次（{presses // 2} 组）", self.moves["fighter.escape"]["trigger"])
        self.assertIn(f"眩晕 {stun:g} 秒", self.moves["gunslinger.duel"]["cost"])
        self.assertIn("原枪掉在脚边", self.moves["gunslinger.duel"]["cost"])
        guide = (budget.HERE / "template.html").read_text(encoding="utf-8")
        for token in ("__REBALANCE__", "__REBALANCE_CURRENT__"):  # The build fills in the two menu labels.
            self.assertIn(f"「{token}」", guide)
        self.assertIn(f"赌徒猜碗时限恢复到 {seconds} 秒", guide)
        self.assertIn(f"格斗家挣脱所需按键恢复到 {presses} 次", guide)
        self.assertIn(f"枪手落败眩晕恢复到 {stun:g} 秒", guide)
        self.assertIn("旧键 <code>DecoyTenths</code> 和 <code>Boost</code> 的自定义值不会迁移", guide)
        for key in ("skill.scan-rest", "skill.warning", "skill.listen-scan", "skill.echo", "skill.listen-root",
                    "skill.gamble-time", "skill.escape", "skill.duel-stun"):
            name = labels[key].split("（")[0]
            self.assertIn(name, labels["skill.rebalance-scope"])
            self.assertIn(name, guide)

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

    def test_fighter_press_example_matches_the_host_slider_and_defaults(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        defaults = (advanced / "Rules/Tuning.cs").read_text(encoding="utf-8")
        values = {k: int(v) for k, v in re.findall(r"\b(FighterTugs\w*|FighterCd|Stamina)\s*=\s*(\d+)", defaults)}
        count = values["FighterTugs"]
        low, high, step = map(int, re.search(r"\bFighterTugs\s*=\s*new\((\d+),\s*(\d+),\s*(\d+)\)", defaults).groups())
        self.assertEqual((low, high, step), (2, 30, 2))
        page = (budget.HERE / "template.html").read_text(encoding="utf-8")
        self.assertIn(f'id="fighterTugs" type="number" min="{low}" max="{high}" step="{step}" value="{count}" required', page)
        fighter = next(row for row in self.ideas if row["name"] == "格斗家")
        for text in (page, fighter["play"], self.moves["fighter.escape"]["trigger"]):
            self.assertIn(f"同一次被抱按满 {count} 次（{count // 2} 组）", text)
        self.assertIn(f'共用本人 {values["FighterCd"]} 秒冷却', fighter["job"]["effect"])
        self.assertIn(f'{values["Stamina"]} 秒冲刺免耗', fighter["job"]["effect"])

    def test_player_guides_identify_plugins_without_deriving_a_wire_channel(self):
        for source in ("role-cards.html.in", "template.html", "balance.html"):
            with self.subTest(source=source):
                text = (budget.HERE / source).read_text(encoding="utf-8")
                self.assertNotRegex(text, r"ratlab\.(advanced|rooms|lobby)\.[^\s<]*__(PLUGIN_)?VERSION__")

    @staticmethod
    def bound_settings():
        """Collect every configuration key from the plugin sources, without using the guide's own index."""
        root = budget.HERE.parent
        advanced = root / "src/RatLab.Advanced"
        bound = {}
        for menu, folder in (("职业与任务", advanced), ("房间与救援", root / "src/RatLab.QoL"),
                             ("地图与房间", root / "extensions/RatLab.Rooms")):
            code = "\n".join(path.read_text(encoding="utf-8-sig") for path in sorted(folder.rglob("*.cs"))
                             if not {"obj", "bin", "tests"} & set(path.relative_to(folder).parts))
            bound[menu] = [f"[{section}] {key}" for section, key in re.findall(
                r'(?:\b[cC]onfig\.Bind(?:<\w+>)?\(|new Option\(config,)\s*"(\w+)",\s*"(\w+)"', code)]
        source = {name: (advanced / file).read_text(encoding="utf-8") for name, file in (
            ("draw", "Rules/JobDraw.cs"), ("tuning", "Rules/Tuning.cs"), ("skills", "Settings/SkillOptions.cs"), ("tarot", "Rules/TarotRules.cs"))}
        cards = re.search(r"enum TarotCard : byte\s*\{([^}]+)\}", source["tarot"])[1]
        own = budget.own_roles()
        bound["职业与任务"] += [f"[{name}] {key}" for name, (_, code) in own.items()
                           for key in ["Enabled", *re.findall(r'\bnew(?: RoleNumber)?\("([a-z0-9-]+)",\s*(?:initial:|\d)', code)]]
        for section, keys in (("Rats", [k for k in budget.rat_duties(source["draw"]) if k.lower() not in own]),
                              ("Chef", [k for k in budget.chef_styles(source["draw"]) if k.lower() not in own]),
                              ("Skills", sorted(set(re.findall(r"\bnameof\(Tuning\.(\w+)\)", source["skills"])))),
                              ("Match", re.findall(r"new Slider\(config, nameof\(Plugin\.(\w+)\)", source["skills"])),
                              ("Tarot", [card for card in re.findall(r"\b[A-Z]\w+", cards) if card != "None"])):
            bound["职业与任务"] += [f"[{section}] {key}" for key in keys]
        return bound

    @staticmethod
    def switch(section, role):
        """A role with its own class has its own section in the config file."""
        return f"[{role.lower()}] Enabled" if role.lower() in budget.own_roles() else f"[{section}] {role}"

    def test_the_menu_finder_lists_every_bound_setting_once(self):
        index = build.settings_index()
        listed = {}
        for key, path in index.items():
            listed.setdefault(path.split(" → ")[1], []).append(key)
        bound = self.bound_settings()
        self.assertEqual(listed.keys(), bound.keys())
        for menu, keys in bound.items():
            with self.subTest(menu=menu):
                self.assertCountEqual(listed[menu], keys)

    def test_setting_paths_match_the_independently_tested_game_bindings(self):
        root = budget.HERE.parent
        probe = (root / "tests/RatLab.Smoke/PanelSettingsScenarios.cs").read_text(encoding="utf-8")
        with (root / "src/RatLab.Advanced/Text/settings.tsv").open(encoding="utf-8-sig") as stream:
            labels = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        index = build.settings_index()
        advanced = "房间规则 → 职业与任务 → "
        home = advanced + "职业对抗 → "
        pages = {"page.common": home + labels["page.common"]}
        draw = (root / "src/RatLab.Advanced/Rules/JobDraw.cs").read_text(encoding="utf-8")
        for keys, group, section in ((budget.rat_duties(draw), "老鼠职业", "Rats"),
                                     (budget.chef_styles(draw), "厨师流派", "Chef")):
            for key in keys:
                pages[key] = advanced + group + " → " + self.by_id[key.lower()]["name"]
                self.assertEqual(index[self.switch(section, key)], pages[key] + "（右侧开关）")
        for page in pages.values():
            self.assertTrue(any(path.startswith(page + " → ") for path in index.values()), page)
        pages["page.listen-follow"] = pages["Listen"] + " → " + labels["page.listen-follow"]
        pages["page.cooldowns"] = pages["page.common"] + " → " + labels["page.cooldowns"]
        # Follow the smoke probe's explicit presets and its separate wire-order caption groups.
        probe = re.sub(r'nameof\((?:Job|ChefStyle)\.(\w+)\)', r'"\1"', probe)
        rows = re.findall(r'new(?: Preset)?\("([^"]+)", (?:nameof\(Tuning\.(\w+)\)|"(\w+)"), "([^"]+)",', probe)
        tuning = (root / "src/RatLab.Advanced/Rules/Tuning.cs").read_text(encoding="utf-8")
        offset = int(re.search(r"int offset = (\d+);", probe)[1])
        # The fields of a role with its own class stay in the frame, but its sliders are in its own section.
        skills = (root / "src/RatLab.Advanced/Settings/SkillOptions.cs").read_text(encoding="utf-8")
        fields = [field for field in re.findall(r"\bpublic byte (\w+);", tuning) if f"nameof(Tuning.{field})" in skills]
        captions = [(page, "skill." + label)
                    for page, choices in re.findall(r'Page\("([^"]+)", ([^;]+?)\);', probe)
                    for label in re.findall(r'"([^"]+)"', choices)]
        implicit = fields[offset:offset + len(captions)]
        self.assertEqual(len(implicit), len(captions))
        rows.extend((page, field, "", label) for (page, label), field in zip(captions, implicit))
        self.assertCountEqual([synced for _, synced, _, _ in rows if synced], fields)
        self.assertEqual(len({synced or host for _, synced, host, _ in rows}), len(rows))
        self.assertEqual({host for _, _, host, _ in rows if host}, {"WatchTenths"})
        for role, synced, host, label in rows:
            key = f"[Skills] {synced}" if synced else f"[Match] {host}"
            self.assertEqual(index[key], pages[role] + " → " + labels[label])
        self.assertEqual(Counter(path.rsplit(" → ", 1)[0] for path in index.values()
                                 if path.startswith(pages["page.common"] + " → ")),
                         {pages["page.common"]: 7, pages["page.cooldowns"]: 3})
        self.assertEqual(len(set(index.values())), len(index))
        self.assertEqual(index["[Match] Enabled"], home.removesuffix(" → "))
        self.assertEqual(index["[Match] Traps"], home + "鼠夹与受伤")
        self.assertEqual(index["[Match] CageCheck"], home + "开笼时机判定")
        for retired in ("ScaleRitualUses", "BottleCheck"):
            self.assertNotIn("[Match] " + retired, index)
        self.assertEqual(index["[Match] PoisonAlarm"], home + "毒饵警报")
        self.assertEqual(index["[Match] FastPoison"], home + "快速下药")
        self.assertEqual(list(index).index("[Match] FastPoison"), list(index).index("[Match] PoisonAlarm") + 1)
        self.assertEqual(index["[Match] FillRoles"], home + "全员职业")
        self.assertEqual(index["[Chef] Breath"], home + "厨师通用 → 屏息")
        self.assertEqual(index["[Match] MoveEmptyCage"], home + "厨师通用 → 厨师可搬空笼")
        self.assertEqual(index["[Match] CageHunger"], home + "厨师通用 → 笼内饥饿加速")
        self.assertEqual(index["[Chef] QuickCarry"], home + "厨师通用 → 大房抱鼠加速")

    def test_tarot_draw_settings_have_their_own_host_pages(self):
        root = build.ADVANCED
        text = build.translations("settings.tsv")
        faces = build.translations("tarot.tsv")
        options = (root / "Settings/TarotOptions.cs").read_text(encoding="utf-8")
        skills = (root / "Settings/SkillOptions.cs").read_text(encoding="utf-8")
        self.assertIn('panel.Page(Text, "page.odds", Cards.Draw)', skills)
        self.assertIn('config.Bind("Tarot", card.ToString(), TarotOdds.Auto', options)
        self.assertIn("Auto = -1", (root / "Rules/TarotOdds.cs").read_text(encoding="utf-8"))
        tarot = (root / "Tarot.cs").read_text(encoding="utf-8")
        self.assertIn("Plugin.CardOdds", tarot)
        self.assertIn("TarotRules.Draw(Pick, odds)", tarot)
        self.assertIn("odds.Redraw(Pick, excluded)", tarot)
        groups = {
            "rare": ["Hierophant", "World", "Death", "Angel", "Fool"],
            "food": ["Sun", "Moon", "WheelUp", "WheelDown", "Lovers"],
            "move": ["HangedMan", "Magician", "Star", "Devil", "Tower"],
        }
        page = "房间规则 → 职业与任务 → 老鼠职业 → 塔罗师 → 抽牌概率"
        expected = {}
        for group, cards in groups.items():
            label = text["page.odds-" + group][0]
            for card in cards:
                title = faces[card.lower() + ".name"][0]
                expected[f"[Tarot] {card}"] = f"{page} → {label} → {title}"
        actual = {key: path for key, path in build.settings_index().items() if key.startswith("[Tarot] ")}
        self.assertEqual(list(actual.items()), list(expected.items()))
        self.assertEqual(len(actual), sum(key.endswith(".name") for key in faces))
        manual = (budget.HERE / "template.html").read_text(encoding="utf-8")
        self.assertIn(text["odds.reset"][0], manual)
        self.assertIn(text["odds.release"][0].format(faces["world.name"][0]), manual)
        self.assertIn("默认初抽概率", manual)

    def test_duplicate_role_page_is_rejected(self):
        path = build.ADVANCED / "Settings/HostOptions.cs"
        read = budget.Path.read_text
        source = read(path, encoding="utf-8")
        for page in ('panel.Page(Text, "page.rats", Rats);', 'panel.Page(Text, "page.chefs", Chefs);'):
            def duplicate(file, **kwargs):
                return source.replace(page, page * 2) if file == path else read(file, **kwargs)

            with self.subTest(page=page), patch.object(budget.Path, "read_text", duplicate):
                with self.assertRaisesRegex(ValueError, "Duplicate role page"):
                    build.settings_index()

    def test_independent_task_default_and_separate_menu_paths(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        host = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        plugin = " ".join((advanced / "Plugin.cs").read_text(encoding="utf-8").split())
        # A fresh install starts with both main switches on. Saved choices stay as they are.
        self.assertIn("string title, bool initial = true", host)
        self.assertIn('"Enabled", "host.enabled", detail: Roles);', host)
        self.assertIn('"Tasks", "host.tasks", detail: TaskRules);', host)
        self.assertIn('"PoisonAlarm", "host.poison-alarm"', host)
        self.assertIn('"FastPoison", "host.fast-poison"', host)
        # One missing or different copy returns the whole round to the original rules.
        self.assertIn("bool wanted = tasks || roles; string issue = wanted ? Panel.MatchVersionIssue(Id, Panel.Version) : null;", plugin)
        self.assertIn("tasks && _settings.RandomPhone ? TaskFeatures.Phone : TaskFeatures.None", plugin)
        self.assertIn("if (!Session.BeginMatch(wanted && issue == null, roles, features))", plugin)
        self.assertIn("ServiceTask.Experimental ? Session.Features : Session.Features & (TaskFeatures.Phone | TaskFeatures.CageCheck)", plugin)
        self.assertIn("if (roles && _settings.CageCheck) features |= TaskFeatures.CageCheck", plugin)
        self.assertIn("if (roles && _settings.FastPoison) features |= TaskFeatures.FastPoison", plugin)
        self.assertIn('_cageCheck = new Option(config, "Match", "CageCheck", "host.cage-check")', host)
        self.assertIn("CageCheck => Requested && _cageCheck.Enabled", host)
        self.assertIn("CageCheck = 16", (advanced / "Rules/Frame.cs").read_text(encoding="utf-8"))
        self.assertIn('_randomPhone = new Option(config, "Match", "RandomPhone", "host.random-phone")', host)
        self.assertIn("RandomPhone => Tasks && _randomPhone.Enabled", host)
        self.assertNotIn("_settings.PuzzleVariants", plugin)
        self.assertNotIn("ServiceTask.DrawExperimental", plugin)
        self.assertIn("sharedScene = chef && !chef.IsBotVar.Value && rats.Count > 0", plugin)
        self.assertIn("(sharedScene || (!ChefSkills.RequiresAim(style) && style is not (ChefStyle.Gambler or ChefStyle.Scarecrow))) && _settings.Allows(style)", plugin)
        self.assertIn("(sharedScene || job != Job.Tarot) && _settings.Allows(job)", plugin)
        self.assertIn("JobDraw.Rats(rats, Pick, AllowsRat,", plugin)
        index = build.settings_index()
        home = "房间规则 → 职业与任务 → 任务异化"
        self.assertEqual(index["[Match] Tasks"], home)
        children = [("ExpandedGoals", "扩展任务池"), ("ShuffleGoals", "随机任务点"),
                    ("ShuffleRitual", "随机复活法阵"), ("RandomPhone", "随机电话号码"), ("GoalLock", "任务锁定")]
        for key, title in children:
            self.assertEqual(index["[Match] " + key], home + " → " + title)
        names = [home + " → " + title for _, title in children]
        self.assertEqual([path for path in index.values() if path in names], names)
        self.assertTrue(index["[Match] GoalLockSeconds"].startswith(home + " → 7 只鼠锁定（秒）"))
        self.assertNotIn("page.content", host)
        for key in ("Puzzles", "ShuffleCables", "BottleWeight", "SafeSum",
                    "GoalDoors", "GoalCandles", "GoalPour", "GoalSinks"):
            self.assertNotIn("[Match] " + key, index)
            self.assertNotIn(f'"Match", "{key}"', host)
        nested = sum(path.startswith(name + " → ") for path in index.values() for name in names)
        self.assertEqual(sum(path.startswith(home) for path in index.values()), len(["Tasks", "GoalLockSeconds"]) + len(names) + nested)

    def test_cage_and_care_prompts_use_their_own_windows(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        rules = (advanced / "Rules/TimingWindow.cs").read_text(encoding="utf-8")
        opening = (advanced / "CageCheck.cs").read_text(encoding="utf-8")
        care = (advanced / "CareCheck.cs").read_text(encoding="utf-8")
        start, end = map(int, re.search(r"CageOpen = (\d+), CageClose = (\d+)", rules).groups())
        self.assertEqual(end - start, 300)
        self.assertIn("WarningLead = 350", rules)
        timing = (advanced / "TimingCheck.cs").read_text(encoding="utf-8")
        self.assertIn("TakeWarning(", timing)
        self.assertIn("rat.IsOwner && rat.IsControlled", timing)
        self.assertIn("PlayOneShot(screen.AlertSound, GameCamera.instance.transform.position)", timing)
        for action in ("鼠夹与受伤", "开笼时机判定"):
            row = next(item for item in self.ideas if item["name"] == action)
            self.assertIn("40% 前约 350 毫秒，只有当前操作者", row["play"] + row["counter"])
        self.assertIn("TimingWindow.CageFits", opening)
        self.assertIn("TaskFeatures.CageCheck", opening)
        self.assertIn("CareRequest.UntrapCue", care)
        self.assertIn("CareRequest.Cue", care)
        self.assertIn("TrapSnare.CareProgress", care)
        card = next(row for row in self.ideas if row["name"] == "开笼时机判定")
        self.assertIn(f"{end - start} 毫秒", card["play"])
        self.assertIn("拆夹和治疗分别", next(a["effect"] for a in self.moves["trap.set"]["atoms"]
                                               if a["op"] == "play_cry"))

    def test_revive_circle_keeps_the_three_stock_uses(self):
        for source in build.ADVANCED.rglob("*.cs"):
            self.assertNotIn("ScaleRitualUses", source.read_text(encoding="utf-8"), source.name)
        stock = next(row for row in budget.load_json(budget.HERE / "data/actions.json") if row["id"] == "Pentagram")
        self.assertIn("每座法阵初始可用 3 次", stock["detail"])
        placement = next(row for row in self.ideas if row["name"] == "随机复活法阵")
        self.assertIn("只改变位置，全队仍共享 3 次", placement["counter"])

    def test_three_bottle_sites_share_the_existing_384_layouts(self):
        advanced = budget.HERE.parent / "src/RatLab.Advanced"
        seating = (advanced / "Rules/Seating.cs").read_text(encoding="utf-8")
        def rows(name):
            body = seating.split("int[,] " + name + " =", 1)[1].split("};", 1)[0]
            return re.findall(r"\{([^{}]+)\}", body)
        per_set = len(rows("Tables")) * len(rows("Walls"))
        sites = [int(row.split(",")[-1]) for row in rows("Sets")]
        counts = Counter(site for site in sites for _ in range(per_set))
        self.assertEqual(counts, {36: 128, 37: 128, 38: 128})
        self.assertIn("FixedSites.Equipment) != 0 ? Original", seating)
        original = int(re.search(r"Original\s*=\s*\{\s*(\d+)\s*\}", seating)[1])
        self.assertEqual(sites[original - 1], 36)
        sites_card = next(row for row in self.ideas if row["name"] == "随机任务点")
        self.assertIn(f"吧台、厨房、餐厅长桌各 {counts[38]} 套", sites_card["counter"])
        self.assertIn("固定设备时，酒瓶留在吧台", sites_card["counter"])
        mapping = (advanced / "RestaurantMap.cs").read_text(encoding="utf-8")
        self.assertIn("LongTableMoved => Layout is 2 or 3 or 4", mapping)
        self.assertIn("keep, RestaurantMap.LongTableMoved", (advanced / "Restaurant.cs").read_text(encoding="utf-8"))
        self.assertIn("if (longTableMoved) sets = sets.Where(id => Sets[id - 1, 7] != 38)", " ".join(seating.split()))
        self.assertIn(f"长桌横摆时只在吧台和厨房放酒瓶，全开共 {counts[36] + counts[37]} 套", sites_card["play"])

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
                caption = re.search(r'panel\.Step\(Plugin\.Copy\.Label\("([^"]+)"\)', size)[1]
            else:
                self.assertEqual(default, "false")
                caption = re.search(rf'panel\.Toggle\(Copy\.Label\("([^"]+)"\), {field}\.Value\)', plugin)[1]
            self.assertEqual(index[f"[{section}] {key}"], home + labels[caption])
        limits = dict(re.findall(r'const int (\w+)Seats = (\d+);', teams))
        self.assertIn(f"默认 {limits['Default']}，可调至 {limits['Min']}～{limits['Max']} 人",
                      (budget.HERE / "template.html").read_text(encoding="utf-8"))

    def test_task_groups_have_distinct_paths_and_defaults(self):
        root = budget.HERE.parent
        host = (root / "src/RatLab.Advanced/Settings/HostOptions.cs").read_text(encoding="utf-8")
        index = build.settings_index()
        self.assertIn("bool initial = true", host)
        groups = (("随机任务点", "Shuffle", "map", ("Walls", "Equipment", "Safe")),
                  ("扩展任务池", "Goal", "pool", ("Priority", "Ovens", "Toilets", "Heist", "Relight")))
        for parent, prefix, label, keys in groups:
            path = "房间规则 → 职业与任务 → 任务异化 → " + parent + " → "
            self.assertEqual(sum(value.startswith(path) for value in index.values()), len(keys))
            for item in keys:
                self.assertTrue(index[f"[Match] {prefix}{item}"].startswith(path))
                initial = ", false" if item in ("Priority", "Relight") else ""
                self.assertIn(f'_{item.lower()} = new Option(config, "Match", "{prefix}{item}", "{label}.{item.lower()}"{initial});', host)

    def test_room_menu_has_five_settings_and_three_routes_to_room(self):
        plugin = (build.ROOMS / "RoomsPlugin.cs").read_text(encoding="utf-8")
        table = build.translations("rooms.tsv", build.ROOMS)
        index = build.settings_index(rooms=table)
        aliases = build.setting_search_names(index, table)
        fields = ["Mode", "Room", "Screen", "Drawing", "Layout"]
        self.assertEqual(list(index)[-5:], ["[Match] " + key for key in fields])
        for field in fields:
            default = "Restaurant" if field == "Mode" else "0"
            self.assertIn(f'config.Bind("Match", "{field}", {default},', plugin)
        self.assertEqual(build.room_labels(plugin, "Modes"), ["rooms.original", "rooms.title"])
        self.assertEqual(build.room_labels(plugin, "Variants"), [
            "rooms.off", "rooms.random-reorder", "rooms.manual", "rooms.expansion", "rooms.remix"])
        root = "房间规则 → 地图与房间 → 地图来源 → "
        restaurant = root + "原版餐厅 → 餐厅布局 → "
        self.assertEqual(index["[Match] Mode"], root + "原版餐厅 · 自制地图 · 原版餐厅默认保持原图。" + table["rooms.challenge"][0])
        self.assertEqual(index["[Match] Room"].splitlines(), [
            restaurant + "随机大改 · 开放厨房 · 失重厅",
            restaurant + "手选地图 → 地图 · 开放厨房 · 失重厅 · 三门配货间 · 环廊餐厅 · 办公室与储藏室对调 · 前厅长桌横摆 · 长桌横摆与后场对调 · 长桌居中 · 四桌换位 · 两间房，四张桌"
            " · 血月烛海 · 巨人宴厅 · 盗梦镜厅 · 洪灾跳板厅 · 打烊搬家",
            restaurant + "单间扩建 → 扩建房间 · 随机 · 备货间 · 值班室 · 分拣间 · 转向备货间 · 转向值班室 · 传菜间",
        ])
        self.assertEqual(index["[Match] Screen"], root + "原版餐厅 → 桌间隔断 · " + table["rooms.screens"][0])
        self.assertEqual(index["[Match] Layout"], restaurant + "原房重组挑战 → 房间布局 · " + table["rooms.remix-layouts"][0])
        self.assertEqual(index["[Match] Drawing"], root + "自制地图 → 拼房地图 · " + table["rooms.drawings"][0] + " · " + build.HOST_MAP)
        for array, key, count in (("Screens", "rooms.screens", 4), ("Drawings", "rooms.drawings", 5),
                                  ("Layouts", "rooms.remix-layouts", 7)):
            choices = build.room_labels(plugin, array)
            self.assertEqual(len(choices), count)
            self.assertEqual(table[key][0].split(" · "), [f"{i} {table[title][0]}" for i, title in enumerate(choices)])
            # The English config legend abbreviates some challenge names. Search uses the actual control label.
            self.assertEqual([int(item.split()[0]) for item in table[key][1].split(" · ")], list(range(count)))
            for title in choices:
                zh, en = table[title]
                self.assertEqual(aliases[en.lower()], zh, title)

    def test_manual_room_order_and_bilingual_config_numbers_match_the_game(self):
        plugin = (build.ROOMS / "RoomsPlugin.cs").read_text(encoding="utf-8")
        route = (build.ROOMS / "NativeShortcutRoute.cs").read_text(encoding="utf-8")
        table = build.translations("rooms.tsv", build.ROOMS)
        aliases = build.setting_search_names(build.settings_index(rooms=table), table)
        # The lobby probe checks encoding and decoding. Here the same saved numbers must identify
        # the right names in the pick list, the random pool and the bilingual config legend.
        manual, pool = build.reorder_titles(route)
        self.assertEqual(list(manual.items()), [
            (16, "rooms.open-kitchen-layout"), (17, "rooms.gravity-layout"),
            (14, "rooms.dispatch-layout"), (15, "rooms.east-layout"),
            (7, "rooms.swap"), (8, "rooms.dining"), (9, "rooms.swap-dining"), (10, "rooms.central"),
            (12, "rooms.tables"), (13, "rooms.cross"),
            (18, "rooms.storm-layout"), (19, "rooms.colossal-layout"), (20, "rooms.mirror-layout"),
            (21, "rooms.flooded-layout"), (22, "rooms.closing-layout"),
        ])
        self.assertEqual(pool, [16, 17])
        annexes = build.room_labels(plugin, "Annexes")
        self.assertEqual(annexes, ["rooms.random", "rooms.store", "rooms.office", "rooms.sorting",
                                   "rooms.turned-store", "rooms.turned-office", "rooms.pantry"])
        by_number = dict(enumerate(annexes)) | manual | {11: "rooms.random-reorder"}
        self.assertEqual(sorted(by_number), list(range(len(by_number))))
        for key in by_number.values():
            zh, en = table[key]
            self.assertEqual(aliases[en.lower()], zh, key)
        for lang, ranges in ((0, {0: "（1～5）", 11: "（16、17）"}), (1, {0: " (1–5)", 11: " (16, 17)"})):
            expected = [f"{i} {table[by_number[i]][lang]}{ranges.get(i, '')}" for i in sorted(by_number)]
            self.assertEqual(table["rooms.variants"][lang].split(" · "), expected)
            for key in (*manual.values(), "rooms.random-reorder"):
                self.assertTrue(table[key + "-note"][lang].strip(), key)
            for key in ("rooms.reorder-rules", "rooms.reorder-settings"):
                self.assertTrue(table[key][lang].strip(), key)

    def test_manual_map_entries_follow_the_live_pick_list_and_keep_new_maps_out_of_random(self):
        rooms = build.translations("rooms.tsv", build.ROOMS)
        titles, pool = build.restaurant_maps()
        lines = list(build.manual_map_lines(rooms, titles))
        self.assertEqual(len(lines), len(titles))
        for line, (number, key) in zip(lines, titles.items()):
            zh, en = rooms[key]
            self.assertTrue(line.startswith(f'{number}「{zh}」（<span lang="en">{en}</span>）'), key)
            self.assertTrue(line.endswith(rooms[key + "-note"][0]), key)
        for number, zh, en in ((18, "血月烛海", "Blood Moon"), (19, "巨人宴厅", "Giant Feast"),
                               (20, "盗梦镜厅", "Mirror Hall"), (21, "洪灾跳板厅", "Flooded Bistro"),
                               (22, "打烊搬家", "Closing Time")):
            self.assertEqual(rooms[titles[number]], (zh, en))
            self.assertNotIn(number, pool)
        source = (budget.HERE / "template.html").read_text(encoding="utf-8")
        self.assertEqual(source.count("__ROOM_MANUAL__"), 1)
        self.assertIn("__ROOM_COUNT__ 种整厅重排", source)
        self.assertIn("这五张图只可手选，尚未完成联机实测", source)

    def test_reorder_titles_reject_ambiguous_or_unreachable_choices(self):
        source = ('ManualMaps = { (16, 25, Example, "rooms.first"), (17, 26, 15, "rooms.second"), }; '
                  'ReorderPool = { 17, 16 };')
        self.assertEqual(build.reorder_titles(source), ({16: "rooms.first", 17: "rooms.second"}, [17, 16]))
        for old, replacement in (("(17,", "(16,"), ("rooms.second", "rooms.first"),
                                 ("17, 16", "17, 17"), ("17, 16", "17, 11"), ("rooms.second", "not-a-label")):
            with self.subTest(replacement=replacement), self.assertRaises(ValueError):
                build.reorder_titles(source.replace(old, replacement))

    def test_map_location_names_follow_the_simplified_chinese_room_labels(self):
        path = budget.HERE.parent / "extensions/RatLab.Rooms/Text/rooms.tsv"
        with path.open(encoding="utf-8-sig") as stream:
            labels = {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}
        guide = (budget.HERE / "template.html").read_text(encoding="utf-8")
        for key in ("main-office", "main-storage", "map-east", "map-west", "map-office-se",
                    "map-office-nw", "map-store-ne", "map-store-sw", "remix-store-wall",
                    "remix-office-se", "remix-store-ne", "remix-east-wall", "remix-south-wall"):
            self.assertIn(labels["rooms." + key], guide)

    def test_host_map_instructions_match_the_path_and_size_accepted_by_rooms(self):
        extensions = budget.HERE.parent / "extensions"
        templates = (extensions / "RatLab.Rooms/RoomTemplates.cs").read_text(encoding="utf-8")
        sync = (extensions / "RatLab.Rooms/RoomSync.cs").read_text(encoding="utf-8")
        layout = (extensions / "RatLab.MapLoader/RoomLayout.cs").read_text(encoding="utf-8")
        self.assertEqual(build.HOST_MAP, "BepInEx/config/RatLab/Layouts/Practice.room")
        self.assertIn("BepInEx.Paths.ConfigPath", sync)
        for part in ("RatLab", "Layouts", "Practice", ".room"):
            self.assertIn(f'"{part}"', templates)
        limit = re.search(r"public const int MaxBytes = (\d+);", layout)[1]
        self.assertIn(f"最多 {limit} 字节", (budget.HERE / "template.html").read_text(encoding="utf-8"))

    def test_sentry_delay_is_the_only_host_slider_outside_synced_tuning(self):
        src = budget.HERE.parent / "src/RatLab.Advanced"
        skills = (src / "Settings/SkillOptions.cs").read_text(encoding="utf-8")
        fields = set(re.findall(r"\bnameof\(Tuning\.(\w+)\)", skills))
        index = build.settings_index()
        self.assertEqual({k.removeprefix("[Skills] ") for k in index if k.startswith("[Skills] ")}, fields)
        self.assertIn("FighterTugs", fields)
        self.assertNotIn("WatchTenths", fields)
        self.assertIn("守望者 → 报警前等待", index["[Match] WatchTenths"])

    def test_reference_table_matches_the_default_cooldowns_and_hunt_floor(self):
        values = build.tuning_defaults()
        presets = build.chef_presets(values)
        self.assertEqual(presets, [(7, 30), (10, 26), (13, 22)])
        normal = [30, 29, 27, 26, 25, 23, 22]
        hunting = [24, 24, 24, 24, 24, 23, 22]
        self.assertEqual(build.chef_times(presets), normal)
        rows = list(build.cooldown_rows(presets, values["HuntSeconds"]))
        self.assertEqual(len(rows), len(normal))
        for rats, row, base, reduced in zip(range(7, 14), rows, normal, hunting):
            self.assertIn(f">{rats} 只", row)
            self.assertIn(f"<td>{base}</td><td>{reduced}</td>", row)
        for key in ("listen.ping", "scarecrow.double", "shepherd.jump", "hunter.hunt",
                    "gunslinger.duel", "exile.banish", "mole.report"):
            self.assertIn("按开局鼠数计算基础冷却", self.moves[key]["cost"], key)
        template = (budget.HERE / "template.html").read_text(encoding="utf-8")
        self.assertIn("抱鼠走路和蹲走的加速度随开局鼠数变化。3 只及以下不加，6、8、12 只分别加 15%、25%、35%，中间按人数均匀过渡", template)
        self.assertIn("__COOLDOWN_ROWS__", template)

    def test_hunt_defaults_and_drain_cap_match_the_room_rules(self):
        rules = budget.HERE.parent / "src/RatLab.Advanced/Rules"
        tuning = (rules / "Tuning.cs").read_text(encoding="utf-8")
        hunt = (rules / "HuntRules.cs").read_text(encoding="utf-8")
        seconds = int(re.search(r"\bHuntSeconds\s*=\s*(\d+)", tuning)[1])
        pressure = int(re.search(r"\bHuntPressure\s*=\s*(\d+)", tuning)[1])
        cap = int(re.search(r"\bMaxTier\s*=\s*(\d+)", hunt)[1])
        action = self.moves["hunter.hunt"]
        self.assertIn(f"默认追猎 {seconds} 秒", action["trigger"])
        self.assertEqual(next(row for row in self.ideas if row["name"] == "追猎者")["huntSeconds"], seconds)
        self.assertIn("冷却最多缩短 25%", action["cost"])
        self.assertIn("脚步和心跳静音", action["counter"])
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
        self.assertCountEqual(skipped, [("scarecrow.double", "只放机器厨师"),
                                        ("scarecrow.double", "机器厨师报警，未折返"),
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
        self.assertEqual([idea["name"] for idea in styles if idea.get("revealCooldown") == 8], ["隐行者"])
        self.assertEqual([idea["name"] for idea in styles if idea.get("recruitsMole")], ["牧羊人"])
        self.assertEqual({i["name"]: i["minRats"] for i in styles if "minRats" in i}, {"牧羊人": 3})
        cloak, = self.by_id["cloak"]["moves"]
        self.assertEqual(cloak["budget"]["F"], 2)
        tuning = (budget.HERE.parent / "src/RatLab.Advanced/Rules/Tuning.cs").read_text(encoding="utf-8")
        defaults = {key: int(n) for key, n in re.findall(r"\b(Cloak\w+)\s*=\s*(\d+)", tuning)}
        self.assertIn(f"完全显形后冷却 {defaults['CloakCd']} 秒", cloak["cost"])
        for key, phase in (("CloakEnterTenths", "渐隐"), ("CloakExitTenths", "显形")):
            self.assertIn(f"{defaults[key] / 10:g} 秒{phase}", cloak["trigger"])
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
