using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static int ActualRoom => _rooms == null ? 0 : Convert.ToInt32(Rooms("BranchRound", "Shortcut"));
    private static bool _drawing;
    private static int _draws;
    private static readonly Vector3 NativeBell = new(-1.429f, 1.299f, 2.898f);
    private static readonly Vector3 NativeSink = new(-5.351f, .233f, -7.693f);
    private static string _nativeDeck;

    private static string NativeDeck() =>
        string.Join(",", Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => Game.ChosenGoals[i]));

    // 两端在真实建图和原生过场都结束后核对房型、回执与任务设施归属。
    private static void CheckPassage()
    {
        var sync = Rooms("RoomsPlugin", "_sync");
        int seed = (int)Read(sync, "Seed");
        int count = (int)Read(sync, "BuiltCount");
        Require((bool)Rooms("BranchRound", "Passage") && (bool)Rooms("BranchRound", "Live") &&
            ActualRoom == ComboCode && (int)Rooms("NativeAnnex", "Spot") == -1 &&
            (int)Read(sync, "OfferBytes") == 6 && seed is >= 0 and < 999984 &&
            (seed & 1) == (int)Game.LevelThemeVar.Value - 1 && (bool)Read(sync, "Released") &&
            count == (Host ? 2 : 1) && Rooms("RoomStations", "Bell") == null && Rooms("RoomStations", "Sink") == null &&
            Rooms("RoomsGeometry", "Root") == null &&
            AccessTools.Method(_rooms.GetType("RatLab.Rooms.RoomHints", true), "LocationFor")
                .Invoke(null, new object[] { GameGoal.RingBell }) == null, "map released only after passage built");
        Log($"PASSAGE room={Annex} code={ComboCode} seed={seed} theme={(int)Game.LevelThemeVar.Value} built={count} spot=-1");
    }

    private static void SelectMode(bool challenge, int room)
    {
        SetMap(challenge ? 2 : room > 0 ? 1 : 0, room, 0);
        Require(!(challenge && room > 0), "exclusive host switches");
        Log($"SET enabled={challenge} shortcut={room > 0} room={room}");
    }

    // 只在核对指定计分的场次换首张候选。常规通行和后场重排第二局保留自然抽题。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void EnterDraw(GameManager __instance) =>
        _drawing = Host && (ReorderCase ? ReorderGoal.HasValue : !Terrain && (!Combo || TasksOn || NativeBellCase) && Annex > 0) &&
            __instance.IsHost && __instance == Game && ActualRoom == ComboCode &&
            __instance.CurrentGameState.Value == GameState.InitializingGame;

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void RememberDraw(GameManager __instance)
    {
        if (Host && (Combo || Terrain) && __instance == Game && __instance.IsHost)
            _nativeDeck = NativeDeck();
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void LeaveDraw() => _drawing = false;

    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameManager), nameof(GameManager.GetPickableGoals))]
    private static void PutBellFirst(GameManager __instance, List<GameGoal> __result)
    {
        if (!_drawing || __instance != Game)
            return;
        // 原版 List.Choose 使用 Random.Range。预读完归还随机状态，把指定候选换到将抽取的槽。
        // 录音带和安眠药互斥，最多只有一张会前移，指定候选仍在开局两张明牌中。
        int chosen = __result.IndexOf(ReorderCase ? ReorderGoal.Value : GameGoal.RingBell);
        if (chosen < 0 || __result.Count < 5)
            throw new InvalidOperationException("Native goal pool unexpectedly filtered.");
        var state = Random.state;
        int index = Random.Range(0, __result.Count);
        Random.state = state;
        (__result[chosen], __result[index]) = (__result[index], __result[chosen]);
        _draws++;
    }

    private static void CheckGate(Vector3 point, Vector3 direction, string wall)
    {
        int rays = 0, floors = 0;
        foreach (float offset in new[] { -.4f, 0f, .4f })
        {
            var sample = point + Vector3.Cross(Vector3.up, direction) * offset;
            if (Physics.RaycastAll(sample + Vector3.up * .1f, Vector3.down, .25f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Any(hit => hit.collider.name == "Flush threshold" && Mathf.Abs(hit.point.y) < .01f))
                floors++;
            foreach (float height in new[] { .14f, 1.25f, 2.4f })
                foreach (int side in new[] { -1, 1 })
                {
                    var start = sample + Vector3.up * height - direction * (side * .57f);
                    var hits = Physics.RaycastAll(start, direction * side, 1.14f, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore).Where(hit => !hit.collider.GetComponentInParent<PlayerController>()).ToArray();
                    // 原图每一条射线都应命中原通风墙。一件纸箱挡住其中一条不足以证明墙已恢复。
                    if (Annex > 0 ? hits.Length != 0 : !hits.Any(hit => hit.collider.transform.root.name == wall))
                        throw new InvalidOperationException($"Wrong west wall {wall} offset={offset} height={height} side={side}: " +
                            string.Join(",", hits.Select(hit => hit.collider.name)));
                    rays++;
                }
        }
        if (floors != (Annex > 0 ? 3 : 0))
            throw new InvalidOperationException($"Wrong threshold coverage at {wall}: {floors}/3");
        Log($"GATE wall={wall} rays={rays} threshold={floors}");
    }

    private static string VerifyAnnex()
    {
        var room = GameObject.Find("RatLab · Annex");
        var trim = GameObject.Find("RatLab · Native doorways");
        Require((bool)room == (Annex > 0) && (bool)trim == (Annex > 0), "annex roots follow selected mode");
        if (Branch)
            return string.Empty;
        Require(Vector3.Distance(_bell.transform.position, NativeBell) < .012f &&
            Vector3.Distance(_sink.transform.position, NativeSink) < .012f && _bell.IsSpawned && _sink.IsSpawned &&
            Vector3.Distance(_bell.AlertTransform.position, NativeBell) < .5f &&
            _bell.RingTimesVar.Value == 0 && Points() == 0, "expected service bell, original sink, clean score");
        CheckGate(new Vector3(-9, 0, -7), Vector3.back, "wall_ventilation_hole (2)");
        CheckGate(new Vector3(-6, 0, -16), Vector3.right, "wall_ventilation_hole (3)");
        Require(Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None).Any(x =>
            Vector3.Distance(Game.RatCage.transform.position, x.transform.position) < .04f) &&
            Object.FindObjectsByType<RatSpawn>(FindObjectsSortMode.None).Any(x => !x.InLevel &&
                FlatDistance(x.transform.position, Rat.CharacterController.transform.position) < .5f) &&
            Object.FindObjectsByType<ChefSpawn>(FindObjectsSortMode.None).Any(x =>
                FlatDistance(x.transform.position, Chef.CharacterController.transform.position) < .5f),
            "original mouse, chef and cage spawn positions");
        if (Annex == 0)
        {
            Require(_rooms == null || Rooms("RoomStations", "Bell") == null, "service bell restored");
            Log("WORLD room=0 doors=closed stars=4 cards=5");
            return "native";
        }
        CheckPassage();
        Require(Game.GoalIsActive(GameGoal.RingBell) && GameGoal.RingBell.GetGoalLocation() == Location.Kitchen,
            "shortcut keeps the active native bell in the kitchen");
        Log($"WORLD room={Annex} doors=open stars=4 cards=5");
        return $"passage{Annex}/{_bell.NetworkObjectId}/{Read(Rooms("RoomsPlugin", "_sync"), "Seed")}/{GeometryIdentity(room, trim)}";
    }

    private static float FlatDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    private static void CheckLabels(PlanElement[] plans)
    {
        if (!Active)
            return;
        var screen = Canvas.GetScreen<GameScreen>();
        var goals = _remix ? new[] { GameGoal.RingBell, GameGoal.TriggerAlarm } :
            Branch ? new[] { GameGoal.RingBell, GameGoal.OverflowSinkKitchen } : new[] { GameGoal.RingBell };
        foreach (var goal in goals)
        {
            string location;
            if (_remix)
                location = goal == GameGoal.TriggerAlarm ? AlarmLabel : BellLabel;
            else if (Branch)
            {
                var plan = Rooms("BranchRound", "_plan");
                int cell = (int)Read(plan, goal == GameGoal.RingBell ? "Bell" : "Valve");
                location = (char)('A' + ((int[])Read(plan, "Rooms"))[cell]) + " 区";
            }
            else
                location = Location.Kitchen.TranslateEnum();
            string label = plans.Single(p => p.MyGoal == goal).GoalText.text;
            string title = label.Split('\n').First();
            string detail = label.Split('\n').Last();
            string shortLine = PlanElement.GetGoalText(goal, preferShort: true, addLocation: true);
            string kitchen = Location.Kitchen.TranslateEnum();
            if (Annex != 0)
            {
                string nativeTitle = "• " + SokLoc.Translate("gamegoal_ringbell",
                    LocParam.Create("amount", Game.GetGoalAmount(goal).ToString()));
                Require(title == nativeTitle && detail.Contains(kitchen) && shortLine.EndsWith($"({kitchen})</size>") &&
                    screen.TodoText.text.Contains(shortLine), "original kitchen bell label on native card and short list");
                Log("BELL_LABEL location=Kitchen card=True short=True");
                continue;
            }
            string expected = goal == GameGoal.RingBell ? "连续敲响服务铃" :
                goal == GameGoal.TriggerAlarm ? "计时器出现指定数字时按警报器" : "让水槽溢水";
            Log($"LABEL goal={goal} location={location} title={title} card={detail} short={shortLine}");
            Require(title == "• " + expected && detail.Contains(location) && !detail.Contains(kitchen) && !detail.Contains("Kitchen") &&
                shortLine == title + " <size=70%>(" + location + ")</size>" &&
                screen.TodoText.text.Contains(shortLine), "native long and short locations");
        }
    }

    private static void CheckNotice(GameGoal goal)
    {
        string expected = Rat.UserNameVar.Value.ToString() +
            (goal == GameGoal.RingBell ? "连续敲响了服务铃！" :
                goal == GameGoal.TriggerAlarm ? "触发了警报器！" : "让水槽溢水了！");
        if (Annex != 0 || ReorderCase)
            expected = $"gamegoal_{goal}_completed".Translate(LocParam.Create("name", Rat.UserNameVar.Value.ToString()));
        var notices = Canvas.GetScreen<GameScreen>().GameMessageParent.GetComponentsInChildren<GameMessageElement>(true);
        Require(notices.Count(n => n.MessageText.text == expected) == 1, "single completion message with current location");
        if (ReorderCase)
            Log($"REORDER_NOTICE goal={goal} original=True count=1");
        else if (Annex != 0)
            Log("BELL_NOTICE original=True count=1");
        else
            Log($"NOTICE goal={goal} title={expected}");
    }

    private static IEnumerable<Func<bool>> RingAnnex()
    {
        if (!IsChef)
            Rat.Unstuck();
        yield return Delay(.45f);
        Require(!Inside(Rat.CharacterController.transform.position) && !Inside(Chef.CharacterController.transform.position) &&
            !Game.GoalCompleted(GameGoal.RingBell) && Points() == 0, "annex unstuck on original restaurant map");
        yield return Gate("spawn");
        int count = GameDifficultySettings.Current.BellRingAmount;
        if (!IsChef)
        {
            var stand = NativeBell + Vector3.back * .245f + Vector3.up * .125f;
            Rat.TeleportTo(stand, Quaternion.LookRotation(Vector3.forward + Vector3.down * .3f));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.55f);
            Require(count > 0 && Rat.CharacterController.isGrounded &&
                Vector3.Distance(Rat.CharacterController.transform.position, NativeBell) < .46f &&
                FlatDistance(Rat.CharacterController.transform.position, stand) < .15f,
                "mouse standing beside original kitchen bell");
            for (int i = 0; i < count; i++)
            {
                yield return Until("bell cooldown", () => _bell.CanBeInteractedBy(Rat), 6);
                _bell.StartInteract(Rat);
                yield return Until("native ring RPC", () => _bell.RingTimesVar.Value == i + 1, 6);
            }
        }
        yield return Until("native annex bell point", () => Game.GoalCompleted(GameGoal.RingBell) &&
            _bell.RingTimesVar.Value == count && Points() == 1 && Game.RestaurantRatingVar.Value == 3, 50);
        CheckNotice(GameGoal.RingBell);
        var active = Game.GetCurrentGoals().ToArray();
        Require(active.Length == 2 && !active.Contains(GameGoal.RingBell) && Game.ChosenGoals.Count == 5 &&
            Game.GoalCountVar.Value == 4 && Game.CurrentGameState.Value == GameState.InGame &&
            Game.CurrentGameResult.Value == GameResult.None && (!Host || _bell.CompletedBy == Rat) &&
            Vector3.Distance(_bell.transform.position, NativeBell) < .012f, "one point and original round continues");
        Log($"ANNEX room={Annex} rings={count} points=1 remaining=3 result=None");
    }
}
