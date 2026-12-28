using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    // 自检从家具出发时也显示当前这站，不调用巡览传送。
    internal static void LabelWall(int station, int site)
    {
        _table = station;
        Station = $"{(station == 5 ? "警报器" : "接线盒")}  ·  {Restaurant.SiteName(site)}    T 下一站    G 重排";
    }
}

// 记录脚底而非机关根节点。接线盒的原点在墙内，和线相距约 0.8。
internal static class LayoutDrills
{
    internal static Vector3 Feet(int site) => site switch
    {
        Seating.DiningAlarm => new(-3.80f, 2.2473f, 8.55f),
        Seating.EastBox => new(1.50f, 1.9063f, -14.35f),
        17 => new(13.593f, 1.4405f, 8.54f),
        18 => new(-5.60f, 1.3417f, -14.099f),
        _ => throw new System.ArgumentOutOfRangeException(nameof(site))
    };

    internal static bool TryFocus(RatController rat, int site)
    {
        if (site is not (Seating.DiningAlarm or Seating.EastBox or 17 or 18))
            return false;
        var face = site switch
        {
            Seating.EastBox => new Vector3(1, .52f, 0),
            18 => new Vector3(-1, .52f, 0),
            _ => new Vector3(0, -.27f, 1)
        };
        rat.TeleportTo(Feet(site) + Vector3.up * .125f, Quaternion.LookRotation(face));
        return true;
    }

    internal static Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);

    // 台面边缘不能只测中心，四周也必须有支撑，不得站在机关、角色或掉落物上。
    internal static bool Supported(RatController rat, Vector3 feet, Transform device)
    {
        foreach (var side in new[] { Vector3.zero, Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
        {
            var origin = feet + Vector3.up * .11f + side * (rat.CharacterController.radius * .9f);
            var hit = Physics.RaycastAll(origin, Vector3.down, .15f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).Where(h => !h.collider.GetComponentInParent<RatController>())
                .OrderBy(h => h.distance).FirstOrDefault();
            if (!hit.collider || hit.normal.y < .80f || Mathf.Abs(feet.y - hit.point.y) > .035f ||
                hit.collider.transform.IsChildOf(device) || hit.collider.GetComponentInParent<PickUpInteractable>() ||
                hit.collider.gameObject.scene != device.gameObject.scene)
            {
                Room.Trace($"Layout support miss sample={origin:F3} first={hit.collider?.name} at={hit.point:F3}");
                return false;
            }
        }
        return true;
    }

    internal static bool Standing(RatController rat, Vector3 feet, float tolerance = .13f)
    {
        var cc = rat.CharacterController;
        return rat.CanControlCharacter() && rat.InFirstPersonVar.Value && !rat.IsStunnedOrDead() &&
            !rat.IsHeldByChef && !rat.HeldObject && !rat.GetCurrentTeleport() && cc.isGrounded &&
            Flat(cc.bounds.center - feet).magnitude <= tolerance && Mathf.Abs(cc.bounds.min.y - feet.y) < .035f;
    }

    internal static Collider FirstHit(RatController rat, Vector3 direction) =>
        Physics.RaycastAll(rat.FirstPersonCameraPosition.position, direction, rat.MaxInteractDistance)
            .OrderBy(h => h.distance).Select(h => h.collider).FirstOrDefault(c =>
                !c.GetComponentInParent<RatController>() && (!c.isTrigger || c.GetComponentInParent<Interactable>()));

    // 线缆在碰撞盒内弯曲。瞄准中心可能从缝隙穿过，或先碰到另一根线。
    internal static IEnumerable Aim(RatController rat, Interactable control, Vector3 face)
    {
        var eye = rat.FirstPersonCameraPosition;
        var lateral = Vector3.Cross(Vector3.up, face);
        foreach (var shape in control.GetComponentsInChildren<Collider>().Where(c => c.enabled))
        {
            var bounds = shape.bounds;
            float width = Mathf.Abs(Vector3.Dot(bounds.extents, lateral));
            foreach (float y in new[] { .5f, .12f, .24f, .07f, .38f, .63f, .80f, .93f })
            {
                foreach (float side in new[] { 0f, -.50f, .50f, -.83f, .83f })
                {
                    var point = bounds.center + Vector3.up * (bounds.size.y * (y - .5f)) + lateral * (width * side);
                    var direction = (point - eye.position).normalized;
                    if (Vector3.Dot(direction, face) < .15f ||
                        FirstHit(rat, direction)?.GetComponentInParent<Interactable>() != control)
                        continue;
                    var rotation = Quaternion.LookRotation(direction);
                    var local = eye.parent ? Quaternion.Inverse(eye.parent.rotation) * rotation : rotation;
                    float pitch = local.eulerAngles.x;
                    var camera = GameCamera.instance;
                    float allowed = GameCamera.ClampAngle(pitch, camera.ChefAngleMin, camera.ChefAngleMax);
                    if (Mathf.Abs(Mathf.DeltaAngle(pitch, allowed)) > .1f)
                        continue;
                    // 让原版 Update 和随后一帧的屏幕提示分别刷新，不写 PossibleInteractables。
                    eye.rotation = rotation;
                    yield return null;
                    yield return null;
                    if (Selected(rat, control))
                        yield break;
                }
            }
        }
    }

    internal static bool Selected(RatController rat, Interactable control) =>
        control && control.isActiveAndEnabled && control.CanBeInteractedBy(rat) &&
        rat.PossibleInteractables.Contains(control) &&
        FirstHit(rat, rat.FirstPersonCameraPosition.forward)?.GetComponentInParent<Interactable>() == control;
}

internal static partial class RoomChecks
{
    [HarmonyPatch]
    private static class LayoutInput
    {
        internal static bool Jump, Book;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetJumpStarted))]
        private static void JumpPressed(ref bool __result) => __result |= Jump;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetShowTodo))]
        private static void ShowBook(ref bool __result) => __result |= Book;
    }

    // 只在起点放鼠。之后只给移动和跳跃输入，逐个物理步记录越障、落地和最大位移。
    private static IEnumerator ApproachWall(int site, Transform device, Vector3 start, bool jump)
    {
        var rat = Exercises.Mice[0];
        var cc = rat.CharacterController;
        var finish = LayoutDrills.Feet(site);
        Exercises.LabelWall(site == Seating.DiningAlarm ? 5 : 6, site);
        string route = $"layout {site} {(jump ? "jump" : "walk")} from {start:F3}";
        if (!LayoutDrills.Supported(rat, start, device) || !LayoutDrills.Supported(rat, finish, device))
        {
            Check(route + " furniture support", false);
            yield break;
        }
        var direction = LayoutDrills.Flat(finish - start).normalized;
        float height = cc.transform.position.y - cc.bounds.min.y;
        rat.TeleportTo(start + Vector3.up * (height + .012f), Quaternion.LookRotation(direction));
        Physics.SyncTransforms();
        yield return Delay(.20f);
        if (!LayoutDrills.Standing(rat, start, .065f))
        {
            Check(route + $" grounded start, observed {cc.bounds.center:F3}", false);
            yield break;
        }
        if (site == Seating.EastBox && !jump && start.z > finish.z)
        {
            // 沿壁架从左边接近时先正视纸条。恢复朝向后继续用正常移动输入走到线前。
            yield return InspectCard(device.GetComponent<ElectricalBox>(), "layout-wiring-card");
            rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(direction);
            GameCamera.instance.HardsetPosition();
        }
        var tick = new WaitForFixedUpdate();
        var begin = cc.bounds.center;
        var previous = begin;
        float high = cc.bounds.min.y, longest = 0;
        bool requested = false, airborne = false, landed = false, arrived = false;
        int steps = 0;
        try
        {
            for (; steps < (jump ? 145 : 60); steps++)
            {
                var current = cc.bounds.center;
                var delta = LayoutDrills.Flat(finish - current);
                high = Mathf.Max(high, cc.bounds.min.y);
                longest = Mathf.Max(longest, Vector3.Distance(current, previous));
                previous = current;
                if (longest > .16f || cc.bounds.min.y < start.y - .10f || !rat.CanControlCharacter() ||
                    rat.GetCurrentTeleport() || rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.HeldObject)
                    break;
                if (requested && !cc.isGrounded)
                {
                    LayoutInput.Jump = false;
                    airborne |= cc.bounds.min.y > start.y + .08f;
                }
                if (airborne && cc.isGrounded)
                {
                    if (Mathf.Abs(cc.bounds.min.y - finish.y) >= .035f)
                        break;
                    landed = true;
                }
                if ((!jump || landed) && (delta.magnitude < .055f || (!jump && Vector3.Dot(delta, direction) <= .02f)))
                {
                    arrived = true;
                    break;
                }
                var camera = GameCamera.instance.transform;
                var desired = jump && !cc.isGrounded ? delta - LayoutDrills.Flat(rat.Velocity) * 3 : delta;
                var heading = desired.normalized;
                DrillInput.Move = desired.magnitude < .035f ? Vector2.zero :
                    new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(camera.right).normalized),
                        Vector3.Dot(heading, LayoutDrills.Flat(camera.forward).normalized));
                if (jump && !requested && cc.isGrounded &&
                    Vector3.Dot(LayoutDrills.Flat(current - begin), direction) >= .16f)
                    requested = LayoutInput.Jump = true;
                yield return tick;
            }
        }
        finally
        {
            LayoutInput.Jump = false;
            DrillInput.Move = Vector2.zero;
        }
        yield return Delay(.14f);
        Room.Trace($"{route} end={cc.bounds.center:F3} steps={steps} peakFeet={high:F3} maxStep={longest:F3} " +
            $"requested={requested} airborne={airborne} landed={landed}");
        Check(route + " arrives on foot", arrived && steps > 1 && LayoutDrills.Flat(cc.bounds.center - begin).magnitude >= .13f &&
            LayoutDrills.Standing(rat, finish) && (!jump || (requested && airborne && landed)));
    }
}
