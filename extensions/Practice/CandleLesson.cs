using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

// 专用 LocalOnly 进程。复用原吹烛任务的编号、交互、扣星和结算，不加第二张卡或个人进度帧。
[HarmonyPatch]
internal sealed class CandleLesson : IGameGoalObject
{
    internal static readonly bool Requested = Room.HasArg("-ratlab-verify")
        ? Room.HasArg("-ratlab-candles-check") : Room.HasArg("-ratlab-candles");
    internal const GameGoal Goal = GameGoal.ExtinguishCandles;
    internal static CandleLesson Active { get; private set; }
    internal readonly TablePair Pair = new();
    internal readonly Dictionary<CandleInteractable, DiningTable> Targets = new();
    internal CandleInteractable Focused { get; private set; }
    private GameManager _game;
    private RatController _last;
    private bool _refresh;
    private static bool Chinese => TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)";
    private bool Local => _game && _game == GameManager.instance && Round.Active &&
        _game.CurrentLevel.Id == LevelId.Restaurant && _game.NetworkManagerReal.NetworkConfig.NetworkTransport is LocalOnly;
    public GameGoal GameGoal => Goal;
    public bool IsCompleted => Pair.Done && Local && GoalLock.Until == 0 && ServiceTask.Revealed(Goal);
    public PlayerController CompletedBy { get => ServiceGoals.Current(_last); set => _last = value as RatController; }

    [HarmonyPrepare]
    private static bool Prepare() => Requested;

    internal static bool Begin(bool hidden)
    {
        Active = null;
        var lesson = new CandleLesson { _game = GameManager.instance };
        if (!lesson.Local || !lesson._game.InTestModeVar.Value)
            return false;
        var ids = new HashSet<ulong>();
        foreach (var c in Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None))
        {
            if (!c.IsSpawned || !c.isActiveAndEnabled || !c.IsOnVar.Value ||
                !c.GetComponentsInChildren<Collider>().Any(h => h.enabled) || !ids.Add(c.NetworkObjectId))
                continue;
            var parent = c.transform.parent;
            if (!parent)
                continue;
            if (parent.name.StartsWith("ReadyTable_2p", System.StringComparison.Ordinal))
                lesson.Targets.Add(c, DiningTable.Small);
            else if (parent.parent && parent.parent.name == "BigTable")
                lesson.Targets.Add(c, DiningTable.Long);
        }
        int small = lesson.Targets.Values.Count(t => t == DiningTable.Small);
        int large = lesson.Targets.Count - small;
        Room.Trace($"CANDLE stock small={small} long={large} hidden={hidden}");
        if (small < 2 || large < 2)
            return false;

        Active = lesson;
        var game = lesson._game;
        RoomChecks.EnableCandleScoring();
        game.InTestModeVar.Value = false;
        Plugin.GoalLockSeconds = 3;
        game.GoalCountVar.Value = game.RestaurantRatingVar.Value = 3;
        game.ChosenGoals.Clear();
        foreach (var card in new[] { GameGoal.RingBell, hidden ? GameGoal.HackComputer : Goal,
            hidden ? Goal : GameGoal.HackComputer, GameGoal.PrankCall })
            game.ChosenGoals.Add((int)card);
        game.LevelStartClientRpc();
        if (!hidden)
        {
            lesson.Focus(Room.HasArg("-ratlab-long-first") ? DiningTable.Long : DiningTable.Small);
            Room.Toast(Chinese ? "T 换桌型，G 换一支，按任务书键查看进度" : "T switch tables, G next candle. Check your plan for progress.");
        }
        return true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "GetObjectForGoal")]
    private static bool Target(GameGoal goal, ref IGameGoalObject __result)
    {
        if (goal != Goal || Active?.Local != true)
            return true;
        __result = Active;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static bool Description(GameGoal goal, bool preferShort, bool addLocation, ref string __result)
    {
        if (goal != Goal || Active?.Local != true)
            return true;
        __result = "• " + Active.Pair.Caption(Chinese, preferShort);
        if (addLocation)
            __result += " <size=70%>(" + Location.MainRestaurant.TranslateEnum() + ")</size>";
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), "Update")]
    private static void Refresh(PlanElement __instance, ref bool ___textCreated)
    {
        if (__instance.MyGoal != Goal || Active?._refresh != true)
            return;
        Active._refresh = false;
        ___textCreated = false;
    }

    // 锁定期仍让原生行显示“主线锁定”，StartInteract 由现有 GoalLock 拦下。
    [HarmonyPostfix, HarmonyPatch(typeof(CandleInteractable), nameof(CandleInteractable.CanBeInteractedBy))]
    private static void Offer(CandleInteractable __instance, ref bool __result)
    {
        if (__result && Active?.Local == true)
            __result = ServiceTask.Revealed(Goal) && Active.Targets.TryGetValue(__instance, out var table) &&
                Active.Pair.Needs(table);
    }

    // 接收端先验资格再放行原版吹烛，避免锁内或迟到请求烧掉最后一支。只认真实亮转灭。
    [HarmonyPrefix, HarmonyPatch(typeof(CandleInteractable), "__rpc_handler_1968221274")]
    private static bool Before(NetworkBehaviour target, __RpcParams rpcParams, out RatController __state)
    {
        __state = null;
        if (Active?.Local != true)
            return true;
        var c = (CandleInteractable)target;
        var rat = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) as RatController;
        if (!rat || rat != Exercises.Mice[0] || rat.IsStunnedOrDead() || rat.IsHeldByChef ||
            !c.IsServer || !c.IsSpawned || !c.isActiveAndEnabled || !Active.Targets.TryGetValue(c, out var table) ||
            !Active.Pair.MayBlow(table, ServiceTask.Revealed(Goal), GoalLock.Until > 0, c.IsOnVar.Value))
            return false;
        __state = rat;
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CandleInteractable), "__rpc_handler_1968221274")]
    private static void After(NetworkBehaviour target, RatController __state)
    {
        var c = (CandleInteractable)target;
        if (!__state || !c || Active?.Local != true || !Active.Targets.TryGetValue(c, out var table) ||
            !Active.Pair.Accept(table, true, c.IsOnVar.Value))
            return;
        Active._refresh = true;
        if (Active.Pair.Done)
            Active.CompletedBy = __state;
        GameCanvas.instance.GetScreen<GameScreen>().UpdateTodo();
        Room.Trace($"CANDLE accepted {table} id={c.NetworkObjectId} done={Active.Pair.Done}");
    }

    internal void Next(bool changeTable)
    {
        if (!Local || Pair.Done || !ServiceTask.Revealed(Goal))
            return;
        var old = Focused && Targets.TryGetValue(Focused, out var t) ? t : DiningTable.Small;
        var next = changeTable ? Other(old) : old;
        if (!Focus(Pair.Needs(next) ? next : Other(next)))
            Room.Toast(Chinese ? "找不到可落脚的桌面，请从旁边走近蜡烛" : "No clear landing. Approach the candle on foot.");
    }

    private static DiningTable Other(DiningTable t) => t == DiningTable.Small ? DiningTable.Long : DiningTable.Small;

    // 斜放的双人桌需要从两份餐具中间接近。先试正面，再看两个斜角。
    private static readonly Vector3[] Views =
    {
        Vector3.forward * .235f, Vector3.back * .235f, Vector3.left * .235f, Vector3.right * .235f,
        new(-.2121f, 0, .2121f), new(.2121f, 0, -.2121f)
    };

    internal bool Focus(DiningTable table)
    {
        var rat = Exercises.Mice[0];
        if (!Local || !rat || !rat.IsControlled || rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.EnteredObject || rat.HeldObject)
            return false;
        var choices = Targets.Where(kv => kv.Value == table && kv.Key && kv.Key.IsSpawned &&
            kv.Key.isActiveAndEnabled && kv.Key.IsOnVar.Value).Select(kv => kv.Key)
            .OrderBy(c => Mathf.Abs(c.transform.position.x - 4f)).ThenByDescending(c => c.transform.position.z).ToList();
        int from = choices.IndexOf(Focused);
        for (int i = 1; i <= choices.Count; i++)
        {
            var c = choices[(from + i) % choices.Count];
            foreach (var offset in Views)
            {
                var side = offset.normalized;
                var point = c.transform.position + offset;
                if (!Physics.Raycast(point + Vector3.up * .10f, Vector3.down, out var surface, .16f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || surface.normal.y < .85f ||
                    Mathf.Abs(surface.point.y - point.y) > .035f || surface.collider.GetComponentInParent<PickUpInteractable>() ||
                    Physics.CheckSphere(surface.point + Vector3.up * .125f, .098f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    continue;
                var eye = surface.point + Vector3.up * .13f;
                if (!Physics.Raycast(eye, -side, out var hit, rat.MaxInteractDistance, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<CandleInteractable>() != c)
                    continue;
                rat.TeleportTo(surface.point + Vector3.up * .125f, Quaternion.LookRotation(-side));
                Physics.SyncTransforms();
                GameCamera.instance.HardsetPosition();
                Focused = c;
                Room.Trace($"CANDLE focus {table} id={c.NetworkObjectId} feet={surface.point:F3}");
                return true;
            }
        }
        return false;
    }
}
