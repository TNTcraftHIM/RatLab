using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

// 低门和高门只是地标。成绩取自控制器经过门平面时的真实位置。
[HarmonyPatch]
internal static class FlightPitchCourse
{
    private const int Gold = 0xffb732, Teal = 0x31e5d0, White = 0xffefd6, Ink = 0x212e3c;
    private const float GoldHeight = 5.75f, TealHeight = 3.50f;
    private static readonly TextTable Copy = new(typeof(FlightPitchCourse), "glider-lesson");
    private static readonly Vector3 Floor = new(40, 1, 44);
    internal static readonly Vector3 Start = Floor + Vector3.up * 6.50f;
    private static readonly Vector3 AirDrop = Start + Vector3.right * .70f;
    internal static readonly Vector3 Near = Floor + new Vector3(6, 3.2f, 3);
    internal static readonly Vector3 Far = Floor + new Vector3(14, 2.4f, -1.8f);
    internal static GameObject Root { get; private set; }
    private static RopeVisual _paint;
    private static bool _kitchen, _started;
    private static Vector3 _previous, _launch;
    private static float _low, _rise, _horizontal, _vertical, _refresh;
    private static int _attempted, _passed;
    internal static int Passed => _passed;
    internal static float Rise => _rise;
    internal static string SteeringHint => Copy["glide"];

    internal static void Enter()
    {
        Clear();
        Root = new GameObject("RatLab · Dive");
        Root.SetActive(false);
        try
        {
            // 把练习室的连续地板、墙和吊灯放大为长 24、宽 12、净高 9.46 米的飞行区。
            var shell = new GameObject("Flight hall").transform;
            shell.SetParent(Root.transform, false);
            var wood = TrialRoom.BuildShell(shell, Vector3.zero, "plankje (4)");
            shell.localScale = new Vector3(3f, 2.2f, 1.2f);
            shell.position = Floor + Vector3.right * 9;
            Root.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
            _paint = new RopeVisual(Root.transform, wood.GetComponent<MeshRenderer>().sharedMaterial);
            Landing(wood, Start + Vector3.left * .68f, 0x46566c, 0, 1.66f);
            Landing(wood, Near, Gold, 1, 2.40f);
            Landing(wood, Far, Teal, 2, 2.40f);
            Markers();
            _paint.Bake("Flight lane").position = Floor;
            Root.SetActive(true);
            Place(Start);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    private static void Landing(Transform wood, Vector3 top, int tint, int bars, float length)
    {
        NativeRoomComposer.Panel(Root.transform, wood, Quaternion.LookRotation(Vector3.up, Vector3.back),
            top - Vector3.up * .1f, new Vector3(length, .20f, 2.40f));
        var p = top - Floor;
        float front = p.x - length * .50f;
        _paint.Box(tint, p.x, p.y, p.z, length, .008f, 2.40f);
        _paint.Box(tint, front, p.y - .1f, p.z, .014f, .20f, 2.40f);
        _paint.Box(Ink, p.x, p.y + .006f, p.z, length - .28f, .008f, 2.13f);
        for (int i = 0; i < bars; i++)
        {
            float z = p.z + (i - (bars - 1) * .5f) * .30f;
            _paint.Box(tint, p.x, p.y + .013f, z, .96f, .008f, .16f);
            _paint.Box(Ink, front - .012f, p.y - .10f, z, .01f, .20f, .16f);
        }
        for (int s = -1; s <= 1; s += 2)
        {
            _paint.Box(White, p.x, p.y + .012f, p.z + s * 1.13f, length - .08f, .008f, .028f);
            if (bars == 0)
                _paint.Box(Gold, front + length - .04f, p.y + .012f, p.z + s * .56f, .08f, .008f, 1.08f);
        }
    }

    private static void Markers()
    {
        // 两旁半米短线给俯冲和改平提供近景参照。中间不放碰撞体，不挡偏航。
        _paint.Box(Ink, 9f, .004f, 0, 23.86f, .006f, 11.86f);
        for (int s = -1; s <= 1; s += 2)
        {
            for (int i = 0; i < 40; i++)
            {
                int tint = i < 10 ? Gold : i < 17 ? Teal : 0x56819a;
                _paint.Box(tint, .5f * i, .010f, s * 1.50f, .045f, .008f, i % 2 == 0 ? .58f : .23f);
            }
            for (int i = -1; i <= 10; i++)
            {
                float x = i * 2;
                _paint.Box(0x31475a, x, .009f, s * 3.99f, .036f, .006f, 3.92f);
                _paint.Box(0x293748, x, 4.60f, s * 5.94f, .20f, 9.20f, .058f);
                for (int y = 1; y <= 8; y++)
                    _paint.Box(y % 2 == 0 ? White : 0x6a8d9c, x, y, s * 5.90f, .16f, .036f, .026f);
            }
            for (int y = 1; y <= 8; y++)
                _paint.Box(0x40596a, 9, y, s * 5.96f, 23.90f, .035f, .036f);
            _paint.Box(Teal, 9, TealHeight, s * 5.96f, 23.90f, .035f, .036f);
        }
        Gate(4.50f, GoldHeight, Gold, -1);
        Gate(8.20f, TealHeight, Teal, 1);
        void Gate(float x, float y, int tint, int sign)
        {
            _paint.Box(Ink, x, y - sign * .08f, 0, .10f, .16f, 3.16f);
            _paint.Box(tint, x, y - sign * .047f, 0, .125f, .088f, 3.16f);
            for (int s = -1; s <= 1; s += 2)
            {
                _paint.Box(Ink, x, (y + .8f) * .5f, s * 1.60f, .12f, y + .8f, .16f);
                _paint.Box(tint, x, y + sign * .46f, s * 1.53f, .16f, 1.06f, .06f);
                for (int j = 0; j < 2; j++)
                    _paint.Panel(tint, new Vector3(x - .1f, y - sign * (.48f + .26f * j), s * .22f),
                        new Vector3(0, -.20f * sign * s, .44f), Vector3.up * .096f);
            }
        }
    }

    private static bool Ready(RatController rat) => Root && rat && rat.IsControlled && !rat.IsHeldByChef &&
        !rat.HeldObject && !rat.IsStunnedOrDead() && !rat.IsInCage() && !rat.EnteredObject;

    internal static void Assist()
    {
        if (Ready(Exercises.Mice[0]))
            Place(AirDrop);
    }

    internal static void SwitchHandling()
    {
        if (!Room.Dive || !Ready(Exercises.Mice[0]))
            return;
        Movement.PracticeClassic = !Movement.PracticeClassic;
        Place(_launch, _kitchen);
    }

    internal static void Kitchen()
    {
        if (!Ready(Exercises.Mice[0]))
            return;
        // 落在真实厨房的高柜上，预留头顶空间。主题变化时不把鼠放在半空或柜内。
        if (Physics.Raycast(new Vector3(1.25f, 4.12f, -7.5f), Vector3.down, out var hit, 1.45f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore) && hit.normal.y > .95f)
            Place(hit.point, true);
        else
            Room.Toast(Copy["missing"]);
    }

    private static void Place(Vector3 top, bool kitchen = false)
    {
        var rat = Exercises.Mice[0];
        var body = rat.CharacterController;
        var point = top + Vector3.up * (body.transform.position.y - body.bounds.min.y + .025f);
        _launch = top;
        _kitchen = kitchen;
        _started = false;
        _attempted = _passed = 0;
        _horizontal = _vertical = _rise = _refresh = 0;
        _previous = top - Floor;
        _low = _previous.y;
        rat.TeleportTo(point, Quaternion.Euler(kitchen ? 14f : 12f, kitchen ? -90f : 90f, 0));
        ResetLaunch(rat, top == AirDrop);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void ResetLaunch(RatController rat, bool airborne)
    {
        Movement.ResetWing();
        // 同一空投点或柜顶重试时，上一趟的冲刺和余量不影响对比。
        rat.IsSprinting = false;
        rat.SprintAmountVar.Value = 1f;
        // 原版耗尽后另有一秒冲刺锁，传送或回满数值都不会解除。
        AccessTools.FieldRefAccess<RatController, bool>(rat, "inSprintExhaustion") = false;
        AccessTools.FieldRefAccess<RatController, float>(rat, "sprintExhaustionTimer") = 0f;
        // 传送没有刷新上一步的着地状态。空投保留展翼前的自由落体，期间按跳不会触发离地宽限跳。
        if (airborne)
            rat.IsGroundedVar.Value = false;
        AccessTools.FieldRefAccess<RatController, bool>(rat, "hasJumped") = airborne;
        AccessTools.FieldRefAccess<RatController, float>(rat, "timeSinceGrounded") = 0;
        AccessTools.FieldRefAccess<RatController, float>(rat, "startJumpY") = rat.CharacterController.transform.position.y;
        AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = false;
        AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpEnd") = false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatController), "FixedUpdate"), HarmonyPriority(Priority.Last)]
    private static void Track(RatController __instance)
    {
        if (!Room.Dive || !Root || __instance != Exercises.Mice[0] || !__instance.IsControlled)
            return;
        var body = __instance.CharacterController;
        var bounds = body.bounds;
        var p = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - Floor;
        if (Movement.Gliding)
        {
            if (!_started)
            {
                _started = true;
                _low = p.y;
            }
            _low = Mathf.Min(_low, p.y);
            _rise = Mathf.Max(_rise, p.y - _low);
            if (Time.fixedTime >= _refresh)
            {
                _refresh = Time.fixedTime + .08f;
                var velocity = body.velocity;
                _horizontal = new Vector2(velocity.x, velocity.z).magnitude;
                _vertical = velocity.y;
            }
            if (!_kitchen)
            {
                Cross(1, 4.50f, GoldHeight - bounds.size.y, true);
                Cross(2, 8.20f, TealHeight, false);
            }
        }
        _previous = p;

        void Cross(int gate, float x, float y, bool below)
        {
            if ((_attempted & gate) != 0 || _previous.x >= x || p.x < x)
                return;
            _attempted |= gate;
            var at = Vector3.Lerp(_previous, p, (x - _previous.x) / (p.x - _previous.x));
            if (Mathf.Abs(at.z) <= 1.5f && (below ? at.y <= y : at.y >= y))
                _passed++;
        }
    }

    internal static (string Goal, string Hint, string Extra) Lesson(string jump)
    {
        var rat = Exercises.Mice[0];
        bool classic = Movement.PracticeClassic;
        string goal, hint;
        if (Movement.Gliding)
        {
            var wing = Movement.Wing;
            goal = _vertical switch
            {
                _ when classic && wing.Stalled => Copy["stall"],
                > .40f => Copy[classic ? "rise.classic" : "rise"],
                < -2f => Copy["dive"],
                _ when Mathf.Abs(wing.Bank) > 14f => Copy["bank"],
                _ => classic ? SteeringHint : Copy["pitch"]
            };
            hint = Copy.Format(_kitchen ? "speed" : "score", _horizontal, _vertical, _rise, _passed);
        }
        else if (_started && rat.IsGroundedOrClimbing)
        {
            goal = Copy.Format("land", _rise);
            hint = _kitchen ? Copy["again"] : Copy.Format("gates", _passed);
        }
        else
        {
            goal = Copy.Prompt(_started ? "folded" : "launch", jump);
            hint = Copy[_kitchen ? "shelf" : "aim"];
        }
        return (goal, hint, Copy[classic ? "keys.classic" : "keys"]);
    }

    internal static void Clear()
    {
        if (Root)
        {
            var rat = Exercises.Mice[0];
            // 换课会在同一帧传回餐厅。清掉试飞高度，防止下一课第一步被判摔晕。
            if (rat && rat.IsSpawned)
                AccessTools.FieldRefAccess<RatController, float>(rat, "startJumpY") = 0;
            Movement.ResetWing();
            Root.SetActive(false);
            Object.Destroy(Root);
        }
        Root = null;
        _paint?.Clear();
        _paint = null;
    }
}
