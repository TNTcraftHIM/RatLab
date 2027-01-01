using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

/// <summary>四房练习共用一只原生服务铃。切换课程前还原铃的计数、操作者和冷却。</summary>
internal static class RemixLab
{
    private static int _layout, _spot, _door;
    private static NativeFloorPlan _map;
    private static (int Count, float At, PlayerController Who) _before;
    private static bool _active;
    internal static int Index => _layout;
    internal static int Gate => _door;
    internal static string Title => _layout switch
    {
        0 => Room.Lessons["remix.staggered"],
        1 => Room.Lessons["remix.parallel"],
        2 => Room.Lessons["remix.opposite"],
        3 => Room.Lessons["remix.stock"],
        NativeRemix.DoubleLoop => Room.Lessons["remix.double"],
        NativeRemix.NorthSouth => Room.Lessons["remix.north-south"],
        _ => Room.Lessons["remix.passage"]
    };
    internal static (string Goal, string Hint) Lesson
    {
        get
        {
#if RATLAB_TEST_ROOM
            if (ChallengeTour.Alarm)
                return ChallengeTour.RemixLesson();
#endif
            bool chef = Exercises.Chef.IsControlled;
            string hint = _layout == NativeRemix.NorthSouth
                ? Room.Lessons[chef ? "remix.switch-chef" : "remix.switch-rat"]
                : Room.Lessons[chef ? "remix.chef" : "remix.rat"];
            if (_layout == NativeRemix.MousePassage && chef)
                return (Room.Lessons["remix.intercept"], hint);
            if (_layout == NativeRemix.MousePassage && RoomStations.Bell.IsCompleted)
                return (Room.Lessons["remix.papers"], hint);
            if (_layout == NativeRemix.NorthSouth && chef)
                return (Room.Lessons["remix.flank"], hint);
            if (_layout == NativeRemix.NorthSouth && RoomStations.Bell.IsCompleted)
                return (Room.Lessons["remix.return"], hint);
            string goal = chef ? (_layout == NativeRemix.DoubleLoop ? Room.Lessons["remix.cut"] :
                Room.Lessons["remix.loop"]) :
                RoomStations.Bell.IsCompleted ? (_layout == NativeRemix.DoubleLoop ? Room.Lessons["remix.middle"] :
                    Room.Lessons["remix.other"]) :
                Vector3.Distance(Exercises.Mice[0].CharacterController.transform.position, NativeRemix.BellPoint) < .45f
                    ? Room.Lessons.Prompt("bell.ring", PracticeHud.UseKey) :
                _layout == NativeRemix.NorthSouth ? (_spot == 0 ? Room.Lessons["remix.west"] : Room.Lessons["remix.east"]) :
                _layout == 3 ? (_spot == 0 ? Room.Lessons["remix.se"] : Room.Lessons["remix.ne"]) :
                _spot == 0 ? Room.Lessons["remix.office"] : Room.Lessons["remix.shelf"];
            return (goal, hint);
        }
    }

    internal static void Start()
    {
        _door = 0;
#if RATLAB_TEST_ROOM
        if (_layout != NativeRemix.NorthSouth)
            ChallengeTour.BeginRemix(_layout, _spot);
        else
#endif
            NativeRemix.Build(_layout, _spot);
        _map = NativeFloorPlan.Draw(map =>
        {
#if RATLAB_TEST_ROOM
            var area = NativeRemixMap.DrawRooms(map, ChallengeTour.Alarm ? RemixStage.CagePoint : (Vector3?)null);
#else
            var area = NativeRemixMap.DrawRooms(map);
#endif
            NativeRemixMap.Focus(map, area);
        });
        var bell = RoomStations.Bell;
        _before = (bell.RingTimesVar.Value, bell.LastRingTimeVar.Value, bell.CompletedBy);
        _active = true;
        ResetBell();
        Position();
    }

    private static void ResetBell()
    {
        var bell = RoomStations.Bell;
        bell.RingTimesVar.Value = 0;
        bell.LastRingTimeVar.Value = 0;
        bell.CompletedBy = null;
    }

    internal static void Select(int layout, int spot)
    {
        _layout = layout;
        _spot = spot;
        Room.Select(Course.Remix);
    }

    // 每张布局各练一次再切换铃位。
    internal static void Next()
    {
        if (_layout == NativeRemix.NorthSouth)
        {
            Select(_layout, _spot ^ 1);
            return;
        }
        int next = (_layout + 1) % NativeRemix.Layouts;
        Select(next, next == 0 ? _spot ^ 1 : _spot);
    }

    internal static void Focus()
    {
        _door = (_door + 1) % (Exercises.Chef.IsControlled ? NativeRemix.DoorCount : NativeRemix.PassageCount);
        Position();
    }

    internal static void SwitchSide()
    {
        Exercises.SwitchSide();
        Position();
    }

    private static void Position()
    {
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        if (chef.IsControlled && _door >= NativeRemix.DoorCount)
            _door = 0;
        var face = NativeRemix.Direction(_door);
        var feet = NativeRemix.Door(_door) - face * 1.35f;
        if (chef.IsControlled)
        {
            if (!rat.IsHeldByChef && !rat.EnteredObject && !rat.IsInCage())
                rat.TeleportTo(new Vector3(-3, .125f, -8.5f), Quaternion.identity);
            float lift = chef.CharacterController.height * .5f - chef.CharacterController.center.y;
            Exercises.PlaceChef(feet + Vector3.up * (lift + .04f), face, 7);
        }
        else
        {
            Exercises.PlaceChef(new Vector3(-3, 1.25f, -8.5f), Vector3.forward, 0);
            if (!rat.IsInCage() && !rat.IsHeldByChef && !rat.EnteredObject)
                PlaceRat(rat, feet, _door == NativeRemix.DoorCount ? face : face + Vector3.up * .09f, .125f);
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void Bell()
    {
        var rat = Exercises.Mice[0];
        if (!rat.IsControlled || rat.IsInCage() || rat.IsHeldByChef || rat.EnteredObject)
            return;
#if RATLAB_TEST_ROOM
        if (ChallengeTour.VisitAlarm(rat))
            return;
#endif
        var face = NativeRemix.Approach;
        PlaceRat(rat, NativeRemix.BellPoint - face * .245f, face + Vector3.down * .30f, .124f);
        GameCamera.instance.HardsetPosition();
    }

    private static void PlaceRat(RatController rat, Vector3 feet, Vector3 look, float lift)
    {
        if (_layout == NativeRemix.NorthSouth)
        {
            // 巡览不是跳跃。落在胶囊的接触层内，避免高出地面再落下引起原版起跳、落地两次镜头晃动。
            var body = rat.CharacterController;
            lift = body.transform.position.y - body.bounds.min.y + .003f;
            rat.CameraBob = Vector3.zero;
        }
        rat.TeleportTo(feet + Vector3.up * lift, Quaternion.LookRotation(look));
    }

    internal static void End()
    {
        var bell = RoomStations.Bell;
        if (_active && bell && bell.IsSpawned && bell.IsServer)
        {
            bell.RingTimesVar.Value = _before.Count;
            bell.LastRingTimeVar.Value = _before.At;
            bell.CompletedBy = _before.Who;
        }
        _active = false;
        _before = default;
        _map?.Clear();
        _map = null;
#if RATLAB_TEST_ROOM
        if (RemixStage.Anchors is not null)
        {
            ChallengeTour.End();
            RemixStage.Clear();
            RoomProps.Restore();
            return;
        }
#endif
        NativeRemix.Clear();
    }
}
