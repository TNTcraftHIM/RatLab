using System.Linq;
using RatLab.Advanced;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private enum PropKind { Food, Item, Bowl }

    private static PropKind _propKind;
    private static (Pose Pose, PlayerController Holder) _propHome;
    internal static PickUpInteractable PracticeProp { get; private set; }
    internal static bool PracticeBowl => _propKind == PropKind.Bowl;

    internal static void NextProp()
    {
        if (!Room.Ready || !Room.PropLesson)
            return;
        _propKind = _propKind switch
        {
            PropKind.Food => PropKind.Item,
            PropKind.Item => PropKind.Bowl,
            _ => PropKind.Food
        };
        Room.Retry();
    }

    private static bool UsableProp(PickUpInteractable item)
    {
        if (!item.IsSpawned || !item.IsOwner || !item.isActiveAndEnabled || item.HeldBy ||
            !item.TryGetComponent<Rigidbody>(out _) || !item.CanBeInteractedBy(Chef))
            return false;
        // 藏碗练的是原版钻入，不要求这只碗能被鼠叼起。
        if (item.TryGetComponent<RatEnterable>(out var bowl))
            return PracticeBowl && bowl.isActiveAndEnabled && !bowl.EnteredBy && bowl.CanBeInteractedBy(Rat);
        if (PracticeBowl || !PropPickup.Eligible(Rat, item))
            return false;
        if (item.TryGetComponent<RatEatable>(out var food))
            return _propKind == PropKind.Food && food.FoodAmount > 0 && !food.InstantlyEat;
        return _propKind == PropKind.Item && (item is RatPoison || item.ItemId == "bullet");
    }

    private static void PreparePracticeProp()
    {
        var start = Floor(_center + _forward);
        // Floor 额外抬高 0.035 米。按站稳后的碰撞体底面落位，薄片食物才不会在落地后低于准星。
        const float settle = .035f - .01f;
        var controller = Rat.CharacterController;
        start.y += controller.transform.position.y - controller.bounds.min.y - settle;
        var side = Vector3.Cross(Vector3.up, _forward);
        for (int i = 1; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(_center - _forward * 1.35f + side * (.65f * (i - 2))), start);
        FaceChef(Floor(_center - _forward * .55f), start);
        Physics.SyncTransforms();
        // 只借场上现成的原物。按网络编号固定同类中的选择，重练时能找回同一件。
        var choices = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(UsableProp).OrderByDescending(item => item.ItemId is "cheese" or "rat_poison" or "bowl")
            .ThenByDescending(item => item.HoldableByGhost).ThenBy(item => item.NetworkObjectId);
        foreach (var item in choices)
        {
            var hits = item.GetComponentsInChildren<Collider>().Where(hit => hit.enabled && !hit.isTrigger).ToArray();
            if (hits.Length == 0)
                continue;
            var bounds = hits[0].bounds;
            for (int i = 1; i < hits.Length; i++)
                bounds.Encapsulate(hits[i].bounds);
            var body = item.GetComponent<Rigidbody>();
            _propHome = (new Pose(body.position, body.rotation), item.LastHeldBy);
            PracticeProp = item;
            // 三角奶酪的近侧可能只是空角，瞄准包围盒中心时也应在原版 0.3 米射程内。
            float distance = Mathf.Min(Rat.MaxInteractDistance * .9f, .18f + Mathf.Max(bounds.extents.x, bounds.extents.z));
            var target = Floor(start - _forward * distance);
            target.y += bounds.extents.y - settle;
            MoveProp(body, new Pose(body.position + (target - bounds.center), body.rotation));
            FaceRat(Rat, start, target);
            Rat.FirstPersonCameraPosition.LookAt(target);
            Physics.SyncTransforms();
            SnapView();
            Room.Trace($"Puppeteer {_propKind} {item.name} id={item.NetworkObjectId} target={target:F3} eye={Rat.FirstPersonCameraPosition.position:F3}");
            return;
        }
        Room.Trace($"Puppeteer {_propKind} unavailable");
    }

    internal static void MoveProp(Rigidbody body, Pose pose)
    {
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = pose.position;
        body.rotation = pose.rotation;
        if (body.TryGetComponent<NetworkTransform>(out var sync) && sync.CanCommitToTransform)
            sync.Teleport(pose.position, pose.rotation, body.transform.localScale);
    }

    private static void RestorePracticeProp(bool keepKind)
    {
        if (!keepKind)
            _propKind = PropKind.Food;
        var item = PracticeProp;
        var home = _propHome;
        PracticeProp = null;
        _propHome = default;
        if (!item || !item.IsSpawned)
            return;
        // 直接返厅时尚未结束职业。先让正式逻辑脱下原物，避免稍后又把它放回鼠脚下。
        if (Puppet.Prop == item)
            Puppet.Release();
        // 交还食物前停掉普通进食读条。换成厨师后，原来的鼠不会再收到松键。
        foreach (var action in item.GetComponents<Interactable>())
        {
            if (action.IsTimingVar.Value && action.InteractingPlayer == Rat)
                action.StopInteract(Rat);
            Rat.PossibleInteractables.Remove(action);
            Rat.LastInteractedInteractables.Remove(action);
        }
        if (item.TryGetComponent<RatEnterable>(out var bowl) && bowl.EnteredBy)
            bowl.LetRatLeaveServerRpc();
        var holder = item.HeldBy;
        if (holder && holder.HeldObject == item)
            item.Drop(holder);
        if (item.HeldBy || !item.IsOwner)
            return;
        MoveProp(item.GetComponent<Rigidbody>(), home.Pose);
        item.LastHeldBy = home.Holder;
        Physics.SyncTransforms();
    }
}
