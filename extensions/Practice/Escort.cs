using System.Collections;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private static float _nextPull;
    internal static int EscortTugs { get; private set; }

    private static void PrepareEscort()
    {
        _nextPull = 0;
        EscortTugs = 0;
        FaceChef(Floor(Cage.transform.position + new Vector3(-.48f, 0, -3.45f)), DoorPoint());
        Hold(Rat);
        if (!Chef.IsControlled)
            SwitchSide();
    }

    private static bool Carrying => Chef.HeldRat == Rat && Rat.IsHeldByChef;

    internal static void EscortPull()
    {
        // 厨师视角只模拟一组按键产生的侧拽。实际位移、转身和两组之间的最短间隔均由原拉扯处理。
        if (Room.Current == Course.Escort && Chef.IsControlled && Carrying && Tug.Try(Rat))
            EscortTugs++;
    }

    internal static void TogglePulls()
    {
        if (Carrying)
            _nextPull = _nextPull > 0 ? 0 : Time.time;
    }

    private static void ObserveEscort()
    {
        if (!Carrying)
            _nextPull = 0;
        if (_nextPull <= 0 || Time.time < _nextPull)
            return;
        _nextPull = Time.time + .38f;
        EscortPull();
    }

    internal static (string Goal, string Hint) EscortLesson
    {
        get
        {
            if (!Carrying)
                return (Rat.IsInCage() ? Room.Lessons["escort.caged"] : Room.Lessons["escort.dropped"], Room.Lessons["escort.retry"]);
            string action = _nextPull > 0 ? Room.Lessons["escort.pause"] : Room.Lessons["escort.tug"];
            return (Room.Lessons.Prompt("escort.cage", PracticeHud.UseKey), Room.Lessons.Format("escort.tugs", EscortTugs, action));
        }
    }
}

#if !RATLAB_TEST_ROOM
internal static partial class RoomChecks
{
    private static IEnumerator CheckEscortPace(ChefController chef, RatController rat)
    {
        var body = chef.CharacterController.transform;
        var step = new WaitForFixedUpdate();
        int ticks = Mathf.RoundToInt(.2f / Time.fixedDeltaTime);
        // W 全程不松开。先让原版厨师加速，再对比拉扯前后两段等长时间内的实际前进距离。
        DrillInput.Move = Vector2.up;
        for (int i = 0; i < ticks; i++)
            yield return step;
        var start = body.position;
        var forward = body.forward;
        var right = body.right;
        float heading = body.eulerAngles.y;
        for (int i = 0; i < ticks; i++)
            yield return step;
        var middle = body.position;
        Exercises.EscortPull();
        bool blocked = false;
        for (int i = 0; i < ticks; i++)
        {
            yield return step;
            blocked |= (chef.CharacterController.collisionFlags & CollisionFlags.Sides) != 0;
        }
        DrillInput.Move = Vector2.zero;
        float normal = Vector3.Dot(middle - start, forward);
        float slowed = Vector3.Dot(body.position - middle, forward);
        float side = Vector3.Dot(body.position - middle, right);
        float turn = Mathf.DeltaAngle(heading, body.eulerAngles.y);
        Room.Trace($"Escort W ticks={ticks} normal={normal:F3} pulled={slowed:F3} side={side:F3} yaw={turn:F3} blocked={blocked}");
        Check("a pull interrupts forward travel while W remains held and leaves room to steer",
            !blocked && normal > .4f && Mathf.Abs(Vector3.Dot(middle - start, right)) < .06f &&
            slowed > .08f && slowed < .70f * normal && Mathf.Abs(side) > .24f && side * turn > 0 &&
            chef.CanControlCharacter() && chef.HeldRat == rat && rat.IsHeldByChef && Exercises.EscortTugs == 1);

        // 身体先于第一人称相机更新。以放手这一物理步的朝向为基准，等镜头跟上再核对。
        float released = body.eulerAngles.y;
        Exercises.StruggleY();
        yield return Delay(.65f);
        float eyeDrift = Mathf.Abs(Mathf.DeltaAngle(released, GameCamera.instance.Cam.transform.eulerAngles.y));
        Check($"the chef keeps the heading reached before releasing the rat (eye drift {eyeDrift:F3})",
            chef.IsControlled && !chef.HeldRat && !rat.IsHeldByChef && Mathf.Abs(turn) > 6f &&
            Mathf.Abs(Mathf.DeltaAngle(released, body.eulerAngles.y)) < .05f && eyeDrift < .25f);
    }

    private static IEnumerator CheckEscort()
    {
        Room.Select(Course.Escort);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var step = new WaitForFixedUpdate();
        var body = chef.CharacterController.transform;
        var previous = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            yield return Delay(.8f);
            Check("escort grants real chef control over a held ordinary mouse", chef.IsControlled &&
                chef.CanControlCharacter() && !rat.IsControlled && chef.HeldRat == rat && rat.IsHeldByChef &&
                Exercises.EscortTugs == 0 && Jobs.State(rat).Job == Job.None &&
                GameManager.instance.GetControlledPlayerController() == chef);
            Snapshot("escort-start");
            yield return Delay(.35f);
            yield return CheckEscortPace(chef, rat);
            // 回到同一处空地，避免上一段移动的惯性和靠近笼门的碰撞干扰单按测量。
            Room.Select(Course.Escort);
            yield return Delay(.8f);
            var view = GameCamera.instance.Cam.transform;
            float yaw = view.eulerAngles.y;
            float heading = body.eulerAngles.y;
            var right = body.right;
            var point = body.position;
            float peak = 0;
            Exercises.EscortPull();
            Exercises.EscortPull();
            float until = Time.fixedTime + .8f;
            while (Time.fixedTime < until)
            {
                yield return step;
                peak = Mathf.Max(peak, Mathf.Abs(Mathf.DeltaAngle(yaw, view.eulerAngles.y)));
            }
            float cameraTurn = Mathf.DeltaAngle(yaw, view.eulerAngles.y);
            float bodyTurn = Mathf.DeltaAngle(heading, body.eulerAngles.y);
            float dx = Vector3.Dot(body.position - point, right);
            Room.Trace($"Chef view tug start={point:F3} end={body.position:F3} peak={peak:F3} camera={cameraTurn:F3} body={bodyTurn:F3} side={dx:F4} pulls={Exercises.EscortTugs}");
            Check("the first-person camera keeps the same signed turn as the chef after one pull",
                Mathf.Abs(cameraTurn) is > 9f and < 11f && Mathf.Abs(cameraTurn - bodyTurn) < .25f &&
                peak - Mathf.Abs(cameraTurn) < .25f && dx * cameraTurn > 0 &&
                Mathf.Abs(dx) is > .34f and < .42f && Exercises.EscortTugs == 1 && chef.HeldRat == rat);
            var walkStart = body.position;
            var forward = body.forward;
            Exercises.TogglePulls();
            DrillInput.Move = Vector2.up;
            yield return Delay(.55f);
            DrillInput.Move = Vector2.zero;
            Exercises.TogglePulls();
            int after = Exercises.EscortTugs;
            Snapshot("escort-cage");
            yield return Delay(.65f);
            Check("the original walk remains usable during repeated pulls", after == 3 && Exercises.EscortTugs == after &&
                Vector3.Dot(body.position - walkStart, forward) > .45f && chef.HeldRat == rat &&
                Mathf.Abs(Mathf.DeltaAngle(heading, body.eulerAngles.y)) < 21f);
            Exercises.ToCage();
            yield return Delay(.45f);
            var cage = GameManager.instance.RatCage;
            Check("manual delivery still uses the real cage", cage.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(cage));
            if (chef.PossibleInteractables.Contains(cage))
                cage.StartInteract(chef);
            yield return Delay(.45f);
            Exercises.EscortPull();
            Check("delivery ends the exercise without a phantom pull", !chef.HeldRat && rat.IsInCage() &&
                Exercises.EscortTugs == after && Jobs.State(rat).Struggle == 0);
            Room.Select(Course.Escort);
            yield return Delay(.4f);
            Check("R restores a fresh grip and chef view", Exercises.EscortTugs == 0 && chef.HeldRat == rat && chef.IsControlled);
        }
        finally
        {
            DrillInput.Move = previous;
            Room.Select(Course.Struggle);
        }
        yield return Delay(.35f);
        Check("leaving escort restores mouse-side training", rat.IsControlled && !chef.IsControlled &&
            chef.HeldRat == rat && rat.IsHeldByChef && !rat.HeldObject && Jobs.State(rat).Struggle == 0);
    }
}
#endif
