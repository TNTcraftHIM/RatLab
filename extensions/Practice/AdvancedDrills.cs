using System.Collections;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static void SentryY()
    {
        if (!Chef.IsControlled)
        {
            SwitchSide();
            return;
        }
        // 只留一只自由鼠，保证是玩家本人决定要不要报警。
        Room.Select(Course.Listening);
        if (Moving)
            Assist(Course.Listening);
        var cage = Cage.RatTargetTransform;
        for (int i = 1; i < Mice.Length; i++)
            Mice[i].TeleportTo(cage.position + cage.forward * ((i - 2) * .085f), Quaternion.identity);
        var home = Chef.CharacterController.transform.position;
        var front = Rat.CharacterController.transform.position;
        AimChef(front);
        if (!Room.TryChefSkill())
            return;
        var side = home + Vector3.right * 1.8f + Vector3.forward * .26f;
        PlaceChef(side, home - side, 7);
        Rat.TeleportTo(front, Quaternion.LookRotation(home + Vector3.up * .28f - front));
        SwitchSide();
    }
}

internal static partial class RoomChecks
{
    private static IEnumerator PressPullKey()
    {
        // 经由原版 RatController.Update 读取一次 F，连同抱持时的输入资格一起检查。
        try
        {
            DrillInput.PressTaunt = true;
            yield return null;
        }
        finally
        {
            DrillInput.PressTaunt = false;
        }
    }

    private static IEnumerator CheckPull()
    {
        Room.Select(Course.Strongman);
        var mouse = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var body = chef.CharacterController.transform;
        yield return Delay(.5f);
        Exercises.StrengthY();
        Check("carrying food does not invoke a practice grab", mouse.HeldObject && !chef.HeldRat);
        mouse.HeldObject.Drop(mouse);
        Exercises.StrengthG();
        yield return Delay(.14f);
        yield return EatStrengthCube(mouse);
        Exercises.StrengthY();
        yield return Delay(.4f);
        Check("Y puts the original live rat in the chef's hands", chef.HeldRat == mouse && mouse.IsHeldByChef &&
            mouse.CanControlCharacter() && Tuning.Current.PullCost == 5);
        float reserve = Jobs.State(mouse).Energy;
        var start = body.position;
        var right = body.right;
        var heading = body.eulerAngles.y;
        float pitch = chef.CameraPositionTransform.localEulerAngles.x;
        float maxTurn = 0, maxStep = 0, peak = 0;
        float lastHeading = heading;
        var last = body.position;
        Snapshot("strongman-tug");
        yield return PressPullKey();
        Check("F on a held rat spends five power only once", Jobs.State(mouse).Energy == reserve - 5 &&
            !Jobs.Use(mouse) && Jobs.State(mouse).Energy == reserve - 5 && Jobs.State(mouse).Wait == 0);
        float until = Time.fixedTime + .75f;
        var step = new WaitForFixedUpdate();
        while (Time.fixedTime < until)
        {
            yield return step;
            float yaw = body.eulerAngles.y;
            maxTurn = Mathf.Max(maxTurn, Mathf.Abs(Mathf.DeltaAngle(lastHeading, yaw)));
            peak = Mathf.Max(peak, Mathf.Abs(Mathf.DeltaAngle(heading, yaw)));
            maxStep = Mathf.Max(maxStep, LayoutDrills.Flat(body.position - last).magnitude);
            last = body.position;
            lastHeading = yaw;
        }
        float travel = Vector3.Dot(body.position - start, right);
        float turn = Mathf.DeltaAngle(heading, body.eulerAngles.y);
        Room.Trace($"Tug side={travel:F4} maxStep={maxStep:F4} yaw={turn:F3} peak={peak:F3} maxTurn={maxTurn:F3}");
        Check("F pulls smoothly toward the turn and leaves ten degrees for the chef to correct",
            Mathf.Abs(travel) is > .34f and < .42f && travel * turn > 0 &&
            maxStep < 3f * Time.fixedDeltaTime + .002f && maxTurn < 78f * Time.fixedDeltaTime + .05f &&
            Mathf.Abs(turn) is > 9f and < 11f && peak - Mathf.Abs(turn) < .1f &&
            Mathf.Abs(Mathf.DeltaAngle(pitch, chef.CameraPositionTransform.localEulerAngles.x)) < .05f &&
            mouse.IsHeldByChef && chef.HeldRat == mouse);
        float second = body.eulerAngles.y;
        yield return PressPullKey();
        for (int i = 0; i < Mathf.RoundToInt(.1f / Time.fixedDeltaTime); i++)
            yield return step;
        float released = body.eulerAngles.y;
        float partial = Mathf.Abs(Mathf.DeltaAngle(second, released));
        Exercises.StrengthY();
        var drop = body.position;
        yield return Delay(.65f);
        float drift = Mathf.Abs(Mathf.DeltaAngle(released, body.eulerAngles.y));
        Room.Trace($"Tug interrupted={partial:F3} driftAfterDrop={drift:F3}");
        Check("a mid-pull drop stops force immediately and keeps the angle already reached",
            partial is > 2f and < 9f && !chef.HeldRat && !mouse.IsHeldByChef &&
            LayoutDrills.Flat(body.position - drop).magnitude < .02f &&
            drift < .05f && Jobs.State(mouse).Energy == reserve - 10);
        Room.StartHunters(ChefStyle.Scarecrow);
        yield return Delay(.4f);
        Exercises.SentryY();
        yield return Delay(Mathf.Min(.2f, (float)Sentry.Seconds * .4f));
        Check("Y starts the rat-side sentry preview with the real warning", mouse.IsControlled && !chef.IsControlled &&
            Jobs.State(mouse).Cue == Cue.Watched);
        Snapshot("warden-demo");
        Exercises.SentryY();
        yield return Delay(1.1f);
        Check("Y returns to the original warden and allows a manual recall", chef.IsControlled && !mouse.IsControlled &&
            FieldEffects.ChefDouble && Room.TryChefSkill());
        yield return Delay(1f);
        Check("recall does not queue a grab or impose an extra lock", !chef.HeldRat && Jobs.State(chef).GripLock == 0);
    }
}
