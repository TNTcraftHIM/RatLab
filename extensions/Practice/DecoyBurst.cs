using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 仅练习房。一次真实嘲讽生成整批分身，切课或重练时立即撤走。
internal static class DecoyBurst
{
    internal const float Seconds = 4f;
    internal static bool Active => View && View.Alive;
    internal static DecoyBurstView View { get; private set; }
    internal static int Count => Active ? View.Count : 0;
    internal static float Left => Active ? Mathf.Max(0, Seconds - View.Age) : 0;

    internal static void Begin()
    {
        End();
        Exercises.PlaceBurst();
    }

    internal static bool Use(RatController rat)
    {
        Tick();
        if (View || !rat || !rat.IsControlled || !RatStatus.CanLocate(rat) || rat.HeldObject ||
            !rat.IsGroundedOrClimbing || !rat.AllVisuals.gameObject.activeInHierarchy ||
            !MirrorGround.Floor(rat.CharacterController.transform.position, out var floor))
            return false;
        var group = new GameObject("RatLab Rat").AddComponent<DecoyBurstView>();
        if (group.StartRun(rat, floor.point, rat.FirstPersonCameraPosition.eulerAngles.y))
        {
            View = group;
            SwapCamera.Follow(rat);
            return true;
        }
        group.Dismiss();
        return false;
    }

    internal static void Tick()
    {
        if (!ReferenceEquals(View, null) && !Active)
            End();
    }

    internal static void End()
    {
        var group = View;
        if (ReferenceEquals(group, null))
            return;
        View = null;
        SwapCamera.Reset();
        if (group)
            group.Dismiss();
    }

    internal static void Destroyed(DecoyBurstView group)
    {
        // Unity 延后回收旧物体。重练后一帧内已开出新一批时，不能把新镜头也关掉。
        if (!ReferenceEquals(View, group))
            return;
        View = null;
        SwapCamera.Reset();
    }

    internal static (string Goal, string Hint) Lesson(string taunt) =>
        Left > 0 ? (Room.Lessons.Format("burst.left", Count, Left), Room.Lessons["burst.turn"]) :
        (Room.Lessons.Prompt("burst.send", taunt), Room.Lessons["burst.hint"]);
}

internal static partial class Exercises
{
    // 沿跑道往受光的地板挪半米，避免左侧分身从阴影里起步。
    internal static void PlaceBurst()
    {
        var start = Floor(_center + Vector3.right * .1f + Vector3.back * 1.18f);
        FaceRat(Rat, start, start + Vector3.right + Vector3.up * .085f);
    }
}
