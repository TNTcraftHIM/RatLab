using System;
using System.Collections.Generic;
using System.Globalization;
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
    private static string CardTag(string card) => "tarot:" + card.ToLowerInvariant() + ".name";
    private static string CardName(string card) => RuleText(CardTag(card));
    private static string Release(string card) => ChineseText("odds.release", ChineseText(CardTag(card)));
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
        string path = RolePath("tarot", rat: true);
        string help = "D\t" + ChineseText("odds.help");
        int start = Array.IndexOf(SnapshotRows, help);
        if (start < 0)
            return false;
        var expected = new List<string>();
        string free = string.Format(CultureInfo.InvariantCulture, ChineseText("odds.free"), Unassigned(death, angel));
        foreach (var (key, cards) in OddsGroups)
        {
            expected.Add($"P\t{path}/page.odds-{key}\t{ChineseText("page.odds-" + key)}");
            expected.Add("D\t" + free);
            foreach (string card in cards)
            {
                int current = Chance(card, death, angel);
                bool fixedCard = (card == "Death" && death >= 0) || (card == "Angel" && angel >= 0);
                int initial = fixedCard ? Chance(card, -1, -1) : current;
                expected.Add($"N\t{ChineseText(CardTag(card))}\t{current}\t1\td={initial}");
            }
            expected.Add("E");
        }
        return SnapshotRows.Skip(start + 1).Take(expected.Count).SequenceEqual(expected);
    }

    private static bool TarotPane(int death = -1, int angel = -1)
    {
        if (!OnListPane("rats", RoleTitle("tarot", rat: true)) || !OddsSnapshot(death, angel))
            return false;
        if (!NoteFromCatalog("tarot:tarot.note") || !NoteFromCatalog("odds.help") ||
            !Value(RoleStepLabel("tarot", "cooldown", "tarot-cd"), "30", numeric: true))
            return false;
        if ((bool)FindRow("Button", ChineseText("odds.reset")) != Host)
            return false;
        var rows = VisibleRows.ToArray();
        string kind = Host ? "Step" : "Value";
        var numericRows = rows.Where(r => r.name == kind).ToArray();
        if (numericRows.Length != 16)
            return false;
        int buttons = Host ? 1 : 0;
        int lastHead = -1;
        string freeNote = RuleText("odds.free", Unassigned(death, angel));
        int freeCount = 0;
        int cardIndex = 1;
        foreach (var (key, cards) in OddsGroups)
        {
            var head = FindRow("Head", ChineseText("page.odds-" + key));
            int headIndex = Array.IndexOf(rows, head);
            if (!head || headIndex <= lastHead)
                return false;
            lastHead = headIndex;
            if (headIndex + 1 >= rows.Length || rows[headIndex + 1].name != "Note" ||
                !Texts(rows[headIndex + 1]).Contains(freeNote))
                return false;
            freeCount++;
            foreach (string card in cards)
            {
                string label = CardName(card);
                string amount = Chance(card, death, angel).ToString(CultureInfo.InvariantCulture);
                var stepRow = numericRows[cardIndex++];
                if (RowTitle(stepRow) != label || RowAmount(stepRow) != amount ||
                    !stepRow.GetComponentsInChildren<TextMeshProUGUI>().Any(t => Visible(t) && t.text == label && !t.isTextTruncated))
                    return false;
                if (Host && (card == "Death" && death >= 0 || card == "Angel" && angel >= 0))
                {
                    if (!FindRow("Button", Release(card)))
                        return false;
                    buttons++;
                }
            }
        }
        return freeCount == OddsGroups.Length &&
            rows.Count(r => r.name == "Button") == buttons &&
            !rows.Any(r => r.name is "Toggle" or "Choice");
    }

    private static IEnumerable<Func<bool>> InspectChances()
    {
        yield return Until("inline tarot odds", () => TarotPane());
        NavigationOnly(true);
        Dump("odds");
        Picture("odds");
        if (EnglishRules)
            foreach (var wait in CheckLanguageSwitch("odds", () => TarotPane()))
                yield return wait;
        Require(ConfigDefaults() && _writes == 0, "tarot chance pages keep the preset");
    }

    private static IEnumerable<Func<bool>> ExerciseChances()
    {
        string original = Snapshot;
        int start = _writes;
        yield return OpenTab("rats", () => Rats());
        yield return PickItem(RoleTitle("tarot", rat: true), () => TarotPane());
        foreach (var (stage, death, angel) in new[]
        {
            ("odds-one", 1, -1), ("odds-zero", 0, -1), ("odds-pair", 0, 3),
            ("odds-release", -1, 3), ("odds-restored", -1, -1)
        })
        {
            bool reset = stage == "odds-restored";
            yield return Gate("ready-" + stage);
            if (Host)
            {
                if (reset)
                    Click(FindRow("Button", ChineseText("odds.reset")));
                else if (stage == "odds-release")
                    Click(FindRow("Button", Release("Death")));
                else
                {
                    string target = CardName(angel == 3 ? "Angel" : "Death");
                    var row = VisibleRows.Single(r => r.name == "Step" && RowTitle(r) == target);
                    Click(Arrow(row, angel == 3 ? "+" : MinusCaption).transform);
                }
            }
            yield return Until(stage, () => TarotPane(death, angel));
            NavigationOnly(true);
            Require(Host ? TarotConfig(death, angel) : ConfigDefaults() && _writes == 0, "independent tarot edit " + stage);
            if (stage == "odds-one")
                continue;
            Dump(stage);
            yield return Gate(stage, RecordSnapshot(stage));
            Require(PeerData(stage) == Digest(Snapshot), "matching tarot chances " + stage);
        }
        Require(original == Snapshot && ConfigDefaults() && (Host
            ? Changed.Skip(start).SequenceEqual(OddsWrites.Select(key => "ratlab.advanced/Tarot/" + key))
            : _writes == 0), "tarot chances fully restored");
    }
}
