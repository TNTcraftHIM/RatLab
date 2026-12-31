from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]


class GamblerRoleTests(unittest.TestCase):
    def test_role_is_registered_as_a_chef_and_reuses_the_existing_game(self):
        source = (ROOT / "src/RatLab.Advanced/Chefs/Gambler.cs").read_text(encoding="utf-8")
        self.assertIn("[BuiltInRole]", source)
        self.assertIn('new("gambler", Text)', source)
        self.assertIn("Side = RoleSide.Chef", source)
        self.assertIn('RoleNumber CooldownNumber = new("cooldown", initial: 30, min: 15, max: 120)', source)
        self.assertIn('RoleNumber RangeNumber = new("range", initial: 6, min: 2, max: 12)', source)
        self.assertIn('RoleNumber TimeNumber = new("time", initial: 6, min: 2, max: 10)', source)
        self.assertIn("Gamble.Start(chef", source)

    def test_role_words_cover_registration_action_and_settings(self):
        rows = {}
        for line in (ROOT / "src/RatLab.Advanced/Text/gambler.tsv").read_text(encoding="utf-8").splitlines()[1:]:
            key, chinese, english = line.split("\t")
            rows[key] = (chinese, english)
        for key in ("gambler", "gambler.use", "gambler.tip", "gambler.cooldown",
                    "gambler.range", "gambler.time", "gambler.action", "gambler.ready"):
            self.assertIn(key, rows)
            self.assertTrue(all(rows[key]))


if __name__ == "__main__":
    unittest.main()
