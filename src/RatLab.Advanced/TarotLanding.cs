using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static class TarotLanding
{
    private static readonly Collider[] Hits = new Collider[64];

    internal static bool NearChef(RatController rat)
    {
        var game = GameManager.instance;
        var chef = game ? Stealth.CurrentChef(game) : null;
        return chef && !chef.IsBotVar.Value && !Duel.Contains(chef) && !Gamble.Contains(chef) &&
            (game.InTestModeVar.Value || Round.ControlledPlayer(Plugin.Seat(chef)) == chef) &&
            Near(rat, chef, chef.CameraPositionTransform, chef.MaxGrabDistance);
    }

    internal static bool NearRat(RatController rat, RatController friend) =>
        friend && friend != rat && Tarot.CanMove(friend) && !friend.IsInCage() &&
        Near(rat, friend, friend.FirstPersonCameraPosition, friend.MaxInteractDistance);

    private static bool Near(RatController rat, PlayerController target, Transform eye, float reach)
    {
        if (!rat || !rat.IsServer || !rat.CharacterController || !rat.CharacterController.enabled || !target.CharacterController ||
            !target.CharacterController.enabled || !eye || target.NetworkManager != rat.NetworkManager ||
            !(reach > 0 && reach < float.PositiveInfinity) ||
            !DuelAim.ValidView(target.CharacterController, eye, eye.position, eye.forward, .2f))
            return false;
        var other = target.CharacterController.bounds;
        var size = rat.CharacterController.bounds.extents;
        // 客机身体只有拥有端执行 Move，房主从目标脚下的实地起算。
        var foot = other.center - Vector3.up * other.extents.y;
        if (!Ground(foot, .1f, out var origin))
            return false;

        int sight = FieldEffects.Walls | rat.VisibilityCheckMask;
        float gap = Radius(other.extents) + Radius(size) + .03f;
        float height = eye.position.y - (origin.y + size.y + .01f);
        float span = reach * reach - height * height;
        if (!(span >= gap * gap && span < float.PositiveInfinity))
            return false;
        float outer = Mathf.Sqrt(span);
        var front = new Vector3(eye.forward.x, 0, eye.forward.z);
        if (front.sqrMagnitude < .0001f)
        {
            front = target.CharacterController.transform.forward;
            front.y = 0f;
        }
        front = front.normalized;

        // 先试正前再左右交替。查目标到落点之间的地面和墙，原鼠可以从别的房间或笼内过来。
        for (int i = 0; i < 12; i++)
        {
            int yaw = ((i + 1) / 2) * (i % 2 == 0 ? -30 : 30);
            var direction = Quaternion.Euler(0, yaw, 0) * front;
            for (int ring = 0; ring < 2; ring++)
            {
                var sample = origin + direction * (ring == 0 ? gap + (outer - gap) * .75f : gap);
                if (!FieldEffects.Path(origin, sample, out var floor) || !TryStand(rat, floor, out var point))
                    continue;
                var center = point + (rat.CharacterController.bounds.center - rat.CharacterController.transform.position);
                if ((center - eye.position).sqrMagnitude > reach * reach ||
                    Physics.Linecast(eye.position, center, sight, QueryTriggerInteraction.Ignore) ||
                    Physics.Linecast(eye.position, center + Vector3.up * (size.y * .5f), sight, QueryTriggerInteraction.Ignore))
                    continue;
                return MoveTo(rat, point);
            }
        }
        return false;
    }

    private static float Radius(Vector3 size) => Mathf.Max(size.x, size.z);

    private static bool Ground(Vector3 sample, float range, out Vector3 floor)
    {
        floor = default;
        if (!(sample.sqrMagnitude < float.PositiveInfinity) ||
            !Physics.Raycast(sample + Vector3.up * range, Vector3.down, out var hit, 2 * range,
                FieldEffects.Walls, QueryTriggerInteraction.Ignore) ||
            !hit.collider || hit.collider.attachedRigidbody || !(hit.normal.y > .75f))
            return false;
        floor = hit.point;
        return true;
    }

    // 笼外、厨师旁和队友旁共用鼠身检查。用世界胶囊尺寸，脚下中心和四周都要有静止支撑。
    internal static bool TryStand(RatController rat, Vector3 floor, out Vector3 position)
    {
        position = default;
        if (!rat || !rat.CharacterController || !rat.CharacterController.enabled || !Ground(floor, .25f, out var ground))
            return false;
        var bounds = rat.CharacterController.bounds;
        var size = bounds.extents;
        float radius = Radius(size);
        if (!(radius > 0 && size.y > 0 && size.sqrMagnitude < float.PositiveInfinity))
            return false;
        var x = new Vector3(radius, 0, 0);
        var z = Vector3.forward * radius;
        if (!Ground(ground + x, .05f, out _) || !Ground(ground - x, .05f, out _) ||
            !Ground(ground + z, .05f, out _) || !Ground(ground - z, .05f, out _))
            return false;

        var point = DuelView.Spawn(rat, ground);
        var center = point + (bounds.center - rat.CharacterController.transform.position);
        var axis = Vector3.up * Mathf.Max(0, size.y - radius);
        int count = Physics.OverlapCapsuleNonAlloc(center - axis, center + axis, radius, Hits, ~0, QueryTriggerInteraction.Ignore);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
            if (Hits[i].GetComponentInParent<PlayerController>() != rat)
                return false;

        // 笼子和危险区按原版鼠身包围盒判定，单扫实体会漏掉触发器。
        count = Physics.OverlapBoxNonAlloc(center, size, Hits, Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
        if (count == Hits.Length)
            return false;
        for (int i = 0; i < count; i++)
        {
            var hit = Hits[i];
            if (hit.GetComponentInParent<TrapRatInteractable>() || hit.GetComponentInParent<TeleportTube>() ||
                hit.GetComponentInParent<DeathZone>() ||
                (hit.GetComponentInParent<Mousetrap>() is { } trap && !trap.HasTriggeredVar.Value) ||
                (!hit.isTrigger && hit.GetComponentInParent<PlayerController>() is { } player && player != rat))
                return false;
        }
        position = point;
        return true;
    }

    // 调用方先选定安全位置或原版入笼点。放物会同步触发回调，复核本局和原身体后再交给拥有端。
    internal static bool MoveTo(RatController rat, Vector3 position)
    {
        int round = Round.Id;
        if (!Plugin.Active || !rat || !rat.IsServer || !rat.FirstPersonCameraPosition ||
            !(position.sqrMagnitude < float.PositiveInfinity) || !Tarot.CanMove(rat) ||
            !RatStatus.DropForMove(rat) || !Plugin.Active || Round.Id != round || !Tarot.CanMove(rat) || rat.HeldObject)
            return false;
        var origin = rat.CharacterController.transform.position;
        rat.MoveToCageClientRpc(position, rat.FirstPersonCameraPosition.rotation);
        TrapSnare.Swapped(rat, position);
        WarpFx.Between(origin, position);
        return true;
    }
}
