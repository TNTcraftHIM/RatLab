using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckDoors()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var previous = DrillInput.Move;
        var doors = new BigRotatingDoorInteractable[3];
        ScoreData[] Scores() => Enumerable.Range(0, game.ScoreDatas.Count).Select(i => game.ScoreDatas[i]).ToArray();
        var scores = Scores();
        int stars = game.RestaurantRatingVar.Value;
        bool Gap(BigRotatingDoorInteractable d) => d.IsOpenVar.Value &&
            Mathf.Abs(d.OpenAmountVar.Value) == d.SmallOpenAmount;
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Doors);
            // 专项从原餐厅的三扇闭门开始，先验选中与按键提示，再调用游戏自身的交互。
            for (int i = 0; i < doors.Length; i++)
            {
                if (i > 0)
                    DoorLesson.Focus();
                yield return Delay(.35f);
                var d = DoorLesson.Target;
                string key = d ? InputController.instance.GetActionDisplayString(d.InteractionKey) : "";
                bool ready = d && !d.IsOpenVar.Value && !doors.Contains(d) &&
                    !string.IsNullOrEmpty(key) && LayoutDrills.Selected(rat, d) &&
                    screen.InteractElements.Any(e => e && e.isActiveAndEnabled && e.Enable &&
                        e.ControlText.text == key && e.InteractText.text == d.GetText(rat));
                Room.Trace($"Door {i} eye={rat.FirstPersonCameraPosition.position:F3} target={d?.name} " +
                    $"native={ready} lesson={DoorLesson.Lesson}");
                Check($"door {i} has a clear first-person target and native prompt", ready);
                if (!ready)
                    yield break;
                doors[i] = d;
                if (i == 0)
                    Snapshot("door-start");
                d.StartInteract(rat);
                yield return Delay(.22f);
                Check($"door {i} rat push leaves a small gap", Gap(d) && !DoorLesson.Done);
                if (i == 1)
                {
                    yield return Delay(.65f);
                    Check("two gaps start the hold", !DoorLesson.Done && DoorLesson.Lesson.Goal == Room.Lessons["door.hold"]);
                    d.StartInteract(Exercises.Chef);
                    yield return Delay(.25f);
                    Check("chef widens a gap without closing it and cancels the hold",
                        d.IsFullyOpen && Gap(doors[0]) && DoorLesson.Lesson.Goal.Contains("1/2"));
                    d.StartInteract(rat);
                    d.StartInteract(rat);
                    yield return Delay(1.2f);
                    Check("the first pair cannot finish in one second",
                        Gap(d) && Gap(doors[0]) && DoorLesson.Lesson.Goal == Room.Lessons["door.hold"] && !DoorLesson.Done);
                }
            }
            // 先开第三扇，再推宽原来的一扇。一直有两条缝，新组合仍要重新计时。
            doors[1].StartInteract(Exercises.Chef);
            float restart = Time.time;
            yield return Delay(TaskProgress.DoorSeconds - 1f);
            Check("replacement pair still needs its own eight seconds", Gap(doors[0]) && Gap(doors[2]) &&
                doors[1].IsFullyOpen && DoorLesson.Lesson.Goal == Room.Lessons["door.hold"] && !DoorLesson.Done);
            yield return Delay(1.15f);
            Check("eight uninterrupted seconds complete the challenge", Time.time - restart >= TaskProgress.DoorSeconds &&
                DoorLesson.Lesson.Goal == Room.Lessons.Format("door.done", TaskProgress.DoorSeconds) &&
                DoorLesson.Done && stars == game.RestaurantRatingVar.Value && scores.SequenceEqual(Scores()));
            Snapshot("door-done");
            Room.Select(Course.Doors);
            yield return Delay(.35f);
            Check("R preserves the doors, aims at the gap and requests a fresh attempt", !DoorLesson.Done &&
                LayoutDrills.Selected(rat, doors[0]) &&
                Gap(doors[0]) && doors[1].IsFullyOpen && Gap(doors[2]) && DoorLesson.Lesson.Goal == Room.Lessons["door.rearm"]);
            DoorLesson.Focus();
            yield return Delay(.35f);
            Check("T also finds a fully open door without changing its state",
                LayoutDrills.Selected(rat, doors[1]) && doors[1].IsFullyOpen && !DoorLesson.Done);
        }
        finally
        {
            DrillInput.Move = previous;
            Room.Select(Course.Sprint);
            foreach (var d in doors)
                if (d && d.IsSpawned && d.IsOpenVar.Value)
                    d.StartInteract(rat);
        }
        yield return Delay(.2f);
        Check("leaving doors clears the lesson, keeps rating and scores", !DoorLesson.Target && !DoorLesson.Done &&
            doors.All(d => !d.IsOpenVar.Value) && stars == game.RestaurantRatingVar.Value && scores.SequenceEqual(Scores()));
    }
}
