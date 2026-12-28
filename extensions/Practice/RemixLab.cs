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
        0 => "环线 · 交错厨房",
        1 => "环线 · 并排厨房",
        2 => "环线 · 双厨换向",
        3 => "环线 · 交错库房",
        NativeRemix.DoubleLoop => "环线 · 双环厨房",
        _ => "环线 · 鼠道厨房"
    };
    internal static (string Goal, string Hint) Lesson
    {
        get
        {
            bool chef = Exercises.Chef.IsControlled;
            string hint = chef ? "G 换布局    T 下一扇门    V 切到老鼠" :
                "G 换布局    T 下一扇门    Y 到铃旁    V 切厨师";
            if (_layout == NativeRemix.MousePassage && chef)
                return ("中央鼠洞只通老鼠，从外圈绕到另一侧拦截", hint);
            if (_layout == NativeRemix.MousePassage && RoomStations.Bell.IsCompleted)
                return ("服务铃完成，沿着地上的告示纸钻回另一间厨房", hint);
            string goal = chef ? (_layout == NativeRemix.DoubleLoop ? "穿过厨房中门，试着抢先拦住回程" :
                "沿四扇门走一圈，熟悉回程路线") :
                RoomStations.Bell.IsCompleted ? (_layout == NativeRemix.DoubleLoop ? "服务铃完成，试试走厨房中门回来" :
                    "服务铃完成，试试从另一扇门回来") :
                Vector3.Distance(Exercises.Mice[0].CharacterController.transform.position, NativeRemix.BellPoint) < .45f
                    ? $"对准服务铃，按 {PracticeHud.UseKey} 响铃" :
                _layout == 3 ? (_spot == 0 ? "去东南办公室，跳上茶几按铃" : "去东北备货间，轻跳上货架底层按铃") :
                _spot == 0 ? "去办公室，跳上茶几按铃" : "去备货间，轻跳上货架底层按铃";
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
