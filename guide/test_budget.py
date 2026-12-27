"""Exercise the real offline catalogue without writing generated files."""
import json
import re
import unittest
from unittest.mock import patch

import budget


class CatalogueTests(unittest.TestCase):
    def setUp(self):
        data = budget.HERE / "data"
        self.roles = json.loads((data / "abilities.json").read_text(encoding="utf-8"))
        self.ideas = json.loads((data / "ideas.json").read_text(encoding="utf-8"))
        self.by_id = {role["id"]: role for role in self.roles}
        self.move = self.by_id["trickster"]["moves"][0]

    def reject(self, record, field, *values):
        for value in values:
            with self.subTest(field=field, value=value), patch.dict(record, {field: value}):
                with self.assertRaises(ValueError):
                    budget.validate(self.roles, self.ideas)

    def test_embedded_json_round_trips_without_closing_the_script(self):
        self.move["intent"] = '中文 "</script><p>\n&'
        before, after = (budget.HERE / "balance.html").read_text(encoding="utf-8").split("__ABILITIES__")
        page = budget.render_budget(self.roles, self.ideas)
        data = page.removeprefix(before).removesuffix(after)
        self.assertNotIn("<", data)
        self.assertEqual(json.loads(data), self.roles)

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

    def test_draw_restrictions_are_shared_by_roster_and_rotation(self):
        jobs = {i["name"]: i["job"] for i in self.ideas if "job" in i}
        self.assertEqual({name for name, job in jobs.items() if job.get("repeatable")},
                         {"侦察员", "诈骗师", "飞鼠"})
        self.assertEqual({name for name, job in jobs.items() if job.get("needsTeammate")},
                         {"魔术师", "跳板鼠"})

    def test_rotation_uses_the_current_skills_cage_permission(self):
        allowed = {i["name"] for i in self.ideas if i.get("job", {}).get("inCage")}
        self.assertEqual(allowed, {"通灵师", "魔术师"})
        rules = (budget.HERE.parent / "src/RatLab.Advanced/Rules/SkillRules.cs").read_text(encoding="utf-8")
        self.assertEqual({self.by_id[key.lower()]["name"] for key in re.findall(r"\bJob\.(\w+)", rules)}, allowed)

    def test_new_actions_link_to_their_trigger_and_effect(self):
        for key, file, methods in (
            ("bowl", "BowlTrick", {"TryUse"}),
            ("spring", "Springboard", {"Begin", "Jump"}),
            ("dash", "Dash", {"Begin", "Apply", "Before"}),
            ("ticket", "Ticket", {"Begin", "Tick"}),
        ):
            with self.subTest(role=key):
                move, = self.by_id[key]["moves"]
                sources = {atom["source"] for atom in move["atoms"]}
                self.assertTrue({f"src/RatLab.Advanced/{file}.cs#{method}" for method in methods} <= sources)
                self.assertEqual(move["resourceKey"], "self." + move["id"])

    def test_names_and_duties_match_the_guide(self):
        for key in ("scout", "listen", "breath", "cage"):
            role = self.by_id[key]
            with self.subTest(role=key):
                self.reject(role, "name", "未收录")
                self.reject(role, "duty", "先锋")
        self.ideas.append(next(idea for idea in self.ideas if "job" in idea))
        with self.assertRaises(ValueError):
            budget.validate(self.roles, self.ideas)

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

    def test_extra_points_have_a_named_secondary_effect(self):
        for role in self.roles:
            for move in role["moves"]:
                with self.subTest(action=move["id"]):
                    self.assertEqual(move["extra"] != "无", move["budget"]["B"] > 0)

    def test_wildcard_is_one_rotating_skill_not_a_sum_of_other_roles(self):
        wildcard = self.by_id["wildcard"]
        self.assertEqual(wildcard["duty"], "游侠")
        self.assertEqual(len(wildcard["moves"]), 1)
        move = wildcard["moves"][0]
        self.assertEqual(move["resourceKey"], "self.wildcard.rotate")
        self.assertEqual({a["op"] for a in move["atoms"]}, {"draw_skill", "rotate_skill", "show_skill", "check_cage"})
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
        self.assertEqual(effects["ring_bell"], "CloakSound.cs#Apply")
        self.assertEqual(effects["block_grab"], "CloakGuard.cs#Grab")
        self.assertEqual(effects["block_pickup"], "CloakGuard.cs#PickUp")
        self.assertEqual(effects["block_interactions"], "CloakGuard.cs#HideInteractions")
        self.assertEqual(effects["block_breath"], "Stealth.cs#Tick")
        self.assertEqual(effects["hide_outline"], "ScoutVision.cs#Show")
        self.assertEqual(effects["reveal_on_use"], "LocalView.cs#ActionPressed")
        self.assertEqual(effects["reenter_cloak"], "ChefSkills.cs#Begin")
        self.assertTrue({"mute_footsteps", "mute_vibration", "suppress_scare", "hide_flashlight"} <= effects.keys())
        self.assertTrue({"start_cooldown", "accelerate", "hide_proximity", "show_outline"}.isdisjoint(effects))

    def test_only_cloak_has_no_cooldown_in_the_team_planner(self):
        styles = [idea for idea in self.ideas if idea.get("chefStyle")]
        self.assertEqual([idea["name"] for idea in styles if idea.get("noCooldown")], ["隐身鬼"])
        cloak, = self.by_id["cloak"]["moves"]
        self.assertEqual(cloak["budget"]["F"], 2)
        self.assertIn("无冷却", cloak["cost"])
        self.assertIn("使用键", cloak["trigger"])


    def test_integer_scales_are_closed_and_complete(self):
        scores = self.move["budget"]
        for key in "PBAFRC":
            low, high = (1, 5) if key == "P" else (0, 2)
            self.reject(scores, key, low - 1, high + 1, True, 1.0, "1")
            for edge in (low, high):
                with patch.dict(scores, {key: edge}):
                    budget.validate(self.roles, self.ideas)
        self.reject(self.move, "budget", {}, dict(scores, unknown=1), list(scores))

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
