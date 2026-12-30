using RatLab.Advanced;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // Begin 已选定传菜间，Place 才会搭好箱堆并发出 AnnexReady。两次调用之间不推进游戏帧。
    private static System.Action CheckOvenOrder(bool baseFirst)
    {
        string order = baseFirst ? "base then oven" : "oven first";
        var rat = Exercises.Mice[0];
        var ring = Ring();
        var oven = GameObject.Find("/Microwave (1)").transform;
        var plug = GameObject.Find("/PlugWithCord (3)").transform;
        var outlet = GameObject.Find("/Outlet (13)").transform;
        var kitchen = GameObject.Find("/Microwave").transform;
        var safe = Object.FindAnyObjectByType<SafeInteractable>().transform;
        bool ready = NativeReorder.Layout == 5 && NativeAnnex.Room == 0 && Restaurant.Layout == 0 &&
            GameManager.instance.IsHost && rat.IsControlled && Session.Epoch != 0 && !LocalView.InMatch &&
            !ring.HeldBy && !rat.HeldObject && ring.CanBeInteractedBy(rat);
        Check($"pantry {order} starts before construction with a free ring", ready);
        if (!ready)
            return null;

        var kitchenHome = kitchen.position;
        var plugHome = plug.position;
        var outletHome = outlet.position;
        var ovenHome = new Vector3(-5.27f, 1.133f, -18.315f);
        bool At(Vector3 offset) => Near(oven.position, ovenHome + offset) && Near(plug.position, plugHome + offset) &&
            Near(outlet.position, outletHome + offset) && Near(kitchen.position, kitchenHome);

        int plan = Seating.Compose(2, 58);
        int shifted = Seating.SetOven(plan, true);
        Restaurant.Apply(baseFirst ? plan : shifted);
        var last = ring.LastHeldBy;
        ring.PickupServerRpc(new(rat), rat.OwnerClientId);
        var heldAt = ring.transform.position;
        bool Held() => rat.HeldObject == ring && ring.HeldBy == rat && Near(ring.transform.position, heldAt);
        // 58 号方案把保险箱移到原储藏室。整套重摆后即便坐标相同，hasChanged 也会暴露二次移动。
        safe.hasChanged = false;
        if (baseFirst)
            Restaurant.Apply(shifted);
        Check($"pantry {order} keeps the base layout until the crates exist",
            Restaurant.Layout == plan && RestaurantMap.WaitingForOven && At(Vector3.zero) && Held() &&
            Near(safe.position, new Vector3(-.65f, .164f, -22.38f)));

        // 整厅课没有职业。按纯任务局的 TaskFrame.Expand 回显已落地的摆位，走练习房的本机投递。
        Session.Send(rat.OwnerClientId, new Frame
        {
            Phase = Phase.Tasks,
            Actor = rat.NetworkObjectId,
            Layout = Restaurant.Layout,
            TaskProgress = ServiceTask.Progress,
            GoalLockUntil = GoalLock.Until,
            Features = Plugin.Features,
            Tuning = Tuning.Defaults,
            Style = ChefStyle.None,
            TrapMeters = -1,
            BreathWait = -1
        });
        Check($"pantry {order} local host echo leaves the oven pending",
            LocalView.InMatch && !LocalView.HasRoles && Restaurant.Layout == plan && RestaurantMap.WaitingForOven &&
            At(Vector3.zero) && Held() && !safe.hasChanged);

        return () =>
        {
            try
            {
                bool Moved() => Restaurant.Layout == shifted && !RestaurantMap.WaitingForOven &&
                    NativeAnnex.IsAnnexOven(ServiceTask.Ovens) &&
                    At(new Vector3(-8, 0, 6));
                Check($"pantry {order} moves the original oven and power on readiness, layout={Restaurant.Layout} at {oven.position:F3}",
                    Moved());
                Restaurant.Apply(shifted);
                Check($"pantry {order} repeated frame preserves the held ring and leaves the safe untouched",
                    Moved() && Held() && !safe.hasChanged);
            }
            finally
            {
                if (ring.HeldBy == rat)
                    ring.Drop(rat);
                ring.LastHeldBy = last;
                LocalView.Receive(default);
            }
            Check($"pantry {order} restores the oven and releases the ring",
                !LocalView.InMatch && !RestaurantMap.WaitingForOven && Restaurant.Layout == 0 &&
                At(Vector3.zero) && !ring.HeldBy && !rat.HeldObject);
        };
    }
}
