using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckComputer(RatController rat)
    {
        var pc = Object.FindAnyObjectByType<Computer>();
        int count = GameDifficultySettings.Current.ComputerPuzzleCount;
        Check("computer retains the native count, multiplication and exact division", pc && rat.IsControlled &&
            count > 0 && pc.Puzzles.Count == count && pc.Puzzles.Any(p => p.GetText().Contains("x")) &&
            (count < 2 || pc.Puzzles.Any(p => p.GetText().Contains("/"))));
        if (!pc || count <= 0 || pc.Puzzles.Count != count)
            yield break;
        Check("native computer font contains slash", pc.PuzzleText.font && pc.PuzzleText.font.HasCharacter('/'));

        var digits = pc.GetComponentsInChildren<NumpadInteractable>()
            .ToDictionary(key => key.GetComponentInChildren<TextMeshPro>().text);
        var controls = pc.GetComponentsInChildren<ComputerSpecialKeyInteractable>();
        var enter = controls.Single(key => key.SpecialKey == ComputerSpecialKey.Submit);
        var back = controls.Single(key => key.SpecialKey == ComputerSpecialKey.Backspace);
        void Type(int value)
        {
            foreach (char digit in value.ToString())
                digits[digit.ToString()].StartInteract(rat);
        }

        bool enabled = Plugin.PuzzleVariants;
        try
        {
            Check("computer keyboard is available", digits["0"].CanBeInteractedBy(rat) && enter.CanBeInteractedBy(rat));
            Type(0);
            yield return Delay(.35f);
            Check("first keypad press wakes the computer without typing", pc.IsBeingHackedVar.Value &&
                pc.CurrentInputVar.Value.Length == 0 && pc.CurrentPuzzleIndexVar.Value == 0);
            Snapshot("computer");
            Type(8);
            Type(7);
            back.StartInteract(rat);
            Check("native backspace erases only the last digit", pc.CurrentInputVar.Value.ToString() == "8");
            back.StartInteract(rat);
            Type(pc.Puzzles[0].Result == 0 ? 1 : 0);
            enter.StartInteract(rat);
            Check("wrong answer flashes red, clears input and keeps the same problem",
                pc.BackgroundImage.color == pc.RedBackgroundColor && pc.CurrentInputVar.Value.Length == 0 &&
                pc.CurrentPuzzleIndexVar.Value == 0 && !pc.IsCompleted && !pc.CompletedBy);

            for (int i = 0; i < count; i++)
            {
                var puzzle = pc.Puzzles[i];
                int a = puzzle.InputA, b = puzzle.InputB;
                string text = pc.PuzzleText.text;
                // 独立从屏幕算出答案，避免直接把判题用的 Result 原样填回去。
                int answer = text == $"{a}+{b} = ?" ? a + b :
                    text == $"{a}x{b} = ?" ? a * b :
                    text == $"{a}/{b} = ?" && b is >= 2 and <= 9 && a % b == 0 && a / b is >= 2 and <= 9 ? a / b :
                    text == $"{a}-{b} = ?" ? a - b :
                    text == $"?+{b} = {a}" ? a - b : -1;
                Check($"computer {i + 1} displays the shared question {text}", answer is >= 0 and <= 999 &&
                    text == pc.PuzzleTextVar.Value.ToString() && text == puzzle.GetText() && puzzle.Result == answer);
                if (answer < 0 || answer > 999)
                    yield break;
                Type(answer);
                enter.StartInteract(rat);
                yield return null;
                Check($"computer {i + 1} advances once and clears input", pc.CurrentPuzzleIndexVar.Value == i + 1 &&
                    pc.CurrentInputVar.Value.Length == 0 && pc.IsCompleted == (i + 1 == count));
            }

            Check("finished computer credits the rat and locks both kinds of key", pc.CompletedBy == rat &&
                !digits["0"].CanBeInteractedBy(rat) && !enter.CanBeInteractedBy(rat));
            Type(1);
            enter.StartInteract(rat);
            Check("late input after completion is ignored", pc.IsCompleted && pc.CompletedBy == rat &&
                pc.CurrentPuzzleIndexVar.Value == count && pc.CurrentInputVar.Value.Length == 0);

            Plugin.PuzzleVariants = false;
            Exercises.ResetComputer(pc);
            yield return null;
            Check("variants off restores original addition and keyboard", pc.Puzzles.Count == count &&
                pc.Puzzles.All(p => p.GetText() == $"{p.InputA}+{p.InputB} = ?" && p.Result == p.InputA + p.InputB) &&
                pc.PuzzleText.text == pc.Puzzles[0].GetText() && enter.CanBeInteractedBy(rat));
        }
        finally
        {
            Plugin.PuzzleVariants = enabled;
            Exercises.ResetComputer(pc);
        }
        yield return null;
        Check("restart clears the old completion and draws fresh variants", !pc.IsCompleted && !pc.CompletedBy &&
            !pc.IsBeingHackedVar.Value && pc.CurrentPuzzleIndexVar.Value == 0 && pc.CurrentInputVar.Value.Length == 0 &&
            pc.Puzzles.Any(p => p.GetText().Contains("x")) && pc.PuzzleText.text == pc.Puzzles[0].GetText());
    }
}
