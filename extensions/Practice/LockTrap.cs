using System;
using HarmonyLib;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class LockTrap
{
    internal const float TripPoint = .25f;
    private static Mousetrap _mounted;
    internal static bool Mounted => Room.Current == Course.LockTrap && _mounted;
    internal static bool Armed => Mounted && !_mounted.HasTriggeredVar.Value;

    internal static bool CanMount => Room.Current == Course.LockTrap && !Mounted &&
        Exercises.PracticeTrap is { } trap && trap && trap.isActiveAndEnabled && trap.IsSpawned && trap.IsOwner &&
        !trap.HasTriggeredVar.Value && trap.Pickup.enabled && Exercises.Chef.CanControlCharacter() &&
        Exercises.Chef.HeldObject == trap.Pickup && trap.Pickup.HeldBy == Exercises.Chef &&
        !Exercises.Door.IsOpenVar.Value && !Exercises.Door.IsTimingVar.Value;

    internal static void Clear()
    {
        if (_mounted)
            _mounted.enabled = _mounted.Pickup.enabled = true;
        _mounted = null;
    }

    private static bool Ours(Placeable place) => Room.Current == Course.LockTrap &&
        Exercises.PracticeTrap && place == Exercises.PracticeTrap.Placeable;

    private static bool AtDoor(RatController rat) => rat && rat.IsSpawned && rat.CanControlCharacter() &&
        rat.RatStateVar.Value == RatController.RatState.Normal && !rat.IsHeldByChef && !rat.EnteredObject &&
        rat.PossibleInteractables.Contains(Exercises.Door) && Exercises.Door.CanBeInteractedBy(rat);

    private static bool CanDisarm(PlayerController player) => Armed && !Exercises.Door.IsTimingVar.Value &&
        player is RatController rat && AtDoor(rat);

    [HarmonyPostfix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(Placeable), nameof(Placeable.CanBeInteractedBy))]
    private static void Offer(Placeable __instance, PlayerController po, ref bool __result)
    {
        if (!Ours(__instance))
            return;
        if (Mounted)
            __result = CanDisarm(po);
        else if (po == Exercises.Chef && LockTrapAnchor.TryAim(Exercises.Chef, out _))
            __result = CanMount;
    }

    // 原生选中的是门，夹子本身可以在鼠够不到的门框上。两项操作仍走原版按键和键帽。
    [HarmonyPrefix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(PlayerController), "PerformInteractions")]
    private static void Choices(PlayerController __instance)
    {
        if (!Mounted)
            return;
        var choices = __instance.PossibleInteractables;
        // 抱鼠的厨师还可能由地夹规则补入复位候选。
        if (__instance is ChefController)
            choices.Remove(_mounted.Placeable);
        else if (CanDisarm(__instance) && !choices.Exists(action => action.InteractionKey == InteractionKey.RightMouseButton))
            choices.Add(_mounted.Placeable);
    }

    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(Placeable), nameof(Placeable.GetText))]
    private static void Caption(Placeable __instance, PlayerController po, ref string __result)
    {
        if (!Ours(__instance))
            return;
        if (Mounted && po is RatController)
            __result = Room.Lessons["locktrap.disarm"];
        else if (po == Exercises.Chef && CanMount && LockTrapAnchor.TryAim(Exercises.Chef, out _))
            __result = Room.Lessons["locktrap.mount"];
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Placeable), nameof(Placeable.CompleteInstantInteraction))]
    private static bool Place(Placeable __instance, PlayerController po)
    {
        if (!Ours(__instance))
            return true;
        if (Mounted)
        {
            if (CanDisarm(po))
                Snap(_mounted);
            return false;
        }
        if (po != Exercises.Chef || !LockTrapAnchor.TryAim(Exercises.Chef, out var pose))
            return true;
        if (!CanMount)
            return false;

        var trap = Exercises.PracticeTrap;
        trap.Pickup.Drop(po);
        if (trap.Pickup.HeldBy || po.HeldObject || !trap.IsOwner)
            return false;
        trap.PlacedBy = po;
        trap.enabled = trap.Pickup.enabled = false;
        _mounted = trap;
        __instance.SetPositionAndRotationServerRpc(pose.position, pose.rotation);
        return false;
    }

    // 装门后停止地面检测。只有拆夹和撬锁能推进原夹一次，合拢、声音、警报、眩晕和计分全部沿用原版。
    private static readonly Action<Mousetrap> Snap =
        (Action<Mousetrap>)AccessTools.Method(typeof(Mousetrap), "Update").CreateDelegate(typeof(Action<Mousetrap>));

    [HarmonyPostfix, HarmonyPatch(typeof(Mousetrap), "IsHittingAnything")]
    private static void Contact(Mousetrap __instance, ref RatController rc, ref bool __result)
    {
        if (!Armed || __instance != _mounted)
            return;
        rc = Exercises.Door.IsTimingVar.Value ? Exercises.Door.InteractingPlayer as RatController : null;
        __result = true;
    }

    private static void CheckProgress(CageDoorInteractable door)
    {
        if (!door.IsTimingVar.Value || !(door.FillAmountVar.Value >= TripPoint))
            return;
        if (door.InteractingPlayer is RatController rat && AtDoor(rat))
            Snap(_mounted);
        door.IsTimingVar.Value = false;
        door.FillAmountVar.Value = 0;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static void AfterProgress(Interactable __instance)
    {
        if (__instance is CageDoorInteractable door && Armed && door == Exercises.Door)
            CheckProgress(door);
    }

    // 同帧从阈值前直接读满时，原版在 LateUpdate 返回前就会开门和记分。
    [HarmonyPrefix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.CompleteStatusInteraction))]
    private static bool BeforeOpen(CageDoorInteractable __instance)
    {
        if (!Armed || __instance != Exercises.Door)
            return true;
        CheckProgress(__instance);
        return false;
    }
}
