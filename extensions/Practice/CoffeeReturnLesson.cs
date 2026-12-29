using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 只在本地咖啡课改变交互。原版咖啡机仍是原任务唯一的完成对象。
[HarmonyPatch]
internal static class CoffeeReturnLesson
{
    internal static CoffeeMachineInteractable Machine { get; private set; }
    internal static RatPoison Bottle { get; private set; }
    internal static PickUpInteractable Pill { get; private set; }
    internal static Mousetrap Trap { get; private set; }
    internal static bool ServedBottle { get; private set; }
    private static Pose _home, _rack;
    private static PlayerController _trapHolder, _trapPlacer;
    private static System.Action _restore;
    private static RatController Rat => Exercises.Mice[0];
    private static bool Local => Room.LocalLesson(TaskLesson.CoffeeReturn);
    internal static bool Active => Local && Machine && Machine.IsSpawned;
    internal static string Pour => Room.Lessons["coffee.pour"];
    internal static string Wrong => Room.Lessons["coffee.wrong"];
    internal static string Drink => Room.Lessons["coffee.drink"];
    internal static string CoffeeTitle(string user) => Room.Lessons.Format("coffee.done", user);

    [HarmonyPrepare]
    private static bool Prepare() => Room.LegacyChecks && Room.Lesson == TaskLesson.CoffeeReturn;

    internal static bool Begin()
    {
        if (!Local)
            return false;
        if (Room.LegacyChecks)
            Room.Select(Course.Sprint);
        Machine = Object.FindAnyObjectByType<CoffeeMachineInteractable>();
        if (!Pill)
        {
            var marker = Object.FindAnyObjectByType<SleepingPill>(FindObjectsInactive.Include);
            Pill = marker ? marker.GetComponent<PickUpInteractable>() : null;
        }
        if (!Bottle || !Bottle.IsSpawned)
        {
            Bottle = Object.FindObjectsByType<RatPoison>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned && p.IsOwner && p.HoldableByRat && !p.HeldBy &&
                    (p.UsesLeftVar.Value == 1 || (!Room.LegacyChecks && p.UsesLeftVar.Value == 0)))
                .OrderByDescending(p => p.UsesLeftVar.Value).ThenBy(p => p.NetworkObjectId).FirstOrDefault();
            if (Bottle)
                _home = new Pose(Bottle.transform.position, Bottle.transform.rotation);
        }
        if (!Active || !Bottle || !Pill || !Machine.transform.Find("PillCollider"))
            return false;
        if (!Room.LegacyChecks)
        {
            var before = (Machine.IsCompleted, Machine.CompletedBy);
            var bottle = (Bottle.UsesLeftVar.Value, Bottle.LastHeldBy);
            var pill = (Pill.IsSpawned, Pill.LastHeldBy, Home: new Pose(Pill.transform.position, Pill.transform.rotation));
            _restore = () =>
            {
                if (Machine && Machine.IsSpawned)
                    (Machine.IsCompletedVar.Value, Machine.CompletedBy) = before;
                if (Bottle && Bottle.IsSpawned)
                {
                    Release(Bottle);
                    ReturnLoose(Bottle, _home);
                    (Bottle.UsesLeftVar.Value, Bottle.LastHeldBy) = bottle;
                }
                if (!Pill || (pill.IsSpawned && !SpawnPill()))
                    return;
                Pill.LastHeldBy = pill.LastHeldBy;
                if (Pill.IsSpawned)
                {
                    Release(Pill);
                    ReturnLoose(Pill, pill.Home);
                    if (!pill.IsSpawned)
                        Pill.NetworkObject.Despawn(destroy: false);
                }
            };
        }
        if (!SpawnPill())
            return false;
        RestoreTrap();
        ReturnLoose(Pill, new Pose(Restaurant.Place(22), Quaternion.identity));
        ReturnLoose(Bottle, _home);
        Bottle.UsesLeftVar.Value = 1;
        Machine.IsCompletedVar.Value = false;
        Machine.CompletedBy = null;
        ServedBottle = false;
        RoomChecks.StartGoals(GameGoal.SleepingPill);
        return Equip(Bottle);
    }

    // 原版吃掉药片使用 Despawn(false)。重练和离课都只复用原件。
    private static bool SpawnPill()
    {
        if (!Pill.IsSpawned)
        {
            Pill.gameObject.SetActive(true);
            Pill.NetworkObject.Spawn(destroyWithScene: true);
            if (!Pill.IsSpawned)
                return false;
            Release(Pill);
        }
        return true;
    }

    private static void Release(PickUpInteractable item)
    {
        var holder = item.HeldBy;
        if (!holder)
            return;
        // 已交付的药片重新生成后可能仍指向原持有人，不能清掉他后来拿的东西。
        if (!holder.HeldObject || holder.HeldObject == item)
            item.Drop(holder);
        else
            item.HeldBy = null;
    }

    private static void RestoreTrap()
    {
        if (Trap && Trap.IsSpawned)
        {
            Release(Trap.Pickup);
            Trap.Placeable.SetPositionAndRotationServerRpc(_rack.position, _rack.rotation);
            Trap.Pickup.LastHeldBy = _trapHolder;
            Trap.PlacedBy = _trapPlacer;
            if (Trap.HasTriggeredVar.Value)
            {
                Trap.HasTriggeredVar.Value = false;
                Trap.ResetTrapClientRpc();
            }
        }
        Trap = null;
        _trapHolder = _trapPlacer = null;
    }

    internal static void End(bool restore)
    {
        try
        {
            if (restore)
            {
                RestoreTrap();
                _restore?.Invoke();
            }
        }
        finally
        {
            _restore = null;
            Machine = null;
            Bottle = null;
            Pill = null;
            Trap = null;
            _trapHolder = _trapPlacer = null;
            ServedBottle = false;
        }
    }

    private static void ReturnLoose(PickUpInteractable item, Pose home)
    {
        if (!item || !item.IsSpawned || !item.IsOwner || item.HeldBy ||
            !item.TryGetComponent<NetworkTransform>(out var sync) || !sync.CanCommitToTransform ||
            !item.TryGetComponent<Rigidbody>(out var body))
            return;
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = home.position;
        body.rotation = home.rotation;
        sync.Teleport(home.position, home.rotation, item.transform.localScale);
    }

    internal static void Assist(Key key)
    {
        if (!Active)
            return;
        if (key == Key.T)
        {
            if (Machine.IsCompleted)
                Room.Toast(Room.Lessons["coffee.served"]);
            else
                Equip(Rat.HeldObject == Bottle ? Pill : Bottle);
        }
        else if (key == Key.G && !DropAtTrap())
            Room.Toast(Room.Lessons["coffee.need-bottle"]);
    }

    internal static bool Equip(PickUpInteractable next)
    {
        if (!Active || !next || !next.IsSpawned || next.HeldBy || !Rat.IsControlled || Rat.IsPoisoned ||
            Rat.IsStunnedOrDead() || Rat.IsHeldByChef || Rat.EnteredObject || Machine.IsCompleted)
            return false;
        var old = Rat.HeldObject;
        if (old)
        {
            old.Drop(Rat);
            if (old == Bottle)
                ReturnLoose(old, _home);
            else if (old == Pill)
                ReturnLoose(old, new Pose(Restaurant.Place(22), Quaternion.identity));
        }
        if (Rat.HeldObject || !next.CanBeInteractedBy(Rat))
            return false;
        next.StartInteract(Rat);
        if (Rat.HeldObject != next || next.HeldBy != Rat)
            return false;
        LayoutDrills.TryFocus(Rat, 19);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        NativeHud.Say(Room.Lessons[next == Pill ? "coffee.to-bottle" : "coffee.to-pill"], 4);
        return true;
    }

    // 由原生夹口自己接收已松手的空瓶。不赋值 HasTriggeredVar，不写鼠夹分或假警报。
    internal static bool DropAtTrap()
    {
        if (!Active || !ServedBottle || !Machine.IsCompleted || !Bottle || Bottle.UsesLeftVar.Value != 0 ||
            Rat.HeldObject != Bottle || Bottle.HeldBy != Rat || Rat.IsStunnedOrDead() || Rat.IsHeldByChef)
            return false;
        var shape = Bottle.GetComponentsInChildren<Collider>().FirstOrDefault(c => !c.isTrigger && c.attachedRigidbody);
        if (!shape)
            return false;
        RestoreTrap();
        var trap = Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None)
            .FirstOrDefault(t => t.IsSpawned && t.IsOwner && t.Pickup && !t.Pickup.HeldBy && t.Placeable &&
                !t.HasTriggeredVar.Value && t.CheckCollider && t.CheckCollider.enabled);
        if (!trap)
            return false;
        Trap = trap;
        _rack = new Pose(trap.transform.position, trap.transform.rotation);
        _trapHolder = trap.Pickup.LastHeldBy;
        _trapPlacer = trap.PlacedBy;
        var spot = new Vector3(-1.5f, .003f, -10.50f);
        trap.Placeable.SetPositionAndRotationServerRpc(spot, Quaternion.identity);
        Physics.SyncTransforms();
        var target = trap.CheckCollider.bounds.center + Vector3.up * .22f;
        var face = Quaternion.LookRotation(new Vector3(0, -.7f, -1));
        var ratPoint = target + new Vector3(0, .05f, .23f);
        Rat.TeleportTo(ratPoint, face);
        Physics.SyncTransforms();
        Rat.TeleportTo(ratPoint + target - shape.bounds.center, face);
        Physics.SyncTransforms();
        Bottle.Drop(Rat);
        var watch = spot + new Vector3(0, .125f, .65f);
        Rat.TeleportTo(watch, Quaternion.LookRotation(trap.CheckCollider.bounds.center - watch));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        NativeHud.Say(string.Empty, 0);
        return !Bottle.HeldBy && !Rat.HeldObject;
    }

    private static bool Valid(PlayerController actor) => Active && actor == Rat && Rat.IsControlled &&
        RatStatus.CanLocate(Rat) && !Rat.IsPoisoned && !Machine.IsCompleted && ServiceTask.Revealed(GameGoal.SleepingPill);
    private static bool Full => Bottle && Bottle.IsSpawned && Bottle.UsesLeftVar.Value == 1 &&
        Rat.HeldObject == Bottle && Bottle.HeldBy == Rat && Bottle.OwnerClientId == Rat.OwnerClientId;

    [HarmonyPostfix, HarmonyPatch(typeof(CoffeeMachineInteractable), nameof(CoffeeMachineInteractable.CanBeInteractedBy))]
    private static void Offer(CoffeeMachineInteractable __instance, PlayerController po, ref bool __result)
    {
        if (Active && __instance == Machine)
            __result = Valid(po) && (Full || (__result && Rat.HeldObject == Pill && Pill.HeldBy == Rat));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CoffeeMachineInteractable), nameof(CoffeeMachineInteractable.GetText))]
    private static void Label(CoffeeMachineInteractable __instance, PlayerController po, ref string __result)
    {
        if (__instance == Machine && Valid(po) && Full)
            __result = Pour;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CoffeeMachineInteractable), nameof(CoffeeMachineInteractable.CompleteInstantInteraction))]
    private static bool Serve(CoffeeMachineInteractable __instance, PlayerController po)
    {
        if (!Active || __instance != Machine)
            return true;
        if (!Valid(po) || GoalLock.Until > 0 || !Rat.PossibleInteractables.Contains(Machine))
            return false;
        if (Rat.HeldObject == Pill && Pill && Pill.IsSpawned && Pill.HeldBy == Rat && Pill.ItemId == "pill")
            return true;
        if (!Full)
            return false;
        Machine.AddPillServerRpc(new NetworkBehaviourReference(Rat));
        if (Machine.IsCompleted && Machine.CompletedBy == Rat)
        {
            ServedBottle = true;
            Bottle.UsesLeftVar.Value = 0;
            NativeHud.Say(Room.Lessons["coffee.trap"], 4);
        }
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(DrinkRatPoisonInteractable), nameof(DrinkRatPoisonInteractable.GetText))]
    private static void DrinkText(PlayerController po, ref string __result)
    {
        if (Active && po == Rat && Full)
            __result = Drink;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.GetText))]
    private static void Empty(PickUpInteractable __instance, PlayerController po, ref string __result)
    {
        if (Active && po == Rat && __instance == Bottle && Bottle.UsesLeftVar.Value == 0)
            __result = Room.Lessons[Bottle.HeldBy == Rat ? "coffee.drop" : "coffee.pick"];
    }

    [HarmonyPostfix, HarmonyPatch(typeof(DrinkRatPoisonInteractable), nameof(DrinkRatPoisonInteractable.CompleteInstantInteraction))]
    private static void Drank(PlayerController po)
    {
        if (Active && po == Rat && Rat.IsPoisoned)
            NativeHud.Say(Wrong, 5);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static bool Plan(GameGoal goal, bool preferShort, ref string __result)
    {
        if (!Active || goal != GameGoal.SleepingPill)
            return true;
        __result = "• " + Room.Lessons["coffee.plan"];
        if (preferShort && !Machine.IsCompleted)
            __result += "  ·  " + Room.Lessons["coffee.switch"];
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(TaskBook), "Message")]
    private static void Message(string term, LocParam[] args, ref string __result)
    {
        if (Active && ServedBottle && term.Equals("gamegoal_SleepingPill_completed", System.StringComparison.OrdinalIgnoreCase))
            __result = CoffeeTitle(args[0].Value);
    }
}
