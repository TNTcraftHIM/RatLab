using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 同一只笼子、同一批鼠。抓取、送笼和开门都由玩家对准原版交互物完成。
internal static class RescueDrill
{
    internal static void Start() => Exercises.StageCapture();

    // 被抓的是哪只鼠由玩家决定，接手的队友必须还在笼外。
    private static RatController Helper() => System.Array.Find(Exercises.Mice,
        static rat => RatStatus.CanLocate(rat) && !rat.HeldObject);

    internal static bool CanSwitch => Room.Current == Course.Capture && (Exercises.Chef.IsControlled
        ? !Exercises.Chef.IsHoldingItem && !Exercises.Door.IsOpenVar.Value && Exercises.Trapped > 0 && Helper()
        : GameManager.instance.GetControlledPlayerController() is RatController);

    internal static void Assist(Key key)
    {
        if (key != Key.V || !CanSwitch)
            return;
        if (Exercises.Chef.IsControlled)
            Exercises.RescueSide(Helper());
        else if (GameManager.instance.GetControlledPlayerController() is RatController helper)
        {
            StopOpening(helper);
            Exercises.RescueSide(helper);
        }
        Room.Refresh();
    }

    internal static void Observe() => Exercises.EvacuateCage();

    internal static (string Goal, string Hint, string Extra) Lesson(string use)
    {
        if (!Exercises.Chef.IsControlled)
            return (Exercises.CageCount == 0 ? TestCatalog.Copy["capture.freed"] :
                TestCatalog.Copy.Prompt("capture.open", use), "", "");
        if (Exercises.Chef.HeldRat)
            return (TestCatalog.Copy.Prompt("capture.deliver", use), "", "");
        return (Exercises.CageCount > 0 ? TestCatalog.Copy["capture.switch"] :
            TestCatalog.Copy.Prompt("capture.grab", use), "", "");
    }

    private static void StopOpening(RatController helper)
    {
        var door = Exercises.Door;
        if (!door || !door.IsSpawned)
            return;
        // 切回厨师后，队友收不到原来那次按键的松手。
        if (door.IsTimingVar.Value && door.InteractingPlayer == helper)
            door.StopInteract(helper);
        helper.LastInteractedInteractables.Remove(door);
    }

    internal static void Reset()
    {
        if (Round.Active && GameManager.instance.RatCage &&
            GameManager.instance.GetControlledPlayerController() is RatController helper)
            StopOpening(helper);
    }
}

internal static partial class Exercises
{
    internal static void StageCapture()
    {
        // 沿用打烊挑战第一只鼠的地面起点，抓住后转身就能看到厨房笼子。
        var anchor = Cage.transform.position;
        var spot = Floor(anchor + new Vector3(-1.4f, 0, -2.28f));
        FaceRat(Rat, spot, anchor + Vector3.up * .1f);
        FaceChef(Floor(anchor + new Vector3(-1.4f, 0, -1.25f)), spot);
        Physics.SyncTransforms();
    }

    internal static void RescueSide(RatController helper)
    {
        if (Chef.IsControlled)
        {
            // 让出门口的通道。沿用练习房开锁的站距和视角，保持实际送笼结果。
            FaceChef(Outside(2.45f), DoorPoint());
            FaceRat(helper, Outside(.19f), DoorPoint());
            Physics.SyncTransforms();
        }
        SwitchSide(helper);
        if (helper.IsControlled)
            BeginAim(DoorPoint());
    }

    internal static void EvacuateCage()
    {
        if (Time.time < _aimUntil && !Steering() && _game.GetControlledPlayerController() is RatController helper)
            helper.FirstPersonCameraPosition.LookAt(DoorPoint());
        if (!_wasOpen || !Door.IsOpenVar.Value)
            return;
        for (int i = 0; i < Mice.Length; i++)
        {
            var mouse = Mice[i];
            if (mouse.IsControlled || mouse.IsHeldByChef || !mouse.IsInCage() ||
                Time.time - _openedAt < .3f + .28f * i)
                continue;
            // 等门板转开，陪练自己走过门口，由原版位置判定出笼。
            MoveOnFloor(mouse.CharacterController, _exit + CageOffset(i % 2 + 1, .2f), 1.6f);
        }
    }
}
