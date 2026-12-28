using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Practice;

// 只随专用练习参数注册。原版咖啡机仍是原任务唯一的完成对象。
[HarmonyPatch]
internal static class CoffeeReturnLesson
{
    internal static readonly bool Requested = !CandleLesson.Requested && (Room.HasArg("-ratlab-verify")
        ? Room.HasArg("-ratlab-coffee-return-check") : Room.HasArg("-ratlab-coffee-return"));
    internal static CoffeeMachineInteractable Machine { get; private set; }
    internal static RatPoison Bottle { get; private set; }
    internal static PickUpInteractable Pill { get; private set; }
    internal static Mousetrap Trap { get; private set; }
    internal static bool ServedBottle { get; private set; }
    private static Pose _home, _rack;
    private static RatController Rat => Exercises.Mice[0];
    private static bool Zh => TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)";
    private static bool Local => Requested && Room.Enabled && Round.Active &&
        GameManager.instance.CurrentLevel.Id == LevelId.Restaurant &&
        GameManager.instance.NetworkManagerReal.NetworkConfig.NetworkTransport is LocalOnly;
    internal static bool Active => Local && Machine && Machine.IsSpawned;
    internal static string Pour => Zh ? "倒入鼠药，留下空瓶" : "Pour into the coffee maker and keep the bottle";
    internal static string Wrong => Zh ? "喝错了！按 R 重练，稍后自动重来" : "You drank it! Press R or wait for a retry.";
    internal static string Drink => Zh ? "喝下鼠药（会中毒）" : "Drink rat poison (harmful)";
    internal static string CoffeeTitle(string user) => Zh ? $"{user}把鼠药倒进了咖啡机！" : $"{user} put rat poison in the coffee maker!";

    [HarmonyPrepare]
    private static bool Prepare() => Requested;

    internal static bool Begin()
    {
        if (!Local)
            return false;
        Room.Select(Course.Sprint);
        var game = GameManager.instance;
        Machine = Object.FindAnyObjectByType<CoffeeMachineInteractable>();
        if (!Pill)
        {
            var marker = Object.FindAnyObjectByType<SleepingPill>(FindObjectsInactive.Include);
            Pill = marker ? marker.GetComponent<PickUpInteractable>() : null;
        }
        if (!Bottle || !Bottle.IsSpawned)
        {
            Bottle = Object.FindObjectsByType<RatPoison>(FindObjectsSortMode.None)
                .FirstOrDefault(p => p.IsSpawned && p.IsOwner && p.HoldableByRat && !p.HeldBy && p.UsesLeftVar.Value == 1);
            if (Bottle)
                _home = new Pose(Bottle.transform.position, Bottle.transform.rotation);
        }
        if (!Active || !Bottle || !Pill || !Machine.transform.Find("PillCollider"))
            return false;
        if (!Pill.IsSpawned)
        {
            // 原版吃掉药片使用 Despawn(false)，复用同一物体，练习重开不复制场景药片。
            Pill.gameObject.SetActive(true);
            Pill.NetworkObject.Spawn(destroyWithScene: true);
            if (!Pill.IsSpawned)
                return false;
            if (Pill.HeldBy == Rat)
                Pill.Drop(Rat);
        }
        if (Trap && Trap.IsSpawned && !Trap.Pickup.HeldBy)
        {
            Trap.Placeable.SetPositionAndRotationServerRpc(_rack.position, _rack.rotation);
            if (Trap.HasTriggeredVar.Value)
            {
                Trap.HasTriggeredVar.Value = false;
                Trap.ResetTrapClientRpc();
            }
        }
        Trap = null;
        ReturnLoose(Pill, new Pose(Restaurant.Place(22), Quaternion.identity));
        ReturnLoose(Bottle, _home);
        Bottle.UsesLeftVar.Value = 1;
        Machine.IsCompletedVar.Value = false;
        Machine.CompletedBy = null;
        ServedBottle = false;
        RoomChecks.EnableCoffeeScoring();
        game.InTestModeVar.Value = false;
        Plugin.GoalLockSeconds = 0;
        game.GoalCountVar.Value = game.RestaurantRatingVar.Value = 3;
        game.ChosenGoals.Clear();
        foreach (var id in new[] { GameGoal.SleepingPill, GameGoal.RingBell, GameGoal.HackComputer, GameGoal.PrankCall })
            game.ChosenGoals.Add((int)id);
        game.LevelStartClientRpc();
        return Equip(Bottle);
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

    internal static void Input(InputController input)
    {
        if (input.GetKeyDown(UnityEngine.InputSystem.Key.R) || (Active && Rat.IsPoisoned && Rat.PoisonTimer >= .5f))
        {
            if (!Begin())
                Room.Toast(Zh ? "练习物件不足，按 R 重试" : "Missing practice items. Press R to retry.");
            return;
        }
        if (!Active)
            return;
        if (input.GetKeyDown(UnityEngine.InputSystem.Key.T))
        {
            if (Machine.IsCompleted)
                Room.Toast(Zh ? "这杯已交，按 R 重练" : "Already served. Press R to retry.");
            else
                Equip(Rat.HeldObject == Bottle ? Pill : Bottle);
        }
        else if (input.GetKeyDown(UnityEngine.InputSystem.Key.G) && !DropAtTrap())
            Room.Toast(Zh ? "交完咖啡，拿着空瓶再试" : "Serve the coffee first and hold the empty bottle.");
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
        NativeHud.Say(next == Pill
            ? (Zh ? "瞄准咖啡机再交    T 换鼠药    R 重练" : "Aim at the coffee maker    T switch to bottle    R retry")
            : (Zh ? "瞄准咖啡机再交    T 换安眠药    R 重练" : "Aim at the coffee maker    T switch to pill    R retry"), 4);
        return true;
    }

    // 由原生夹口自己接收已松手的空瓶。不赋值 HasTriggeredVar，不写鼠夹分或假警报。
    internal static bool DropAtTrap()
    {
        if (!Active || !ServedBottle || !Machine.IsCompleted || !Bottle || Bottle.UsesLeftVar.Value != 0 ||
            Rat.HeldObject != Bottle || Bottle.HeldBy != Rat || Rat.IsStunnedOrDead() || Rat.IsHeldByChef)
            return false;
        var trap = Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None)
            .FirstOrDefault(t => t.IsSpawned && t.IsOwner && t.Pickup && !t.Pickup.HeldBy && t.Placeable &&
                !t.HasTriggeredVar.Value && t.CheckCollider && t.CheckCollider.enabled);
        if (!trap)
            return false;
        Trap = trap;
        _rack = new Pose(trap.transform.position, trap.transform.rotation);
        var spot = new Vector3(-1.5f, .003f, -10.50f);
        trap.Placeable.SetPositionAndRotationServerRpc(spot, Quaternion.identity);
        Physics.SyncTransforms();
        var target = trap.CheckCollider.bounds.center + Vector3.up * .22f;
        var face = Quaternion.LookRotation(new Vector3(0, -.7f, -1));
        var ratPoint = target + new Vector3(0, .05f, .23f);
        Rat.TeleportTo(ratPoint, face);
        Physics.SyncTransforms();
        var shape = Bottle.GetComponentsInChildren<Collider>().First(c => !c.isTrigger && c.attachedRigidbody);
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
            NativeHud.Say(Zh ? "拿着空瓶按 G 试鼠夹    R 重练" : "Hold the empty bottle and press G to try a trap    R retry", 4);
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
            __result = Bottle.HeldBy == Rat ? (Zh ? "放下空瓶" : "Drop empty bottle") :
                (Zh ? "捡起空瓶" : "Pick up empty bottle");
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
        __result = "• " + (Zh ? "把安眠药或一整瓶鼠药放进咖啡机" : "Put a pill or a full poison bottle in the coffee maker");
        if (preferShort && !Machine.IsCompleted)
            __result += Zh ? "  ·  T 换物" : "  ·  T switch";
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(TaskBook), "Message")]
    private static void Message(string term, LocParam[] args, ref string __result)
    {
        if (Active && ServedBottle && term.Equals("gamegoal_SleepingPill_completed", System.StringComparison.OrdinalIgnoreCase))
            __result = CoffeeTitle(args[0].Value);
    }
}
