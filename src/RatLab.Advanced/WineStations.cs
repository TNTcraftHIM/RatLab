using System;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

internal static class WineStations
{
    private static FallAnimation _pending;
    private static (FallAnimation Item, Vector3 Start, Vector3 End) _home;

    internal static bool Prepare(int site)
    {
        _pending = null;
        if (site is 0 or 36)
            return true;
        if (site is not (37 or 38))
            return false;

        var bottle = Object.FindAnyObjectByType<PushableBottle>();
        if (!bottle || !bottle.IsSpawned || bottle.NetworkManager != NetworkManager.Singleton)
            return false;
        var root = bottle.transform;
        var fall = bottle.GetComponent<FallAnimation>();
        if (!fall || !fall.InitialStartPoint || fall.InitialStartPoint.parent != root ||
            !fall.StartPoint || fall.StartPoint.parent != root || !fall.EndPoint || fall.EndPoint.parent != root ||
            !fall.PushableBottle || fall.PushableBottle.parent != root || !fall.HidingThings ||
            !fall.HidingThings.IsChildOf(fall.PushableBottle) || !fall.HidingThings.GetComponentInChildren<Collider>(true) ||
            !fall.KurkRigidbody || !fall.KurkRigidbody.transform.IsChildOf(fall.PushableBottle) ||
            !bottle.PushSound || !bottle.PushSound.transform.IsChildOf(root) ||
            !fall.PuddleTransform || !fall.PuddleTransform.IsChildOf(fall.EndPoint))
            return false;
        var drink = fall.PuddleTransform.GetComponentInChildren<AlcoholInteractable>(true);
        if (!drink || !drink.GetComponent<Collider>())
            return false;
        _pending = fall;
        return true;
    }

    internal static void Move(int site, Action<Transform, Vector3, Quaternion> move)
    {
        var fall = _pending;
        _pending = null;
        if (!fall)
            return;
        _home = (fall, fall.StartPoint.localPosition, fall.EndPoint.localPosition);
        var point = Restaurant.Place(site);
        move(fall.transform, point, Restaurant.Rotation(site));
        // 原版沿世界 +X 倒。初始瓶底仍在台上，滑到这里才开始下落。
        // 鼠会被瓶身挡在约 0.195 米外，滑动全程须在 0.30 米的原生射程内。
        fall.StartPoint.position = new Vector3(site == 38 ? 13.545f : -.755f, point.y, point.z);
        fall.EndPoint.position = new Vector3(site == 38 ? 13.680f : -.62f, .116f, point.z);
        Align(fall);
    }

    internal static void Restore(bool host)
    {
        _pending = null;
        var saved = _home;
        _home = default;
        var fall = saved.Item;
        if (!fall || !fall.StartPoint || !fall.EndPoint || !fall.PushableBottle)
            return;
        fall.StartPoint.localPosition = saved.Start;
        fall.EndPoint.localPosition = saved.End;
        Align(fall);
    }

    // 裂片由各端原版动画在场景根生成。只移动现有碎瓶和瓶塞，不重播动画或重写联网进度。
    private static void Align(FallAnimation fall)
    {
        if (fall.BrokenBottle)
        {
            fall.BrokenBottle.transform.position = fall.EndPoint.position;
            fall.PushableBottle.position = fall.EndPoint.position;
        }
        else if (!fall.Fall && fall.InitialStartPoint)
            fall.PushableBottle.position = Vector3.Lerp(fall.InitialStartPoint.position, fall.StartPoint.position, fall.Progress);
    }

    internal static Vector3 Feet(int site) => site switch
    {
        36 => new(2.45f, 2.2125f, -7.952f),
        37 => new(-1.13f, 1.1415f, -2.22f),
        38 => new(13.168f, 1.13f, -6.67f),
        _ => throw new ArgumentOutOfRangeException(nameof(site))
    };

    internal static bool Focus(RatController rat, int site)
    {
        if (site is not (36 or 37 or 38))
            return false;
        rat.TeleportTo(Feet(site) + Vector3.up * .125f, Quaternion.LookRotation(Vector3.right));
        return true;
    }
}
