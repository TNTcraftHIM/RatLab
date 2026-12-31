using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static Mousetrap PracticeTrap { get; private set; }
    internal static Pose? TrapRack { get; private set; }
    private static PlayerController _lastHolder, _lastPlacer;
    private static float _helpAimUntil;
    // 药夹的毒发时间。正式对局由房主设置，练习房用同一个初值，自检时改短。
    internal static int PoisonSeconds { get; set; } = PoisonClock.DefaultSeconds;
    internal static RatPoison TrapBottle { get; private set; }

    private static void PrepareTraps()
    {
        // 夹子正前方留给老鼠，其他陪练站在厨师两侧。
        var cook = Floor(_center + Vector3.left * 1.35f);
        // 夹口中心也要落在原版抓取距离内，不能只够到碰撞体的边缘。
        var goal = Floor(cook + Vector3.right * .94f + Vector3.back * .22f);
        FaceChef(cook, goal);
        FaceRat(Rat, Floor(_center + Vector3.right * 1.4f + Vector3.back * .66f), goal);
        for (int i = 1; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(cook + Vector3.forward * (i == 1 ? -.95f : .45f * i)), goal);
        GiveTrap();
        // 药瓶放在厨师右前方的地上，离夹子的落点半步远。布好夹再捡起来抹药。
        if (PracticeTrap && PrefabManager.instance.PoisonBottlePrefab.TryGetComponent<RatPoison>(out var bottle))
        {
            TrapBottle = Object.Instantiate(bottle, cook + Vector3.right * .6f + Vector3.forward * .4f + Vector3.up * .14f,
                Quaternion.identity);
            TrapBottle.NetworkObject.Spawn(destroyWithScene: true);
        }
    }

    private static void GiveTrap()
    {
        // ShockTrapPrefab 是另一种机关。优先生成已注册的原版 Mousetrap，只有场景物件时借一只空夹。
        var prefab = _game.NetworkManager.NetworkConfig.Prefabs.Prefabs.FirstOrDefault(
            entry => entry.Prefab && entry.Prefab.GetComponent<Mousetrap>());
        if (prefab != null)
        {
            PracticeTrap = Object.Instantiate(prefab.Prefab, Chef.GetItemPosition(), Quaternion.identity).GetComponent<Mousetrap>();
            PracticeTrap.NetworkObject.Spawn(destroyWithScene: true);
        }
        else
        {
            PracticeTrap = Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None)
                .FirstOrDefault(t => t.IsSpawned && t.IsOwner && !t.HasTriggeredVar.Value && !t.Pickup.HeldBy &&
                    t.Pickup.CanBeInteractedBy(Chef));
            if (!PracticeTrap)
                return;
            TrapRack = new Pose(PracticeTrap.transform.position, PracticeTrap.transform.rotation);
            _lastHolder = PracticeTrap.Pickup.LastHeldBy;
            _lastPlacer = PracticeTrap.PlacedBy;
        }
        PracticeTrap.Pickup.StartInteract(Chef);
    }

    private static void ClearTraps()
    {
        CaughtTrap.Clear();
        _helpAimUntil = 0;
        var bottle = TrapBottle;
        TrapBottle = null;
        if (bottle && bottle.IsSpawned)
        {
            if (bottle.HeldBy)
                bottle.Drop(bottle.HeldBy);
            foreach (var actor in _game.AllPlayerControllers)
                if (actor && actor.IsSpawned)
                {
                    actor.PossibleInteractables.Remove(bottle);
                    actor.LastInteractedInteractables.Remove(bottle);
                }
            bottle.NetworkObject.Despawn();
        }
        var trap = PracticeTrap;
        PracticeTrap = null;
        if (trap && trap.IsSpawned)
        {
            // 借来的原件要干净地还回去：抹到一半的读条和已经抹上的药都撤掉。
            if (trap.Placeable.IsTimingVar.Value)
                trap.Placeable.StopTimedInteractionServerRpc();
            TrapCoat.Use(trap);
            if (trap.Pickup.HeldBy)
                trap.Pickup.Drop(trap.Pickup.HeldBy);
            if (TrapRack is Pose rack)
            {
                // 只在离开练习时恢复借来的未触发原件。课内的复位全部由玩家按放置键完成。
                trap.Placeable.SetPositionAndRotationServerRpc(rack.position, rack.rotation);
                trap.Pickup.LastHeldBy = _lastHolder;
                trap.PlacedBy = _lastPlacer;
                if (trap.HasTriggeredVar.Value)
                {
                    trap.HasTriggeredVar.Value = false;
                    trap.ResetTrapClientRpc();
                }
            }
            else
            {
                // 同帧换课后，原版交互栏可能早于下一次准星扫描读取上一把临时鼠夹。
                foreach (var actor in _game.AllPlayerControllers)
                {
                    if (!actor || !actor.IsSpawned)
                        continue;
                    actor.PossibleInteractables.Remove(trap.Placeable);
                    actor.PossibleInteractables.Remove(trap.Pickup);
                    actor.LastInteractedInteractables.Remove(trap.Placeable);
                    actor.LastInteractedInteractables.Remove(trap.Pickup);
                }
                trap.NetworkObject.Despawn();
            }
        }
        TrapRack = null;
        _lastHolder = _lastPlacer = null;
    }

    // 切回厨师后，原来的鼠收不到松键，不能让它继续读条。
    private static void StopOpening()
    {
        if (!RatLab.API.Round.Active || !Cage || !Door || !Door.IsSpawned || !Rat || !Rat.IsSpawned)
            return;
        if (Door.IsTimingVar.Value && Door.InteractingPlayer == Rat)
            Door.StopInteract(Rat);
        Rat.LastInteractedInteractables.Remove(Door);
    }

    internal static void LockTrapT()
    {
        StopOpening();
        SwitchSide();
        Room.Refresh();
    }

    internal static void EndLockTrap()
    {
        StopOpening();
        LockTrap.Clear();
    }

    internal static void TrapG()
    {
        var trap = PracticeTrap;
        // 手里拿着这一课的药瓶不碍事。把瓶子扔到夹口上反而会把刚抹好药的夹子压弹。
        if (!trap || !Chef.IsControlled || (Chef.IsHoldingItem && Chef.HeldObject != TrapBottle) || trap.Pickup.HeldBy ||
            trap.HasTriggeredVar.Value ||
            Rat.IsStunnedOrDead() || Rat.IsHeldByChef || Rat.EnteredObject)
            return;
        // 把陪练放到夹口正上方。落地、触发判定、警报和眩晕仍由原版逐帧执行。
        var box = trap.CheckCollider.bounds;
        var spot = box.center;
        spot.y = box.max.y + .02f + Rat.CharacterController.transform.position.y - Rat.CharacterController.bounds.min.y;
        FaceRat(Rat, spot, spot + Vector3.right);
        Physics.SyncTransforms();
        BeginAim(box.center);
    }

    // 队友也能自己踩夹，挣脱后仍能由另一只鼠治疗。
    private static RatController TrapPatient => CaughtTrap.Target ? CaughtTrap.Target :
        TrapSnare.Remaining(Mice[1]) > 0 && TrapSnare.Remaining(Rat) <= 0 ? Mice[1] : Rat;

    private static void StopHelping()
    {
        if (_game.GetControlledPlayerController() is not RatController helper)
            return;
        if (helper.GetCurrentInteractable() is RatReviveInteractable help)
            help.StopInteract(helper);
        // 扶起刚完成就切人，原操作者也收不到下一帧的松键。
        helper.LastInteractedInteractables.RemoveAll(action => action is RatReviveInteractable);
    }

    private static bool HoldingRescue(RatController patient)
    {
        // 起身弹跳可能短暂离开准星，原版会移除旧交互。重新瞄准时若仍按着，提示先松手。
        var input = InputController.instance;
        if (!input || !input.PlayerInput || !input.PlayerInput.actions["Interact_Use"].IsPressed())
            return false;
        var helper = Rat.IsControlled ? Rat : Mice[1];
        foreach (var action in helper.PossibleInteractables)
            if (action is RatReviveInteractable && action && !action.IsTimingVar.Value &&
                action.GetComponentInParent<RatController>() == patient)
                return true;
        return false;
    }

    internal static void TrapT()
    {
        if (!PracticeTrap)
            return;
        var helper = Mice[1];
        PlayerController next = Chef.IsControlled ? Rat : Rat.IsControlled ? helper : Chef;
        StopHelping();
        SelfCare.Cancel();
        CaughtTrap.Hide();
        _aimUntil = _helpAimUntil = 0;
        // 单人换角色共用同一张原生画布，避免把厨师刚收到的匿名警报带到鼠的视角。
        if (Chef.IsControlled && PracticeTrap.HasTriggeredVar.Value)
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            foreach (var pin in screen.AlertMessageParent.GetComponentsInChildren<AlertMessageElement>())
                if (string.IsNullOrEmpty(pin.Id) && Vector3.Distance(pin.WorldPos, PracticeTrap.transform.position) < .12f)
                {
                    pin.gameObject.SetActive(false);
                    Object.Destroy(pin.gameObject);
                }
        }
        Chef.ControllingClientIdVar.Value = Rat.ControllingClientIdVar.Value =
            helper.ControllingClientIdVar.Value = RatStatus.Parked;
        next.ControllingClientIdVar.Value = _game.NetworkManagerReal.LocalClientId;
        var patient = TrapPatient;
        if (next is RatController rescuer && rescuer != patient && !patient.IsHeldByChef &&
            !rescuer.IsHeldByChef && !rescuer.IsStunnedOrDead())
        {
            var goal = patient.CharacterController.bounds.center;
            // 按原版使用距离站到队友面前，给双方碰撞体留出空隙。
            FaceRat(rescuer, Floor(goal + Vector3.forward * (rescuer.MaxInteractDistance * .94f)), goal);
            _helpAimUntil = Time.time + .32f;
        }
        if (next == Chef && !Chef.IsHoldingItem)
            BeginAim(PracticeTrap.CheckCollider.bounds.center);
        Physics.SyncTransforms();
        SnapView();
        LocalView.Receive(Jobs.State(next));
    }

    private static void ObserveTraps()
    {
        if (Time.time >= _helpAimUntil || _game.GetControlledPlayerController() is not RatController helper)
            return;
        var patient = TrapPatient;
        if (helper == patient || Steering())
            _helpAimUntil = 0;
        else
            helper.FirstPersonCameraPosition.LookAt(patient.CharacterController.bounds.center);
    }

    internal static (string Goal, string Hint) TrapLesson
    {
        get
        {
            var trap = PracticeTrap;
            if (!trap)
                return (Room.Lessons["trap.missing"], Room.Lessons["retry"]);
            var patient = TrapPatient;
            bool trapped = patient == CaughtTrap.Target;
            bool injured = TrapSnare.Remaining(patient) > 0;
            if (patient.IsControlled)
            {
                if (patient.IsHeldByChef)
                    return (Room.Lessons["trap.caught"], Room.Lessons[patient == Rat ? "trap.free" : "trap.release"]);
                if (trapped && CaughtTrap.Awake)
                    return (Room.Lessons["trap.stuck"], Room.Lessons["trap.escape"]);
                if (trapped || injured && patient.IsStunnedOrDead())
                    return (Room.Lessons.Format("trap.stun", Mathf.CeilToInt(patient.StunTimer)),
                        Room.Lessons[trapped ? "trap.wake" : "trap.help"]);
                if (!injured)
                    return (Room.Lessons["trap.unhurt"], Room.Lessons["trap.switch"]);
                if (TrapSnare.Poisoned(patient))
                    return (Room.Lessons.Format("trap.poison-left", Mathf.CeilToInt(TrapView.PoisonLeft(patient))),
                        Room.Lessons["trap.poison-switch"]);
                return (Room.Lessons.Prompt("trap.self", PracticeHud.SecondaryUseKey, SelfCare.Seconds),
                    Room.Lessons["trap.noise"]);
            }
            string name = patient.UserNameVar.Value.ToString();
            if (Mice[1].IsControlled || Rat.IsControlled)
            {
                if (trapped)
                    return (Room.Lessons.Prompt("trap.assist", name, PracticeHud.UseKey),
                        Room.Lessons.Format("trap.assist-hint", CaughtTrap.HelpSeconds));
                if (!injured)
                    return (Room.Lessons.Format("trap.uninjured", name), Room.Lessons["trap.chef"]);
                if (patient.IsHeldByChef)
                    return (Room.Lessons.Format("trap.held-rat", name),
                        Room.Lessons[patient == Rat ? "trap.release" : "trap.free"]);
                if (patient.IsStunnedOrDead())
                    return (Room.Lessons.Prompt("trap.revive", name, PracticeHud.UseKey),
                        Room.Lessons.Format("trap.near", patient.GetComponentInChildren<RatReviveInteractable>().InteractionTime));
                return (Room.Lessons.Prompt(TrapSnare.Poisoned(patient) ? "trap.poison-cure" : "trap.treat", name, PracticeHud.UseKey),
                    Room.Lessons.Format(HoldingRescue(patient) ? "trap.again" : "trap.near", CaughtTrap.TreatSeconds));
            }
            if (Chef.HeldRat)
                return (Room.Lessons.Prompt("trap.drop", PracticeHud.UseKey), !trapped && trap.HasTriggeredVar.Value
                    ? Room.Lessons.Prompt("trap.reset", PracticeHud.PlaceKey) : Room.Lessons["trap.held"]);
            if (Chef.HeldObject == trap.Pickup)
                return (Room.Lessons.Prompt("trap.place", PracticeHud.PlaceKey), Room.Lessons["trap.preview"]);
            bool dose = TrapBottle && TrapBottle.UsesLeftVar.Value > 0 && !trap.Pickup.HeldBy && !TrapCoat.Coated(trap);
            if (dose && Chef.HeldObject == TrapBottle)
                return (Room.Lessons.Prompt("trap.poison-coat", PracticeHud.PoisonKey, TrapCoat.Seconds),
                    Room.Lessons["trap.poison-coat-hint"]);
            if ((Chef.IsHoldingItem && (Chef.HeldObject != TrapBottle || trap.HasTriggeredVar.Value)) || trap.Pickup.HeldBy)
                return (Room.Lessons["hands.empty"], Room.Lessons["trap.retry"]);
            if (!trap.HasTriggeredVar.Value)
                return TrapCoat.Coated(trap) ? (Room.Lessons["trap.poison-ready"], Room.Lessons["trap.circle"]) :
                    (Room.Lessons["trap.trigger"],
                        dose ? Room.Lessons.Prompt("trap.poison-pick", PracticeHud.UseKey) : Room.Lessons["trap.circle"]);
            if (trapped || injured)
                return (Room.Lessons.Prompt("trap.grab", name, PracticeHud.UseKey), Room.Lessons.Format("trap.rat", name));
            return (Room.Lessons.Prompt("trap.reset", PracticeHud.PlaceKey), Room.Lessons.Format("trap.clear", name));
        }
    }
}
