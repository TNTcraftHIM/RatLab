using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal enum TrickMode { Original, MirrorSwap, DecoyBurst }

// 练习课只管理模式、输入和退出。正式分身沿用职业的分配、冷却和加速。
internal static class TrickLesson
{
    internal static TrickMode Mode { get; private set; }
    internal static bool Experimental => Mode != TrickMode.Original;
    internal static string Controls => Mode switch
    {
        TrickMode.MirrorSwap => Room.Lessons["trick.try-burst"],
        TrickMode.DecoyBurst => Room.Lessons["trick.back"],
        _ when Exercises.CanCoverTrickster => Room.Lessons["trick.try-bowl"],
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
        Room.Trace($"Trick lesson {mode}");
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
    internal static bool CanCoverTrickster => Room.Ready && Room.Current == Course.Sprint &&
        Room.Trial == ChefTrial.None && !TrickLesson.Experimental && Rat.IsControlled &&
        !Rat.HeldObject && !Rat.GetCurrentInteractable() && RatStatus.CanLocate(Rat) &&
        (!LocalView.TryGetState(Rat, out var state) || state.BoostUntil <= Rat.NetworkManager.ServerTime.Time);

    internal static void TryCoverTrickster()
    {
        if (!CanCoverTrickster)
            return;
        // 只借原生空碗。离课或重练时沿用 RestorePracticeProp 归还原位置、朝向和最后持有人。
        if (!PracticeProp)
        {
            foreach (var bowl in Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None))
            {
                if (!bowl.IsSpawned || !bowl.IsOwner || !bowl.isActiveAndEnabled || bowl.EnteredBy ||
                    !bowl.TryGetComponent<PickUpInteractable>(out var item) || item.ItemId != "bowl" ||
                    !bowl.TryGetComponent<Rigidbody>(out var body) || !bowl.CanBeInteractedBy(Rat))
                    continue;
                PracticeProp = item;
                _propHome = (new Pose(body.position, body.rotation), item.LastHeldBy);
                break;
            }
        }
        if (!PracticeProp || !PracticeProp.IsSpawned || !PracticeProp.TryGetComponent<RatEnterable>(out var cover) ||
            cover.EnteredBy || !cover.CanBeInteractedBy(Rat))
        {
            Room.Toast(Room.Lessons["trick.no-bowl"]);
            return;
        }
        cover.StartInteract(Rat);
        if (Rat.EnteredObject == cover && cover.EnteredBy == Rat)
            PlaceDecoyTrial(Rat);
    }

    // 三只陪练不要夹在跟拍镜头和真鼠之间。正式分身保留原来的位置与第一人称视角。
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
