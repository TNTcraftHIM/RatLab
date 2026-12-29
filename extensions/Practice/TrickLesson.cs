using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal enum TrickMode { Original, MirrorSwap, DecoyBurst }

// 练习课只管理模式、输入和退出。普通镜像仍走原职业的分配、冷却和加速。
internal static class TrickLesson
{
    internal static TrickMode Mode { get; private set; }
    internal static bool Experimental => Mode != TrickMode.Original;
    internal static string Title => Mode switch
    {
        TrickMode.MirrorSwap => Room.Lessons["trick.swap"],
        TrickMode.DecoyBurst => Room.Lessons["trick.burst"],
        _ => Room.Lessons["trick.original"]
    };
    internal static string Controls => Mode switch
    {
        TrickMode.MirrorSwap => Room.Lessons["trick.try-burst"],
        TrickMode.DecoyBurst => Room.Lessons["trick.back"],
        _ => Room.Lessons["trick.try-swap"]
    };

    internal static void Next() => Room.Select(Course.Sprint, trick: Mode switch
    {
        TrickMode.Original => TrickMode.MirrorSwap,
        TrickMode.MirrorSwap => TrickMode.DecoyBurst,
        _ => TrickMode.Original
    });

    internal static void Begin(TrickMode mode)
    {
        Mode = mode;
        if (mode == TrickMode.MirrorSwap)
            MirrorSwapLesson.Begin();
        else if (mode == TrickMode.DecoyBurst)
            DecoyBurst.Begin();
        Exercises.ClearTrickView();
        Room.Trace($"Trick lesson {mode} · {Title}");
    }

    internal static (string Goal, string Hint) Lesson(string taunt) => Mode == TrickMode.MirrorSwap
        ? MirrorSwapLesson.Lesson(taunt)
        : DecoyBurst.Lesson(taunt);

    internal static bool Use(RatController rat)
    {
        var canvas = GameCanvas.instance;
        if (!Round.Active || Room.Current != Course.Sprint || !GameManager.instance.InTestModeVar.Value ||
            !canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen ||
            (TransitionScreen.instance && TransitionScreen.instance.InTransition) ||
            rat != Exercises.Mice[0] || !rat.CanControlCharacter())
            return false;
        return Mode == TrickMode.MirrorSwap ? MirrorSwapLesson.Use(rat) :
            Mode == TrickMode.DecoyBurst && DecoyBurst.Use(rat);
    }

    internal static void Tick()
    {
        if (Mode == TrickMode.MirrorSwap)
            MirrorSwapLesson.Tick();
        else if (Mode == TrickMode.DecoyBurst)
            DecoyBurst.Tick();
    }

    // 暂停只结束这次施放；按 R、G 或离开课程时也要清掉当前模式。
    internal static void Cancel()
    {
        if (Mode == TrickMode.MirrorSwap)
            MirrorSwapLesson.End();
        else if (Mode == TrickMode.DecoyBurst)
            DecoyBurst.End();
    }

    internal static void End()
    {
        Cancel();
        Mode = TrickMode.Original;
    }
}

internal static partial class Exercises
{
    // 三只陪练不要夹在跟拍镜头和真鼠之间。原镜像课保留原来的位置与第一人称视角。
    internal static void ClearTrickView()
    {
        var focus = Rat.CharacterController.transform.position;
        var behind = _center + Vector3.left * 2.55f + Vector3.back * .66f;
        for (int i = 1; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(behind + Vector3.forward * (.32f * (i - 2))), focus);
        FaceChef(Floor(_center + Vector3.forward * 1.2f), focus + Vector3.up * .1f);
        Physics.SyncTransforms();
        SnapView();
    }
}
