using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static PickUpInteractable PackerFood { get; private set; }
    internal static PickUpInteractable PartnerFood { get; private set; }
    internal static bool CanDropPartnerFood => Room.Current == Course.Packer && PartnerFood &&
        PartnerFood.IsSpawned && PartnerFood.HeldBy == Mice[1] && Mice[1].HeldObject == PartnerFood;

    private static void PreparePacker()
    {
        // 打包鼠和叼货的陪练在正中，两边留两只空手鼠作对照。
        var middle = _center + _forward;
        var side = Vector3.Cross(Vector3.up, _forward);
        var cook = Floor(middle - _forward * 1.65f);
        for (int i = 0; i < Mice.Length; i++)
        {
            float offset = i switch { 0 => -.24f, 1 => .24f, 2 => -.72f, _ => .72f };
            var spot = Floor(middle + side * offset);
            var controller = Mice[i].CharacterController;
            spot.y += controller.transform.position.y - controller.bounds.min.y - .025f;
            FaceRat(Mice[i], spot, spot - _forward + Vector3.up * .085f);
        }
        FaceChef(cook, middle + Vector3.up * .09f);

        // 原版持有关系决定哪件货要显示成包裹。两份都能吃，离课只收走本课生成的食物。
        var prefabs = PrefabManager.instance;
        var target = Floor(Rat.CharacterController.transform.position - _forward * (Rat.MaxInteractDistance * .85f));
        PackerFood = SpawnMeal(prefabs.CheeseTrianglePrefab, target + Vector3.up * .025f);
        PartnerFood = SpawnMeal(prefabs.CheeseCubePrefab, Mice[1].GetItemPosition());
        PartnerFood.StartInteract(Mice[1]);
        Physics.SyncTransforms();
        Rat.FirstPersonCameraPosition.LookAt(PackerFood.GetComponentInChildren<Collider>().bounds.center);
        SnapView();
    }

    private static PickUpInteractable SpawnMeal(PickUpInteractable prefab, Vector3 position)
    {
        var food = Object.Instantiate(prefab, position, Quaternion.identity);
        food.NetworkObject.Spawn(destroyWithScene: true);
        return food;
    }

    internal static void SwitchPackerView()
    {
        // 切走的身体收不到松键。停止进食等长按，保留嘴里的原物和本轮倒计时。
        PlayerController actor = Chef.IsControlled ? Chef : Rat;
        var action = actor.GetCurrentInteractable();
        if (action)
        {
            action.StopInteract(actor);
            actor.LastInteractedInteractables.Remove(action);
        }
        SwitchSide();
        Room.Refresh();
    }

    internal static void DropPartnerFood()
    {
        if (CanDropPartnerFood)
            PartnerFood.Drop(Mice[1]);
    }

    internal static void EndPacker()
    {
        ClearMeal(PackerFood);
        ClearMeal(PartnerFood);
        PackerFood = PartnerFood = null;
    }

    private static void ClearMeal(PickUpInteractable item)
    {
        if (!item)
            return;
        if (!item.IsSpawned)
        {
            // 原版吃完只停用预制体。
            Object.Destroy(item.gameObject);
            return;
        }
        var holder = item.HeldBy;
        if (holder && holder.HeldObject == item)
            item.Drop(holder);
        foreach (var action in item.GetComponents<Interactable>())
        {
            if (action.IsTimingVar.Value && action.InteractingPlayer)
                action.StopInteract(action.InteractingPlayer);
            foreach (var player in _game.AllPlayerControllers)
            {
                if (!player || !player.IsSpawned)
                    continue;
                player.PossibleInteractables.Remove(action);
                player.LastInteractedInteractables.Remove(action);
            }
        }
        item.NetworkObject.Despawn();
    }

    internal static byte CurtainSite { get; set; } = 1;
    private static (BigRotatingDoorInteractable Door, bool Open, float Angle) _practiceDoor;

    private static void PrepareDoorman()
    {
        // 门板转开后也瞄准固定的门洞，在远离铰链的一侧留出直行空间。
        DoorCurtain.Geometry(CurtainSite, out var center, out var rotation, out _);
        var forward = rotation * Vector3.forward;
        var aim = center - rotation * Vector3.right * .12f;
        var door = DoorCurtain.Leaf(CurtainSite);
        if (door)
        {
            _practiceDoor = (door, door.IsOpenVar.Value, door.OpenAmountVar.Value);
            if (!door.IsFullyOpen)
                door.ToggleDoorServerRpc(forward, false);
        }
        FaceChef(Floor(aim - forward * 1.35f), aim);
    }

    internal static void EndDoorman()
    {
        var (door, open, angle) = _practiceDoor;
        _practiceDoor = default;
        if (!door || !door.IsSpawned)
            return;
        // 恢复上课前的开度和方向，包括鼠留下的小门缝。
        door.IsOpenVar.Value = open;
        door.OpenAmountVar.Value = angle;
    }
}
