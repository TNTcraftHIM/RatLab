using System;
using System.Reflection;
using HarmonyLib;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class ComputerVariants
{
    [HarmonyPostfix, HarmonyPatch(typeof(Computer), nameof(Computer.GeneratePuzzles))]
    private static void Mix(Computer __instance)
    {
        if (!Plugin.PuzzleVariants || !Plugin.Active || !__instance.IsServer || __instance.Puzzles.Count == 0)
            return;

        // 原版 Update 用 GetText 的缓存写 PuzzleTextVar，提交时只核对 Result。
        // 游戏更新若移除了缓存，整组保留原题，避免题面与判定不一致。
        var text = typeof(ComputerPuzzle).GetField("txt", BindingFlags.NonPublic | BindingFlags.Instance);
        if (text?.FieldType != typeof(string))
            return;

        // 首题的两个原版随机数均在 1 到 98 之间。另起随机序列，避免影响接着出题的接线盒。
        var first = __instance.Puzzles[0];
        var random = new Random(first.InputA * 100 + first.InputB);
        int index = 0;
        foreach (var kind in ComputerQuestions.Draw(__instance.Puzzles.Count, random.Next))
        {
            var puzzle = __instance.Puzzles[index++];
            var question = ComputerQuestions.Make(kind, puzzle.InputA, puzzle.InputB, random.Next);
            text.SetValue(puzzle, question.Text);
            puzzle.InputA = question.A;
            puzzle.InputB = question.B;
            puzzle.Result = question.Answer;
        }
    }
}
