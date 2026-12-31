using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckChase()
    {
        var game = GameManager.instance;
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var previous = Session.Style;
        var before = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.StartHunters(ChefStyle.Listen);
            yield return Delay(.75f);
            int alerts = SignalAlerts.Count;
            double now = chef.NetworkManager.ServerTime.Time;
            Check("first press starts just one half-second warning", HunterShift() && !HunterShift() &&
                Jobs.State(chef).Cue == Cue.Windup && System.Math.Abs(Jobs.State(chef).CueUntil - now - .5) < .01);
            yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning) + .25f);
            var partner = Exercises.Mice[1];
            var firstEcho = Jobs.State(chef);
            Check("the first hit opens the follow-up and the partner is still being scanned",
                firstEcho.Cue == Cue.Heard && System.Math.Abs(firstEcho.CueUntil - now - 9) < .01 &&
                Jobs.State(rat).Cue == Cue.Detected && Jobs.State(partner).Cue == Cue.Listening &&
                System.Math.Abs(Jobs.State(partner).CueUntil - now - 3) < .01);
            var heard = screen.GetAlertWithId($"ratlab-echo-{rat.NetworkObjectId}-{Jobs.State(chef).Sequence}");
            Check("the first runner gets one native mark and one sound at the same point",
                SignalPin(heard) && SignalAlerts.Count == alerts + 1 && Near(heard.WorldPos, SignalAlerts.Last));
            float initialAlpha = MarkAlpha(heard);

            // 第二只陪练稍后起步。只施加与跑鼠相同的加速度，脚步、命中及位置由原版与监听判定。
            float limit = Time.time + .45f;
            var step = new WaitForFixedUpdate();
            while (Jobs.State(partner).Cue == Cue.Listening && Time.time < limit)
            {
                partner.Velocity += Vector3.right * (partner.Movement.Acceleration * Time.fixedDeltaTime);
                yield return step;
            }
            yield return Delay(.16f);
            var extra = screen.GetAlertWithId($"ratlab-echo-{partner.NetworkObjectId}");
            Check("the second runner adds a silent mark without moving the first",
                Jobs.State(partner).Cue == Cue.Detected && SignalPin(extra) && SignalPin(heard) &&
                Near(heard.WorldPos, SignalAlerts.Last) && SignalAlerts.Count == alerts + 1);
            float older = MarkAlpha(heard), newer = MarkAlpha(extra);
            Check($"older echo fades ({initialAlpha:F2} to {older:F2}) below the newer mark ({newer:F2})",
                older > 0f && older < initialAlpha && older < newer);
            Snapshot("echo-pair");
            Exercises.Assist(Course.Listening);
            yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan));
            var first = Jobs.State(chef);
            Check("waiting for a second mouse does not restart the follow-up window", first.Cue == Cue.Heard &&
                first.CueUntil == firstEcho.CueUntil && System.Math.Abs(first.CueUntil - now - 9) < .01 &&
                Jobs.State(rat).Cue == Cue.Detected);
            Check("both scan markers expire before the follow-up without another alarm",
                !heard && !extra && SignalAlerts.Count == alerts + 1);
            Snapshot("follow-choice");
            yield return Delay(1.85f);
            Check("stopping after the mark keeps the target eligible", !Exercises.Moving &&
                Jobs.State(rat).Cue == Cue.Detected && rat.IsGroundedVar.Value &&
                !Listen.Footstep(true, rat.SyncedVelocity.Value.x, rat.SyncedVelocity.Value.z));
            Check("one additional press is accepted during the original cooldown", HunterShift() && !HunterShift() &&
                Jobs.State(chef).Cue == Cue.FollowWindup && Jobs.State(rat).Cue == Cue.FollowWindup);
            yield return Delay(.12f);
            Snapshot("follow-start");
            yield return Delay(.39f);
            var again = Jobs.State(chef);
            var rooted = Jobs.State(rat);
            Check("the 1.5s marker outlasts the 1.2s root by 0.3s", rooted.Cue == Cue.Rooted &&
                System.Math.Abs(again.CueUntil - rooted.CueUntil - .3) < .01);
            Check("second echo roots only the two heard bodies and extends the first deadline", again.Cue == Cue.Rooted &&
                rooted.Cue == Cue.Rooted && again.Cooldown == 35 &&
                System.Math.Abs(again.Wait + chef.NetworkManager.ServerTime.Time - now - 35) < .08 &&
                !HunterShift() && Jobs.State(partner).Cue == Cue.Rooted &&
                Exercises.Mice.Skip(2).All(other => Jobs.State(other).Cue != Cue.Rooted));
            var follow = screen.GetAlertWithId($"ratlab-{screen.GetInstanceID()}-{again.Sequence}-{(int)again.Cue}");
            Check("two follow-up marks share one new sound at the first rooted position",
                SignalPin(follow) && SignalAlerts.Count == alerts + 2 &&
                Near(follow.WorldPos, SignalAlerts.Last) && Near(follow.WorldPos, new Vector3(again.X, again.Y, again.Z)) &&
                new[] { rat, partner }.All(target => screen.AlertMessageElements.Any(pin => SignalPin(pin) &&
                    Vector3.Distance(pin.WorldPos, target.CharacterController.transform.position) < .05f)));
            Snapshot("follow-end");
            yield return CheckEarlyEcho(chef, rat, partner);

            Room.Select(Course.Dodge);
            yield return Delay(.65f);
            var cc = rat.CharacterController;
            // 预警时站定，监听开始后才起步，命中就松开。第二声时一直按住移动。
            rat.TeleportTo(new Vector3(-3, .125f, -8.4f), Quaternion.LookRotation(Vector3.forward));
            float timeout = Time.time + 7;
            while (Jobs.State(rat).Cue != Cue.Windup && Time.time < timeout)
                yield return null;
            while (Jobs.State(rat).Cue == Cue.Windup && Time.time < timeout)
                yield return null;
            Check("a stationary mouse reaches the listening phase", Jobs.State(rat).Cue == Cue.Listening);
            yield return Delay(.2f);
            DrillInput.Move = Vector2.up;
            while (Jobs.State(rat).Cue == Cue.Listening && Time.time < timeout)
                yield return null;
            DrillInput.Move = Vector2.zero;
            Check("chased mouse hears the warning and is marked", Jobs.State(rat).Cue == Cue.Detected);
            Snapshot("follow-rat-risk");
            timeout = Time.time + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan) + 2;
            while (Jobs.State(rat).Cue != Cue.Rooted && Time.time < timeout)
                yield return null;
            var frame = Jobs.State(rat);
            Check("practice chef repeats on the hit list even though the rat stopped", frame.Cue == Cue.Rooted);
            if (frame.Cue == Cue.Rooted)
            {
                double left = frame.CueUntil - rat.NetworkManager.ServerTime.Time;
                Check("the first rooted frame has 1.2 seconds remaining", System.Math.Abs(left - 1.2) < .01);
                yield return new WaitForFixedUpdate();
                var start = cc.bounds.center;
                DrillInput.Move = Vector2.up;
                yield return Delay(.2f);
                Snapshot("follow-rat-root");
                var end = cc.bounds.center;
                Check("root holds the mouse in place without losing control of its camera", rat.CanControlCharacter() &&
                    LayoutDrills.Flat(end - start).magnitude < .04f && cc.isGrounded);
                // 真实结束时刻由房主采样决定。截图后只等剩余时间和恢复移动的几帧。
                yield return Delay(Mathf.Max(0f, (float)(frame.CueUntil - rat.NetworkManager.ServerTime.Time)) + .4f);
                Check("release needs no new press", Jobs.State(rat).Cue == Cue.None && LayoutDrills.Flat(cc.bounds.center - end).magnitude > .1f);
                DrillInput.Move = Vector2.zero;
            }

            Room.StartHunters(ChefStyle.Scarecrow);
            yield return Delay(.75f);
            var home = chef.CharacterController.transform.position;
            Check("robot double starts with the full fifteen seconds", HunterShift() && FieldEffects.ChefDouble &&
                Mathf.Abs(FieldEffects.ScarecrowLeft(chef.NetworkObjectId, chef.NetworkManager.ServerTime.Time) - 15) < .1f);
            chef.TeleportTo(home + Vector3.right * 2, Quaternion.LookRotation(Vector3.left));
            yield return Delay(.4f);
            CheckSentryTravel(home, chef);
            CheckScarecrowModel(chef);
            Snapshot("double");
            Exercises.ToCage();
            yield return Delay(.5f);
            yield return CheckCageMove(chef, Exercises.Door, screen);
            yield return CheckRecall(chef, rat, screen, false);
            yield return CheckRecall(chef, rat, screen, true);
            yield return CheckCloak(chef, rat);
        }
        finally
        {
            DrillInput.Move = before;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
    }

    private static IEnumerator CheckEarlyEcho(ChefController chef, RatController runner, RatController partner)
    {
        Room.Retry();
        yield return Delay(.7f);
        double Now() => chef.NetworkManager.ServerTime.Time;
        double start = Now();
        Check("retry starts a fresh echo", HunterShift() && Jobs.State(chef).Cue == Cue.Windup);
        double scanEnd = start + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning) + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan);
        while (Jobs.State(runner).Cue != Cue.Detected && Now() < scanEnd)
            yield return null;

        // 以首次命中的个人帧为准。提前追加会收起其余鼠的警告，不再补记后来响起的脚步。
        double pressed = Now();
        Check($"the first detected frame offers Shift at {pressed - start:F3}s", pressed < scanEnd &&
            LocalView.TryGetState(chef, out var local) && local.Cue == Cue.Heard && local.Wait > 0 &&
            Jobs.State(runner).Cue == Cue.Detected && Jobs.State(partner).Cue == Cue.Listening);
        Check("Shift immediately starts one follow-up and cuts off listening", HunterShift() &&
            !HunterShift() && !Room.TryChefSkill() && Jobs.State(chef) is { Cue: Cue.FollowWindup, Cooldown: 35 } &&
            System.Math.Abs(Jobs.State(chef).CueUntil - pressed - RoleRuntime.Number(ChefStyle.Listen, EchoChef.Cast)) < .01 &&
            Jobs.State(runner).Cue == Cue.FollowWindup && Jobs.State(partner).Cue == Cue.None);

        var step = new WaitForFixedUpdate();
        bool stepped = false;
        while (!stepped && Now() < pressed + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Cast))
        {
            partner.Velocity += Vector3.right * (partner.Movement.Acceleration * Time.fixedDeltaTime);
            yield return step;
            var velocity = partner.SyncedVelocity.Value;
            stepped = Listen.Footstep(partner.IsGroundedVar.Value, velocity.x, velocity.z);
        }
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Cast) + .1f);
        var second = Jobs.State(chef);
        Check("a later footstep cannot join the early root or extend cooldown a second time", stepped &&
            second.Cue == Cue.Rooted && Jobs.State(runner).Cue == Cue.Rooted && Jobs.State(partner).Cue == Cue.None &&
            System.Math.Abs(second.Wait + Now() - start - 35) < .08);
    }

    private static IEnumerator CheckDrawing()
    {
        Room.Select(Course.Branch);
        yield return Delay(.4f);
        Check("drawing loads from the fixed practice filename", BranchLab.LoadDrawing());
        yield return Delay(.45f);
        var plan = BranchLab.Plan;
        if (plan == null)
            yield break;
        Check("authored branch has its own layout, walls, native bell and tap", plan.LayoutName == "Practice" &&
            string.Concat(plan.Rooms.Select(i => (char)('A' + i))) == "AAABBCDDEBCCDFEEGGFFHHHG" &&
            RoomStations.Bell && RoomStations.Sink && RoomStations.Tap && plan.Bell == 5 && plan.Valve == 21);
        CheckBranchGeometry(plan, RoomsGeometry.Root, Exercises.Mice[0].CharacterController, Exercises.Chef.CharacterController);
        BranchMap.Draw(true, true);
        Snapshot("practice-drawing");
        Room.Select(Course.Branch);
        yield return Delay(.3f);
        Check("redraw retains the chosen room", ReferenceEquals(plan, BranchLab.Plan));
        BranchLab.Next();
        yield return Delay(.5f);
        Check("G restores native generation", BranchLab.Plan != plan && BranchLab.Plan.LayoutName == "");
    }
}
