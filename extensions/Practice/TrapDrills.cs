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
        _helpAimUntil = 0;
        var trap = PracticeTrap;
        PracticeTrap = null;
        if (trap && trap.IsSpawned)
        {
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
        if (!trap || !Chef.IsControlled || Chef.IsHoldingItem || trap.Pickup.HeldBy || trap.HasTriggeredVar.Value ||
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

    private static void StopHelping()
    {
        var helper = Mice[1];
        if (helper.GetCurrentInteractable() is RatReviveInteractable help)
        {
            help.StopInteract(helper);
            helper.LastInteractedInteractables.Remove(help);
        }
    }

    internal static void TrapT()
    {
        if (!PracticeTrap)
            return;
        var helper = Mice[1];
        PlayerController next = Chef.IsControlled ? Rat : Rat.IsControlled ? helper : Chef;
        StopHelping();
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
        if (next == helper && !Rat.IsHeldByChef && !helper.IsHeldByChef)
        {
            var goal = Rat.CharacterController.bounds.center;
            // 按原版使用距离站到队友面前，给双方碰撞体留出空隙。
            FaceRat(helper, Floor(goal + Vector3.forward * (helper.MaxInteractDistance * .94f)), goal);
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
        if (Time.time >= _helpAimUntil || !Mice[1].IsControlled)
            return;
        if (Steering())
            _helpAimUntil = 0;
        else
            Mice[1].FirstPersonCameraPosition.LookAt(Rat.CharacterController.bounds.center);
    }

    internal static (string Goal, string Hint) TrapLesson
    {
        get
        {
            var trap = PracticeTrap;
            if (!trap)
                return (Room.Lessons["trap.missing"], Room.Lessons["retry"]);
            float left = TrapSnare.Remaining(Rat);
            if (Rat.IsControlled)
            {
                if (Rat.IsHeldByChef)
                    return (Room.Lessons["trap.caught"], Room.Lessons["trap.free"]);
                if (left <= 0)
                    return (Room.Lessons["trap.unhurt"], Room.Lessons["trap.switch"]);
                return Rat.IsStunnedOrDead()
                    ? (Room.Lessons.Format("trap.stun", Mathf.CeilToInt(Rat.StunTimer)), Room.Lessons["trap.help"])
                    : (Room.Lessons.Format("trap.walk", Mathf.Ceil(left * 10) / 10), Room.Lessons["trap.noise"]);
            }
            string name = Rat.UserNameVar.Value.ToString();
            if (Mice[1].IsControlled)
                return left <= 0 ? (Room.Lessons.Format("trap.uninjured", name), Room.Lessons["trap.chef"]) :
                    Rat.IsHeldByChef ? (Room.Lessons.Format("trap.held-rat", name), Room.Lessons["trap.release"]) :
                    (Room.Lessons.Prompt("trap.treat", name, PracticeHud.UseKey), Rat.IsStunnedOrDead()
                        ? Room.Lessons.Format("trap.revive", name) : Room.Lessons["trap.near"]);
            if (Chef.HeldRat)
                return (Room.Lessons.Prompt("trap.drop", PracticeHud.UseKey), trap.HasTriggeredVar.Value
                    ? Room.Lessons.Prompt("trap.reset", PracticeHud.PlaceKey) : Room.Lessons["trap.held"]);
            if (Chef.HeldObject == trap.Pickup)
                return (Room.Lessons.Prompt("trap.place", PracticeHud.PlaceKey), Room.Lessons["trap.preview"]);
            if (Chef.IsHoldingItem || trap.Pickup.HeldBy)
                return (Room.Lessons["hands.empty"], Room.Lessons["trap.retry"]);
            if (!trap.HasTriggeredVar.Value)
                return (Room.Lessons["trap.trigger"], Room.Lessons["trap.circle"]);
            if (left > 0)
                return (Room.Lessons.Prompt("trap.grab", name, PracticeHud.UseKey), Room.Lessons.Format("trap.rat", name));
            return (Room.Lessons.Prompt("trap.reset", PracticeHud.PlaceKey), Room.Lessons.Format("trap.clear", name));
        }
    }
}
