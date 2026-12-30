using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 不动镜头、碰撞盒和灯。先连拍两帧估计后处理噪点，再只关掉布面的绘制，卷轴不能代替布面过关。
    private static void CurtainPixels(string shot, BoxCollider gate, bool lowered)
    {
        if (!Room.HasArg("-ratlab-preview"))
            return;
        if (!gate)
        {
            Check($"{shot} has a curtain to render", false);
            return;
        }
        var camera = GameCamera.instance.Cam;
        var planes = GeometryUtility.CalculateFrustumPlanes(camera);
        var meshes = gate.GetComponentsInChildren<MeshRenderer>(true);
        var cloth = meshes.Where(m => m.name == "Cloth" && m.enabled && !m.forceRenderingOff &&
            m.gameObject.activeInHierarchy && (camera.cullingMask & (1 << m.gameObject.layer)) != 0 &&
            GeometryUtility.TestPlanesAABB(planes, m.bounds)).ToArray();
        foreach (var mesh in meshes)
            Room.Trace($"{shot} {mesh.name} pos={mesh.bounds.center:F3} size={mesh.bounds.size:F3} " +
                $"layer={mesh.gameObject.layer} visible={mesh.isVisible} enabled={mesh.enabled} off={mesh.forceRenderingOff} " +
                $"material={mesh.sharedMaterial?.name} shader={mesh.sharedMaterial?.shader?.name}");
        const int width = 640, height = 360;
        Color32[] Image() => Snapshot(null, true, width, height);
        var baseline = Image();
        var shown = Image();
        Color32[] hidden;
        try
        {
            foreach (var mesh in cloth)
                mesh.forceRenderingOff = true;
            hidden = Image();
        }
        finally
        {
            foreach (var mesh in cloth)
                mesh.forceRenderingOff = false;
        }
        Snapshot(shot);
        // 拍摄时门框正对玩家。落帘须实质覆盖正中视野，挂帘则只在门楣一带找布。
        static int Difference(Color32 a, Color32 b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        int pixels = 0, noise = 0, area = 0;
        int half = lowered ? width / 20 : width / 4;
        int bottom = lowered ? height * 2 / 5 : height * 2 / 3;
        int top = lowered ? height * 3 / 5 : height;
        for (int y = bottom; y < top; y++)
            for (int x = width / 2 - half; x < width / 2 + half; x++)
            {
                int i = y * width + x;
                int drift = Difference(baseline[i], shown[i]);
                area++;
                if (drift > 30)
                    noise++;
                if (Difference(shown[i], hidden[i]) > 30 + 3 * drift)
                    pixels++;
            }
        Room.Trace($"{shot} camera={camera.transform.position:F3} fov={camera.fieldOfView:F1} " +
            $"target={camera.WorldToViewportPoint(gate.transform.position):F3} cloth={cloth.Length} " +
            $"changed={pixels}/{area} noise={noise}");
        Check($"{shot} cloth visibly changes the {(lowered ? "centre of the passage" : "upper doorway")}",
            cloth.Length > 0 && pixels > noise + (lowered ? area / 3 : 200));
    }

    private static IEnumerator CheckCurtain()
    {
        var previous = Session.Style;
        var move = DrillInput.Move;
        var chef = Exercises.Chef;
        var runner = Exercises.Mice[0];
        var second = Exercises.Mice[1];
        var doors = ServiceGoals.FindDoors();
        Check("curtain test has all three original kitchen doors", doors != null);
        if (doors == null)
            yield break;
        var east = doors[0];
        var north = doors[1];
        float eastAngle = east.OpenAmountVar.Value, northAngle = north.OpenAmountVar.Value;
        double Now() => chef.NetworkManager.ServerTime.Time;
        Frame State() => Jobs.State(chef);
        bool EastUp() => State().CurtainDoor == 1 && Jobs.State(runner).CurtainDoor == 1;
        var sill = new Vector3(2, 0, -4);
        float Depth(PlayerController player) => player.CharacterController.bounds.center.x - sill.x;
        static BoxCollider Barrier() => GameObject.Find("RatLab · Door curtain")?.GetComponent<BoxCollider>();

        // 陪练鼠没有键盘席位。只在起点摆位，途中每小步都用原版控制器，绝不直接改越门后的坐标。
        void Stage(RatController rat, float lane) =>
            rat.TeleportTo(sill + new Vector3(-.55f, .13f, lane), Quaternion.LookRotation(Vector3.right));

        bool MoveTo(PlayerController player, float destination)
        {
            var body = player.CharacterController;
            for (int i = 0; i < 64; i++)
            {
                float start = Depth(player);
                float delta = destination - start;
                if (Mathf.Abs(delta) < .01f)
                    return true;
                body.Move(Vector3.right * Mathf.Clamp(delta, -.05f, .05f));
                if (Mathf.Abs(Depth(player) - start) < .001f)
                    break;
            }
            return false;
        }

        IEnumerator Expire(double until)
        {
            byte phase = State().CurtainDoor;
            bool unchanged = phase != 0;
            float limit = Time.unscaledTime + 10f;
            while (State().CurtainDoor != 0 && Time.unscaledTime < limit)
            {
                unchanged &= State().CurtainDoor == phase && State().CurtainUntil == until;
                yield return null;
            }
            yield return null;
            Check("curtain clears at its server deadline and leaves the skill cooling",
                unchanged && Now() >= until && State() is { CurtainDoor: 0, CurtainUntil: 0, Wait: > 0 } &&
                !Barrier() && !Room.TryChefSkill());
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            Room.StartHunters(ChefStyle.Doorman);
            yield return Delay(.65f);
            Stage(runner, 0);
            yield return Delay(.2f);
            var eye = chef.CameraPositionTransform;
            Room.Trace($"Curtain east eye={eye.position:F3} aim={eye.forward:F3} chef={chef.CharacterController.bounds.center:F3} " +
                $"mouse={runner.CharacterController.bounds.center:F3} angle={east.OpenAmountVar.Value} target={DoorCurtain.Target(chef)}");
            bool ready = Exercises.CurtainSite == 1 && chef.IsControlled && chef.CanControlCharacter() &&
                State() is { Style: ChefStyle.Doorman, Wait: 0, CurtainDoor: 0 } && east.IsFullyOpen &&
                DoorCurtain.Target(chef) == 1 && DoorCurtain.Leaf(1) == east && !Exercises.Moving;
            Check("the local chef faces the open east kitchen door with empty hands", ready);
            if (!ready)
                yield break;
            Snapshot("curtain-east-ready");
            double armed = Now();
            bool cast = HunterShift();
            Check("the sprint action arms the east door once, with an eight-second window and thirty-second cooldown",
                cast && EastUp() && State() is { Cooldown: 30, Wait: > 29 } && System.Math.Abs(State().CurtainUntil - armed - 8) < .05 &&
                !Room.TryChefSkill());
            if (!cast)
                yield break;
            yield return Delay(.2f);
            var gate = Barrier();
            Check("the raised curtain has no solid barrier", gate && !gate.enabled && EastUp());
            CurtainPixels("curtain-east-armed", gate, false);
            Check("the first mouse reaches the middle of the door", MoveTo(runner, 0));
            yield return null;
            Check("pausing in the door leaves it open", EastUp() && DoorCurtain.Occupied(1));
            Check("the same mouse returns to its starting side", MoveTo(runner, -.5f));
            yield return null;
            Check("turning around does not consume the first crossing", EastUp() && !DoorCurtain.Occupied(1));
            Check("the mouse enters again", MoveTo(runner, 0));
            yield return null;
            Check("the mouse leaves on the other side", MoveTo(runner, .5f));
            double passed = Now();
            yield return null;
            yield return null;
            double closed = State().CurtainUntil;
            Room.Trace($"Curtain east crossed at={passed:F3} until={closed:F3} mouse={Depth(runner):F3} " +
                $"door={State().CurtainDoor} barrier={gate && gate.enabled}");
            Check("the first complete passage lowers a real curtain for two seconds without swinging the original leaf",
                State().CurtainDoor == 3 && Jobs.State(runner).CurtainUntil == closed && gate && gate.enabled &&
                !gate.isTrigger && east.IsFullyOpen && closed >= passed + 2 - .001 && closed <= Now() + 2.001);
            CurtainPixels("curtain-east-down", gate, true);
            Check("the lowered cloth blocks a returning mouse and the chef on opposite sides",
                !MoveTo(runner, -.4f) && Depth(runner) is > .05f and < .28f &&
                !MoveTo(chef, .55f) && Depth(chef) is < -.25f and > -.6f);
            Room.Trace($"Curtain contacts mouse={Depth(runner):F3} chef={Depth(chef):F3}");
            yield return Delay(.18f);
            CurtainPixels("curtain-east-contact", gate, true);
            yield return Expire(closed);
            Check("both bodies can cross the original east door each way after expiry",
                east.IsFullyOpen && MoveTo(runner, 1.25f) && MoveTo(chef, .6f) && MoveTo(chef, -1.1f) &&
                MoveTo(runner, -.45f) && MoveTo(runner, .45f));

            Room.Retry();
            yield return Delay(.55f);
            Stage(runner, -.18f);
            Stage(second, .18f);
            yield return Delay(.2f);
            Check("retry arms a fresh east curtain with two mice approaching", HunterShift() && EastUp());
            yield return null;
            Check("two mice fit side by side under the raised curtain", MoveTo(runner, 0) && MoveTo(second, 0));
            yield return null;
            float waiting = Depth(second);
            Check("the first mouse clears the occupied door", MoveTo(runner, .5f) && DoorCurtain.Occupied(1));
            yield return Delay(.15f);
            Check("a second body spends the curtain without getting pushed or enclosed",
                State() is { CurtainDoor: 0, CurtainUntil: 0, Wait: > 0 } && !Barrier() &&
                Mathf.Abs(Depth(second) - waiting) < .025f && MoveTo(second, .5f));
            yield return null;
            Check("clearing a crowded doorway cannot trigger a delayed closure", State().CurtainDoor == 0 && !Barrier());

            // 同一进程也有裁决与显示之间的空档。房主 Update 后才踏入门口，LateUpdate 不得在鼠身上开碰撞。
            Room.Retry();
            yield return Delay(.55f);
            Stage(runner, -.18f);
            Stage(second, .18f);
            yield return Delay(.2f);
            Check("a fresh curtain admits the first mouse", HunterShift() && MoveTo(runner, 0));
            yield return null;
            yield return null;
            gate = Barrier();
            Check("the first mouse completes its pass while the other is still outside", gate && !gate.enabled &&
                MoveTo(runner, .5f) && !DoorCurtain.Occupied(1));
            yield return null;
            closed = State().CurtainUntil;
            Check("the second mouse enters after the host decision but before the local barrier",
                State().CurtainDoor == 3 && gate && !gate.enabled && MoveTo(second, 0));
            yield return null;
            Check("late occupancy defers physical closure without displacing the mouse",
                gate && !gate.enabled && Mathf.Abs(Depth(second)) < .025f && MoveTo(second, .5f));
            yield return null;
            Check("the empty door closes without extending the server deadline",
                gate && gate.enabled && State().CurtainDoor == 3 && State().CurtainUntil == closed);

            Room.Assist(Key.G);
            yield return Delay(.65f);
            Check("G changes to the open north door with a fresh aim and cooldown", Exercises.CurtainSite == 2 &&
                north.IsFullyOpen && DoorCurtain.Target(chef) == 2 && DoorCurtain.Leaf(2) == north && State().Wait == 0);
            Check("the north curtain can be armed", HunterShift() && State().CurtainDoor == 2);
            double waitingUntil = State().CurtainUntil;
            yield return Delay(.2f);
            CurtainPixels("curtain-north-armed", Barrier(), false);
            yield return Expire(waitingUntil);
            Room.Retry();
            yield return Delay(.55f);
            Check("retry keeps the north site and clears the previous window", HunterShift() && State().CurtainDoor == 2);
            // 真正受控的厨师从课程起点一直向前走，检查自己也会触发门帘。
            float limit = Time.unscaledTime + 2.5f;
            DrillInput.Move = Vector2.up;
            while (State().CurtainDoor == 2 && Time.unscaledTime < limit)
                yield return null;
            DrillInput.Move = Vector2.zero;
            yield return null;
            gate = Barrier();
            Check("walking the chef through the north door lowers it behind the chef", north.IsFullyOpen &&
                chef.CharacterController.bounds.min.z > 3 && State().CurtainDoor == 4 && gate && gate.enabled);
        }
        finally
        {
            DrillInput.Move = move;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.25f);
        Check("leaving the lesson removes an active curtain and restores both original doors",
            !Barrier() && DoorCurtain.Door == 0 && DoorCurtain.Until == 0 && runner.IsControlled &&
            east.OpenAmountVar.Value == eastAngle && north.OpenAmountVar.Value == northAngle);
    }
}
