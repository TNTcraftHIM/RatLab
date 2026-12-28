using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 计时、准星和取消由原版救援交互负责。房主只记录开始时的意图，不能把一次救援结算成吃鼠。
internal static class Devour
{
    private static readonly TextTable Copy = new(typeof(Devour), "hud");
    private static readonly List<(RatReviveInteractable Action, RatController Eater, RatController Target, bool Dead)> Bites = new();

    private static bool Dead(RatController rat) => rat.RatStateVar.Value == RatController.RatState.Dead;

    private static bool Eligible(RatController eater, RatController target) =>
        eater && target && eater != target && eater.IsSpawned && target.IsSpawned &&
        !eater.HeldObject && !eater.IsStunnedOrDead() && RatStatus.Free(eater) && !eater.IsInCage() &&
        !Puppet.IsShell(eater) && !Projection.IsBody(eater) && !Projection.IsBody(target) &&
        !Puppet.IsActor(target) && !Puppet.IsShell(target) && RatStatus.Free(target) && !target.IsInCage() &&
        target.RatStateVar.Value != RatController.RatState.Stunned && !StrongMeal.Consumed(target) &&
        eater.CharacterController && target.CharacterController &&
        Vector3.Distance(eater.CharacterController.transform.position, target.CharacterController.transform.position) <=
            Mathf.Max(RatStatus.Reach, eater.MaxInteractDistance + eater.InteractRadius) && RatStatus.ClearPath(eater, target);

    internal static bool Offered(RatController eater, RatController target) =>
        eater && LocalView.TryGetState(eater, out var state) && state.Job == Job.Strongman &&
        state.BoostUntil <= eater.NetworkManager.ServerTime.Time && Eligible(eater, target);

    internal static string Caption(RatController target) => Copy[Dead(target) ? "strong.corpse" : "strong.meal"];
    internal static string Progress => Copy["strong.feeding"];

    private static bool CanEat(RatController eater, RatController target) =>
        Plugin.Active && eater && Jobs.HasJob(Plugin.Seat(eater), Job.Strongman) && !Strongman.Fed(eater) &&
        RatStatus.CurrentBody(eater) && Eligible(eater, target) && TrapSnare.Remaining(target) <= 0 &&
        (RatStatus.CurrentBody(target) || (Dead(target) && target.ControllingClientIdVar.Value == RatStatus.Parked));

    internal static void Start(RatReviveInteractable action)
    {
        if (!action.IsServer || !action.IsTimingVar.Value || action.InteractingPlayer is not RatController eater)
            return;
        var target = action.GetComponentInParent<RatController>();
        // 新读条可能紧跟在上一次松手之后。
        for (int i = Bites.Count - 1; i >= 0; --i)
            if (Bites[i].Action == action)
                Bites.RemoveAt(i);
        if (!CanEat(eater, target))
            return;
        Bites.Add((action, eater, target, Dead(target)));
        if (!Dead(target))
            Session.Send(target.OwnerClientId, Jobs.State(target));
    }

    internal static void Warn(PlayerController player, ref Frame frame)
    {
        if (frame.Cue == Cue.Rooted)
            return;
        foreach (var bite in Bites)
        {
            if (bite.Target != player || bite.Dead || !bite.Action || !bite.Action.IsTimingVar.Value)
                continue;
            frame.Cue = Cue.Devour;
            frame.CueUntil = player.NetworkManager.ServerTime.Time +
                Mathf.Max(0, 1f - bite.Action.FillAmountVar.Value) * bite.Action.InteractionTime;
            return;
        }
    }

    private static void Cancel(RatReviveInteractable action)
    {
        if (!action || !action.IsServer || !action.IsSpawned)
            return;
        action.IsTimingVar.Value = false;
        action.FillAmountVar.Value = 0;
    }

    internal static bool Finish(RatReviveInteractable action, PlayerController player)
    {
        for (int i = Bites.Count - 1; i >= 0; --i)
        {
            var bite = Bites[i];
            if (bite.Action != action)
                continue;
            Bites.RemoveAt(i);
            bool completed = action.IsServer && action.IsTimingVar.Value && action.FillAmountVar.Value >= 1f &&
                action.InteractingPlayer == player && player == bite.Eater && CanEat(bite.Eater, bite.Target) &&
                Dead(bite.Target) == bite.Dead;
            Cancel(action);
            if (completed && StrongMeal.Consume(bite.Target))
                Strongman.Feed(bite.Eater);
            return true;
        }
        return false;
    }

    internal static bool Tick()
    {
        int count = Bites.Count;
        for (int i = count - 1; i >= 0; --i)
        {
            var bite = Bites[i];
            if (bite.Action && bite.Action.IsTimingVar.Value && bite.Action.InteractingPlayer == bite.Eater)
            {
                if (CanEat(bite.Eater, bite.Target) && Dead(bite.Target) == bite.Dead)
                    continue;
                Cancel(bite.Action);
            }
            Bites.RemoveAt(i);
        }
        return count != Bites.Count;
    }

    internal static void Reset()
    {
        foreach (var bite in Bites)
            Cancel(bite.Action);
        Bites.Clear();
    }
}
