using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>去洗手间抽纸，几只鼠可以一起抽。次数由房主记，跟着任务进度发给各端。</summary>
internal static class PaperTask
{
    private static readonly Dictionary<ulong, double> LastPull = new();
    private static PaperDispenser _rack;

    internal static int Status { get; private set; }
    internal static RatController Last { get; private set; }
    internal static bool Done => Status == PaperTaskRules.Pulls;
    internal static bool Open => ServiceTask.Revealed(ServiceTask.Paper) &&
        ServiceTask.Status(ServiceTask.Paper) < PaperTaskRules.Pulls;

    // 各端载入餐厅时都挂上，客机的任务名单可能晚到。没抽到这项任务的局里它不出提示。
    // 房主抽签比那更早，先挂一次。
    internal static void Attach()
    {
        if (!_rack && GameObject.Find("paper dispenser") is { } rack)
            _rack = rack.AddComponent<PaperDispenser>();
    }

    internal static bool CanOffer()
    {
        Attach();
        return _rack;
    }

    internal static Component Nearest() => Open ? _rack : null;

    // 只退张数，下一次 ServiceTask.Tick 照常同步。各只鼠的抽纸间隔不变。
    internal static void Rewind(int pulls) => Status -= pulls;

    internal static void Receive(ulong sender, ulong actor)
    {
        // 进度要到本帧稍后才汇总。最后一张时两只鼠同帧抽，只记先到的那一张。
        if (Done || !Open || GoalLock.Until > 0 || Round.ControlledPlayer(sender) is not RatController rat ||
            rat.NetworkObjectId != actor || !ServiceGoals.InReach(rat, _rack.Closest(rat.CharacterController.transform.position)))
            return;
        double now = NetworkManager.Singleton.ServerTime.Time;
        if (LastPull.TryGetValue(actor, out double last) && now - last < PaperTaskRules.Interval - PaperTaskRules.Early)
            return;
        LastPull[actor] = now;
        Status++;
        Last = rat;
        PullEffect();
        ServiceAlerts.Report(ServiceTask.Paper, ServiceAlerts.Paper, _rack.transform.position, Done);
    }

    // 房主在记数时播，客机在收到的次数变多时播，不另发消息。
    internal static void PullEffect() => PaperSheet.Fly(_rack.transform);

    internal static void Reset()
    {
        LastPull.Clear();
        Status = 0;
        Last = null;
    }
}
