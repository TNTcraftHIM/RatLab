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
    // 纸架能取纸时，只有当前揭晓的抽纸任务才显示进度、参与侦察和破坏。
    internal static bool CanPull => Session.PaperEnabled && _rack && _rack.isActiveAndEnabled;
    // 烧纸可能需要从纸架取纸，即使本局没抽到“从抽纸架抽纸”。
    internal static Component Supply => CanPull ? _rack : null;
    internal static bool Open => ServiceTask.Revealed(ServiceTask.Paper) &&
        ServiceTask.Status(ServiceTask.Paper) < PaperTaskRules.Pulls;

    // 房主抽签时先挂一次。客机载入餐厅时也挂上，按房主同步的开关决定是否可用。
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
        if (!CanPull || GoalLock.Until > 0 || Round.ControlledPlayer(sender) is not RatController rat ||
            rat.NetworkObjectId != actor || !rat.CharacterController ||
            !ServiceGoals.InReach(rat, _rack.Closest(rat.CharacterController.transform.position)))
            return;
        // 最后一张到原版扣星之间，晚到的请求不能再领一次纸或改变归属。
        bool scoring = ServiceTask.Revealed(ServiceTask.Paper);
        if (scoring && Done)
            return;
        double now = NetworkManager.Singleton.ServerTime.Time;
        if (LastPull.TryGetValue(actor, out double last) && now - last < PaperTaskRules.Interval - PaperTaskRules.Early)
            return;
        LastPull[actor] = now;
        int round = Round.Id;
        bool supplied = ToiletSupply.Dispense(_rack.Outlet);
        // 生成网络物件时的回调可能已经结束本局。
        if (!Plugin.Active || Round.Id != round)
            return;
        if (!scoring)
        {
            // 真纸团由原版同步。没有实物也没有进度变化时，才单独通知客机飘纸。
            if (!supplied)
            {
                PullEffect();
                Session.PaperPulled();
            }
            return;
        }
        // 纸团已满也能完成抽纸任务。
        Status++;
        Last = rat;
        PullEffect();
        ServiceAlerts.Report(ServiceTask.Paper, ServiceAlerts.Paper, _rack.transform.position, Done);
    }

    internal static void PullEffect()
    {
        if (_rack)
            PaperSheet.Fly(_rack.transform);
    }

    internal static void Reset()
    {
        LastPull.Clear();
        Status = 0;
        Last = null;
    }
}
