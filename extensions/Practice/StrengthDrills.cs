using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static bool LaunchAlly { get; private set; }
    private static PickUpInteractable _practiceFood;

    private static void ClearStrengthFood()
    {
        if (!_practiceFood)
            return;
        // 原生吃完只反生成并停用物件，换餐时也要清掉留在场景里的空壳。
        if (_practiceFood.IsSpawned)
            _practiceFood.NetworkObject.Despawn();
        else
            Object.Destroy(_practiceFood.gameObject);
        _practiceFood = null;
    }

    private static void PrepareStrongman()
    {
        LaunchAlly = false;
        PlaceRushTargets();
        ServeCheese(Rat, PrefabManager.instance.CheeseTrianglePrefab, "G");
    }

    internal static void StrengthG() => ServeCheese(Rat, PrefabManager.instance.CheeseCubePrefab, "G");

    private static void ServeCheese(RatController rat, PickUpInteractable prefab, string key)
    {
        if (rat.HeldObject || rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.EnteredObject)
            return;
        ClearStrengthFood();
        if (!prefab || !prefab.HoldableByRat || !prefab.GetComponent<RatEatable>())
        {
            Room.Toast("没找到奶酪，试试餐厅里的食物");
            return;
        }
        _practiceFood = Object.Instantiate(prefab, rat.GetItemPosition(), Quaternion.identity);
        _practiceFood.NetworkObject.Spawn(destroyWithScene: true);
        _practiceFood.StartInteract(rat);
        if (_practiceFood.HeldBy != rat)
            Room.Toast($"没拿到奶酪，空手按 {key} 再试");
    }

    internal static void StrengthY()
    {
        var grip = Rat.GetComponentInChildren<RatPickupInteractable>();
        if (Chef.HeldRat == Rat)
            grip.DropRatServerRpc(new(Rat), new(Chef));
        else if (Rat.HeldObject)
            Room.Toast("先吃完或放下手里的东西");
        else if (!Chef.HeldRat && !Rat.IsStunnedOrDead() && !Rat.EnteredObject && !Rat.IsInCage())
            grip.PickUpRatServerRpc(new(Rat), new(Chef));
    }

    internal static void StrengthT()
    {
        if (Rat.IsHeldByChef || Rat.IsStunnedOrDead() || Rat.EnteredObject || Chef.HeldRat)
            return;
        LaunchAlly = !LaunchAlly;
        PlaceRushTargets();
    }

    private static void PlaceRushTargets()
    {
        // 与投手共用开阔地。正面只放一个目标，侧面的陪练不会抢先碰到冲锋路径。
        // 推厨师的起点后移 1.2 米，给击退留出空地，不改变抛队友的柜面落点。
        var start = Floor(_center + Vector3.left * (LaunchAlly ? 1.35f : 2.55f) + Vector3.back * .66f);
        var target = Floor(start + Vector3.right * (LaunchAlly ? .72f : 1.82f));
        var side = Floor(target + Vector3.forward * 1.1f);
        Chef.ControllingClientIdVar.Value = VesselSeat;
        Mice[1].ControllingClientIdVar.Value = VesselSeat;
        // 镜头略微上仰，起跳的队友和抛物线最高点都留在画面里。
        FaceRat(Rat, start, target + Vector3.up * .34f);
        FaceChef(LaunchAlly ? side : target, start);
        FaceRat(Mice[1], LaunchAlly ? target : side, start + Vector3.up * .1f);
        FaceRat(Mice[2], Floor(side + Vector3.right * .85f), target);
        FaceRat(Mice[3], Floor(side + Vector3.right * 1.35f), target);
        if (LaunchAlly)
        {
            // 缩低练习柜当台阶，落地和碰撞仍走正式冲锋。重练和换课由 Room.Select 清场。
            var floor = Floor(target + Vector3.right * 1.82f);
            PrepCounter.Place(false);
            if (PrepCounter.Root)
            {
                var step = PrepCounter.Root.transform;
                step.SetPositionAndRotation(floor - Vector3.up * .035f, Quaternion.Euler(0, 90, 0));
                step.localScale = new Vector3(.65f, .36f, 1.1f);
            }
        }
        else
            PrepCounter.Clear();
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }
}
