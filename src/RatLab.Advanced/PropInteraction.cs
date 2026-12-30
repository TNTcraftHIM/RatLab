using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class PropInteraction
{
    private static (int Frame, int Actor) _changed;

    // 原版在同一次 Update 里先读 F 再读交互键。脱下当帧也不重新捡起刚放下的道具。
    internal static void Changed(RatController actor)
    {
        if (!actor || !actor.IsSpawned)
            return;
        _changed = (Time.frameCount, actor.GetInstanceID());
        actor.PossibleInteractables.Clear();
        if (actor.IsOwner && actor.IsEmoting)
            actor.EmoteIndexVar.Value = -1;
    }

    internal static bool Blocked(PlayerController player) => player is RatController rat &&
        (RatStatus.Restrained(rat) || Puppet.IsPropActor(rat) ||
        (_changed.Frame == Time.frameCount && _changed.Actor == rat.GetInstanceID()));

    // 直接启动也得遵守同一限制。StopInteract 始终交给原版收尾。
    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.StartInteract))]
    private static bool Start(PlayerController po) => !Blocked(po);

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool Pickup(PickUpInteractable __instance, NetworkBehaviourReference player, ulong clientId) =>
        PropPickup.AllowsPickup(__instance, player, clientId);

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.DropServerRpc))]
    private static bool Drop(PickUpInteractable __instance, NetworkBehaviourReference player) =>
        PropPickup.AllowsDrop(__instance, player);

    // 原版投掷在放下之后单独给刚体写速度，即使放下已被拒绝也会继续。
    [HarmonyPrefix, HarmonyPatch(typeof(Throwable), nameof(Throwable.ThrowObjectServerRpc))]
    private static bool Throw(Throwable __instance) => !Puppet.Prop || __instance.gameObject != Puppet.Prop.gameObject;

    // 装填会在放下子弹后直接销毁它。披着枪或子弹时都不能完成先前发出的装填。
    [HarmonyPrefix, HarmonyPatch(typeof(ReloadGunInteractable), nameof(ReloadGunInteractable.LoadGunServerRpc))]
    private static bool Reload(ReloadGunInteractable __instance, NetworkBehaviourReference bulletReference) =>
        !Puppet.Prop || (__instance.gameObject != Puppet.Prop.gameObject &&
            (!bulletReference.TryGet(out PickUpInteractable bullet) || bullet != Puppet.Prop));

    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), "UpdateEmoteMenu")]
    private static void Emote(ref PlayerController localPlayer)
    {
        if (Blocked(localPlayer))
            localPlayer = null;
    }
}
