using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 餐厅里的桌烛都算：先空手吹灭够数，再用打火机点回这几支。光看亮灭分不出是在吹还是在点，客机以同步进度区分。
// 桌烛都是 CandleInteractable，本机读到普通主题 14 支、节日 13 支，全摆在餐桌上。法阵用的是 WaxineInteractable，血月的浮烛只有模型。
internal static class Relight
{
    private const GameGoal Goal = ServiceTask.Relight;
    private static (CandleInteractable Candle, ulong Id)[] _targets;
    private static float _nextScan;
    private static bool _writing;

    internal static int Status { get; private set; }
    internal static RatController Last { get; private set; }
    internal static int Required => TaskAmounts.Candles(GameDifficultySettings.Current.ToiletClogAmount);
    internal static bool Done => Status == 2 * Required;
#if RATLAB_TRIALS
    internal static bool Selected => ServiceTask.Selected(Goal, GameGoal.ExtinguishCandles, ServiceTask.Candles);
#else
    internal static bool Selected => ServiceTask.Selected(Goal, GameGoal.ExtinguishCandles);
#endif

    private static bool Lighter(PickUpInteractable item) =>
        item && item.IsSpawned && item.isActiveAndEnabled && item.HoldableByRat &&
        item.ItemId == "lighter" && item.NetworkManager == NetworkManager.Singleton;

    internal static bool TryPrepare(GameManager game)
    {
        // 打火机可以被其他玩家带走，整场要保留一张备用牌。
        if (!Round.Active || game != GameManager.instance || game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || game.ChosenGoals == null ||
            game.ChosenGoals.Count <= game.GoalCountVar.Value ||
            game.ChosenGoalsContains(GameGoal.ExtinguishCandles))
            return false;
#if RATLAB_TRIALS
        if (game.ChosenGoalsContains(ServiceTask.Candles))
            return false;
#endif
        foreach (var item in Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None))
            if (Lighter(item))
                return Scan(true);
        return false;
    }

    private static bool Scan(bool host)
    {
        // 节日换下的桌子连同蜡烛停用在场外，不算。开局就灭着的蜡烛客机认不出来，碰到就不出这项任务。
        var found = new List<(CandleInteractable Candle, ulong Id)>();
        foreach (var c in Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None))
        {
            if (!c.IsSpawned || !c.isActiveAndEnabled || c.NetworkManager != NetworkManager.Singleton || !TableCandles.HasCollider(c))
                continue;
            if (host && !c.IsOnVar.Value)
                return false;
            found.Add((c, c.NetworkObjectId));
        }
        if (found.Count < Required)
            return false;
        _targets = found.ToArray();
        return true;
    }

    // 每支桌烛的亮灭由各自的网络变量同步。进度帧先到、火焰晚到时先不显示错误的动作或侦察点。
    private static bool Ready(out bool lighting)
    {
        int step = Round.Active ? Status : ServiceTask.Status(Goal);
        int need = Required;
        lighting = step >= need;
        if (step >= 2 * need || !(Plugin.Active || LocalView.InMatch) || !ServiceTask.Revealed(Goal))
            return false;
        if (_targets == null && (Round.Active || !ServiceGoals.ScanDue(ref _nextScan) || !Scan(false)))
            return false;
        int dark = 0;
        foreach (var (c, id) in _targets)
        {
            if (!TableCandles.Current(c, id))
                return false;
            if (!c.IsOnVar.Value)
                dark++;
        }
        return dark == (lighting ? 2 * need - step : step);
    }

    // 原版按键提示在锁内仍可见。GoalLock 拦下开始操作，房主在接收请求时另查一次截止时间。
    internal static bool CanUse(CandleInteractable candle, PlayerController actor)
    {
        if (actor is not RatController rat || !rat.CharacterController || !RatStatus.CanLocate(rat) ||
            !Ready(out bool lighting) ||
            !System.Array.Exists(_targets, target => target.Candle == candle) || candle.IsOnVar.Value == lighting)
            return false;
        var held = rat.HeldObject;
        return lighting ? Lighter(held) && held.HeldBy == rat && held.OwnerClientId == rat.OwnerClientId : !held;
    }

    internal static void CollectTargets(List<Component> output)
    {
        if (!Selected || !Ready(out bool lighting))
            return;
        foreach (var (c, _) in _targets)
            if (c.IsOnVar.Value != lighting && TableCandles.HasCollider(c))
                output.Add(c);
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
        var targets = _targets;
        bool light = Status >= Required;
        _writing = true;
        try
        {
            c.IsOnVar.Value = light;
            // 火焰回调可能同步结束本局，不能给重新找过的蜡烛补记旧请求。
            if (_targets != targets || c.IsOnVar.Value != light)
                return;
            Status++;
            if (Done)
                Last = rat;
            if (!light)
                c.PlayExtinguishEffectClientRpc();
            if (Status == Required)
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
