using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal const ulong VesselSeat = 1200;
    internal static RatController Vessel { get; private set; }
    private static readonly System.Collections.Generic.List<RatController> OldBodies = new();

    internal static Job CurrentJob => Jobs.State(Rat).Job;

    internal static void FollowControlledRat()
    {
        if (_game.GetControlledPlayerController() is not RatController current || current == Rat)
            return;
        if (Rat && Rat.IsSpawned)
            OldBodies.Add(Rat);
        Mice[0] = current;
        GameCamera.instance.HardsetPosition();
    }

    private static void ClearPracticeBodies()
    {
        if (Vessel && Vessel.IsSpawned)
            Vessel.NetworkObject.Despawn();
        Vessel = null;
        foreach (var old in OldBodies)
            if (old && old.IsSpawned && !old.IsControlled)
                old.NetworkObject.Despawn();
        OldBodies.Clear();
    }

    internal static void PrepareVessel()
    {
        var ghost = Projection.Spirit;
        if (!ghost || !ghost.IsControlled)
            return;
        // 在两块开阔地中选远离活本体的一块，避免按 F 时优先回到自己的身体。
        var side = Vector3.Cross(Vector3.up, _forward);
        var spot = Floor(_center - _forward * 1.5f - side * .55f);
        if (Vector3.Distance(spot, Rat.CharacterController.transform.position) < 1.5f)
            spot = Floor(_center + _forward * 1.05f - side * .55f);
        if (!Vessel || !Vessel.IsSpawned)
        {
            var body = Object.Instantiate(PrefabManager.instance.RatObject);
            body.transform.position = spot;
            Vessel = body.GetComponent<RatController>();
            Vessel.ControllingClientIdVar.Value = VesselSeat;
            body.Spawn(destroyWithScene: true);
            Vessel.UserNameVar.Value = "练习队友";
            Vessel.KillMeServerRpc();
        }
        FaceRat(Vessel, spot, spot + _forward);
        var eye = spot + Vector3.up * .23f - _forward * .35f;
        ghost.TeleportTo(eye, Quaternion.LookRotation(spot + Vector3.up * .08f - eye));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        Room.Toast("已到队友遗体旁，按 F 永久借尸");
    }

    // 原生鼠模型有缩放。按世界碰撞体中心和半径贴墙，保留上爬、蹬开和下落的空间。
    internal static Vector3 ToWall()
    {
        if (Rat.IsHeldByChef || Rat.HeldObject || Rat.IsStunnedOrDead())
            return Vector3.zero;
        var layers = LayerMask.GetMask("Default", "DontPush", "Cage");
        var controller = Rat.CharacterController;
        var bounds = controller.bounds;
        float radius = bounds.extents.x;
        float reach = radius + .04f;
        var centerOffset = bounds.center - controller.transform.position;
        // 餐厅西侧书柜有可贴地起步的平面。办公室的墙脚有凸起，不能只探测半空。
        foreach (var origin in new[] { new Vector3(-3f, 1.55f, 5f), new Vector3(-8.3f, 1.55f, -2.7f) })
            foreach (var direction in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
            {
                if (!Physics.Raycast(origin, direction, out var hit, 8f, layers, QueryTriggerInteraction.Ignore) ||
                    Mathf.Abs(hit.normal.y) > .02f || Vector3.Dot(hit.normal, -direction) < .98f)
                    continue;
                var center = hit.point + hit.normal * (radius + .015f);
                if (!Physics.Raycast(center, Vector3.down, out var floor, 2f, layers, QueryTriggerInteraction.Ignore) ||
                    floor.normal.y < .98f || floor.point.y > .15f)
                    continue;
                center.y = floor.point.y + bounds.extents.y + .012f;
                if (Physics.CheckCapsule(center + Vector3.up * 1.35f, center,
                        radius, layers, QueryTriggerInteraction.Ignore) ||
                    !Physics.Raycast(center, direction, out var lower, reach,
                        layers, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, lower.normal) < .99f ||
                    !Physics.Raycast(center + Vector3.up * 1.1f, direction, out var upper, reach,
                        layers, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, upper.normal) < .99f)
                    continue;
                var position = center - centerOffset;
                FaceRat(Rat, position, position - hit.normal + Vector3.up * .35f);
                Physics.SyncTransforms();
                return hit.normal;
            }
        Room.Toast("墙边没有足够空间，按 G 练习滑翔");
        return Vector3.zero;
    }

    private static void EnterBowl()
    {
        if (Rat.EnteredObject || Rat.IsHeldByChef || Rat.HeldObject)
            return;
        var bowl = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None)
            .FirstOrDefault(b => b.IsSpawned && !b.EnteredBy && b.TryGetComponent<PickUpInteractable>(out var item) &&
                item.ItemId == "bowl" && b.CanBeInteractedBy(Rat));
        if (!bowl)
        {
            Room.Toast("没有空碗可用");
            return;
        }
        var spot = Floor(_center + _forward);
        FaceChef(Floor(_center + Vector3.forward * 1.25f), spot);
        FaceRat(Rat, spot, _center + Vector3.up * .1f);
        bowl.CompleteInstantInteraction(Rat);
    }

    private static void JumpHelper()
    {
        var helper = Mice[1];
        if (!helper.IsGroundedOrClimbing || helper.IsHeldByChef || helper.IsStunnedOrDead())
            return;
        // 仅在同步调用借跳判定时让本机代按。下一步仍由原版处理起跳、撞顶和落地。
        var seat = helper.ControllingClientIdVar;
        ulong previous = seat.Value;
        try
        {
            seat.Value = helper.OwnerClientId;
            Springboard.Jump(helper, true);
            HarmonyLib.AccessTools.FieldRefAccess<RatController, bool>(helper, "inputJumpStart") = true;
        }
        finally { seat.Value = previous; }
    }

    internal static void WildcardAssist()
    {
        if (Chef.HeldRat)
        {
            var held = Chef.HeldRat;
            held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(Chef));
            return;
        }
        switch (CurrentJob)
        {
            case Job.Glider:
                Assist(Course.Flight);
                break;
            case Job.Bowl:
                EnterBowl();
                break;
            case Job.Spring:
                JumpHelper();
                break;
            case Job.Scout:
                Wall();
                break;
            case Job.Fighter:
                Hold(Rat);
                break;
            case Job.Magician:
            case Job.Shaman:
                Hold(Mice[1]);
                break;
            case Job.Trickster:
            case Job.Medium:
                FaceRat(Rat, Floor(_center + _forward * 1.03f), _center);
                break;
        }
    }
}
