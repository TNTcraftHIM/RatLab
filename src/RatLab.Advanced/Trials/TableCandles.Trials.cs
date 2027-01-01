using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 旧两桌试验按桌型统计，每种桌子只计一次。
internal static partial class TableCandles
{
    private const GameGoal Goal = ServiceTask.Candles;
    private static readonly Dictionary<CandleInteractable, (ulong Id, DiningTable Kind)> Targets = new();
    private static TablePair _pair;
    private static float _nextScan;
    private static bool _writing;

    internal static RatController Last { get; private set; }
    internal static bool Done => _pair?.Done == true;

    private static bool Selected => ServiceTask.Selected(Goal, GameGoal.ExtinguishCandles);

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

    static partial void OfferTrial(CandleInteractable candle, PlayerController actor, ref bool offered)
    {
        if (!offered || !Selected)
            return;
        int mask = Status;
        offered = actor is RatController && ServiceTask.Revealed(Goal) &&
            Targets.TryGetValue(candle, out var target) && Current(candle, target.Id) &&
            (mask & (int)target.Kind) == 0;
    }

    static partial void BlowTrial(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams, ref bool original)
    {
        if (!Selected)
            return;
        original = false;
        if (!Plugin.Active || _writing || _pair == null || target is not CandleInteractable c || !c.IsServer ||
            !Targets.TryGetValue(c, out var slot) || !Current(c, slot.Id) ||
            !_pair.MayBlow(slot.Kind, ServiceTask.Revealed(Goal), GoalLock.Until > 0, c.IsOnVar.Value))
            return;
        var rat = Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) as RatController;
        if (!RatStatus.CanLocate(rat) || !rat.CharacterController || !HasCollider(c) ||
            !(Vector3.Distance(rat.CharacterController.transform.position, c.transform.position) <= RatStatus.Reach) ||
            !ServiceGoals.ReadAndMatchActor(reader, rat))
            return;

        // 同帧请求在房主依次处理，变量回调重入则先拒绝。只确认真实的亮转灭。
        _writing = true;
        try
        {
            c.IsOnVar.Value = false;
            if (!_pair.Accept(slot.Kind, true, c.IsOnVar.Value))
                return;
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
