using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    private static ClogToiletInteractable[] _toilets;
    private static int _toilet;
    private static int _swappedCard = -1, _originalCard;
    private static bool _addedCards;
    private static readonly PickUpInteractable[] PaperBalls = new PickUpInteractable[3];

    private static bool BathroomGoal(GameGoal goal) =>
        goal is GameGoal.ClogToiletMale or GameGoal.ClogToiletFemale or GameGoal.OverflowSinkToilet;

    private static void PrepareToilets()
    {
        if (!Round.Active || !_game.InTestModeVar.Value)
            return;
        _toilets = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None)
            .OrderByDescending(t => t.IsMaleToilet).ToArray();
        _toilet = 0;

        // 原版每局最多抽到一张洗手间任务卡。保留它的位置和本局星数，换课时原样还回。
        RoomChecks.TestingBonus = true;
        _game.InTestModeVar.Value = false;
        _addedCards = _game.ChosenGoals.Count == 0;
        if (_addedCards)
        {
            _game.ChosenGoals.Add((int)GameGoal.RingBell);
            _game.ChosenGoals.Add((int)GameGoal.PrankCall);
            _game.ChosenGoals.Add((int)GameGoal.HackComputer);
        }
        for (int i = 0; i < _game.ChosenGoals.Count; i++)
        {
            if (!BathroomGoal((GameGoal)_game.ChosenGoals[i]))
                continue;
            _swappedCard = i;
            _originalCard = _game.ChosenGoals[i];
            _game.ChosenGoals[i] = (int)_game.GetPickableGoals()
                .First(g => !BathroomGoal(g) && !_game.ChosenGoalsContains(g));
            break;
        }
        GameCanvas.instance.GetScreen<GameScreen>().UpdateTodo();

        // 用原版垃圾生成区的纸团。多备一团供试投同侧，不动场景里原有的存量。
        var prefab = Object.FindObjectsByType<TrashSpawnArea>(FindObjectsSortMode.None)
            .SelectMany(area => area.ObjectsToSpawn)
            .FirstOrDefault(p => p && p.TryGetComponent<NetworkObject>(out _) && p.TryGetComponent<Cloggable>(out _) &&
                p.TryGetComponent<PickUpInteractable>(out var item) && item.ItemId == "paper");
        if (prefab)
        {
            var points = new[] { new Vector3(7.60f, .06f, -13.57f), new Vector3(8.66f, .06f, -13.64f),
                new Vector3(9.47f, .06f, -13.65f) };
            for (int i = 0; i < PaperBalls.Length; i++)
            {
                var item = Object.Instantiate(prefab, points[i], Quaternion.identity).GetComponent<PickUpInteractable>();
                item.NetworkObject.Spawn(destroyWithScene: true);
                PaperBalls[i] = item;
            }
            FacePaper(PaperBalls[0]);
        }
        Physics.SyncTransforms();
        BonusOvens.Draw(_ => 1);
        BonusOvens.Tick(Plugin.ExtraTasks);
    }

    // Reset 已经让持有人放手。在恢复原版测试模式之前，先收走投偏和重复投放的纸团。
    private static void ClearToilets()
    {
        if (!RoomChecks.TestingBonus)
            return;
        for (int i = 0; i < PaperBalls.Length; i++)
        {
            var item = PaperBalls[i];
            if (item && item.IsSpawned)
                item.NetworkObject.Despawn();
            PaperBalls[i] = null;
        }
        _toilets = null;
        _game.InTestModeVar.Value = true;
        RoomChecks.TestingBonus = false;
        if (_addedCards)
            _game.ChosenGoals.Clear();
        if (_swappedCard >= 0)
        {
            _game.ChosenGoals[_swappedCard] = _originalCard;
            _swappedCard = -1;
        }
        GameCanvas.instance.GetScreen<GameScreen>().UpdateTodo();
    }

    private static bool CanPracticeDrop => Room.Current == Course.Toilets && Round.Active && RoomChecks.TestingBonus &&
        BonusOvens.State is OvenProgress.Toilets or OvenProgress.Male or OvenProgress.Female &&
        Rat.IsControlled && !Rat.IsHeldByChef && !Rat.IsStunnedOrDead() && !Rat.EnteredObject;

    private static void FacePaper(PickUpInteractable paper)
    {
        var point = paper.transform.position;
        FaceRat(Rat, Floor(point + Vector3.forward * .19f), point);
    }

    private static void FaceBowl()
    {
        var area = _toilets[_toilet].ClogCheckCollider.bounds;
        var rim = area.center + new Vector3(0, area.extents.y + .26f, area.extents.z + .045f);
        FaceRat(Rat, rim, area.center + Vector3.up * .1f);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void ToiletT()
    {
        if (!CanPracticeDrop)
            return;
        _toilet = 1 - _toilet;
        FaceBowl();
    }

    internal static void ToiletG()
    {
        if (!CanPracticeDrop)
            return;
        var paper = Rat.HeldObject;
        if (!paper)
        {
            // 优先拿还没投过的纸，重复落在同一边的纸仍可捡回来。
            var free = PaperBalls.Where(p => p && p.IsSpawned && !p.HeldBy && p.CanBeInteractedBy(Rat));
            paper = free.FirstOrDefault(p => !p.LastHeldBy) ?? free.FirstOrDefault();
            if (!paper)
            {
                Room.Toast("练习纸团用完了，按 R 重练");
                return;
            }
            FacePaper(paper);
            paper.StartInteract(Rat);
            if (paper.HeldBy == Rat)
                FaceBowl();
            return;
        }
        if (paper.ItemId != "paper" || paper.HeldBy != Rat || paper.LastHeldBy != Rat)
            return;

        // 只移动持纸的鼠。让原版 TeleportTo 对齐手中物，松手后从检测区上方自由落下。
        var area = _toilets[_toilet].ClogCheckCollider.bounds;
        var target = new Vector3(area.center.x, area.max.y + .32f, area.center.z);
        var position = target + new Vector3(0, .04f, .18f);
        var rotation = Quaternion.LookRotation(new Vector3(0, -.75f, -1));
        Rat.TeleportTo(position, rotation);
        Physics.SyncTransforms();
        Rat.TeleportTo(position + target - paper.transform.position, rotation);
        Physics.SyncTransforms();
        if (paper.HeldBy == Rat && Vector3.Distance(paper.transform.position, target) < .075f)
            paper.Drop(Rat);
        FaceBowl();
    }

    internal static (string Goal, string Hint) ToiletLesson
    {
        get
        {
            var state = BonusOvens.State;
            if (state == OvenProgress.ToiletsDone)
                return ("两边都投进了，星数不变", "再试一次，换个顺序投");
            if (state is not (OvenProgress.Toilets or OvenProgress.Male or OvenProgress.Female))
                return ("两厕任务暂不可用", "R 重新布置纸团");
            if (Rat.HeldObject && Rat.HeldObject.ItemId != "paper")
                return ("先放下手里的东西", "空手按 G 取纸");
            bool male = _toilet == 0;
            string side = male ? "男厕" : "女厕";
            bool done = state == (male ? OvenProgress.Male : OvenProgress.Female);
            if (done)
                return ($"{side}投过了，去{(male ? "女厕" : "男厕")}吧", "同一边再投，纸团还能捡回来");
            return Rat.HeldObject
                ? ($"对准马桶口，按 {PracticeHud.UseKey} 松手", $"{side}    G 辅助投纸")
                : ("往男厕和女厕的马桶各丢一团纸", $"{side}    {PracticeHud.UseKey} 捡纸    G 取纸到马桶边");
        }
    }
}
