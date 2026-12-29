using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 正式局只用普通桌烛。原版已同步每支的火焰，入池要求整组全亮，客机便能从当前火焰恢复进度。
[HarmonyPatch]
internal static class TableCandles
{
    private const GameGoal Goal = ServiceTask.Candles;
    private static readonly Dictionary<CandleInteractable, (ulong Id, DiningTable Kind)> Targets = new();
    private static TablePair _pair;
    private static float _nextScan;
    private static bool _writing;

    internal static RatController Last { get; private set; }
    internal static bool Done => _pair?.Done == true;

    private static bool Selected
    {
        get
        {
            var game = GameManager.instance;
            return game && !game.InTestModeVar.Value && game.ChosenGoals != null &&
                game.ChosenGoalsContains(Goal) && !game.ChosenGoalsContains(GameGoal.ExtinguishCandles);
        }
    }

    internal static DiningTable Table(CandleInteractable candle)
    {
        var parent = candle.transform.parent;
        if (!parent)
            return DiningTable.Neither;
        if (parent.name.StartsWith("ReadyTable_2p", System.StringComparison.Ordinal))
            return DiningTable.Small;
        return parent.parent && parent.parent.name == "BigTable" ? DiningTable.Long : DiningTable.Neither;
    }

    internal static bool TryPrepare(GameManager game)
    {
        if (!Round.Active || game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.ChosenGoalsContains(GameGoal.ExtinguishCandles) || !Scan(true))
            return false;
        _pair = new TablePair();
        return true;
    }

    private static bool Scan(bool host)
    {
        Targets.Clear();
        var ids = new HashSet<ulong>();
        int small = 0, large = 0;
        foreach (var c in Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None))
        {
            var table = Table(c);
            if (table == DiningTable.Neither)
                continue;
            if (!c.IsSpawned || !c.isActiveAndEnabled || !ids.Add(c.NetworkObjectId) ||
                (host && (!c.IsOnVar.Value || !HasCollider(c))))
            {
                Targets.Clear();
                return false;
            }
            Targets.Add(c, (c.NetworkObjectId, table));
            if (table == DiningTable.Small)
                small++;
            else
                large++;
        }
        if (small >= 2 && large >= 2)
            return true;
        Targets.Clear();
        return false;
    }

    private static bool HasCollider(CandleInteractable c)
    {
        foreach (var hit in c.GetComponentsInChildren<Collider>())
            if (hit.enabled && hit.gameObject.activeInHierarchy && hit.GetComponentInParent<CandleInteractable>() == c)
                return true;
        return false;
    }

    private static bool Current(CandleInteractable c, ulong id) =>
        c && c.isActiveAndEnabled && c.IsSpawned && c.NetworkObjectId == id;

    internal static int Status
    {
        get
        {
            if (Round.Active)
                return _pair?.Mask ?? 0;
            if (!Selected || !ServiceTask.Revealed(Goal))
                return 0;
            if (Targets.Count == 0 && ServiceGoals.ScanDue(ref _nextScan))
                Scan(false);
            int mask = 0;
            foreach (var entry in Targets)
                if (Current(entry.Key, entry.Value.Id) && !entry.Key.IsOnVar.Value)
                    mask |= (int)entry.Value.Kind;
            return mask;
        }
    }

    internal static Component Nearest(Vector3 origin)
    {
        int mask = Status;
        CandleInteractable nearest = null;
        float best = float.PositiveInfinity;
        foreach (var entry in Targets)
        {
            var c = entry.Key;
            if ((mask & (int)entry.Value.Kind) != 0 || !Current(c, entry.Value.Id) || !c.IsOnVar.Value)
                continue;
            float distance = (c.transform.position - origin).sqrMagnitude;
            if (distance < best)
            {
                best = distance;
                nearest = c;
            }
        }
        return nearest;
    }

    // 锁内保留原版交互行，让 GoalLock 显示剩余秒数。隐藏中与已交付的桌型都不能再吹。
    [HarmonyPostfix, HarmonyPatch(typeof(CandleInteractable), nameof(CandleInteractable.CanBeInteractedBy))]
    private static void Offer(CandleInteractable __instance, PlayerController po, ref bool __result)
    {
        if (!__result || !Selected)
            return;
        int mask = Status;
        __result = po is RatController && ServiceTask.Revealed(Goal) &&
            Targets.TryGetValue(__instance, out var target) && Current(__instance, target.Id) &&
            (mask & (int)target.Kind) == 0;
    }

    // 只在这张卡入选的局接管接收端。原版 RPC 还会无条件增加普通吹烛计数，故复用火焰和音效，不调用计数器。
    [HarmonyPrefix, HarmonyPatch(typeof(CandleInteractable), "__rpc_handler_1968221274")]
    private static bool Blow(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        if (!Selected)
            return true;
        if (!Plugin.Active || _writing || _pair == null || target is not CandleInteractable c || !c.IsServer ||
            !Targets.TryGetValue(c, out var slot) || !Current(c, slot.Id) ||
            !_pair.MayBlow(slot.Kind, ServiceTask.Revealed(Goal), GoalLock.Until > 0, c.IsOnVar.Value))
            return false;
        var rat = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) as RatController;
        if (!RatStatus.CanLocate(rat) || !rat.CharacterController || !HasCollider(c) ||
            !(Vector3.Distance(rat.CharacterController.transform.position, c.transform.position) <= RatStatus.Reach))
            return false;
        try
        {
            reader.ReadValueSafe(out NetworkBehaviourReference body);
            if (reader.Position != reader.Length || !body.Equals(new NetworkBehaviourReference(rat)))
                return false;
        }
        catch (System.OverflowException)
        {
            return false;
        }

        // 同帧请求在房主依次处理，变量回调重入则先拒绝。只确认真实的亮转灭。
        _writing = true;
        try
        {
            c.IsOnVar.Value = false;
            if (!_pair.Accept(slot.Kind, true, c.IsOnVar.Value))
                return false;
            if (Done)
                Last = rat;
            c.PlayExtinguishEffectClientRpc();
            ServiceAlerts.Report(Goal, slot.Kind == DiningTable.Small ? ServiceAlerts.Small : ServiceAlerts.Long,
                c.transform.position, Done);
        }
        finally
        {
            _writing = false;
        }
        return false;
    }

    internal static void Reset()
    {
        Targets.Clear();
        Last = null;
        _pair = null;
        _writing = false;
        _nextScan = 0;
    }
}
