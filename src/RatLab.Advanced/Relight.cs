using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 长桌两支原烛先全灭再全亮。同样的一亮一灭可能是第 1 步或第 3 步，客机以同步进度区分。
internal static class Relight
{
    private const GameGoal Goal = ServiceTask.Relight;
    private static (CandleInteractable Candle, ulong Id)[] _targets;
    private static float _nextScan;
    private static bool _writing;

    internal static int Status { get; private set; }
    internal static RatController Last { get; private set; }
    internal static bool Done => Status == 4;
    internal static bool Selected => ServiceTask.Selected(Goal, GameGoal.ExtinguishCandles, ServiceTask.Candles);

    private static bool Lighter(PickUpInteractable item) =>
        item && item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat &&
        item.ItemId == "lighter" && item.NetworkManager == NetworkManager.Singleton;

    internal static bool TryPrepare(GameManager game)
    {
        // 打火机可以被其他玩家带走，整场要保留一张备用牌。
        if (!Round.Active || game != GameManager.instance || game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || game.ChosenGoals == null ||
            game.ChosenGoals.Count <= game.GoalCountVar.Value ||
            game.ChosenGoalsContains(GameGoal.ExtinguishCandles) || game.ChosenGoalsContains(ServiceTask.Candles))
            return false;
        foreach (var item in Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None))
            if (Lighter(item))
                return Scan(true);
        return false;
    }

    private static bool Scan(bool host)
    {
        var pair = new (CandleInteractable Candle, ulong Id)[2];
        int count = 0;
        foreach (var c in Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None))
        {
            if (TableCandles.Table(c) != DiningTable.Long)
                continue;
            if (count == pair.Length || !c.IsSpawned || !c.isActiveAndEnabled ||
                c.NetworkManager != NetworkManager.Singleton || !TableCandles.HasCollider(c) ||
                host && (!c.IsServer || !c.IsOnVar.Value))
                return false;
            pair[count++] = (c, c.NetworkObjectId);
        }
        if (count != pair.Length || pair[0].Id == pair[1].Id)
            return false;
        _targets = pair;
        return true;
    }

    // 两支原烛的亮灭由各自的网络变量同步。进度帧先到、模型晚到时先不显示错误的动作或侦察点。
    private static bool Ready(out bool lighting)
    {
        int step = Round.Active ? Status : ServiceTask.Status(Goal);
        lighting = step >= 2;
        if (step is < 0 or >= 4 || !(Plugin.Active || LocalView.InMatch) || !ServiceTask.Revealed(Goal))
            return false;
        if (_targets == null && (Round.Active || !ServiceGoals.ScanDue(ref _nextScan) || !Scan(false)))
            return false;
        int lit = 0;
        foreach (var (c, id) in _targets)
        {
            if (!TableCandles.Current(c, id) || TableCandles.Table(c) != DiningTable.Long)
                return false;
            if (c.IsOnVar.Value)
                lit++;
        }
        return lit == (lighting ? step - 2 : 2 - step);
    }

    // 原版按键提示在锁内仍可见。GoalLock 拦下开始操作，房主在接收请求时另查一次截止时间。
    internal static bool CanUse(CandleInteractable candle, PlayerController actor)
    {
        if (actor is not RatController rat || !rat.CharacterController || !RatStatus.CanLocate(rat) ||
            !Ready(out bool lighting) ||
            (candle != _targets[0].Candle && candle != _targets[1].Candle) || candle.IsOnVar.Value == lighting)
            return false;
        var held = rat.HeldObject;
        return lighting ? Lighter(held) && held.HeldBy == rat && held.OwnerClientId == rat.OwnerClientId : !held;
    }

    internal static Component Nearest(Vector3 origin)
    {
        if (!Selected || !Ready(out bool lighting))
            return null;
        CandleInteractable nearest = null;
        float best = float.PositiveInfinity;
        foreach (var (c, _) in _targets)
        {
            if (c.IsOnVar.Value == lighting)
                continue;
            float distance = (c.transform.position - origin).sqrMagnitude;
            if (distance < best)
            {
                nearest = c;
                best = distance;
            }
        }
        return nearest;
    }

    // 沿用桌烛的即时交互请求。只写桌烛自身的火焰，避开普通吹烛计数和法阵点火。
    internal static void Receive(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        if (_writing || !Plugin.Active || GoalLock.Until > 0 || target is not CandleInteractable c || !c.IsServer ||
            Round.ControlledPlayer(rpcParams.Server.Receive.SenderClientId) is not RatController rat ||
            !CanUse(c, rat) || !ServiceGoals.InReach(rat, c.transform.position) || !TableCandles.HasCollider(c) ||
            !ServiceGoals.ReadAndMatchActor(reader, rat))
            return;
        var pair = _targets;
        bool light = Status >= 2;
        _writing = true;
        try
        {
            c.IsOnVar.Value = light;
            // 火焰回调可能同步结束本局，不能给重建后的一对蜡烛补记旧请求。
            if (_targets != pair || c.IsOnVar.Value != light)
                return;
            Status++;
            if (Done)
                Last = rat;
            if (!light)
                c.PlayExtinguishEffectClientRpc();
            if (Status == 2)
                ServiceAlerts.Report(Goal, ServiceAlerts.Relight, c.transform.position, complete: false);
        }
        finally
        {
            _writing = false;
        }
    }

    internal static void Reset()
    {
        _targets = null;
        Last = null;
        Status = 0;
        _writing = false;
        _nextScan = 0;
    }
}
