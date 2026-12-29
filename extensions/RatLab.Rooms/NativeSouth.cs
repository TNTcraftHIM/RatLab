#if RATLAB_PRACTICE
using System;
using System.Linq;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>隔离练习。厨房南门西移一格，水槽旁的藏身箱移到出餐窗边。</summary>
internal static class NativeSouth
{
    internal static readonly Vector3 OldDoor = new(-1, 0, -13);
    internal static readonly Vector3 Door = new(-3, 0, -13);
    internal const float Width = 1.20f;

    internal static void Select(NativeReorder.Plan plan)
    {
        // 在抽取食物之前选齐两季原件，统一交给 Plan 提交和复位。
        void Move(string path, Vector3 home, Vector3 delta, bool structural = false)
        {
            int split = path.IndexOf('/');
            string root = split < 0 ? path : path.Substring(0, split);
            var original = plan.Roots.SingleOrDefault(go => go && go.name == root);
            var item = original ? original.transform : null;
            if (item && split >= 0)
                item = item.Find(path.Substring(split + 1));
            if (!item || (item.position - home).sqrMagnitude > .0001f)
                throw new InvalidOperationException($"Missing south door fixture {path} at {home}.");
            if (structural && (!item.GetComponent<MeshRenderer>() ||
                !item.TryGetComponent<MeshCollider>(out var solid) || !solid.enabled || solid.isTrigger))
                throw new InvalidOperationException($"Unexpected south door panel {path}.");
            plan.Move(item, item.position + delta, Quaternion.identity);
        }

        // 墙根还带着地板或天花。只对移两面墙皮、踢脚线和整副门套，保留地下封边。
        var west = Door - OldDoor;
        Move("doorframe (1)", OldDoor, west, true);
        Move("doorway (8)/Plane.036", OldDoor + Vector3.forward, west, true);
        Move("doorway (8)/Cube.102", OldDoor + Vector3.forward, west, true);
        Move("doorway (9)/Plane.036", OldDoor + Vector3.back, west, true);
        Move("doorway (9)/Cube.102", OldDoor + Vector3.back, west, true);
        Move("wall (36)/Plane.021", Door + Vector3.forward, -west, true);
        Move("wall (40)/Plane.021", Door + Vector3.back, -west, true);

        // 只平移两米会把储藏室插座嵌进门框。三台冰箱各自保留门扇、灯和食物点。
        var store = Vector3.right * 2.41f;
        Move("Fridge (2)", new(-3.004f, .265f, -13.568f), store);
        Move("ThickPlugWithCord (2)", new(-4.453f, .312f, -13.252f), store);
        Move("Outlet (11)", new(-4.45f, .311f, -13.197f), store);

        var kitchen = Vector3.right * 2.39f;
        Move("Fridge", new(-2.703f, .265f, -12.436f), kitchen);
        Move("Fridge (1)", new(-3.922f, .265f, -12.436f), kitchen);
        Move("ThickPlugWithCord (3)", new(-1.9962f, .089f, -12.524f), kitchen);
        Move("ThickPlugWithCord (4)", new(-2.066f, .089f, -12.396f), kitchen);
        Move("Stekkerdoos (2)", new(-2.394f, .116f, -12.598f), kitchen);
        Move("Outlet (14)", new(-1.949f, .35f, -12.801f), kitchen);
        Move("ActiveForHolidays/gift1 (5)", new(-3.717f, 2.765f, -12.2704f), kitchen);

        Move("LightSwitch (2)", new(-2.109f, 1.6342f, -13.2f), west);
        Move("mayo (5)", new(-2.061f, .139f, -13.682f), Vector3.right * 3.56f);
        Move("chair_v2 (33)", new(1.104f, .627f, -14.112f), Vector3.left * 5.4f);
        var stack = Vector3.right * .53f;
        Move("cardboardbox (25)", new(.196f, -.03f, -14.045f), stack);
        Move("cardboardbox (26)", new(.196f, .449f, -14.045f), stack);
        Move("box_big (1)", new(.3757f, .915f, -13.96f), stack);
        Move("GarbageBags/garbagebag1", new(.5745f, .6265f, -12.2089f), Vector3.left * 4.87f);

        // 这个箱子卡在水槽和厨房笼之间。其余藏身点继续留在原位。
        Move("CardboardStack (1)/cardboardbox_with_hole (3)", new(-4.1994f, 0, -8.4303f),
            new(2.45f, 0, 10.4f));
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        // 原底图的南墙笔迹在实体北侧约 0.36 米，只替换两块墙板所在的四米。
        var ink = Vector3.forward * .36f;
        plan.Cut((Door + OldDoor) * .5f, 4, 1.30f);
        plan.Wall(Door + Vector3.left + ink, OldDoor + Vector3.right + ink, Door + ink, Width);
    }
}
#endif
