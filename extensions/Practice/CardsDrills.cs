using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static bool CanStageGamble => Room.GamblerLesson && Room.Ready && Chef.IsControlled &&
        Gamble.Idle && !BowlRound.Active;
    internal static bool CanSwitchGambleView => GambleParticipant();

    private static RatController GambleParticipant()
    {
        if (!Room.GamblerLesson || !Room.Ready || !_game.InTestModeVar.Value)
            return null;
        if (BowlRound.Enabled)
            return BowlRound.Active ? BowlRound.Rat : null;
        // 在鼠视角等到超时后仍能切回厨师。厨师只能切到本轮抽中的鼠。
        foreach (var mouse in Mice)
            if (mouse && mouse.IsSpawned && (Chef.IsControlled ? Gamble.Contains(mouse) : mouse.IsControlled))
                return mouse;
        return null;
    }

    private static void PrepareGambler()
    {
        // 起点只有正前方的鼠在六米内。厨师靠近其他陪练时也能试多人抽取。
        var cook = Floor(_center + _forward * .5f);
        var mouse = Floor(_center - _forward * 1.1f);
        foreach (var rat in Mice)
            rat.ControllingClientIdVar.Value = VesselSeat;
        FaceRat(Rat, mouse, cook + Vector3.up * 1.4f);
        FaceChef(cook, mouse + Vector3.up * .1f);
        for (int i = 1; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(new Vector3(-3.65f, 0, -2.7f + .42f * (i - 2))), mouse);
        Physics.SyncTransforms();
        SnapView();
    }

    internal static void StageGamble()
    {
        if (!CanStageGamble)
            return;
        if (Chef.HeldRat)
        {
            var held = Chef.HeldRat;
            held.GetComponentInChildren<RatPickupInteractable>(true).DropRatServerRpc(new(held), new(Chef));
        }
        else if (Chef.HeldObject)
            Chef.HeldObject.Drop(Chef);
        else
            PrepareGambler();
        Room.Refresh();
    }

    internal static void SwitchGambleView()
    {
        var mouse = GambleParticipant();
        if (!mouse)
            return;
        if (BowlRound.Active)
        {
            SwitchSide(mouse);
            Room.Refresh();
            return;
        }
        GambleView.Clear();
        SwitchSide(mouse);
        Room.Refresh();
        Session.ShowGambleHand();
    }

    internal static void BowlChefView()
    {
        _aimUntil = 0;
        if (Rat.IsControlled)
            SwitchSide(Rat);
    }

    internal static bool TarotPartnerNear { get; private set; }
    internal static bool CanStageTarot => Room.Current == Course.Tarot && Rat.IsControlled &&
        !Rat.HeldObject && !Rat.GetCurrentInteractable() && RatStatus.CanLocate(Rat) &&
        !Mice[1].HeldObject && RatStatus.CanLocate(Mice[1]);

    private static void PrepareTarot()
    {
        var side = Vector3.Cross(Vector3.up, _forward);
        for (int i = 2; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(_center - _forward * 1.35f + side * (i == 2 ? -.65f : .65f)), _center);
        FaceChef(Floor(_center + side * 1.65f), _center);
        PlaceTarotPartner(true);
    }

    private static void PlaceTarotPartner(bool near)
    {
        TarotPartnerNear = near;
        var start = Floor(_center + _forward);
        var side = Vector3.Cross(Vector3.up, _forward);
        var spot = Floor(near ? start - _forward * .5f : start - _forward * 1.55f + side * .85f);
        FaceRat(Mice[1], spot, start + Vector3.up * .1f);
        FaceRat(Rat, start, start - _forward + Vector3.up * .085f);
        Physics.SyncTransforms();
        // 只摆准星。F 仍由原版输入和正式的选人射线决定给谁抽牌。
        if (near)
            Rat.FirstPersonCameraPosition.LookAt(Mice[1].CharacterController.bounds.center);
        SnapView();
    }

    internal static void ToggleTarotPartner()
    {
        if (!CanStageTarot)
            return;
        PlaceTarotPartner(!TarotPartnerNear);
        Room.Refresh();
    }
}
