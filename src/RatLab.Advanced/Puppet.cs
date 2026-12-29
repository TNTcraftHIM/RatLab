using System.Collections.Generic;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本局只可能有一名傀儡师。两个原生身体保持各自身份，由房主维护配对和脱身加速。</summary>
[HarmonyPatch]
internal static class Puppet
{
    public static RatController Actor { get; private set; }
    public static RatController Shell { get; private set; }
    private static ChefController _catcher;
    private static bool _confirmed;
    private static (RatController Rat, ulong Body, ulong Owner, double Until) _escape;
    private static bool Caught => !ReferenceEquals(_catcher, null);
    public static bool Active => !Caught && Actor && Actor.IsSpawned && Shell && Shell.IsSpawned &&
        !Actor.IsStunnedOrDead() && !Actor.IsHeldByChef && !Shell.IsHeldByChef &&
        (Plugin.Active || LocalView.InMatch);
    public static bool IsActor(RatController rat) => Active && Actor == rat;
    public static bool IsShell(RatController rat) => Active && Shell == rat;

    private static float Cost => Tuning.Current.PuppetCost / 100f;
    public static bool CanPay(float hunger) => hunger > Cost;

    // 原版死亡鼠进入停放状态后，真正的玩家已经在操作幽灵。练习房另有无人陪练。
    private static bool Available(RatController rat, bool shell)
    {
        if (!rat || !rat.IsSpawned || Shepherd.IsMole(Plugin.Seat(rat)) ||
            !RatStatus.Free(rat) || rat.IsInCage() ||
            rat.TeleporterFadeProgress > .05f || rat.GetCurrentDeathZone())
            return false;
        return ControlMatches(rat, shell);
    }

    private static bool ControlMatches(RatController rat, bool shell)
    {
        bool dead = rat.RatStateVar.Value == RatController.RatState.Dead;
        if (dead ? !shell || rat.HeldObject : rat.IsStunnedOrDead())
            return false;
        ulong control = rat.ControllingClientIdVar.Value;
        if (GameManager.instance.InTestModeVar.Value && control == 1200)
            return true;
        if (dead)
            return control == RatStatus.Parked;
        // 在线名单只在房主端有效。客机从同步的控制权检查当前身体。
        return rat.IsServer ? Round.ControlledPlayer(rat.OwnerClientId) == rat :
            GameManager.instance.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat;
    }

    internal static bool HasTarget(RatController rat) => FindTarget(rat, preview: true);

    private static RatController FindTarget(RatController rat, bool preview)
    {
        if (!ReferenceEquals(Actor, null) || !rat || !rat.IsSpawned || !rat.CharacterController ||
            !CanPay(rat.HungerAmountVar.Value) || rat.HeldObject || !GameManager.instance)
            return null;

        var game = GameManager.instance;
        var origin = rat.CharacterController.transform.position;
        RatController nearest = null;
        IReadOnlyList<Interactable> actions = null;
        float best = RatStatus.Reach * RatStatus.Reach;
        foreach (var other in game.RatControllers)
        {
            if (!other || other == rat || !other.IsSpawned || !other.CharacterController ||
                (!game.InTestModeVar.Value && other.OwnerClientId == rat.OwnerClientId))
                continue;
            float distance = (other.CharacterController.transform.position - origin).sqrMagnitude;
            if (!(distance <= best) || (nearest && distance == best && other.NetworkObjectId > nearest.NetworkObjectId) ||
                !Available(other, true) || !RatStatus.CanDropForMove(other, preview) || !RatStatus.ClearPath(rat, other))
                continue;
            if (actions == null)
            {
                if (!Available(rat, false))
                    return null;
                // 提示只看已登记的读条。按键可能早于本帧 LateUpdate，房主再即时核对一次。
                actions = preview ? InteractionTimer.Active :
                    Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
                if (RatStatus.Interacting(rat, actions))
                    return null;
            }
            if (RatStatus.Interacting(other, actions))
                continue;
            if (preview)
                return other;
            nearest = other;
            best = distance;
        }
        return nearest;
    }

    public static bool TryStart(RatController rat)
    {
        if (!rat || !rat.IsServer)
            return false;
        var nearest = FindTarget(rat, preview: false);
        if (!nearest || !RatStatus.DropForMove(nearest))
            return false;

        rat.HungerAmountVar.Value -= Cost;
        _escape = default;
        Actor = rat;
        Shell = nearest;
        Shell.HeldByVar.OnValueChanged += Grabbed;
        Follow();
        return true;
    }

    private static bool HeldByCatcher(NetworkBehaviourReference holder) =>
        _catcher && _catcher.IsSpawned && Shell && Shell.IsSpawned &&
        holder.TryGet(out ChefController chef) && chef == _catcher && chef.HeldRat == Shell;

    // 原版先写鼠的 HeldBy，再写厨师的 HeldRat。若同帧雷击松手，第二次回调时厨师还没清空手中鼠。
    private static void Grabbed(NetworkBehaviourReference previous, NetworkBehaviourReference current)
    {
        // 先执行的持有回调可能已经换局。旧通知不能拆掉新一局的配对。
        if (!Plugin.Active || !Shell || !Shell.IsServer || !Shell.HeldByVar.Value.Equals(current))
            return;
        if (Caught)
        {
            _confirmed |= HeldByCatcher(previous);
            return;
        }
        if (!current.TryGet(out ChefController chef) || !chef)
            return;
        _catcher = chef;
        if (!chef.IsSpawned || !Shell.IsSpawned || !ControlMatches(Shell, true) ||
            !Available(Actor, false) || Actor.HungerAmountVar.Value <= 0f)
            return;
        if (!GameManager.instance.InTestModeVar.Value && (Round.ControlledPlayer(chef.OwnerClientId) != chef ||
            !Shell.NetworkManager.ConnectedClients.ContainsKey(Shell.OwnerClientId)))
            return;
        _escape = (Actor, Actor.NetworkObjectId, Actor.OwnerClientId,
            Actor.NetworkManager.ServerTime.Time + Balance.PuppetBoostSeconds);
    }

    internal static double BoostUntil(RatController rat) =>
        rat && rat == _escape.Rat && rat.IsSpawned && rat.NetworkObjectId == _escape.Body &&
        rat.OwnerClientId == _escape.Owner && rat.NetworkManager.ServerTime.Time < _escape.Until &&
        (!Caught || _confirmed || (Shell && HeldByCatcher(Shell.HeldByVar.Value))) &&
        !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        rat.HungerAmountVar.Value > 0f && RatStatus.CurrentBody(rat) ? _escape.Until : 0;

    // 自然饥饿仍由原版结算。只有房主追加消耗，客机从原版饱食条读取。
    public static bool Tick()
    {
        if (_escape.Until > 0 && BoostUntil(_escape.Rat) == 0)
            _escape = default;
        if (ReferenceEquals(Actor, null))
            return false;
        if (Caught)
            return Detach();
        if (!Available(Actor, false) || !Available(Shell, true))
            return Release();
        float left = Actor.HungerAmountVar.Value - Tuning.Current.PuppetDrainTenths / 1000f * Time.deltaTime;
        Actor.HungerAmountVar.Value = Mathf.Max(0f, left);
        return left <= 0f && Release();
    }

    public static bool Release()
    {
        _escape = default;
        return Detach();
    }

    private static bool Detach()
    {
        if (ReferenceEquals(Actor, null))
            return false;
        Shell.HeldByVar.OnValueChanged -= Grabbed;
        _catcher = null;
        _confirmed = false;
        Actor = Shell = null;
        PuppetLook.Reset();
        return true;
    }

    // 客机只从当前局次的房主帧恢复关系。晚于帧生成的身体会在下一帧补齐。
    public static void Receive(in Frame state)
    {
        var game = GameManager.instance;
        if (game && game.IsHost)
            return;
        if (!game || state.PuppetActor == state.PuppetShell)
        {
            Release();
            return;
        }
        if (Active && Actor.NetworkObjectId == state.PuppetActor && Shell.NetworkObjectId == state.PuppetShell)
            return;
        Release();
        RatController actor = null, shell = null;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !rat.IsSpawned)
                continue;
            if (rat.NetworkObjectId == state.PuppetActor)
                actor = rat;
            if (rat.NetworkObjectId == state.PuppetShell)
                shell = rat;
        }
        if (actor && shell)
        {
            Actor = actor;
            Shell = shell;
        }
    }

    public static void Follow()
    {
        if (!Active)
            return;
        Shell.CharacterController.transform.position = Actor.CharacterController.transform.position;
    }

    // 两个碰撞体都可能被准星选中。选中外层直接走原版，选中内层只转给外层自己的抓取器。
    // 这次原生调用仍须通过普通禁抓、空手、隐身和身体校验。失败时不能退而抓走内层。
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static bool TryCatch(RatPickupInteractable __instance, NetworkBehaviourReference rat,
        NetworkBehaviourReference chef, bool __runOriginal)
    {
        if (!__runOriginal || !__instance.IsServer || !IsActor(__instance.Rat))
            return __runOriginal;
        if (rat.TryGet(out RatController target) && target == Actor &&
            chef.TryGet(out ChefController cook) && cook && cook.IsSpawned && !cook.IsHoldingItem)
        {
            var pickup = Shell.GetComponentInChildren<RatPickupInteractable>();
            if (pickup && pickup.IsSpawned && pickup.Rat == Shell)
                pickup.PickUpRatServerRpc(new NetworkBehaviourReference(Shell), chef);
        }
        return false;
    }
}
