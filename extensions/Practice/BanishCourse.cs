using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static class BanishCourse
{
    internal static readonly Vector3 Spawn = new(48, 2, 44);
    private const float Drop = .32f, Radius = RopeRound.Radius;
    private const float Half = 1.05f, Rail = 1.21f, Edge = -RopeRound.Step * (RopeRound.Limit - .5f);
    private const float Front = RopeRound.Front + .32f;
    private const int Iron = 0x302838, Steel = 0x635669, Brass = 0xe39d46, Cream = 0xffe4a8;
    internal static float LavaY => Spawn.y - Drop;
    private static GameObject _root;
    private static Transform _rope, _shadow, _fringe, _arms;
    private static readonly Transform[] Cables = new Transform[3], Cues = new Transform[3];
    private static RopeVisual _art;
    private static readonly GameObject[] Lamps = new GameObject[RopeRound.Limit];

    internal static void Build(RopeRound game)
    {
        Clear();
        _root = new GameObject("RatLab · Banish");
        _root.SetActive(false);
        try
        {
            var root = _root.transform;
            // 原房地板直接承接落进熔岩的鼠，木台只有一块连续的承重面。
            var wood = TrialRoom.BuildShell(root, Spawn + new Vector3(0, -Drop, -.60f), "plankje (4)");
            _root.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
            NativeRoomComposer.Panel(root, wood, Quaternion.LookRotation(Vector3.up, Vector3.back),
                Spawn + new Vector3(0, -Drop * .5f, (Front + Edge) * .5f), new Vector3(Half * 2, Drop, Front - Edge));
            _art = new RopeVisual(root, wood.GetComponent<MeshRenderer>().sharedMaterial);
            _art.Lava(.006f - Drop);
            _art.Bake("Lava").position = Spawn;
            Frame();
            Deck();
            Cable();
            Draw(game);
            _root.SetActive(true);
            Physics.SyncTransforms();
        }
        catch
        {
            Clear();
            throw;
        }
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
        _rope = _shadow = _fringe = _arms = null;
        System.Array.Clear(Cables, 0, Cables.Length);
        System.Array.Clear(Cues, 0, Cues.Length);
        System.Array.Clear(Lamps, 0, Lamps.Length);
    }

    internal static void Draw(RopeRound game)
    {
        var point = Spawn + Vector3.forward * game.RopeZ;
        _rope.position = point + Vector3.up * (game.Top - Radius);
        _shadow.position = point + Vector3.up * (.024f - (game.RopeZ < Edge ? Drop : 0));
        bool visible = game.RopeZ > RopeRound.Back;
        bool signal = game.Pace == RopePace.Normal && !game.Fell && game.Resolved < RopeRound.Count;
        Show(_shadow.gameObject, visible);
        Show(_arms.gameObject, visible);
        _arms.localScale = new Vector3(1, game.Top - Radius, 1);
        for (int i = 0; i < Cables.Length; i++)
        {
            Show(Cables[i].gameObject, visible && i == (int)game.Kind);
            Show(Cues[i].gameObject, signal && i == (int)game.Cue);
        }
        // 网带以上沿为原点，底沿始终留出站立高度。中绳的垂带一直拖到台面。
        if (game.Kind == RopeKind.High)
            Cables[(int)game.Kind].localScale = new Vector3(1, game.Top - RopeRound.HighBottom, 1);
        else if (game.Kind == RopeKind.Medium)
            _fringe.localScale = new Vector3(1, game.Top - Radius, 1);
        for (int i = 0; i < Lamps.Length; i++)
            Show(Lamps[i], i >= game.Misses);

        static void Show(GameObject obj, bool active)
        {
            if (obj.activeSelf != active)
                obj.SetActive(active);
        }
    }

    private static void Cable()
    {
        _rope = new GameObject("RatLab · Rope").transform;
        _rope.SetParent(_root.transform, false);
        for (int s = -1; s <= 1; s += 2)
        {
            _art.Box(Iron, s * Rail, -.5f, 0, .135f, 1, .14f);
            _art.Box(Brass, s * Rail, -.5f, -.07f, .035f, .9f, .012f);
        }
        _arms = _art.Bake("Rail arms");
        _arms.SetParent(_rope, false);
        for (int i = 0; i < Cables.Length; i++)
        {
            var kind = (RopeKind)i;
            int tint = kind switch { RopeKind.Low => 0x45ede0, RopeKind.Medium => 0xffb236, _ => 0xff5748 };
            bool high = kind == RopeKind.High;
            _art.Braid(Rail, tint, high ? -Radius : 0);
            if (high)
            {
                _art.Braid(Rail, tint, Radius - 1);
                for (int j = -4; j < 4; j++)
                    _art.Panel(tint, new Vector3((j + .5f) * .30f, -.5f, 0),
                        new Vector3(j % 2 == 0 ? .28f : -.28f, .92f, 0), Vector3.right * .042f);
            }
            var cable = Cables[i] = _art.Bake("Braid");
            cable.SetParent(_rope, false);
            if (high)
                cable.localPosition = Vector3.up * Radius;
            if (kind == RopeKind.Medium)
            {
                for (int j = -5; j < 5; j++)
                    _art.Box(tint, (j + .5f) * .215f, -.50f, 0, .038f, .98f, .018f);
                _fringe = _art.Bake("Tassels");
                _fringe.SetParent(cable, false);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * Rail;
                _art.Reel(Iron, x, .22f, .115f);
                _art.Reel(Brass, x, .155f, .122f);
                _art.Reel(tint, x, .065f, .126f);
                _art.Reel(Brass, s * (Rail - .15f), .085f, .064f);
            }
            var reel = _art.Bake("Spools");
            reel.SetParent(cable, false);
            if (high)
                reel.localPosition = Vector3.down * Radius;
            var sign = new Vector3(0, 1.62f, Front - .138f);
            if (high)
                _art.Panel(tint, sign, Vector3.up * .12f, Vector3.right * .72f);
            else
                for (int n = 0; n <= i; n++)
                    for (int s = -1; s <= 1; s += 2)
                        _art.Panel(tint, sign + new Vector3(s * .17f, .11f * (i - 2 * n), 0),
                            Vector3.up * .093f, new Vector3(.34f, -s * .15f, 0));
            Cues[i] = _art.Bake("Cue " + kind);
            Cues[i].position = Spawn;
        }
        _art.Panel(0x1e1822, Vector3.zero, Vector3.forward * .075f, Vector3.right * (2 * Half));
        _shadow = _art.Bake("Rope shadow");
    }

    private static void Deck()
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
        _art.Bake("Takeoff").position = Spawn;
        for (int i = 0; i < Lamps.Length; i++)
        {
            int color = i switch { 0 => 0x9be493, 1 => 0xffbe4c, _ => 0xff6841 };
            for (int s = -1; s <= 1; s += 2)
                for (int n = 0; n < Lamps.Length - i; n++)
                    _art.Box(color, s * (.53f + n * .16f), .013f, -i * RopeRound.Step, .11f, .01f, .12f);
            for (int s = -1; s <= 1; s += 2)
                _art.Box(color, s * (.55f + .14f * i), 1.62f, Front - .14f, .085f, .12f, .018f);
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
                foreach (float y in new[] { .18f, .90f, 1.24f })
                    _art.Box(Cream, s * 1.50f, y, z, .16f, .026f, .16f);
            }
        }
        _art.Box(Iron, 0, .88f, Front, Rail * 2, 2.16f, .24f);
        _art.Box(Steel, 0, 1.97f, Front, Rail * 2, .075f, .29f);
        _art.Bake("Furnace").position = Spawn;
    }
}
