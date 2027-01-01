using System.Collections.Generic;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static bool CanStageGamble => Room.GamblerLesson && Room.Ready && Chef.IsControlled &&
        Gamble.Idle && !BowlRound.Active && !AimFx.GambleLit(Chef);
    internal static bool CanSwitchGambleView => BowlRound.Enabled && Room.Ready && _game.InTestModeVar.Value &&
        BowlRound.Active && BowlRound.Rat && BowlRound.Rat.IsSpawned;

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
        if (!CanSwitchGambleView)
            return;
        SwitchSide(BowlRound.Rat);
        Room.Refresh();
    }

    internal static void BowlChefView()
    {
        _aimUntil = 0;
        if (BowlRound.Rat && BowlRound.Rat.IsControlled)
            SwitchSide(BowlRound.Rat);
    }

    internal static TarotCard SelectedTarot { get; private set; }
    private static int _stars, _credit;
    private static int[] _savedGoals;
    private static HashSet<GameGoal> _marks;
    internal static bool CanScoreTarot => Room.Current == Course.Tarot && Room.Ready &&
        _game.RestaurantRatingVar.Value == _stars && _stars > 1 && TarotGoal.Settling;

    internal static void SelectTarot(TarotCard card)
    {
        if (!Room.Ready || Room.Current != Course.Tarot || card > TarotRules.Last)
            return;
        SelectedTarot = card;
        Room.Retry();
    }

    // 只在世界牌借用原版计分时留下变动。练习重开不把完成标记、星数或个人加分带到别的课。
    private static void PrepareTarotGoals()
    {
        _stars = _game.RestaurantRatingVar.Value;
        _credit = _game.ScoreDatas.Count > 0 ? _game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) : 0;
        _marks = new HashSet<GameGoal>(AccessTools.FieldRefAccess<GameManager, HashSet<GameGoal>>(_game, "hasCompleted"));
        var goals = _game.GetCurrentGoals();
        if (goals.Count > 0 && !goals.Exists(_game.GoalIsCompleteNow))
            return;
        // 之前的练习可能已经完成了机关，保留本来就能用的任务，没有时再借空闲机关。
        _savedGoals = PracticeGoals.Snapshot();
        var available = new List<int>();
        foreach (var goal in new[] { GameGoal.RingBell, GameGoal.PrankCall, GameGoal.HackComputer, GameGoal.OpenSafe })
            if (!_marks.Contains(goal) && !_game.GoalIsCompleteNow(goal))
                available.Add((int)goal);
        PracticeGoals.Replace(available.ToArray());
    }

    internal static void FollowRevivedRat()
    {
        // 法阵或天使会生成新鼠。临时借用现有陪练的视角不能顶替施法者。
        if (Rat && Rat.IsSpawned && Rat.RatStateVar.Value != RatController.RatState.Dead)
            return;
        FollowControlledRat();
    }

    internal static void EndTarot(bool keepCard)
    {
        if (!keepCard)
            SelectedTarot = TarotCard.None;
        if (_game && _game.IsSpawned && Room.Ready && _marks != null)
        {
            FollowRevivedRat();
            ResetPracticeDeath();
            if (_game.RestaurantRatingVar.Value != _stars)
            {
                _game.RestaurantRatingVar.Value = _stars;
                AccessTools.FieldRefAccess<GameManager, HashSet<GameGoal>>(_game, "hasCompleted").IntersectWith(_marks);
                if (_game.ScoreDatas.Count > 0 && !_game.ScoreDatas[0].IsChefData)
                {
                    var score = _game.ScoreDatas[0];
                    score.SetValue(ScoreDataField_Rat.GoalsCompleted, _credit);
                    _game.ScoreDatas[0] = score;
                }
                GameCanvas.instance.GetScreen<GameScreen>().UpdateTodo();
            }
            if (_savedGoals != null)
                PracticeGoals.Replace(_savedGoals);
        }
        _marks = null;
        _savedGoals = null;
    }

    // 原版两只鼠各占 0.1 米半径。两身之间留 0.02 米空隙，仍在代抽的 0.25 米以内。
    internal const float TarotSpacing = .22f;
    internal static bool TarotPartnerNear { get; private set; }
    internal static bool CanStageTarot => Room.Current == Course.Tarot && Rat.IsControlled &&
        !Rat.HeldObject && !Rat.GetCurrentInteractable() && RatStatus.CanLocate(Rat) &&
        !Mice[1].HeldObject && RatStatus.CanLocate(Mice[1]);

    private static void PrepareTarot()
    {
        PrepareTarotGoals();
        var side = Vector3.Cross(Vector3.up, _forward);
        for (int i = 2; i < Mice.Length; i++)
            ParkTarotAlly(i);
        FaceChef(Floor(_center + side * 1.65f), _center);
        PlaceTarotPartner(true);
        if (SelectedTarot == TarotCard.Hierophant)
            ToggleTarotCage();
        if (SelectedTarot is TarotCard.Sun or TarotCard.Moon or TarotCard.Lovers or TarotCard.WheelUp or TarotCard.WheelDown)
        {
            Rat.HungerAmountVar.Value = .4f;
            Mice[1].HungerAmountVar.Value = .65f;
        }
    }

    private static void ParkTarotAlly(int index)
    {
        var side = Vector3.Cross(Vector3.up, _forward);
        FaceRat(Mice[index], Floor(_center - _forward * 1.35f + side * (index == 2 ? -.65f : .65f)), _center);
    }

    internal static bool TarotCaged => Rat.IsInCage() || Mice[1].IsInCage();
    internal static bool CanStageTarotCage => Room.Current == Course.Tarot &&
        SelectedTarot is TarotCard.HangedMan or TarotCard.Hierophant &&
        Rat.IsControlled && !Rat.IsStunnedOrDead() && !Rat.HeldObject && !Rat.GetCurrentInteractable() &&
        RatStatus.Free(Rat) && !Door.IsOpenVar.Value;

    internal static void ToggleTarotCage()
    {
        if (!CanStageTarotCage)
            return;
        var center = Cage.RatTargetTransform.position;
        if (TarotCaged)
        {
            // 教皇在笼外也能开门。把第三只鼠留在真笼中，不借用厨师送笼或记分。
            if (SelectedTarot == TarotCard.Hierophant)
                FaceRat(Mice[2], center, DoorPoint());
            PlaceTarotPartner(true);
            Room.Refresh();
            return;
        }
        if (SelectedTarot == TarotCard.Hierophant && Mice[2].IsInCage())
            ParkTarotAlly(2);
        var side = Cage.transform.forward * (TarotSpacing / 2);
        FaceRat(Rat, center - side, center + side + Vector3.up * .085f);
        FaceRat(Mice[1], center + side, center - side + Vector3.up * .085f);
        Physics.SyncTransforms();
        TarotPartnerNear = true;
        Rat.FirstPersonCameraPosition.LookAt(Mice[1].CharacterController.bounds.center);
        SnapView();
    }

    private static void PlaceTarotPartner(bool near)
    {
        TarotPartnerNear = near;
        bool rescue = SelectedTarot == TarotCard.Hierophant && Mice[2].IsInCage();
        const float fromDoor = 1.25f;
        var start = rescue ? Outside(fromDoor) : Floor(_center + _forward);
        var side = Vector3.Cross(Vector3.up, _forward);
        var spot = rescue && near ? Outside(fromDoor - TarotSpacing) :
            Floor(near ? start - _forward * TarotSpacing : start - _forward * 1.55f + side * .85f);
        FaceRat(Mice[1], spot, start + Vector3.up * .1f);
        FaceRat(Rat, start, rescue ? DoorPoint() : start - _forward + Vector3.up * .085f);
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
