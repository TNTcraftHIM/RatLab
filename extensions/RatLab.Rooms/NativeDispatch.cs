using System;
using System.Linq;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>三门配货间。搬动旧货架、原刷物点和两扇门前的箱子，保留厨师绕架与鼠穿架两种走法。</summary>
internal static class NativeDispatch
{
    internal const int Layout = ShortcutRoute.DispatchLayout;
    internal const string RootName = "RatLab · Dispatch";
    // 地图模块按任务编号认原件，无需引用任务插件。
    private const GameGoal Paper = (GameGoal)1009, Flour = (GameGoal)1010;
    private const string SouthSack = "flour_sack (2)", NorthSack = "flour_sack (3)";
    internal static readonly Vector3 Kitchen = new(-6, 0, -10);
    // 北货架下层的西沿。地图只提供坐标，是否搬动原铃由任务摆位决定。
    internal static readonly Vector3 BellPoint = new(-9.24f, .384f, -11.845f);
    internal static readonly Bounds Area = new(new Vector3(-9, 2.4f, -12), new Vector3(6, 5.2f, 10));
    internal static string Name => AnnexNames.Words["rooms.dispatch"];
    private static bool MovedRack => NativeReorder.WithEastLoop || NativeReorder.WithOpenKitchen;
    internal static bool HasAlternateStations => NativeReorder.WithDispatch || MovedRack;

    internal static string AlternateStation(GameGoal goal, Location room, out Vector3 point)
    {
        point = default;
        // 洗杯后廊和南巷占用同一区域。打烊搬家沿用开放厨房的南巷。
        if (goal == Paper && room == Location.RestRoom && MovedRack)
        {
            var rack = GameObject.Find("paper dispenser");
            if (!rack || !NativeEastLoop.Area.Contains(rack.transform.position))
                return null;
            point = rack.transform.position;
            return NativeReorder.WithEastLoop ? NativeEastLoop.Name : AnnexNames.Words["rooms.south-alley"];
        }
        if (!NativeReorder.WithDispatch)
            return null;
        // 电话、戒指也能抽到办公室。只有服务铃改放到北货架上。
        if (goal == GameGoal.RingBell && room == Location.BackOffice)
            point = BellPoint;
        else if (goal == Flour && room == Location.Kitchen)
        {
            // 任务只查这组原件搬去了哪间房。落点取自已搬好的货架，具体剩余哪袋由任务判断。
            var sack = GameObject.Find(NorthSack) ?? GameObject.Find(SouthSack);
            if (!sack || !Area.Contains(sack.transform.position))
                return null;
            point = sack.transform.position;
        }
        else
            return null;
        return Name;
    }

    internal static void Select(NativeReorder.Plan plan)
    {
        // 物品和食物都在 InitializeWorld 内抽取。连同两季货物在前缀选齐，统一由 Plan 提交和复位。
        var byName = plan.All.Where(t => t && (!t.parent || !t.parent.parent)).ToLookup(t => t.name);
        void Shift(Vector3 delta, params (string Path, float X, float Z)[] items)
        {
            foreach (var (path, x, z) in items)
            {
                int slash = path.IndexOf('/');
                string parent = slash < 0 ? null : path.Substring(0, slash);
                string name = path.Substring(slash + 1);
                var item = byName[name].SingleOrDefault(t =>
                    (t.parent ? t.parent.name == parent : parent == null) &&
                    Mathf.Abs(t.position.x - x) < .01f && Mathf.Abs(t.position.z - z) < .01f);
                if (!item || (name.StartsWith("FoodSpawn", StringComparison.Ordinal) && !item.GetComponent<FoodSpawn>()) ||
                    (name.StartsWith("ItemSpawn", StringComparison.Ordinal) &&
                        (!item.TryGetComponent<ItemSpawn>(out var spawn) || spawn.MySpawnType != ItemSpawnType.Any)))
                    throw new InvalidOperationException($"Missing dispatch fixture {path} at ({x}, {z}).");
                plan.Move(item, item.position + delta, Quaternion.identity);
            }
        }

        // 原货架下面的食品安全告示挂到新厨房门对面。原平面法线是 +Y，图案上沿朝局部 -Z。
        var notice = byName["Plane (2)"].SingleOrDefault(t => !t.parent &&
            (t.position - new Vector3(-5.359f, .0014f, -9.37466f)).sqrMagnitude < .0001f);
        if (!notice || !notice.TryGetComponent<MeshRenderer>(out var paper) || !paper.sharedMaterial ||
            paper.sharedMaterial.name != "food_safety_notice" || !notice.GetComponent<MeshCollider>())
            throw new InvalidOperationException("Missing original food safety notice.");
        var upright = Quaternion.LookRotation(Vector3.down, Vector3.right);
        plan.Move(notice, new Vector3(-11.796f, 1.72f, -10), upright * Quaternion.Inverse(notice.rotation));

        // 两架南北相接。整组只平移，所有层板、箱装食品和刷新点保持原始相对位置。
        Shift(new(-3.757f, 0, -2.42f),
            ("stellingkast (12)", -5.243f, -9.179f), ("stellingkast (11)", -5.243f, -10.978f),
            ("packaged_cheese", -5.116f, -11.304f), ("packaged_cheese (1)", -5.116f, -11.304f),
            ("pork_sausages", -5.108f, -8.967f), ("pork_sausages (1)", -5.108f, -10.648f),
            ("pork_sausages (2)", -5.108f, -10.648f), ("minced_meat", -5.140f, -9.529f),
            ("chicken_stock (1)", -5.103f, -10.685f), ("chicken_stock (2)", -5.371f, -10.685f),
            ("chicken_stock (3)", -5.103f, -11.121f), ("rice (8)", -5.205f, -9.5f),
            ("rice (7)", -5, -9.154f), ("butter", -4.964f, -9.702f), ("butter (1)", -5.27f, -9.702f),
            (SouthSack, -5.243f, -10.860f), (NorthSack, -4.968f, -9.093f),
            ("ActiveForHolidays/gift2", -4.953f, -9.125f), ("ActiveForHolidays/gift2 (5)", -5.176f, -10.867f),
            ("FoodSpawn (1)", -5.236f, -8.755f), ("FoodSpawn (2)", -5.411f, -8.755f),
            ("FoodSpawn (3)", -5.11f, -11.559f), ("FoodSpawn (4)", -5.11f, -11.106f),
            ("FoodSpawn (5)", -5.11f, -11.513f));

        // 空出两个旧管口。箱子放在门旁，不复制也不销毁，节日时仍由原主题组选择礼物箱。
        Shift(new(1.05f, 0, -2.27f),
            ("cardboardbox (16)", -9.037f, -6.029f), ("box_1 (1)", -9.208f, -6.134f),
            ("cardboardbox (17)", -8.078f, -5.508f), ("box_flat (1)", -8.020f, -5.690f));
        Shift(new(-5.75f, 0, -.60f),
            ("InactiveForHolidays/kratje (6)", -5.349f, -15.338f),
            ("InactiveForHolidays/kratje (10)", -5.355f, -15.382f),
            ("ActiveForHolidays/gift_enterable", -5.316f, -15.448f),
            ("ItemSpawn (15)", -5.34f, -15.34f));
        Shift(new(-6.75f, 0, .1f), ("CardboardStack (1)/cardboardbox_with_hole (3)", -4.199f, -8.430f));
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        NativeAnnex.DrawOutline(plan, Area);
        plan.MoveStorageLabel();
        plan.Cut(Kitchen, 1.30f, 1.20f);
        plan.Furniture(new Vector3(-9, 0, -12.50f), 1, 3.54f);
        // 英文名比房间宽，折成两行才能用原版字号。右沿离厨房门洞约半米。
        plan.Label(new Vector3(-9, 0, -9.20f), () => Name, 5f, 3.6f, wrap: true);
    }
}
