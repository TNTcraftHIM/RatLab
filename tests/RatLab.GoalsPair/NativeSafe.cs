using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static int[] VisibleDigits(PostIt paper) =>
        Enumerable.Range(0, 4).Where(i => paper.Texts[i].gameObject.activeSelf).ToArray();

    private static readonly Vector3 SafeFeet = new(5.33f, .344f, -8.419f);
    private static bool WatchingSum() => (int)AccessTools.Method(_safeSum, "Total").Invoke(null, null) != 0;
    private const string SumText = "四个数相加得 ";
    private static string _solution;

    private static string ReadPaper(PostIt paper)
    {
        var result = new char[] { '-', '-', '-', '-' };
        foreach (int i in VisibleDigits(paper))
        {
            var cell = paper.Texts[i];
            Require(cell.text.Length == 1 && (cell.text[0] is >= '1' and <= '9' or '?') &&
                (cell.text != "?" || (cell.font && cell.font.HasCharacter('?', true, false))),
                "native note has legible digits and question glyph");
            result[i] = cell.text[0];
        }
        return new string(result);
    }

    private static IEnumerable<Func<bool>> CheckSafePaper(string stage, bool visible)
    {
        _book = true;
        yield return Until("safe pages " + stage, () => Pages.Length == 4 && _safe.WantedCodeVar.Value.Length == 4 &&
            _notes.All(p => p.Texts.All(t => t) && NoteCalls.ContainsKey(p.NetworkObjectId)) && WatchingSum() == visible, 6);
        yield return Delay(.22f);
        string wanted = _safe.WantedCodeVar.Value.ToString();
        string[] faces = _notes.Select(ReadPaper).ToArray();
        bool split = Game.GoalDifficultyVar.Value != GoalDifficulty.Easy;
        int slot = EnabledTasks ? (int)(Epoch % 4) : -1;
        int[] masks = _notes.Select(p => VisibleDigits(p).Sum(i => 1 << i)).OrderBy(m => m).ToArray();
        Require(masks.SequenceEqual(split ? new[] { 3, 12 } : new[] { 15, 15 }) &&
            Enumerable.Range(0, 4).All(i => faces.Where(s => s[i] != '-').All(s => s[i] == (slot == i ? '?' : wanted[i]))),
            "original masks, one missing index across both notes");
        var shown = Pages.Single(p => p.MyGoal == GameGoal.OpenSafe);
        string card = shown.GoalText.text;
        string full = PlanElement.GetGoalText(GameGoal.OpenSafe);
        string shortName = PlanElement.GetGoalText(GameGoal.OpenSafe, true, true);
        string scout = PlanElement.GetGoalText(GameGoal.OpenSafe, true, false);
        int sum = wanted.Sum(d => d - '0');
        string clue = SumText + sum;
        var keys = _safe.GetComponentsInChildren<SafeButtonInteractable>(true);
        bool finished = stage == "finished";
        bool HasSum(string value) => value.Contains(SumText);
        bool GoodSum(string value) => visible ? value.EndsWith(clue, StringComparison.Ordinal) : !HasSum(value);
        Require(keys.Length == 9 && keys.Select(k => k.Number).Distinct().Count() == 9 &&
            keys.All(k => GoodSum(k.GetText(Rat)) && !HasSum(k.GetText(Chef)) && k.CanBeInteractedBy(Rat) == visible) &&
            GoodSum(full) && !HasSum(shortName) && !HasSum(scout) && !HasSum(Screen.TodoText.text) &&
            !HasSum(Screen.GetGoalsText()) && (visible ? card.Contains(full) && !card.Contains("???") :
                !HasSum(card) && (finished ? card == "<s>" + full + "</s>" : card.Contains("???"))) &&
            Pages.Where(p => p.MyGoal != GameGoal.OpenSafe).All(p => !HasSum(p.GoalText.text)),
            "sum only in the revealed long card and rat keys " + stage);
        if (visible)
        {
            UnityEngine.Canvas.ForceUpdateCanvases();
            Require(!shown.GoalText.isTextTruncated && NativeScore(1), "revealed safe task fits on the original card");
            // Derive the digit from the displayed sum and the visible paper cells, before comparing to native authority.
            var digits = Enumerable.Range(0, 4).Select(i => faces.Select(s => s[i]).First(d => d != '-')).ToArray();
            int observed = int.Parse(full.Substring(full.LastIndexOf(SumText, StringComparison.Ordinal) + SumText.Length));
            int missing = observed - digits.Where(d => d != '?').Sum(d => d - '0');
            digits[slot] = (char)('0' + missing);
            _solution = new string(digits);
            Require(_solution == wanted && missing is >= 1 and <= 9, "both papers and the shown total yield the original code");
        }
        else
            Require(NativeScore(finished ? 2 : 0), "no additional credit " + stage);
        _book = false;
        string report = $"slot={slot} masks={masks[0]},{masks[1]} faces={faces[0]},{faces[1]} sum={(visible ? sum : 0)} " +
            $"card={DumpText(card)} compact=0 scout=0 chef=0 keys={(visible ? 9 : 0)}";
        foreach (var wait in MatchNative(stage, report))
            yield return wait;
    }

    private static IEnumerable<Func<bool>> UnlockSafe()
    {
        foreach (var wait in Stand(SafeFeet, Vector3.right))
            yield return wait;
        yield return Gate("safe-armed");
        if (!IsChef)
        {
            var keys = _safe.GetComponentsInChildren<SafeButtonInteractable>();
            foreach (char digit in _solution)
            {
                var key = keys.Single(k => k.Number == digit.ToString());
                foreach (var wait in Aim(key))
                    yield return wait;
                Use(key, Rat);
                yield return Delay(.12f);
            }
        }
        yield return Until("correct original keypad entry", () => _safe.IsCompleted && NativeScore(2), 19);
        Require(_safe.WantedCodeVar.Value.ToString() == _solution && _safe.SafeStateVar.Value == SafeInteractable.SafeState.CodeCorrect &&
            (!Host || _safe.CompletedBy == Rat), "four original presses open the original safe");
    }
}
