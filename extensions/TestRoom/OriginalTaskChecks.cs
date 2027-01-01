using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 只观察原版的清单、实物和进度。自检不写完成集合、操作者或星数。
internal static class OriginalTaskChecks
{
    internal static bool CheckCatalog()
    {
        var menu = OriginalTasks.Goals;
        var live = GameManager.instance.GetPickableGoals();
        return live.Count == 18 && !live.Contains(GameGoal.SetOffTraps) &&
            menu.Length == live.Count && menu.All(live.Contains) &&
            menu.Select(OriginalTasks.Id).Distinct().Count() == live.Count &&
            menu.All(goal => !string.IsNullOrWhiteSpace(OriginalTasks.Title(goal)) &&
                !string.IsNullOrWhiteSpace(OriginalTasks.Hint(goal)) &&
                !string.IsNullOrWhiteSpace(OriginalTasks.ActionFor(goal)));
    }

    internal static bool Ready(GameGoal goal)
    {
        var game = GameManager.instance;
        if (!TestTasks.IsCurrent(goal) || game.InTestModeVar.Value || !Exercises.Mice[0].IsControlled ||
            !game.GetPickableGoals().Contains(goal) || !game.GoalIsActive(goal) ||
            !ServiceTask.Revealed(goal) || game.GoalCompleted(goal) ||
            game.RestaurantRatingVar.Value != game.GoalCountVar.Value)
            return false;
        var hand = PracticeGoals.Snapshot();
        if (hand.Length != game.GoalCountVar.Value + 1 || hand.Distinct().Count() != hand.Length ||
            !hand.Take(2).Contains((int)goal))
            return false;

        var station = Object.FindObjectsByType<NetworkBehaviour>(FindObjectsSortMode.None)
            .FirstOrDefault(item => item.IsSpawned && item is IGameGoalObject objective && objective.GameGoal == goal);
        if (!station || ((IGameGoalObject)station).IsCompleted)
            return false;
        var settings = GameDifficultySettings.Current;
        return goal switch
        {
            GameGoal.HackComputer => station is Computer pc && pc.IsSpawned &&
                pc.Puzzles.Count == settings.ComputerPuzzleCount && pc.CurrentPuzzleIndexVar.Value == 0,
            GameGoal.OpenSafe => station is SafeInteractable safe && safe.WantedCodeVar.Value.Length == 4 &&
                Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None).Count(note => note.IsSpawned) == 2,
            GameGoal.PlayTape => !game.ChosenGoalsContains(GameGoal.SleepingPill) &&
                Object.FindAnyObjectByType<HauntedTape>() && game.ChosenGoals[0] == (int)goal,
            GameGoal.SleepingPill => !game.ChosenGoalsContains(GameGoal.PlayTape) &&
                Object.FindAnyObjectByType<SleepingPill>() && game.ChosenGoals[0] == (int)goal,
            GameGoal.ClogToiletMale or GameGoal.ClogToiletFemale =>
                station is ClogToiletInteractable toilet && toilet.ClogAmountVar.Value == 0 &&
                Object.FindObjectsByType<Cloggable>(FindObjectsSortMode.None).Length >= settings.ToiletClogAmount,
            GameGoal.StealRing or GameGoal.StealReservedSign =>
                station is PickUpInteractable item && item.HoldableByRat && !item.HeldBy,
            _ => true
        };
    }
}
