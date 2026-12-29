using System.Collections;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 从课程实际出生点出发。每个角色连续绕行两圈，第二圈按相反顺序走，不在门前重新定位。
    private static IEnumerator CheckRemixRoute()
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || Room.Current != Course.Remix ||
            !GameManager.instance.InTestModeVar.Value || !Exercises.Mice[0].IsControlled)
        {
            Check("remix circuit needs isolated muted rat practice", false);
            yield break;
        }
        var origin = NativeRemix.Origin;
        Vector3 P(float x, float z) => origin + new Vector3(x, 0, z);
        var start = NativeRemix.StartPoint;
        string id = "remix-" + (char)('A' + NativeRemix.Layout);
        // 第一圈走主道，逆向回程经两处真实铃台。门的位置相同也可能是另一间房，按完整布局选择拐点。
        Vector3[] ShortLoops() =>
            new[] { start, P(3, 17.95f), P(5.65f, 17.95f), P(5.65f, 19), P(10.5f, 19),
                P(10.5f, 17.4f), P(13, 17.4f), P(13, 13), P(3, 13), P(3, 8.6f), P(5.5f, 8.6f),
                P(5.5f, 7), P(13, 7), P(13, 13), P(3, 13), start };
        Vector3[] route, detour;
        switch (NativeRemix.Layout)
        {
            case 0:
            case NativeRemix.MousePassage:
                route = new[] { start, P(3, 17.95f), P(5.65f, 17.95f), P(5.65f, 19), P(10.5f, 19), P(10.5f, 17.4f),
                    P(13, 17.4f), P(13, 7), P(5.5f, 7), P(5.5f, 8.6f), P(3, 8.6f), start };
                detour = new[] { start, P(3, 17.95f), P(2.55f, 17.95f), P(2.55f, 23.7f), P(2.55f, 17.95f),
                    P(5.65f, 17.95f), P(5.65f, 19), P(10.5f, 19), P(10.5f, 17.4f), P(13, 17.4f), P(13, 7),
                    P(11, 7), P(11, 2.67f), P(11.8f, 2.67f), P(11, 2.67f), P(11, 7), P(5.5f, 7), P(5.5f, 8.6f),
                    P(3, 8.6f), start };
                break;
            case 1:
                route = new[] { start, P(3, 19), P(11, 19), P(11, 13.4f), P(10.29f, 13.4f), P(10.29f, 9),
                    P(5.70f, 9), P(5.70f, 13.4f), P(3, 13.4f), start };
                detour = new[] { start, P(3, 19), P(5, 19), P(5, 23.33f), P(4.2f, 23.33f), P(5, 23.33f), P(5, 19),
                    P(10.55f, 19), P(10.55f, 23.7f), P(10.55f, 19), P(11, 19), P(11, 13.4f), P(10.29f, 13.4f),
                    P(10.29f, 9), P(5.70f, 9), P(5.70f, 13.4f), P(3, 13.4f), start };
                break;
            case 2:
                route = new[] { start, P(3, 17.95f), P(5.65f, 17.95f), P(5.65f, 19), P(11, 19),
                    P(11, 7), P(5.5f, 7), P(5.5f, 8.6f), P(3, 8.6f), start };
                detour = new[] { start, P(3, 17.95f), P(2.55f, 17.95f), P(2.55f, 23.7f), P(2.55f, 17.95f),
                    P(5.65f, 17.95f), P(5.65f, 19), P(13, 19), P(13, 23.33f), P(12.2f, 23.33f),
                    P(13, 23.33f), P(13, 19), P(11, 19), P(11, 7), P(5.5f, 7), P(5.5f, 8.6f), P(3, 8.6f), start };
                break;
            case 3:
                route = new[] { start, P(3, 19), P(11, 19), P(11, 13), P(3, 13), start };
                detour = new[] { start, P(3, 19), P(10.55f, 19), P(10.55f, 23.7f), P(10.55f, 19), P(11, 19),
                    P(11, 13), P(9, 13), P(9, 8.67f), P(9.8f, 8.67f), P(9, 8.67f), P(9, 13), P(3, 13), start };
                break;
            case NativeRemix.DoubleLoop:
                // 两个短环共用中门。先走北环再走南环，原路反向再跑，确保五扇门两侧都能穿过。
                route = ShortLoops();
                detour = route;
                break;
            case NativeRemix.NorthSouth:
                // 两间办公室里从沙发背后绕开箱堆。第二圈沿两张茶几的起跳侧折返。
                route = new[] { start, P(3, 14.5f), P(5, 14.5f), P(5, 16.6f), P(7, 16.6f), P(7, 20.9f),
                    P(13, 20.9f), P(13, 11.5f), P(11, 11.5f), P(11, 9.4f), P(9, 9.4f), P(9, 5.1f), P(3, 5.1f), start };
                detour = new[] { start, P(3, 10.67f), P(3.7f, 10.67f), P(3, 10.67f), P(3, 14.5f), P(5, 14.5f),
                    P(5, 16.6f), P(7, 16.6f), P(7, 20.9f), P(13, 20.9f), P(13, 15.33f), P(12.3f, 15.33f),
                    P(13, 15.33f), P(13, 11.5f), P(11, 11.5f), P(11, 9.4f), P(9, 9.4f), P(9, 5.1f), P(3, 5.1f), start };
                break;
            default:
                throw new System.ArgumentOutOfRangeException(nameof(NativeRemix.Layout));
        }
        var old = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            if (NativeRemix.Layout == NativeRemix.MousePassage)
            {
                var shortcut = ShortLoops();
                yield return WalkRemixCircuit(id + "-rat", Exercises.Mice[0], shortcut, shortcut);
            }
            else
                yield return WalkRemixCircuit(id + "-rat", Exercises.Mice[0], route, detour);
            RemixLab.SwitchSide();
            yield return Delay(.4f);
            yield return WalkRemixCircuit(id + "-chef", Exercises.Chef, route, detour);
        }
        finally
        {
            DrillInput.Move = old;
            if (Room.Current == Course.Remix && Exercises.Chef.IsControlled)
                RemixLab.SwitchSide();
        }
        yield return Delay(.4f);
        Check(id + " restores rat control at the first door", LayoutDrills.Standing(Exercises.Mice[0], start, .16f));
    }

    private static IEnumerator WalkRemixCircuit(string id, PlayerController actor, Vector3[] route, Vector3[] detour)
    {
        var chef = actor as ChefController;
        var rat = actor as RatController;
        var body = actor.CharacterController;
        float floor = route[0].y;
        bool Free() => Room.Current == Course.Remix && actor.IsControlled && actor.CanControlCharacter() &&
            !actor.IsStuck && !actor.HeldObject && (!chef || !chef.HeldRat) && (!rat ||
                rat.InFirstPersonVar.Value && !rat.GetCurrentTeleport() && !rat.IsStunnedOrDead() && !rat.IsHeldByChef);
        // 原版厨师着地后碰撞体底边离地 8 cm，鼠为 1 cm。保留落地与穿地检查，按各自皮肤宽度验收。
        bool At(Vector3 point) => body.isGrounded && body.bounds.min.y > floor - .06f &&
            body.bounds.min.y < floor + body.skinWidth + .015f &&
            LayoutDrills.Flat(body.bounds.center - point).magnitude < .16f;
        if (!Free() || !At(route[0]))
        {
            Check($"{id} starts free on the starting floor at {route[0]:F3} (got {body.bounds.center:F3})", false);
            yield break;
        }

        var tick = new WaitForFixedUpdate();
        var previous = body.bounds.center;
        float low = body.bounds.min.y, high = low, peak = 0, distance = 0;
        int steps = 0, air = 0, longestAir = 0;
        // 门序以 1 起计，符号为沿门法线方向。两个短环各穿过一次共用中门。
        bool mouse = NativeRemix.Layout == NativeRemix.MousePassage && rat;
        bool linked = NativeRemix.Layout == NativeRemix.DoubleLoop || mouse;
        int[] sequence = linked ? new[] { 1, 2, -5, -4, -3, -5 } : new[] { 1, 2, 3, 4 };
        for (int lap = 0; lap < 2; lap++)
        {
            bool back = lap == 1;
            if (back)
                route = detour;
            int gates = 0;
            bool ordered = true;
            for (int leg = 1; leg < route.Length; leg++)
            {
                var target = route[back ? route.Length - 1 - leg : leg];
                var delta = LayoutDrills.Flat(target - body.bounds.center);
                int limit = Mathf.CeilToInt(delta.magnitude / (chef ? .035f : .016f)) + 80;
                if (chef)
                {
                    body.transform.rotation = Quaternion.LookRotation(delta);
                    chef.CameraPositionTransform.localRotation = Quaternion.Euler(9, 0, 0);
                }
                else
                {
                    rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(delta);
                    GameCamera.instance.HardsetPosition();
                }
                float drag = chef ? chef.Drag : rat.Movement.Drag;
                float best = float.MaxValue;
                int stalled = 0;
                bool arrived = false;
                try
                {
                    for (int frame = 0; frame < limit; frame++)
                    {
                        var current = body.bounds.center;
                        peak = Mathf.Max(peak, Vector3.Distance(current, previous));
                        distance += LayoutDrills.Flat(current - previous).magnitude;
                        low = Mathf.Min(low, body.bounds.min.y);
                        high = Mathf.Max(high, body.bounds.min.y);
                        air = body.isGrounded ? 0 : air + 1;
                        longestAir = Mathf.Max(longestAir, air);
                        if (!Free() || low < floor - .06f || high > floor + .12f || peak > .17f || air > 9)
                            break;
                        // 线段与门平面的交点必须在窄口内。忽略同一平面远处的另一间房。
                        for (int gate = 0; gate < NativeRemix.PassageCount; gate++)
                        {
                            var center = NativeRemix.Door(gate);
                            var normal = NativeRemix.Direction(gate);
                            float a = Vector3.Dot(previous - center, normal);
                            float b = Vector3.Dot(current - center, normal);
                            if ((a < 0) == (b < 0))
                                continue;
                            var cross = Vector3.Lerp(previous, current, a / (a - b));
                            float lateral = LayoutDrills.Flat(cross - center).magnitude;
                            if (lateral > .72f)
                                continue;
                            int expected = gates >= sequence.Length ? 0 :
                                back ? -sequence[sequence.Length - 1 - gates] : sequence[gates];
                            float margin = mouse && gate == 4 ? .067f : .22f;
                            ordered &= expected == (gate + 1) * (b < 0 ? -1 : 1) && lateral < margin;
                            gates++;
                            Room.Trace($"{id} lap={lap} gate={gate} at={cross:F3} lateral={lateral:F3} foot={body.bounds.min.y:F4}");
                        }
                        previous = current;
                        delta = LayoutDrills.Flat(target - current);
                        var speed = LayoutDrills.Flat(chef ? chef.Velocity : rat.Velocity);
                        if (delta.magnitude < .075f && speed.magnitude < .009f)
                        {
                            arrived = true;
                            break;
                        }
                        if (delta.magnitude + .003f < best)
                        {
                            best = delta.magnitude;
                            stalled = 0;
                        }
                        else if (++stalled > 42)
                            break;
                        var basis = chef ? body.transform : GameCamera.instance.transform;
                        var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
                        var heading = move.normalized;
                        DrillInput.Move = move.magnitude < .03f ? Vector2.zero :
                            new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                                Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                        steps++;
                        yield return tick;
                    }
                }
                finally { DrillInput.Move = Vector2.zero; }
                if (!arrived || !At(target))
                {
                    Check($"{id} lap={lap} leg={leg} reached {target:F3} from {body.bounds.center:F3} " +
                        $"feet={low:F3}..{high:F3} peak={peak:F3} stalled={stalled}", false);
                    ExplainAnnexStop(id, actor, target);
                    yield break;
                }
            }
            Room.Trace($"{id} lap={lap} gates={gates} distance={distance:F2} steps={steps} " +
                $"feet={low:F4}..{high:F4} maxStep={peak:F4} longestAir={longestAir}");
            string label = mouse ? $"{id} lap={lap} both loops via the kitchen mouse passage" :
                linked ? $"{id} lap={lap} both loops through five native doors" :
                $"{id} {(back ? "counterclockwise via both bell stations" : "clockwise")} through all four native doors";
            Check(label, gates == sequence.Length && ordered && At(route[0]) && Free() && high - low < .12f && longestAir <= 9);
        }
    }
}
