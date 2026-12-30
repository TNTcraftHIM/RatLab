using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static readonly (string Key, string[] Cards)[] OddsGroups =
    {
        ("rare", new[] { "Hierophant", "World", "Death", "Angel", "Fool" }),
        ("food", new[] { "Sun", "Moon", "WheelUp", "WheelDown", "Lovers" }),
        ("move", new[] { "HangedMan", "Magician", "Star", "Devil", "Tower" })
    };
    private static readonly string[] OddsWrites = { "Death", "Death", "Angel", "Death", "Angel" };
    private static string OddsTitle => Catalog["page.odds"].Chinese;
    private static string CardTag(string card) => "tarot:" + card.ToLowerInvariant() + ".name";
    private static string CardName(string card) => EnglishRules ? Catalog[CardTag(card)].English : Catalog[CardTag(card)].Chinese;
    private static string Release(string card) => string.Format(Catalog["odds.release"].Chinese, CardName(card));
    private static bool TarotConfig(int death, int angel) => OddsGroups.SelectMany(g => g.Cards).All(card =>
        Setting<int>("advanced", "Tarot", card) == (Host
            ? card == "Death" ? death : card == "Angel" ? angel : -1
            : card == "Sun" ? 100 : -1));

    // Magician gains the first spare ticket. WheelUp wins the tie for the second.
    private static int Chance(string card, int death, int angel) => card switch
    {
        "Hierophant" or "World" => 2,
        "Death" => death < 0 ? 2 : death,
        "Angel" => angel < 0 ? 2 : angel,
        "Fool" => 4,
        "Sun" or "Moon" => 6,
        "WheelUp" => death == 0 && angel < 0 ? 13 : 12,
        "WheelDown" => 10,
        "Lovers" or "Star" => 12,
        "HangedMan" => 8,
        "Magician" => death is 0 or 1 ? 17 : angel == 3 ? 15 : 16,
        "Devil" or "Tower" => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(card))
    };
    private static int Unassigned(int death, int angel) => 100 - Math.Max(death, 0) - Math.Max(angel, 0);
    private static bool OddsSnapshot(int death, int angel)
    {
        const string path = RatsPath + "/job.tarot/page.odds";
        int start = Array.IndexOf(SnapshotRows, $"P\t{path}\t{OddsTitle}");
        if (start < 0)
            return false;
        var expected = new List<string> { "D\t" + Catalog["odds.help"].Chinese };
        string free = string.Format(Catalog["odds.free"].Chinese, Unassigned(death, angel));
        foreach (var (key, cards) in OddsGroups)
        {
            expected.Add($"P\t{path}/page.odds-{key}\t{Catalog["page.odds-" + key].Chinese}");
            expected.Add("D\t" + free);
            foreach (string card in cards)
                expected.Add($"N\t{Catalog[CardTag(card)].Chinese}\t{Chance(card, death, angel)}\t1");
            expected.Add("E");
        }
        expected.Add("E");
        return SnapshotRows.Skip(start + 1).Take(expected.Count).SequenceEqual(expected);
    }

    private static bool TarotPage() => SkillSteps(("skill.tarot-cd", 30, 1)) &&
        NoteFromCatalog("job.tarot") && FindRow("Button", OddsTitle);
    private static bool ChancesHome() => Page(OddsTitle, Tarot) && NoteFromCatalog("odds.help") &&
        OddsGroups.All(g => FindRow("Button", Catalog["page.odds-" + g.Key].Chinese)) &&
        Rows.Count(r => r.name == "Button") == (Host ? 5 : 4) &&
        (bool)FindRow("Button", Catalog["odds.reset"].Chinese) == Host;

    private static bool ChanceGroup(int index, int death, int angel)
    {
        var (key, cards) = OddsGroups[index];
        if (!Page(Catalog["page.odds-" + key].Chinese, OddsTitle) ||
            !NoteFromCatalog("odds.free", Unassigned(death, angel)) || !OddsSnapshot(death, angel))
            return false;
        string kind = Host ? "Step" : "Value";
        int buttons = 1;
        var displayed = VisibleRows.Where(r => r.name == kind).ToArray();
        if (displayed.Length != cards.Length)
            return false;
        for (int i = 0; i < cards.Length; i++)
        {
            string card = cards[i], label = CardName(card);
            if (!Value(label, Chance(card, death, angel).ToString(), true) ||
                !displayed[i].GetComponentsInChildren<TextMeshProUGUI>().Any(t => Visible(t) && t.text == label && !t.isTextTruncated))
                return false;
            if (Host && (card == "Death" && death >= 0 || card == "Angel" && angel >= 0))
            {
                if (!FindRow("Button", Release(card)))
                    return false;
                buttons++;
            }
        }
        return Rows.Count(r => r.name == "Button") == buttons && !Rows.Any(r => r.name is "Toggle" or "Feature" or "Choice");
    }

    private static IEnumerable<Func<bool>> InspectChances()
    {
        yield return Open(OddsTitle, ChancesHome);
        NavigationOnly(false);
        Dump("odds");
        for (int i = 0; i < OddsGroups.Length; i++)
        {
            string group = OddsGroups[i].Key;
            bool VisibleGroup() => ChanceGroup(i, -1, -1);
            yield return Open(Catalog["page.odds-" + group].Chinese, VisibleGroup);
            NavigationOnly(true);
            Dump("odds-" + group);
            Picture("odds-" + group);
            if (EnglishRules && group == "move")
                foreach (var wait in CheckLanguageSwitch("odds-move", VisibleGroup))
                    yield return wait;
            yield return Back(OddsTitle, ChancesHome);
        }
        yield return Back(Tarot, TarotPage);
        Require(ConfigDefaults() && _writes == 0, "tarot chance pages keep the preset");
    }

    private static IEnumerable<Func<bool>> ExerciseChances()
    {
        string original = Snapshot;
        int start = _writes;
        yield return Open("老鼠职业", Rats);
        yield return OpenDetails(Tarot, "老鼠职业", TarotPage);
        yield return Open(OddsTitle, ChancesHome);
        yield return Open(Catalog["page.odds-rare"].Chinese, () => ChanceGroup(0, -1, -1));
        foreach (var (stage, death, angel) in new[]
        {
            ("odds-one", 1, -1), ("odds-zero", 0, -1), ("odds-pair", 0, 3),
            ("odds-release", -1, 3), ("odds-restored", -1, -1)
        })
        {
            bool reset = stage == "odds-restored";
            if (reset)
                yield return Back(OddsTitle, ChancesHome);
            yield return Gate("ready-" + stage);
            if (Host)
            {
                if (reset)
                    Click(FindRow("Button", Catalog["odds.reset"].Chinese));
                else if (stage == "odds-release")
                    Click(FindRow("Button", Release("Death")));
                else
                    Click(Arrow(FindRow("Step", CardName(angel == 3 ? "Angel" : "Death")), angel == 3 ? "+" : "-").transform);
            }
            yield return Until(stage, () => reset ? ChancesHome() && OddsSnapshot(-1, -1) : ChanceGroup(0, death, angel));
            NavigationOnly(!reset);
            Require(Host ? TarotConfig(death, angel) : ConfigDefaults() && _writes == 0, "independent tarot edit " + stage);
            if (stage == "odds-one")
                continue;
            Dump(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching tarot chances " + stage);
            if (stage is "odds-zero" or "odds-release")
            {
                int index = stage == "odds-zero" ? 1 : 2;
                yield return Back(OddsTitle, ChancesHome);
                yield return Open(Catalog["page.odds-" + OddsGroups[index].Key].Chinese, () => ChanceGroup(index, death, angel));
                NavigationOnly(true);
                Dump(stage + "-auto");
                yield return Back(OddsTitle, ChancesHome);
                yield return Open(Catalog["page.odds-rare"].Chinese, () => ChanceGroup(0, death, angel));
            }
        }
        yield return Back(Tarot, TarotPage);
        yield return Back("老鼠职业", Rats);
        yield return Back(RulesTitle, Combined);
        Require(original == Snapshot && ConfigDefaults() && (Host
            ? Changed.Skip(start).SequenceEqual(OddsWrites.Select(key => "ratlab.advanced/Tarot/" + key))
            : _writes == 0), "tarot chances fully restored");
    }
}
