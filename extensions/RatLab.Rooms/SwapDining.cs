using System;
using System.Linq;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>成组移动前厅桌椅和独立投放点。保留吧台和原门洞。</summary>
internal static class SwapDining
{
    private static bool Central => NativeReorder.Layout == 4 || NativeReorder.WithPantry;
    internal static Quaternion Yaw => Quaternion.Euler(0, 90, 0);

    // 长桌的根在椅背。用两只原蜡烛的中点旋转，桌边的独立任务、牌位和座椅共用此变换。
    internal static Vector3 Point(Vector3 p) =>
        (Central ? new Vector3(8.50f, 0, 1.28f) : new Vector3(12.90f, 0, -7.30f)) +
        Yaw * (p - new Vector3(12.698f, 0, -7.881f));

    internal static void Select(NativeReorder.Plan plan)
    {
        Transform Find(string path, float x, float z)
        {
            int split = path.IndexOf('/');
            string root = split < 0 ? path : path.Substring(0, split);
            var origin = plan.Roots.SingleOrDefault(obj => obj.name == root);
            var t = origin ? origin.transform : null;
            if (t && split >= 0)
                t = t.Find(path.Substring(split + 1));
            if (!t || Mathf.Abs(t.position.x - x) > .025f || Mathf.Abs(t.position.z - z) > .025f)
                throw new InvalidOperationException($"Missing restaurant furniture at ({x}, {z}) for {path}.");
            return t;
        }

        void Banquet(string name, float x, float z)
        {
            var t = Find(name, x, z);
            plan.Move(t, Point(t.position), Yaw);
        }

#if RATLAB_PRACTICE
        if (NativeReorder.WithFourTables)
        {
            Window(11.65f, 4.70f);
            Entrance();
            Reserved(4.15f, 5.75f, -27);
            // 调味瓶挂在另一张桌下。只带走这一对，保留长桌、酒瓶点和壁炉两侧的座椅。
            Set(4.45f, 4.137f, 10.40f, .90f, 0,
                ("ReadyTable_2p (2)", 4.45f, 4.137f),
                ("stoel_thick (7)", 3.523f, 4.216f),
                ("stoel_thick (8)", 5.297f, 4.101f),
                ("Bar/ItemSpawn (13)", 4.243f, 4.704f),
                ("MenuTable/Zoutmolen (4)", 4.624f, 3.6143f),
                ("MenuTable/Pepermolen (4)", 4.518f, 4.4733f));
            return;
        }
#endif

        Banquet("BigTable", 13.264f, -5.970f);
        Banquet("stoel_thick (13)", 11.677f, -7.269f);
        Banquet("stoel_thick (17)", 13.491f, -8.302f);
        Banquet("ReservedSignSpawn", 12.781f, -7.990f);
        Banquet("ExtinguishCandlesGoal", 13.824f, -5.807f);
        Banquet("menu (5)", 13.085f, -9.072f);
        Banquet("coffee (7)", 12.626f, -7.467f);
        Banquet("Lamp (19)", 12.640f, -7.411f);
        Banquet("ActiveForHolidays/Spot Light (1)", 12.970f, -5.972f);

        // 中央布局把两组桌椅分别放到原宴会长桌的两端，留出通往东窗的横向过道。
        Window(Central ? 12.60f : 10.52f, Central ? -6.40f : 5.43f);
        Entrance();
        Reserved(Central ? 12.60f : 8.05f, Central ? -8.83f : 1.42f, Central ? 150 : 75);

        // 壁炉桌名下还有三个吧台上方的食物点，桌子留在原地，只收进左椅给厨师让路。
        Set(5.008f, -1.595f, 5.14f, -1.66f, -22,
            ("chair_v2 (66)", 5.008f, -1.595f));
        if (Central)
            Set(6.26f, .39f, 6.66f, -.65f, 45,
                ("chair_v2 (67)", 6.26f, .39f));

        void Set(float x, float z, float toX, float toZ, float turn,
            params (string Path, float X, float Z)[] pieces)
        {
            var delta = Quaternion.Euler(0, turn, 0);
            var offset = new Vector3(toX, 0, toZ) - delta * new Vector3(x, 0, z);
            foreach (var piece in pieces)
            {
                var t = Find(piece.Path, piece.X, piece.Z);
                plan.Move(t, offset + delta * t.position, delta);
            }
        }

        // 菜单、加餐点和节日礼盒都在窗边四人桌上，实际层级独立于餐桌。
        void Window(float x, float z) => Set(8, 7.4f, x, z, 90,
            ("ReadyTable (6)", 7.805f, 7.400f),
            ("stoel_thick (2)", 8.880f, 7.800f),
            ("stoel_thick (9)", 8.816f, 6.803f),
            ("stoel_thick (10)", 7.098f, 6.904f),
            ("stoel_thick (11)", 7.181f, 7.942f),
            ("menu (7)", 7.500f, 6.275f),
            ("FoodSpawn (24)", 8.241f, 7.760f),
            ("ActiveForHolidays/gift1 (4)", 8.008f, 8.316f));

        // 该桌的随机拾取点挂在吧台下。只挪这个标记，吧台其余物件和拾取点留在原位。
        void Entrance() => Set(10.735f, 4.940f, 7.98f, 7.43f, 45,
            ("ReadyTable_2p (3)", 10.735f, 4.940f),
            ("stoel_thick", 11.321f, 5.429f),
            ("stoel_thick (1)", 9.746f, 4.076f),
            ("menu (9)", 10.694f, 5.819f),
            ("Bar/ItemSpawn (14)", 10.302f, 5.220f));

        void Reserved(float x, float z, float turn) => Set(10.035f, 1.040f, x, z, turn,
            ("ReadyTable_2p (4)", 10.035f, 1.040f),
            ("stoel_thick (15)", 9.136f, 1.407f),
            ("stoel_thick (16)", 10.890f, .501f),
            ("ReservedSignSpawn (4)", 10.226f, 1.561f));
    }
}
