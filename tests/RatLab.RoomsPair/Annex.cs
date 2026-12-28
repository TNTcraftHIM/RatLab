using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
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
    private static Vector3 _expectedBell, _approach;

    private static string ReadSeat()
    {
        if (Annex == 0)
        {
            _expectedBell = NativeBell;
            return "native";
        }
        var sync = Rooms("RoomsPlugin", "_sync");
        int seed = (int)Read(sync, "Seed");
        int slots = (int)Rooms("NativeAnnex", "Slots");
        int spot = (int)Rooms("NativeAnnex", "Spot");
        Require(slots == 3 && seed is >= 0 and <= 999999 && spot == seed % slots, "annex seed selects bell slot");
        var type = _rooms.GetType("RatLab.Rooms.NativeAnnex", true);
        object[] args = { Annex - 1, spot };
        _expectedBell = (Vector3)AccessTools.Method(type, "BellPoint").Invoke(null, args);
        _approach = (Vector3)AccessTools.Method(type, "Approach").Invoke(null, args);
        string direction = _approach == Vector3.left ? "left" : _approach == Vector3.right ? "right" :
            _approach == Vector3.back ? "back" : throw new InvalidOperationException("Unknown bell approach.");
        // 保留毫米坐标，避免半厘米处的舍入掩盖落错货架。检查器独立记录六个验过的点。
        var p = _bell.transform.position * 1000;
        string point = $"{Mathf.RoundToInt(p.x)},{Mathf.RoundToInt(p.y)},{Mathf.RoundToInt(p.z)}";
        return $"annex{Annex}/{_bell.NetworkObjectId}/{seed}/{spot}/{direction}/{point}";
    }

    private static void SelectMode(bool challenge, int room)
    {
        var config = Chainloader.PluginInfos["ratlab.rooms"].Instance.Config;
        if (!config.TryGetEntry<bool>("Match", "Enabled", out var enabled) ||
            !config.TryGetEntry<bool>("Match", "Shortcut", out var shortcut) ||
            !config.TryGetEntry<int>("Match", "Room", out var variant))
            throw new InvalidOperationException("Missing Match/Enabled, Shortcut or Room.");
        enabled.Value = false;
        shortcut.Value = false;
        variant.Value = room;
        enabled.Value = challenge;
        shortcut.Value = room > 0;
        Require(enabled.Value == challenge && shortcut.Value == (room > 0) && variant.Value == room &&
            !(challenge && room > 0), "exclusive host switches");
        Log($"SET enabled={enabled.Value} shortcut={shortcut.Value} room={variant.Value}");
    }

    // 只在探针房主的两轮环线局调整候选顺序。保留原版五张牌、四星和原生计分。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void EnterDraw(GameManager __instance) =>
        _drawing = Host && Annex > 0 && __instance.IsHost && __instance == Game && ActualRoom == Annex &&
            __instance.CurrentGameState.Value == GameState.InitializingGame;

    [HarmonyFinalizer, HarmonyPatch(typeof(GameManager), "PickGoals")]
    private static void LeaveDraw() => _drawing = false;

    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameManager), nameof(GameManager.GetPickableGoals))]
    private static void PutBellFirst(GameManager __instance, List<GameGoal> __result)
    {
        if (!_drawing || __instance != Game)
            return;
        // 原版 List.Choose 使用 Random.Range。预读完归还随机状态，把铃换到原版将要抽取的槽。
        // 录音带和安眠药互斥，最多只有一张会前移，服务铃必在开局两张明牌中。
        int bell = __result.IndexOf(GameGoal.RingBell);
        if (bell < 0 || __result.Count < 5)
            throw new InvalidOperationException("Native goal pool unexpectedly filtered.");
        var state = Random.state;
        int index = Random.Range(0, __result.Count);
        Random.state = state;
        (__result[bell], __result[index]) = (__result[index], __result[bell]);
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
        string layout = ReadSeat();
        Require(Vector3.Distance(_bell.transform.position, _expectedBell) < .012f &&
            Vector3.Distance(_sink.transform.position, NativeSink) < .012f && _bell.IsSpawned && _sink.IsSpawned &&
            Vector3.Distance(_bell.AlertTransform.position, _expectedBell) < .5f &&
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
        Require(room.GetComponentsInChildren<MeshRenderer>().Length > 0 && room.GetComponentsInChildren<Collider>().Length > 0 &&
            _bell == (BellInteractable)Rooms("RoomStations", "Bell") && Rooms("RoomStations", "Sink") == null &&
            Rooms("RoomsGeometry", "Root") == null && Game.GoalIsActive(GameGoal.RingBell), "native annex fixtures and revealed bell");
        Log($"WORLD room={Annex} doors=open stars=4 cards=5");
        return layout;
    }

    private static float FlatDistance(Vector3 a, Vector3 b) => Vector3.ProjectOnPlane(a - b, Vector3.up).magnitude;

    private static void CheckLabels(PlanElement[] plans)
    {
        if (!Active)
            return;
        var screen = Canvas.GetScreen<GameScreen>();
        var goals = Branch ? new[] { GameGoal.RingBell, GameGoal.OverflowSinkKitchen } : new[] { GameGoal.RingBell };
        foreach (var goal in goals)
        {
            string location;
            if (Branch)
            {
                var plan = Rooms("BranchRound", "_plan");
                int cell = (int)Read(plan, goal == GameGoal.RingBell ? "Bell" : "Valve");
                location = (char)('A' + ((int[])Read(plan, "Rooms"))[cell]) + " 区";
            }
            else
                location = Annex == 1 ? "备货间" : "值班室";
            string label = plans.Single(p => p.MyGoal == goal).GoalText.text;
            string title = label.Split('\n').First();
            string detail = label.Split('\n').Last();
            string shortLine = PlanElement.GetGoalText(goal, preferShort: true, addLocation: true);
            string kitchen = Location.Kitchen.TranslateEnum();
            string expected = goal == GameGoal.RingBell ? "连续敲响服务铃" : "让水槽溢水";
            Log($"LABEL goal={goal} location={location} title={title} card={detail} short={shortLine}");
            Require(title == "• " + expected && detail.Contains(location) && !detail.Contains(kitchen) && !detail.Contains("Kitchen") &&
                shortLine == title + " <size=70%>(" + location + ")</size>" &&
                screen.TodoText.text.Contains(shortLine), "native long and short locations");
        }
    }

    private static void CheckNotice(GameGoal goal)
    {
        string expected = Rat.UserNameVar.Value.ToString() +
            (goal == GameGoal.RingBell ? "连续敲响了服务铃！" : "让水槽溢水了！");
        var notices = Canvas.GetScreen<GameScreen>().GameMessageParent.GetComponentsInChildren<GameMessageElement>(true);
        Require(notices.Count(n => n.MessageText.text == expected) == 1, "single completion message with current location");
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
            var stand = _bell.transform.position - _approach * .245f + Vector3.up * .124f;
            Rat.TeleportTo(stand, Quaternion.LookRotation(_approach + Vector3.down * .3f));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.55f);
            Require(count > 0 && Rat.CharacterController.isGrounded &&
                Vector3.Distance(Rat.CharacterController.transform.position, _expectedBell) < .46f &&
                FlatDistance(Rat.CharacterController.transform.position, stand) < .15f,
                "mouse standing beside moved bell");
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
            Vector3.Distance(_bell.transform.position, _expectedBell) < .012f, "one point and original round continues");
        Log($"ANNEX room={Annex} rings={count} points=1 remaining=3 result=None");
    }
}
