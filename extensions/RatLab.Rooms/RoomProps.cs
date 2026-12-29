using System.Collections.Generic;
using System.Linq;
using Unity.Netcode.Components;
using UnityEngine;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

/// <summary>笼子和食物沿用原版网络对象，位置由房主同步。练习换课时把还在场的物品放回去。</summary>
internal static class RoomProps
{
    private static readonly List<(PickUpInteractable Item, Pose Home)> Meals = new();
    private static NetworkTransform _cage;
    private static Pose _home;
    public static Vector3 ChefSpawn => Cell(Cage) + Vector3.left * .98f;
    public static Vector3 RatSpawn => Cell(RoomPlan.Nest);
    internal static Vector3 CagePoint => Cell(Cage) + Vector3.right * .84f;
    public static Vector3 Cell(int index) => new(X(index), FloorY, Z(index));

    public static Vector3 FoodPoint(int cell) => Cell(cell) + new Vector3(.65f, .28f, .64f);

    public static void Place() =>
        Place(CagePoint, Vector3.left, index => FoodPoint(Food[index]));

    internal static void Place(Vector3 cagePoint, Vector3 cageFacing, System.Func<int, Vector3> foodPoint)
    {
        var game = GameManager.instance;
        if (!game.IsServer || _cage)
            return;
        var cage = game.RatCage;
        _cage = cage.GetComponent<NetworkTransform>();
        _home = Home(cage);
        var door = cage.CageDoorInteractable.GetComponent<Collider>();
        var facing = Vector3.ProjectOnPlane((door ? door.bounds.center : cage.CageDoorInteractable.transform.position) -
            _home.position, Vector3.up);
        var rotation = Quaternion.FromToRotation(facing, cageFacing) * _home.rotation;
        _cage.Teleport(cagePoint, rotation, cage.transform.localScale);

        foreach (var item in Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(item => item.IsSpawned && item.IsOwner && !item.HeldBy && item.GetComponent<RatEatable>() &&
                item.GetComponent<Rigidbody>() && item.HoldRadius < .24f)
            .OrderBy(item => item.HoldRadius).ThenBy(item => item.NetworkObjectId).Take(Food.Count))
        {
            var spot = foodPoint(Meals.Count);
            var body = item.GetComponent<Rigidbody>();
            Meals.Add((item, new Pose(body.position, body.rotation)));
            Move(item, new Pose(spot, item.transform.rotation));
        }
        Physics.SyncTransforms();
    }

    private static Pose Home(Component obj) => new(obj.transform.position, obj.transform.rotation);

    private static void Move(PickUpInteractable item, Pose pose)
    {
        var body = item.GetComponent<Rigidbody>();
        // 练习换图可能在同一物理帧重新挑到它。插值中的 Transform 和刚体都要复位。
        item.transform.SetPositionAndRotation(pose.position, pose.rotation);
        body.position = pose.position;
        body.rotation = pose.rotation;
        if (!body.isKinematic)
        {
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }
    }

    public static void Restore()
    {
        if (_cage && _cage.IsSpawned && _cage.IsServer)
            _cage.Teleport(_home.position, _home.rotation, _cage.transform.localScale);
        _cage = null;
        foreach (var (item, home) in Meals)
            if (item && item.IsSpawned && item.IsOwner && !item.HeldBy)
                Move(item, home);
        if (Meals.Count > 0)
            Physics.SyncTransforms();
        Meals.Clear();
    }
}
