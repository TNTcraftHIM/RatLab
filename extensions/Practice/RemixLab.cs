using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

/// <summary>四房练习共用一只原生服务铃。切换课程前还原铃的计数、操作者和冷却。</summary>
internal static class RemixLab
{
    private static int _layout, _spot, _door;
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
        _ => Room.Lessons["remix.passage"]
    };
    internal static (string Goal, string Hint) Lesson
    {
        get
        {
            bool chef = Exercises.Chef.IsControlled;
            string hint = chef ? Room.Lessons["remix.chef"] :
                Room.Lessons["remix.rat"];
            if (_layout == NativeRemix.MousePassage && chef)
                return (Room.Lessons["remix.intercept"], hint);
            if (_layout == NativeRemix.MousePassage && RoomStations.Bell.IsCompleted)
                return (Room.Lessons["remix.papers"], hint);
            string goal = chef ? (_layout == NativeRemix.DoubleLoop ? Room.Lessons["remix.cut"] :
                Room.Lessons["remix.loop"]) :
                RoomStations.Bell.IsCompleted ? (_layout == NativeRemix.DoubleLoop ? Room.Lessons["remix.middle"] :
                    Room.Lessons["remix.other"]) :
                Vector3.Distance(Exercises.Mice[0].CharacterController.transform.position, NativeRemix.BellPoint) < .45f
                    ? Room.Lessons.Prompt("bell.ring", PracticeHud.UseKey) :
                _layout == 3 ? (_spot == 0 ? Room.Lessons["remix.se"] : Room.Lessons["remix.ne"]) :
                _spot == 0 ? Room.Lessons["remix.office"] : Room.Lessons["remix.shelf"];
            return (goal, hint);
        }
    }

    internal static void Start()
    {
        _door = 0;
        NativeRemix.Build(_layout, _spot);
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
                rat.TeleportTo(feet + Vector3.up * .125f, Quaternion.LookRotation(_door == NativeRemix.DoorCount ? face : face + Vector3.up * .09f));
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void Bell()
    {
        var rat = Exercises.Mice[0];
        if (!rat.IsControlled || rat.IsInCage() || rat.IsHeldByChef || rat.EnteredObject)
            return;
        var face = NativeRemix.Approach;
        var point = NativeRemix.BellPoint - face * .245f + Vector3.up * .124f;
        rat.TeleportTo(point, Quaternion.LookRotation(face + Vector3.down * .30f));
        GameCamera.instance.HardsetPosition();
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
        NativeRemix.Clear();
    }
}
