using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 计时、准星和取消由原版救援交互负责。房主只记录开始时的意图，不能把一次救援结算成吃鼠。
[HarmonyPatch]
internal static class Devour
{
    private static readonly TextTable Copy = new(typeof(Devour), "hud");
    private static (RatReviveInteractable Action, RatController Eater, RatController Target, bool Dead) _bite;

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

    // 同一个救援读条有两个用途。只在按键时明确选择了吃鼠才走专用请求。
    // 普通救援即使到达时队友已醒，也永远只走原版。
    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartInteract))]
    [HarmonyPriority(Priority.Last)]
    private static bool Choose(Interactable __instance, PlayerController po, bool __runOriginal)
    {
        if (!__runOriginal)
            return false;
        if (__instance is not RatReviveInteractable action || po is not RatController eater ||
            !eater.IsOwner || !LocalView.InMatch)
            return true;
        var target = action.GetComponentInParent<RatController>();
        if (TrapView.Attached(target) || !Offered(eater, target))
            return true;
        Session.RequestMeal(new MealIntent
        {
            Eater = eater.NetworkObjectId,
            Target = target.NetworkObjectId,
            Corpse = Dead(target) ? (byte)1 : (byte)0
        });
        return false;
    }

    // 职业池最多同时有一个大力士。计时仍由同一个原版交互同步，重复请求不能重置它。
    internal static void Start(RatController eater, MealIntent meal)
    {
        if (!meal.Valid || !eater || !eater.IsServer || eater.NetworkObjectId != meal.Eater ||
            !Jobs.HasJob(Plugin.Seat(eater), Job.Strongman) || (_bite.Action && _bite.Action.IsTimingVar.Value))
            return;
        foreach (var target in GameManager.instance.RatControllers)
        {
            if (!target || target.NetworkObjectId != meal.Target)
                continue;
            bool dead = meal.Corpse == 1;
            if (!CanEat(eater, target) || Dead(target) != dead)
                return;
            var action = target.GetComponentInChildren<RatReviveInteractable>();
            if (!action || !action.IsSpawned || !action.isActiveAndEnabled || action.IsTimingVar.Value)
                return;
            action.StartTimedInteractionServerRpc(new NetworkBehaviourReference(eater));
            if (!action.IsTimingVar.Value || action.InteractingPlayer != eater)
                return;
            _bite = (action, eater, target, dead);
            action.IsTimingVar.OnValueChanged += Stopped;
            if (!dead)
                Session.Send(target.OwnerClientId, Jobs.State(target));
            return;
        }
    }

    internal static void Warn(PlayerController player, ref Frame frame)
    {
        if (_bite.Target != player || _bite.Dead || !_bite.Action || !_bite.Action.IsTimingVar.Value ||
            frame.Cue == Cue.Rooted)
            return;
        frame.Cue = Cue.Devour;
        frame.CueUntil = player.NetworkManager.ServerTime.Time +
            Mathf.Max(0, 1f - _bite.Action.FillAmountVar.Value) * _bite.Action.InteractionTime;
    }

    private static bool Current => _bite.Action && _bite.Action.IsTimingVar.Value &&
        _bite.Action.InteractingPlayer == _bite.Eater && CanEat(_bite.Eater, _bite.Target) &&
        Dead(_bite.Target) == _bite.Dead;

    internal static bool Finish(RatReviveInteractable action, PlayerController player)
    {
        if (_bite.Action != action || _bite.Eater != player)
            return false;
        var bite = _bite;
        bool completed = Current && action.FillAmountVar.Value >= 1f;
        Reset();
        if (completed && StrongMeal.Consume(bite.Target))
            Strongman.Feed(bite.Eater);
        return true;
    }

    internal static bool Tick()
    {
        if (ReferenceEquals(_bite.Action, null) || Current)
            return false;
        Reset();
        return true;
    }

    // 松手和下一次救援可能在同一帧到达，不能等到下一次 Tick 才丢弃吃鼠意图。
    private static void Stopped(bool previous, bool current)
    {
        if (current)
            return;
        var target = _bite.Target;
        Reset();
        if (Plugin.Active && target && !Dead(target) && RatStatus.CurrentBody(target))
            Session.Send(target.OwnerClientId, Jobs.State(target));
    }

    internal static void Reset()
    {
        var (action, eater, _, _) = _bite;
        _bite = default;
        if (!action)
            return;
        action.IsTimingVar.OnValueChanged -= Stopped;
        if (!action.IsServer || !action.IsSpawned || action.InteractingPlayer != eater)
            return;
        action.IsTimingVar.Value = false;
        action.FillAmountVar.Value = 0;
    }
}
