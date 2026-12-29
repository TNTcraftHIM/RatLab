using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Vector3 _expectedBell, _approach;
    private static bool _remix, _declined;
    private static NewAlarmInteractable _alarm;
    private static Vector3 AlarmRoot => Layout switch
    {
        0 => new(55.761f, 1.248f, 54),
        1 or 2 => new(53, 1.248f, 35.239f),
        3 => new(43.4f, 1.248f, 41.229f),
        _ => new(55.761f, 1.248f, 47.1f)
    };
    private static Vector3 AlarmFeet => AlarmRoot + (Layout is 0 or 4 or 5 ? Vector3.left : Vector3.forward) * .232f - Vector3.up * .123f;
    private static Vector3 CagePoint => Layout switch
    {
        0 => new(51.65f, 1, 58.35f),
        1 => new(52.10f, 1, 41.45f),
        2 => new(52.60f, 1, 44.45f),
        3 => new(45, 1, 56),
        _ => new(51.20f, 1, 58.20f)
    };
    private static Vector3 BellPoint => (Layout, Slot) switch
    {
        (1, 0) => new(42.145f, 1.452f, 58.33f),
        (2, 0) => new(50.145f, 1.452f, 58.33f),
        (3, 0) => new(51.855f, 1.452f, 43.67f),
        (_, 0) => new(53.855f, 1.452f, 37.67f),
        (1 or 3, 1) => new(51.775f, 1.384f, 58.7f),
        _ => new(43.775f, 1.384f, 58.7f)
    };
    private static string BellLabel => Layout == 3 ? (Slot == 0 ? "东南办公室茶几" : "东北备货间货架") :
        Slot == 0 ? "办公室茶几" : "备货间货架";
    private static string AlarmLabel => Layout == 3 ? "西侧备货间南墙" : Layout is 1 or 2 ? "东厨南墙" : "东厨东墙";
    private static Vector3 ChefOrigin => Layout switch
    {
        4 or 5 => new(53, 1, 51.75f),
        0 => new(53, 1, 46.35f),
        _ => new(51, 1, 52.35f)
    };
    private static readonly Vector3 West = new(43, 1, 48), East = new(53, 1, 48);
    private static readonly Vector3 RatOrigin = new(43, 1, 49.65f);
    private static int _offerSeed;

    private static void VerifyOffer()
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        Require(sync != null && (bool)Read(sync, "Offered") && Convert.ToInt32(Read(sync, "_shortcut")) == 3 &&
            Convert.ToInt32(Rooms("RoomSync", "Size")) == 6, "six-byte mode 3 offer prepared");
        _offerSeed = Convert.ToInt32(Read(sync, "Seed"));
        Require(_offerSeed is >= 0 and <= 999999 && _chosen == 1 && _offerSeed % 6 == Layout && _offerSeed / 6 % 2 == Slot && _offerSeed / 12 % 2 + 1 == (int)TrialTheme,
            "host offered the requested layout and theme");
        Log($"OFFER mode=3 bytes=6 seed={_offerSeed}");
    }

    private static void VerifyDeclined()
    {
        Require(!Active && (_rooms == null || (Rooms("RoomsPlugin", "_sync") == null && Rooms("BranchRound", "Remix") == null)) &&
            !GameObject.Find("RatLab · Remix") && !GameObject.Find("RatLab · Remix spawns") &&
            Game.CurrentGameResult.Value == GameResult.None && Game.GoalCountVar.Value == 4 && Game.ChosenGoals.Count == 5 &&
            Object.FindObjectsByType<NewAlarmInteractable>(FindObjectsSortMode.None).Single().transform.position.x < 40,
            "declined trial kept original world");
        Log("DECLINED mode=3 active=False stars=4 cards=5");
    }

    private static void VerifyReleased()
    {
        Require((_rooms == null || (Rooms("RoomsPlugin", "_sync") == null && Rooms("BranchRound", "Remix") == null &&
            Rooms("RemixStage", "Anchors") == null && Rooms("NativeRemix", "Root") == null)) &&
            !GameObject.Find("RatLab · Remix") && !GameObject.Find("RatLab · Remix spawns") &&
            !Canvas.ShowLoadingScreen && Game.CurrentGameState.Value == GameState.InLobby, "trial state and loading mask released");
        Log("RELEASE sync=False plan=False root=False anchors=False mask=False");
    }

    private static string VerifyRemix()
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        var plan = Rooms("BranchRound", "Remix");
        Require(sync != null && plan != null && (bool)Rooms("BranchRound", "Live") && !Canvas.ShowLoadingScreen,
            "remix live after synchronized scene release");
        int built = Convert.ToInt32(Read(sync, "BuiltCount"));
        int seed = Convert.ToInt32(Read(sync, "Seed"));
        int layout = Convert.ToInt32(Read(plan, "Layout"));
        int slot = Convert.ToInt32(Read(plan, "Spot"));
        int theme = Convert.ToInt32(Read(plan, "Theme"));
        Require(seed is >= 0 and <= 999999 && (!Host || seed == _offerSeed) && seed == Convert.ToInt32(Read(plan, "Seed")) &&
            layout == Layout && slot == Slot && layout == seed % 6 && slot == seed / 6 % 2 && theme == seed / 12 % 2 + 1 &&
            theme == (int)TrialTheme && Game.LevelThemeVar.Value == TrialTheme && built == (Host ? 2 : 1) &&
            (int)Rooms("NativeRemix", "Layout") == layout && (int)Rooms("NativeRemix", "Spot") == slot &&
            (int)Rooms("NativeRemix", "DoorCount") == (Layout == 4 ? 5 : 4) &&
            (int)Rooms("NativeRemix", "PassageCount") == (Layout >= 4 ? 5 : 4), "layout seed and both built acknowledgements");
        Log($"LIVE mode=3 seed={seed} layout={layout} spot={slot} theme={theme} built={built} mask=False");
        var root = (GameObject)Rooms("NativeRemix", "Root");
        Require(root && root.activeInHierarchy && root.GetComponentsInChildren<MeshRenderer>().Length > 0 &&
            root.GetComponentsInChildren<Collider>().Length > 0 && root.transform.Find("RatLab · Door 3") &&
            (bool)root.transform.Find("RatLab · Door 4") == (Layout == 4) &&
            Rooms("RoomsGeometry", "Root") == null && !GameObject.Find("RatLab · Annex"), "expected native geometry present");
        var cards = Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();
        Require(cards.Length == 2 && cards.Contains(GameGoal.RingBell) && cards.Contains(GameGoal.TriggerAlarm) &&
            Game.GetCurrentGoals().SequenceEqual(cards) && Game.GoalCountVar.Value == 2 && Game.RestaurantRatingVar.Value == 2 &&
            Points() == 0 && Game.CurrentGameResult.Value == GameResult.None && _draws == 0, "native two-star bell and alarm draw");
        var plans = Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true);
        Require(plans.Length == 2 && plans.Select(p => p.MyGoal).SequenceEqual(cards), "cards on native game screen");
        CheckLabels(plans);
        _alarm = Object.FindObjectsByType<NewAlarmInteractable>(FindObjectsSortMode.None).Single();
        _approach = (Vector3)Rooms("NativeRemix", "Approach");
        _expectedBell = BellPoint;
        var cage = Game.RatCage.transform.position;
        if (Layout == 3)
        {
            var entry = Game.RatCage.CageDoorInteractable;
            var door = entry.GetComponent<Collider>();
            Require(door && !entry.IsOpenVar.Value &&
                Vector3.Distance(door.bounds.center, cage + new Vector3(.847f, .408f, 0)) < .06f,
                "D cage faces east and starts closed");
        }
        Require(_bell.IsSpawned && _alarm.IsSpawned && Game.RatCage.IsSpawned && _alarm.Button &&
            _bell == (BellInteractable)Rooms("RoomStations", "Bell") && _approach == (Layout is 1 or 2 && slot == 0 ? Vector3.left : Vector3.right) &&
            _bell.RingTimesVar.Value == 0 && _alarm.CompletionsVar.Value == 0 && !_alarm.IsCompletedVar.Value &&
            Vector3.Distance((Vector3)Rooms("NativeRemix", "BellPoint"), _expectedBell) < .002f &&
            Vector3.Distance(_bell.transform.position, _expectedBell) < .012f &&
            Vector3.Distance(_alarm.transform.position, AlarmRoot) < .012f &&
            Vector3.Distance(cage, CagePoint) < .06f &&
            Vector3.Distance(_sink.transform.position, NativeSink) < .012f, "original network fixtures at expected positions");
        Require(Rat.IsSpawned && Chef.IsSpawned && !Chef.IsBotVar.Value && Rat.OwnerClientId != Chef.OwnerClientId &&
            FlatDistance(Rat.CharacterController.transform.position, RatOrigin) < .45f &&
            FlatDistance(Chef.CharacterController.transform.position, ChefOrigin) < .45f, "both bodies at remix spawns");
        // Do not round half-centimetre bell coordinates differently between machines.
        return $"remix/{seed}/{layout}/{slot}/{theme}|{Chef.OwnerClientId}:{Chef.NetworkObjectId}|{Rat.OwnerClientId}:{Rat.NetworkObjectId}|" +
            $"{string.Join(",", cards)}|{Game.RatCage.NetworkObjectId}:{Millimetres(cage)}|{_bell.NetworkObjectId}:{Millimetres(_bell.transform.position)}|" +
            $"{_alarm.NetworkObjectId}:{Millimetres(_alarm.transform.position)}";
    }

    private static string Millimetres(Vector3 p) =>
        $"{Mathf.RoundToInt(p.x * 1000)},{Mathf.RoundToInt(p.y * 1000)},{Mathf.RoundToInt(p.z * 1000)}";

    private static IEnumerable<Func<bool>> CompleteRemix()
    {
        if (Layout >= 4)
            foreach (var wait in WalkMiddle())
                yield return wait;
        foreach (var wait in CheckMeals(true))
            yield return wait;
        var goals = new[] { GameGoal.RingBell, GameGoal.TriggerAlarm };
        if (_round == 2)
            Array.Reverse(goals);
        for (int index = 0; index < goals.Length; index++)
        {
            var goal = goals[index];
            if (!IsChef)
                foreach (var wait in goal == GameGoal.RingBell ? RingTrialBell() : PressTrialAlarm())
                    yield return wait;
            yield return Until("native remix point " + goal, () => Game.GoalCompleted(goal) &&
                Game.RestaurantRatingVar.Value == 1 - index && Points() == 1 + index, 100);
            CheckNotice(goal);
            Require(!Host || (goal == GameGoal.RingBell ? _bell.CompletedBy : _alarm.CompletedBy) == Rat,
                "host credits the controlling mouse");
            if (index == 0)
                Require(Game.CurrentGameState.Value == GameState.InGame && Game.GetCurrentGoals().SequenceEqual(goals.Skip(1)),
                    "remaining remix task stays active");
            Log($"SCORE goal={goal} points={Points()} remaining={Game.RestaurantRatingVar.Value}");
            yield return Gate("score-" + index);
        }
        yield return Until("native remix victory screen", () => Game.CurrentGameState.Value == GameState.ScoreScreen &&
            !Busy && Canvas.CurrentScreen is ScoreScreen, 35);
        Require(Active && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && Points() == 2 &&
            Game.RestaurantRatingVar.Value == 0 && _alarm.IsCompletedVar.Value &&
            _alarm.CompletionsVar.Value == GameDifficultySettings.Current.AlarmPresses &&
            _bell.RingTimesVar.Value == GameDifficultySettings.Current.BellRingAmount &&
            SharedGameSettings.Current.UnlockedHats.Count == 0, "native remix score screen and rat victory");
        Log($"END result=RatsCompletedGoals points=2 rings={_bell.RingTimesVar.Value} presses={_alarm.CompletionsVar.Value} stars=0");
    }

    private static IEnumerable<Func<bool>> RingTrialBell()
    {
        var stand = _expectedBell - _approach * .245f + Vector3.up * .124f;
        Rat.TeleportTo(stand, Quaternion.LookRotation(_approach + Vector3.down * .3f));
        GameCamera.instance.HardsetPosition();
        yield return Delay(.55f);
        int rings = GameDifficultySettings.Current.BellRingAmount;
        Require(rings > 0 && _bell.RingTimesVar.Value == 0 && Rat.CharacterController.isGrounded &&
            FlatDistance(Rat.CharacterController.transform.position, stand) < .15f &&
            Vector3.Distance(Rat.CharacterController.transform.position, _expectedBell) < .46f,
            "mouse in reach of remix bell");
        for (int i = 0; i < rings; i++)
        {
            yield return Until("remix bell cooldown", () => _bell.CanBeInteractedBy(Rat), 6);
            _bell.StartInteract(Rat);
            yield return Until("remix native bell RPC", () => _bell.RingTimesVar.Value == i + 1, 6);
        }
        Log($"BELL original=True rings={rings}");
    }

    private static IEnumerable<Func<bool>> PressTrialAlarm()
    {
        Rat.TeleportTo(AlarmFeet, Quaternion.LookRotation(_alarm.Button.position - AlarmFeet));
        yield return Delay(.55f);
        Rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(_alarm.Button.position - Rat.FirstPersonCameraPosition.position);
        GameCamera.instance.HardsetPosition();
        yield return Delay(.25f);
        int presses = GameDifficultySettings.Current.AlarmPresses;
        Require(presses > 0 && _alarm.CompletionsVar.Value == 0 && !_alarm.IsCompletedVar.Value &&
            Rat.CharacterController.isGrounded && FlatDistance(Rat.CharacterController.transform.position, AlarmFeet) < .15f &&
            Vector3.Distance(Rat.CharacterController.transform.position, AlarmRoot) < .46f, "mouse in reach of remix alarm");
        var format = AccessTools.Method(typeof(NewAlarmInteractable), "FormatTime");
        var terms = Enumerable.Range(1, 9).ToDictionary(i => i, i => _alarm.TopTerms
            .Select(t => t.Translate(LocParam.Create("number", i.ToString())))
            .Where(t => t.Contains(i.ToString())).ToArray());
        for (int press = 1; press <= presses; press++)
        {
            int digit = 0;
            _readAlarmAfterUpdate = true;
            // A completion counter can contain the same digit. Require the current instruction and the real clock.
            yield return Until("matching visible alarm digit", () =>
            {
                digit = _alarm.SelectedNumberVar.Value;
                string shown = _alarm.TimeText.text;
                string now = (string)format.Invoke(_alarm, new object[] { Net.LocalTime.TimeAsFloat });
                return _alarm.CanBeInteractedBy(Rat) && terms.TryGetValue(digit, out var current) &&
                    current.Contains(_alarm.TopText.text) && shown == now && shown.Contains(digit.ToString()) &&
                    AccessTools.FieldRefAccess<NewAlarmInteractable, float>(_alarm, "succesTimer") < 0;
            }, 30);
            _readAlarmAfterUpdate = false;
            Log($"PRESS index={press} target={digit} display={_alarm.TimeText.text}");
            _alarm.StartInteract(Rat);
            yield return Until("remix native alarm RPC", () => _alarm.CompletionsVar.Value == press, 6);
        }
    }
}
