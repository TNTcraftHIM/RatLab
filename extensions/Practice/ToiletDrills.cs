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
    private static readonly PickUpInteractable[] PaperBalls = new PickUpInteractable[2 * TaskProgress.PerToilet + 1];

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

        // 两侧各四团。多备一团试投已满的一侧，不改场景原有的纸。
        if (!SpawnPaper(PaperBalls))
        {
            Room.Toast(Room.Lessons["toilets.crowded"]);
            return;
        }
        FacePaper(PaperBalls[0]);
        BonusOvens.Draw();
    }

    internal static bool SpawnPaper(PickUpInteractable[] paper)
    {
        var prefab = Object.FindObjectsByType<TrashSpawnArea>(FindObjectsSortMode.None)
            .SelectMany(area => area.ObjectsToSpawn)
            .FirstOrDefault(p => p && p.TryGetComponent<NetworkObject>(out _) && p.TryGetComponent<Cloggable>(out _) &&
                p.TryGetComponent<PickUpInteractable>(out var item) && item.ItemId == "paper" && item.HoldableByRat);
        if (!prefab)
            return false;
        Physics.SyncTransforms();
        var points = new Vector3[paper.Length];
        int count = paper.Length;
        // 用正式场地的空位判定。放不下第九团时可把误投的纸捡回来用，不能占用原有物件的位置。
        if (!ToiletSupply.FindSpace(count, points))
        {
            count = 2 * TaskProgress.PerToilet;
            if (count == paper.Length || !ToiletSupply.FindSpace(count, points))
                return false;
        }
        for (int i = 0; i < count; i++)
        {
            paper[i] = Object.Instantiate(prefab, points[i], Quaternion.identity).GetComponent<PickUpInteractable>();
            paper[i].NetworkObject.Spawn(destroyWithScene: true);
        }
        Physics.SyncTransforms();
        return true;
    }

    // Reset 已经让持有人放手。在恢复原版测试模式之前，先收走投偏和重复投放的纸团。
    private static void ClearToilets()
    {
        if (!RoomChecks.TestingBonus)
            return;
        BonusOvens.Reset();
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
        BonusOvens.CanDrop &&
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
            // 优先拿还没投过的纸，投进已满马桶的纸仍可捡回来。
            var free = PaperBalls.Where(p => p && p.IsSpawned && !p.HeldBy && p.CanBeInteractedBy(Rat));
            paper = free.FirstOrDefault(p => !p.LastHeldBy) ?? free.FirstOrDefault();
            if (!paper)
            {
                Room.Toast(Room.Lessons["toilets.empty"]);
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
            int status = BonusOvens.ToiletStatus;
            string goal = TaskBook.Toilets(status, brief: false);
            if (status == TaskProgress.ToiletsDone)
                return (goal, Room.Lessons["toilets.done"]);
            if (!BonusOvens.CanDrop)
                return (Room.Lessons["toilets.missing"], Room.Lessons["toilets.retry"]);
            // 拿取和放下的按键由原版根据实际瞄准对象提示。这里只说明投法和练习辅助键。
            var held = Rat.HeldObject;
            if (held && held.ItemId != "paper")
                return (goal, Room.Lessons["toilets.drop"]);
            if ((_toilet == 0 ? TaskProgress.Male(status) : TaskProgress.Female(status)) == TaskProgress.PerToilet)
                return (goal, _toilet == 0 ? Room.Lessons["toilets.women"] : Room.Lessons["toilets.men"]);
            string side = _toilet == 0 ? Room.Lessons["toilets.male"] : Room.Lessons["toilets.female"];
            return (goal, held ? Room.Lessons.Format("toilets.aim", side) : Room.Lessons.Format("toilets.get", side));
        }
    }
}
