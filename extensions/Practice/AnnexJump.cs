using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    [HarmonyPatch]
    private static class AnnexInput
    {
        internal static bool Release;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetJumpEnded))]
        private static void JumpEnd(ref bool __result)
        {
            if (Release)
            {
                __result = true;
                Release = false;
            }
        }
    }

    // 与巡览分开验证。重开后只在地板放鼠，选中、按键提示及计数都在实际落脚点检查。
    private static IEnumerator CheckAnnexSites()
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || !GameManager.instance.InTestModeVar.Value)
        {
            Check("annex sites need isolated muted practice", false);
            yield break;
        }
        if (Room.Current == Course.Annex)
        {
            Room.Select(Course.Sprint);
            yield return Delay(.4f);
        }
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var rat = Exercises.Mice[0];
        var home = new Pose(bell.transform.position, bell.transform.rotation);
        var alert = bell.AlertTransform.position;
        var owner = bell.NetworkObjectId;
        var player = bell.CompletedBy;
        int rings = bell.RingTimesVar.Value;
        float last = bell.LastRingTimeVar.Value;
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            for (int index = 0; index < 2; index++)
            {
                for (int spot = 0; spot < 3; spot++)
                {
                    string label = $"annex site {index}/{spot}";
                    AnnexLab.Select(index, spot);
                    yield return Delay(.6f);
                    var point = NativeAnnex.BellPoint(index, spot);
                    bool ready = Room.Current == Course.Annex && AnnexLab.Index == index && NativeAnnex.Spot == spot &&
                        RoomStations.Bell == bell && bell.IsSpawned && bell.NetworkObjectId == owner &&
                        Near(bell.transform.position, point) && Near(bell.AlertTransform.position - point, alert - home.position) &&
                        bell.RingTimesVar.Value == 0 && !bell.CompletedBy && rat.IsControlled;
                    Check(label + " same bell, alert and fresh counter", ready);
                    if (!ready)
                        continue;
                    int failures = _failed;
                    yield return CheckAnnexJump(index == 1);
                    if (_failed != failures)
                        continue;
                    var screen = GameCanvas.instance.GetScreen<GameScreen>();
                    bool prompt = screen.InteractElements.Any(row => row && row.isActiveAndEnabled && row.Enable &&
                        row.InteractText.text == bell.GetText(rat) &&
                        row.ControlText.text == InputController.instance.GetActionDisplayString(bell.InteractionKey));
                    bool selected = LayoutDrills.Selected(rat, bell) && rat.CharacterController.isGrounded;
                    Check(label + " native binding on landing", prompt && selected);
                    if (!selected)
                        continue;
                    bell.StartInteract(rat);
                    bool waiting = !bell.CanBeInteractedBy(rat);
                    yield return Delay(.68f);
                    Check(label + " one ring credited after actual jump", waiting && bell.CanBeInteractedBy(rat) &&
                        bell.RingTimesVar.Value == 1 && bell.CompletedBy == rat && Near(bell.transform.position, point));
                }
            }
        }
        finally
        {
            LayoutInput.Jump = AnnexInput.Release = false;
            DrillInput.Move = move;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.5f);
        Check("annex six sites restore the original bell", bell && bell.IsSpawned && bell.NetworkObjectId == owner &&
            Near(bell.transform.position, home.position) && Quaternion.Angle(bell.transform.rotation, home.rotation) < .1f &&
            Near(bell.AlertTransform.position, alert) && bell.CompletedBy == player &&
            bell.RingTimesVar.Value == rings && bell.LastRingTimeVar.Value == last && !GameObject.Find("RatLab · Annex"));
    }

    // 只在地面放鼠。实际移动、起跳、松键缩短跳高、落脚和选中均由原版完成。
    private static IEnumerator CheckAnnexJump(bool office)
    {
        var rat = Exercises.Mice[0];
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        int spot = NativeAnnex.Spot;
        string label = (office ? "annex office jump " : "annex storage jump ") + spot;
        if (!bell || !bell.IsSpawned || !rat.CanControlCharacter() || !rat.InFirstPersonVar.Value ||
            !Room.HasArg("-ratlab-verify") || !Room.Silent || Room.Current != Course.Annex)
        {
            Check(label + " requires the original bell and a controlled rat", false);
            yield break;
        }
        // 起跳点按台边和鼠控制器的半径留出助跑。高书桌要等接近跳跃顶点才能越过桌沿。
        var (face, run) = (office, spot) switch
        {
            (false, 0) => (Vector3.left, .955f),
            (false, 1) => (Vector3.right, .91f),
            (false, 2) => (Vector3.left, .91f),
            (true, 0) => (Vector3.left, 1.825f),
            (true, 1) => (Vector3.back, .95f),
            (true, 2) => (Vector3.right, 1.175f),
            _ => throw new System.ArgumentOutOfRangeException(nameof(spot))
        };
        yield return ApproachNativeBell(label, office, face, run, 0);
    }

    private static IEnumerator ApproachNativeBell(string label, bool office, Vector3 face, float run, float floor)
    {
        var bell = RoomStations.Bell;
        var start = LayoutDrills.Flat(bell.transform.position) - face * run + Vector3.up * floor;
        return ApproachNativeBell(label, bell, office, start, face, face);
    }

    // 普通跳台正对铃。配货间从货架侧面跳上层板，站稳后才转向铃。
    private static IEnumerator ApproachNativeBell(string label, BellInteractable bell, bool office,
        Vector3 start, Vector3 face, Vector3 aim)
    {
        var rat = Exercises.Mice[0];
        var cc = rat.CharacterController;
        float floor = start.y;
        var target = bell.transform.position - aim * .245f;
        if (!LayoutDrills.Supported(rat, start, bell.transform) || !LayoutDrills.Supported(rat, target, bell.transform))
        {
            Check(label + " stable floor and landing", false);
            yield break;
        }
        var old = DrillInput.Move;
        int count = bell.RingTimesVar.Value;
        int steps = 0;
        float peak = 0, longest = 0;
        bool requested = false, flying = false, released = false, landed = false;
        try
        {
            DrillInput.Move = Vector2.zero;
            var height = cc.transform.position.y - cc.bounds.min.y;
            rat.TeleportTo(start + Vector3.up * (height + .012f), Quaternion.LookRotation(face));
            Physics.SyncTransforms();
            yield return Delay(.24f);
            if (!LayoutDrills.Standing(rat, start, .06f))
            {
                Check(label + $" grounded start {cc.bounds.center:F3}", false);
                yield break;
            }
            var tick = new WaitForFixedUpdate();
            var previous = cc.bounds.center;
            for (; steps < 155; steps++)
            {
                var current = cc.bounds.center;
                float y = cc.bounds.min.y;
                peak = Mathf.Max(peak, y);
                longest = Mathf.Max(longest, Vector3.Distance(current, previous));
                previous = current;
                if (!rat.CanControlCharacter() || rat.IsHeldByChef || rat.GetCurrentTeleport() ||
                    rat.HeldObject || rat.IsStunnedOrDead() || y < floor - .08f || longest > .16f)
                    break;
                if (requested && !cc.isGrounded)
                {
                    LayoutInput.Jump = false;
                    flying |= y > floor + .08f;
                    // 货架下层的上沿仅 1.10 米，鼠跳到半高时要松开跳跃键。
                    if (!office && !released && y >= floor + .41f)
                        released = AnnexInput.Release = true;
                }
                if (flying && cc.isGrounded)
                {
                    if (Mathf.Abs(y - target.y) > .035f)
                        break;
                    landed = true;
                }
                var delta = LayoutDrills.Flat(target - current);
                var velocity = LayoutDrills.Flat(rat.Velocity);
                if (landed && delta.magnitude < .045f && velocity.magnitude < .009f)
                    break;
                var desired = delta - velocity * 2.5f;
                var basis = GameCamera.instance.transform;
                var heading = desired.normalized;
                DrillInput.Move = desired.magnitude < .018f ? Vector2.zero :
                    new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                        Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                if (!requested && cc.isGrounded && Vector3.Dot(current - start, face) >= .155f)
                {
                    requested = LayoutInput.Jump = true;
                    Room.Trace($"{label} takeoff={current:F3} step={steps}");
                }
                yield return tick;
            }
        }
        finally
        {
            LayoutInput.Jump = AnnexInput.Release = false;
            DrillInput.Move = old;
        }
        yield return Delay(.18f);
        bool reached = requested && flying && landed && (office || released) && longest < .16f &&
            steps < 155 && LayoutDrills.Standing(rat, target, .085f);
        if (reached)
            foreach (var wait in LayoutDrills.Aim(rat, bell, aim))
                yield return wait;
        bool aimed = reached && LayoutDrills.Selected(rat, bell);
        Room.Trace($"{label} floor={start:F3} end={cc.bounds.center:F3} feet={cc.bounds.min.y:F3} " +
            $"peak={peak:F3} maxStep={longest:F3} steps={steps} jump={requested} release={released} " +
            $"air={flying} landed={landed} aimed={aimed}");
        Check(label + " from the floor to native selection", aimed && bell.RingTimesVar.Value == count);
    }
}
