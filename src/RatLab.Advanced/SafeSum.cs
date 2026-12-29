using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 只替换原纸上已经显示的同一格。原生四位题、按键、错误警报和完成判定均不改。
[HarmonyPatch]
internal static class SafeSum
{
    private static readonly TextTable Copy = new(typeof(SafeSum), "tasks");
    private static SafeInteractable _safe;
    private static PostIt _first, _second;
    private static uint _checked;
    private static int _slot, _sum;
    private static string _digit;

    // 纸条和房主首帧可能以任意顺序到达。原版重填纸条后重新核对两张，避免简单难度另一张泄题。
    [HarmonyPostfix, HarmonyPatch(typeof(PostIt), nameof(PostIt.SetTextClientRpc))]
    private static void Filled()
    {
        Reset();
        Apply();
    }

    internal static void Apply()
    {
        uint epoch = Session.Epoch;
        if (epoch == 0 || !Plugin.TaskEnabled(TaskFeatures.Notes))
        {
            Reset();
            return;
        }
        if (_checked == epoch)
            return;
        if (_checked != 0)
            Reset();

        var game = GameManager.instance;
        if (!game || game.ChosenGoals == null || !game.ChosenGoalsContains(GameGoal.OpenSafe))
            return;
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        // 客机可能已经收到两张纸，而题目网络变量还未同步。等下一份原有对局帧重查。
        if (!safe || !safe.IsSpawned || safe.WantedCodeVar.Value.Length != 4)
            return;
        _checked = epoch;
        var code = safe.WantedCodeVar.Value.ToString();
        int total = 0;
        foreach (char digit in code)
        {
            if (digit is < '1' or > '9')
                return;
            total += digit - '0';
        }
        var notes = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None);
        if (notes.Length != 2)
            return;
        int slot = (int)(epoch % 4);
        int a = Mask(notes[0], code, slot);
        int b = Mask(notes[1], code, slot);
        // 原版简单难度两张都显示四位。中等、困难分别显示前半或后半，顺序不依赖摆位。
        if (game.GoalDifficultyVar.Value == GoalDifficulty.Easy ? a != 15 || b != 15 :
            !((a == 3 && b == 12) || (a == 12 && b == 3)))
            return;

        _safe = safe;
        _first = notes[0];
        _second = notes[1];
        _slot = slot;
        _digit = code[slot].ToString();
        _sum = total;
        if ((a & (1 << slot)) != 0)
            _first.Texts[slot].text = "?";
        if ((b & (1 << slot)) != 0)
            _second.Texts[slot].text = "?";
    }

    private static int Mask(PostIt paper, string code, int slot)
    {
        if (!paper || !paper.IsSpawned || paper.Texts?.Count != 4)
            return 0;
        int mask = 0;
        for (int i = 0; i < 4; i++)
        {
            var cell = paper.Texts[i];
            if (!cell)
                return 0;
            if (!cell.gameObject.activeSelf)
                continue;
            if (cell.text != code[i].ToString() || (i == slot && (!cell.font || !cell.font.HasCharacter('?', true, false))))
                return 0;
            mask |= 1 << i;
        }
        return mask;
    }

    internal static int Total()
    {
        var game = GameManager.instance;
        if (_sum == 0 || _checked != Session.Epoch || !_safe || !_safe.IsSpawned || _safe.WasCrackedVar.Value ||
            !game || game.CurrentGameState.Value != GameState.InGame || game.GoalCompleted(GameGoal.OpenSafe))
            return 0;
        // 任务书可能正在遍历原版共享短清单。这里不能再调用 GoalIsActive 重建它。
        var chosen = game.ChosenGoals;
        for (int i = 0, shown = 0; chosen != null && i < chosen.Count && shown < 2; i++)
        {
            var goal = (GameGoal)chosen[i];
            if (game.GoalCompleted(goal))
                continue;
            if (goal == GameGoal.OpenSafe)
                return _sum;
            shown++;
        }
        return 0;
    }

    internal static void Append(ref string label)
    {
        int sum = Total();
        if (sum > 0)
            label += " · " + Copy.Format("safe.sum", sum);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(SafeButtonInteractable), nameof(SafeButtonInteractable.GetText))]
    private static void AtKey(SafeButtonInteractable __instance, PlayerController po, ref string __result)
    {
        if (_safe && po is RatController && __instance.GetComponentInParent<SafeInteractable>() == _safe)
            Append(ref __result);
    }

    internal static void Reset()
    {
        Restore(_first);
        Restore(_second);
        _safe = null;
        _first = _second = null;
        _checked = 0;
        _sum = 0;
        _digit = null;
    }

    private static void Restore(PostIt paper)
    {
        if (paper && paper.Texts?.Count == 4 && paper.Texts[_slot] && paper.Texts[_slot].text == "?")
            paper.Texts[_slot].text = _digit;
    }
}
