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
        // 复用投手课的空地。夹子正前方留给老鼠，其他陪练站在厨师两侧。
        var cook = Floor(_center + Vector3.left * 1.35f);
        // 夹口中心也要落在原版抓取距离内，不能只够到碰撞体的边缘。
        var goal = Floor(cook + Vector3.right * .94f + Vector3.back * .22f);
        FaceChef(cook, goal);
        FaceRat(Rat, Floor(_center + Vector3.right * 1.4f + Vector3.back * .66f), goal);
        for (int i = 1; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(cook + Vector3.forward * (i == 1 ? -.95f : .45f * i)), goal);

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
                trap.NetworkObject.Despawn();
        }
        TrapRack = null;
        _lastHolder = _lastPlacer = null;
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
        _aimPoint = box.center;
        _aimUntil = Time.time + .32f;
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
        {
            _aimPoint = PracticeTrap.CheckCollider.bounds.center;
            _aimUntil = Time.time + .32f;
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        LocalView.Receive(Jobs.State(next));
    }

    private static void ObserveTraps()
    {
        if (Time.time < _helpAimUntil && Mice[1].IsControlled)
            Mice[1].FirstPersonCameraPosition.LookAt(Rat.CharacterController.bounds.center);
    }

    internal static (string Goal, string Hint) TrapLesson
    {
        get
        {
            var trap = PracticeTrap;
            if (!trap)
                return ("没有可用的鼠夹", "按 R 重试");
            float left = TrapSnare.Remaining(Rat);
            if (Rat.IsControlled)
            {
                if (Rat.IsHeldByChef)
                    return ("厨师抓住了你", "再按两次 T，切回厨师放手");
                if (left <= 0)
                    return ("你没有夹伤", "按 T 切到队友，再切回厨师");
                return Rat.IsStunnedOrDead()
                    ? ($"你被夹晕了，还剩 {Mathf.CeilToInt(Rat.StunTimer)} 秒", "等醒来再走，或按 T 让队友帮忙")
                    : ($"再走 {Mathf.Ceil(left * 10) / 10:F1} 米，夹伤就会好", "跑动时偶尔会痛叫，停下就安静");
            }
            if (Mice[1].IsControlled)
                return left <= 0 ? ("小米没有夹伤", "按 T 切回厨师") :
                    Rat.IsHeldByChef ? ("小米被抓住了", "按 T 切回厨师放手") :
                    ($"瞄准小米，按住 {PracticeHud.UseKey} 处理夹伤", Rat.IsStunnedOrDead()
                        ? "处理夹伤也能扶起小米" : "空手靠近，按满 1 秒");
            if (Chef.HeldRat)
                return ($"按 {PracticeHud.UseKey} 放下老鼠", "抱着鼠不能复位");
            if (Chef.HeldObject == trap.Pickup)
                return ($"瞄准地面，按 {PracticeHud.PlaceKey} 布夹", "半透明鼠夹显示落点");
            if (Chef.IsHoldingItem || trap.Pickup.HeldBy)
                return ("先放下手里的东西", "按 R 重新布夹");
            if (!trap.HasTriggeredVar.Value)
                return ("按 G 让陪练踩夹", "留意地上的橙色圆圈");
            if (left > 0)
                return ($"瞄准小米，按 {PracticeHud.UseKey} 抓鼠", "按 T 接手小米，再按一次换队友");
            return ($"空手瞄准鼠夹，按 {PracticeHud.PlaceKey} 复位", "夹口要空着，按 T 让小米走开");
        }
    }
}
