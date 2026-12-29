using UnityEngine;

namespace RatLab.Advanced;

internal static class BanishCourse
{
    internal static Vector3 Spawn => ExileStage.Spawn;
    private const float Drop = ExileStage.Drop, Radius = RopeRound.Radius;
    private const float Half = 1.05f, Rail = 1.21f, Edge = -RopeRound.Step * (RopeRound.Limit - .5f);
    private const float Front = RopeRound.Front + .32f, Crossbar = 2f;
    private const int Iron = 0x302838, Steel = 0x635669, Brass = 0xe39d46, Twine = 0x59d7c8;
    internal static float LavaY => ExileStage.LavaY;
    private static GameObject _root;
    private static Transform _rope, _shadow, _cords, _arms, _upper, _upperCords;
    private static RopeVisual _art;
    private static readonly GameObject[] Lamps = new GameObject[RopeRound.Limit];

    internal static void Build(RopeRound game)
    {
        _root = new GameObject(game == null ? "RatLab · Orders" : "RatLab · Banish");
        _root.SetActive(false);
        var root = _root.transform;
        var room = new GameObject("RatLab · Room").transform;
        room.SetParent(root, false);
        room.position = Spawn;
        if (game == null)
            DuelStageRoom.Build(room, cover: false);
        else
        {
            // 原房地板直接承接落进熔岩的鼠，木台只有一块连续的承重面。
            room.position += new Vector3(0, -Drop, -.60f);
            var wood = DuelStageRoom.Build(room, cover: false, prop: "plankje (4)");
            _root.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
            DuelStageRoom.Panel(root, wood, Quaternion.LookRotation(Vector3.up, Vector3.back),
                Spawn + new Vector3(0, -Drop * .5f, (Front + Edge) * .5f), new Vector3(Half * 2, Drop, Front - Edge));
            _art = new RopeVisual(root, wood.GetComponent<MeshRenderer>().sharedMaterial);
            _art.Lava(.006f - Drop);
            _art.Bake("Lava").position = Spawn;
            Frame();
            Deck(game.Gap);
            Cable(game.Gap);
            _art.FinishBuild();
            Draw(game);
        }
        _root.SetActive(true);
        Physics.SyncTransforms();
    }

    internal static void Clear()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _art?.Clear();
        _art = null;
        _root = null;
        _rope = _shadow = _cords = _arms = _upper = _upperCords = null;
        System.Array.Clear(Lamps, 0, Lamps.Length);
    }

    internal static void Draw(RopeRound game)
    {
        var point = Spawn + Vector3.forward * game.RopeZ;
        float axis = game.Top - Radius;
        _rope.position = point + Vector3.up * axis;
        _shadow.position = point + Vector3.up * (.024f - (game.RopeZ < Edge ? Drop : 0));
        // 用绳子朝向开口的内沿对齐判定。两根绳共用一个滑架，始终在同一个平面上扫过。
        _cords.localScale = new Vector3(1, axis - game.Bottom, 1);
        if (game.Gap)
        {
            float upperAxis = game.Ceiling + Radius;
            _upper.localPosition = Vector3.up * (upperAxis - axis);
            _arms.localPosition = _upperCords.localPosition = Vector3.up * (Crossbar - axis);
            _upperCords.localScale = new Vector3(1, Crossbar - upperAxis, 1);
        }
        else
            _arms.localScale = new Vector3(1, axis, 1);
        bool visible = game.RopeZ > RopeRound.Back;
        Show(_rope.gameObject, visible);
        Show(_shadow.gameObject, visible);
        for (int i = 0; i < Lamps.Length; i++)
            Show(Lamps[i], i >= game.Misses);

        static void Show(GameObject obj, bool active)
        {
            if (obj.activeSelf != active)
                obj.SetActive(active);
        }
    }

    private static void Cable(bool gap)
    {
        _rope = new GameObject("RatLab · Rope").transform;
        _rope.SetParent(_root.transform, false);
        for (int s = -1; s <= 1; s += 2)
        {
            _art.Box(Iron, s * Rail, -.5f, 0, .135f, 1, .14f);
            _art.Box(Brass, s * Rail, -.5f, -.07f, .035f, .9f, .012f);
        }
        if (gap)
            _art.Box(Steel, 0, 0, 0, Rail * 2 + .14f, .028f, .14f);
        _arms = _art.Bake("Rail arms");
        _arms.SetParent(_rope, false);
        if (gap)
            _arms.localScale = new Vector3(1, Crossbar, 1);
        _art.Braid(Rail, Twine);
        var braid = _art.Bake("Braid");
        braid.SetParent(_rope, false);
        // 正中留出准星，两线净距小于鼠的宽度。
        for (int i = -6; i < 6; i++)
            _art.Box(Twine, (i + .5f) * .18f, -.5f, 0, .016f, 1, .016f);
        _cords = _art.Bake("Cords");
        _cords.SetParent(_rope, false);
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * Rail;
            _art.Reel(Iron, x, .22f, .115f);
            _art.Reel(Brass, x, .155f, .122f);
            _art.Reel(Twine, x, .065f, .126f);
            _art.Reel(Brass, s * (Rail - .15f), .085f, .064f);
        }
        var spools = _art.Bake("Spools");
        spools.SetParent(_rope, false);
        if (gap)
        {
            _upper = RopeVisual.Copy(braid, "Upper braid", _rope);
            RopeVisual.Copy(spools, "Upper spools", _upper);
            _upperCords = RopeVisual.Copy(_cords, "Upper cords", _rope);
        }
        _art.Panel(0x1e1822, Vector3.zero, Vector3.forward * .075f, Vector3.right * (2 * Half));
        _shadow = _art.Bake("Rope shadow");
    }

    private static void Deck(bool gap)
    {
        float mid = (Edge + Front) * .5f;
        for (int s = -1; s <= 1; s += 2)
        {
            _art.Box(Iron, s * Half, -.06f, mid, .085f, .14f, Front - Edge);
            _art.Box(Brass, s * Half, .012f, mid, .035f, .008f, Front - Edge);
            for (float z = .48f; z < Front; z += .4f)
                _art.Box(Steel, s * .92f, .004f, z, .14f, .008f, .035f);
            for (float z = .85f; z < Front; z += .84f)
                _art.Panel(0xb18458, new Vector3(s * .64f, .006f, z), Vector3.forward * .055f,
                    new Vector3(.30f, 0, s * .16f));
        }
        // 后缘警戒带与最后一格贴齐。每退一步，身前的一对指示灯熄灭。
        _art.Box(Iron, 0, -.055f, Edge + .05f, 2 * Half, .12f, .11f);
        for (int i = -5; i <= 5; i++)
            _art.Panel(Brass, new Vector3(i * .18f, .009f, Edge + .05f),
                new Vector3(.06f, 0, .108f), Vector3.right * .09f);
        for (int i = 0; i < Lamps.Length; i++)
            for (int s = -1; s <= 1; s += 2)
                _art.Box(Iron, s * .69f, .004f, -i * RopeRound.Step, .56f, .008f, .21f);
        // 跳缝的上绳从炉口掠过，把剩余机会灯移到轨道外侧。
        if (gap)
            for (int s = -1; s <= 1; s += 2)
                _art.Box(Iron, s * 1.74f, 1.62f, Front - .06f, .68f, .21f, .13f);
        _art.Bake("Takeoff").position = Spawn;
        float firstLamp = gap ? 1.60f : .55f;
        for (int i = 0; i < Lamps.Length; i++)
        {
            int color = i switch { 0 => 0x9be493, 1 => 0xffbe4c, _ => 0xff6841 };
            for (int s = -1; s <= 1; s += 2)
                for (int n = 0; n < Lamps.Length - i; n++)
                    _art.Box(color, s * (.53f + n * .16f), .013f, -i * RopeRound.Step, .11f, .01f, .12f);
            for (int s = -1; s <= 1; s += 2)
                _art.Box(color, s * (firstLamp + .14f * i), 1.62f, Front - .14f, .085f, .12f, .018f);
            var lamp = _art.Bake("Safety lights");
            lamp.position = Spawn;
            Lamps[i] = lamp.gameObject;
        }
    }

    private static void Frame()
    {
        float end = RopeRound.Back - .16f;
        for (int s = -1; s <= 1; s += 2)
        {
            float x = s * Rail;
            float mid = (end + Front) * .5f;
            _art.Box(Iron, x, -.05f, mid, .225f, .17f, Front - end);
            _art.Box(Steel, x, .04f, mid, .135f, .02f, Front - end);
            _art.Box(Iron, x, -.05f, end, .35f, .52f, .18f);
            _art.Box(Brass, x, .22f, end, .36f, .045f, .19f);
            // 两侧炉篦露出火红的沟槽，远端立柱的格栅与轨道入口对齐。
            for (int i = 0; i < 2; i++)
                _art.Box(Iron, s * (2.43f + 1.32f * i), -.18f, -.60f, .16f, .32f, 10);
            for (int i = 0; i < 40; i++)
                _art.Box(Iron, s * 3.09f, -.10f, -5.48f + .25f * i, 1.26f, .065f, .165f);
            _art.Box(Iron, x, .84f, Front, .52f, 2.32f, .37f);
            _art.Box(Steel, x, 2.03f, Front, .58f, .12f, .42f);
            _art.Box(Brass, x, 1.90f, Front, .54f, .07f, .39f);
            for (int i = 0; i < 3; i++)
            {
                float z = 1.05f + i * 1.12f;
                _art.Box(Iron, s * 1.50f, .52f, z, .13f, 1.68f, .14f);
                _art.Box(0xfd7731, x, .49f + i * .145f, Front - .19f, .31f, .065f, .035f);
                // 每 20 厘米一道，不标记跳跃临界值。浅铜刻度在左上文字背后也不刺眼。
                for (int tick = 1; tick <= 6; tick++)
                    _art.Box(0xab8a6c, s * 1.50f, tick * .20f, z, .16f, .022f, .16f);
            }
        }
        _art.Box(Iron, 0, .88f, Front, Rail * 2, 2.16f, .24f);
        _art.Box(Steel, 0, 1.97f, Front, Rail * 2, .075f, .29f);
        _art.Bake("Furnace").position = Spawn;
    }
}
