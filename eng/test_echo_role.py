from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[1]
ADVANCED = ROOT / "src" / "RatLab.Advanced"


class EchoRoleTests(unittest.TestCase):
    def read(self, relative):
        return (ADVANCED / relative).read_text(encoding="utf-8")

    def test_role_declares_all_listener_timings_as_numbers(self):
        source = self.read("Chefs/EchoChef.cs")
        for key in ("warning", "scan", "follow-window", "cast", "root", "marker", "extra-cd"):
            self.assertIn(f'new("{key}"', source)
        self.assertIn("Numbers = new[] { Warning, Scan, Follow, Cast, Root, Marker, ExtraCooldown }", source)
        self.assertIn("Listening.Configure(", source)

    def test_old_listener_tick_is_disabled_when_role_api_is_registered(self):
        source = self.read("ChefSkills.cs")
        self.assertIn("if (RoleRuntime.Of(style) != null)", source)
        self.assertNotIn("Listening.Begin(chef)", source)
        self.assertNotIn("Listening.Follow(chef, now)", source)
        self.assertNotIn("Listening.Resolve()", source)

    def test_listen_reads_role_profile_before_legacy_tuning(self):
        source = self.read("Rules/Listen.cs")
        self.assertIn("Listening.Profile is { Length: 7 }", source)
        self.assertIn("Tuning.Current.ListenScanTenths", source)
        self.assertIn("Tuning.Current.ListenExtraCd", source)

    def test_words_cover_role_name_and_all_number_keys(self):
        text = (ADVANCED / "Text" / "listen.tsv").read_text(encoding="utf-8")
        for key in ("listen\t", "listen.use\t", "listen.warning\t", "listen.scan\t",
                    "listen.follow-window\t", "listen.cast\t", "listen.root\t",
                    "listen.marker\t", "listen.extra-cd\t"):
            self.assertIn(key, text)


if __name__ == "__main__":
    unittest.main()
