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
            double now = chef.NetworkManager.ServerTime.Time;
            Check("first press starts just one warning", HunterShift() && !HunterShift());
            yield return Delay(Listen.Windup + .16f);
            var first = Jobs.State(chef);
            Check("a hit grants the extra press for six seconds", first.Cue == Cue.Heard &&
                first.CueUntil - now - Listen.Windup is > 5.9 and < 6.2 && Jobs.State(rat).Cue == Cue.Detected);
            Snapshot("follow-choice");
            Exercises.Assist(Course.Listening);
            yield return Delay(1.85f);
            Check("stopping after the mark keeps the target eligible", !Exercises.Moving &&
                Jobs.State(rat).Cue == Cue.Detected && !Listen.Audible(rat.SyncedVelocity.Value.x, rat.SyncedVelocity.Value.z));
            Check("one additional press is accepted during the original cooldown", HunterShift() && !HunterShift() &&
                Jobs.State(chef).Cue == Cue.FollowWindup && Jobs.State(rat).Cue == Cue.FollowWindup);
            yield return Delay(.12f);
            Snapshot("follow-start");
            yield return Delay(.39f);
            var again = Jobs.State(chef);
            Check("second echo marks the same body at rest and extends the first deadline", again.Cue == Cue.Rooted &&
                Jobs.State(rat).Cue == Cue.Rooted && again.Cooldown == 35 &&
                System.Math.Abs(again.Wait + chef.NetworkManager.ServerTime.Time - now - 35) < .08 &&
                !HunterShift() && Exercises.Mice.Skip(1).All(other => Jobs.State(other).Cue != Cue.Rooted));
            Snapshot("follow-end");

            Room.Select(Course.Dodge);
            yield return Delay(.65f);
            var cc = rat.CharacterController;
            // 用空旷地面和正方向输入模拟被追鼠，第一声后松开。第二声时一直按住移动。
            rat.TeleportTo(new Vector3(-3, .125f, -8.4f), Quaternion.LookRotation(Vector3.forward));
            float timeout = Time.time + 6;
            while (Jobs.State(rat).Cue != Cue.Windup && Time.time < timeout)
                yield return null;
            while (Jobs.State(rat).Cue == Cue.Windup && Time.time < timeout)
            {
                if (Jobs.State(rat).CueUntil - chef.NetworkManager.ServerTime.Time < .3)
                    DrillInput.Move = Vector2.up;
                yield return null;
            }
            DrillInput.Move = Vector2.zero;
            Check("chased mouse hears the warning and is marked", Jobs.State(rat).Cue == Cue.Detected);
            Snapshot("follow-rat-risk");
            timeout = Time.time + 3;
            while (Jobs.State(rat).Cue != Cue.Rooted && Time.time < timeout)
                yield return null;
            var frame = Jobs.State(rat);
            Check("practice chef repeats on the hit list even though the rat stopped", frame.Cue == Cue.Rooted);
            if (frame.Cue == Cue.Rooted)
            {
                yield return new WaitForFixedUpdate();
                var start = cc.bounds.center;
                DrillInput.Move = Vector2.up;
                yield return Delay(.2f);
                Snapshot("follow-rat-root");
                var end = cc.bounds.center;
                Check("root holds the mouse in place without losing control of its camera", rat.CanControlCharacter() &&
                    LayoutDrills.Flat(end - start).magnitude < .04f && cc.isGrounded);
                yield return Delay(.84f);
                Check("release needs no new press", Jobs.State(rat).Cue == Cue.None && LayoutDrills.Flat(cc.bounds.center - end).magnitude > .1f);
                DrillInput.Move = Vector2.zero;
            }

            Room.StartHunters(ChefStyle.Scarecrow);
            yield return Delay(.75f);
            var home = chef.CharacterController.transform.position;
            Check("robot double lasts ten seconds", HunterShift() && FieldEffects.ChefDouble &&
                Mathf.Abs(FieldEffects.ScarecrowLeft(chef.NetworkObjectId, chef.NetworkManager.ServerTime.Time) - 10) < .1f);
            chef.TeleportTo(home + Vector3.right * 2, Quaternion.LookRotation(Vector3.left));
            yield return Delay(.4f);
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
