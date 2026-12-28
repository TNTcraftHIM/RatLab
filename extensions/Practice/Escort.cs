using System.Collections;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private static float _nextPull;

    private static void PrepareEscort()
    {
        _nextPull = 0;
        // 先让本机鼠走一次原生进食结算，再接手厨师。陪练仍须真正被抓，仍按正常力量和间隔出手。
        ServeCheese(Rat, PrefabManager.instance.CheeseTrianglePrefab, "R");
        if (Rat.HeldObject && Rat.HeldObject.TryGetComponent<RatEatable>(out var meal))
            meal.CompleteStatusInteraction(Rat);
        FaceChef(Floor(Cage.transform.position + new Vector3(-.48f, 0, -3.45f)), DoorPoint());
        Hold(Rat);
        SwitchSide();
    }

    private static bool Carrying => Chef.HeldRat == Rat && Rat.IsHeldByChef;

    internal static void EscortPull()
    {
        if (Carrying)
            Strongman.Pull(Rat);
    }

    internal static void TogglePulls()
    {
        if (Carrying)
            _nextPull = _nextPull > 0 ? 0 : Time.time;
    }

    private static void ObserveEscort()
    {
        if (!Carrying || Strongman.Energy(Rat.OwnerClientId) < Tuning.Current.PullCost)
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
                return (Rat.IsInCage() ? "送进笼子了！" : "大力士已经落地", "R 重新抱起大力士");
            int power = Mathf.FloorToInt(Strongman.Energy(Rat.OwnerClientId));
            string action = power < Tuning.Current.PullCost ? "力量用完了    R 重练" :
                _nextPull > 0 ? "T 暂停连拉    G 单拉" : "G 拉一下    T 连续拉扯";
            return ($"对准笼子，按 {PracticeHud.UseKey} 送鼠入笼", $"力量 {power}/100    {action}");
        }
    }
}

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
            chef.CanControlCharacter() && chef.HeldRat == rat && rat.IsHeldByChef && Strongman.Energy(rat.OwnerClientId) == 95);

        // 身体先于第一人称相机更新。以放手这一物理步的朝向为基准，等镜头跟上再核对。
        float released = body.eulerAngles.y;
        Exercises.StrengthY();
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
        float Power() => Strongman.Energy(rat.OwnerClientId);
        var step = new WaitForFixedUpdate();
        var body = chef.CharacterController.transform;
        var previous = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            yield return Delay(.8f);
            Check("escort grants real chef control over a fully charged passenger", chef.IsControlled &&
                chef.CanControlCharacter() && !rat.IsControlled && chef.HeldRat == rat && rat.IsHeldByChef &&
                Power() == 100 && GameManager.instance.GetControlledPlayerController() == chef);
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
            Room.Trace($"Chef view tug start={point:F3} end={body.position:F3} peak={peak:F3} camera={cameraTurn:F3} body={bodyTurn:F3} side={dx:F4} power={Power()}");
            Check("the first-person camera keeps the same signed turn as the chef after one pull",
                Mathf.Abs(cameraTurn) is > 9f and < 11f && Mathf.Abs(cameraTurn - bodyTurn) < .25f &&
                peak - Mathf.Abs(cameraTurn) < .25f && dx * cameraTurn > 0 &&
                Mathf.Abs(dx) is > .34f and < .42f && Power() == 95 && chef.HeldRat == rat);
            var walkStart = body.position;
            var forward = body.forward;
            Exercises.TogglePulls();
            DrillInput.Move = Vector2.up;
            yield return Delay(.55f);
            DrillInput.Move = Vector2.zero;
            Exercises.TogglePulls();
            float after = Power();
            Snapshot("escort-cage");
            yield return Delay(.65f);
            Check("the original walk remains usable during repeated pulls", after == 85 && Power() == after &&
                Vector3.Dot(body.position - walkStart, forward) > .45f && chef.HeldRat == rat &&
                Mathf.Abs(Mathf.DeltaAngle(heading, body.eulerAngles.y)) < 21f);
            Exercises.ToCage();
            yield return Delay(.45f);
            var cage = GameManager.instance.RatCage;
            Check("manual delivery still uses the real cage", cage.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(cage));
            if (chef.PossibleInteractables.Contains(cage))
                cage.StartInteract(chef);
            yield return Delay(.45f);
            Check("delivery ends the exercise without a phantom pull", !chef.HeldRat && rat.IsInCage() && Power() == after);
            Room.Select(Course.Escort);
            yield return Delay(.4f);
            Check("R restores 100 power, hold and chef view", Power() == 100 && chef.HeldRat == rat && chef.IsControlled);
        }
        finally
        {
            DrillInput.Move = previous;
            Room.Select(Course.Strongman);
        }
        yield return Delay(.35f);
        Check("leaving escort restores mouse-side training", rat.IsControlled && !chef.HeldRat && rat.HeldObject && Power() == 0);
    }
}
