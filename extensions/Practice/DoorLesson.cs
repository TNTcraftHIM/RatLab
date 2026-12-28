using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 只读原版门的网络状态。换课和重练都不替玩家开关门。
internal static class DoorLesson
{
    private static readonly string[] Names = { "东门", "北门", "西门" };
    private static BigRotatingDoorInteractable[] _doors;
    private static int _focus, _pair;
    private static bool _rearm;
    private static float _until;
    internal static bool Done { get; private set; }
    internal static BigRotatingDoorInteractable Target => _doors?[_focus];

    private static bool Ready => _doors != null && Round.Active && Room.Current == Course.Doors &&
        _doors.All(d => d && d.transform.parent && d.IsSpawned && d.isActiveAndEnabled && d.CanBeInteractedBy(Exercises.Mice[0]));

    private static bool Gap(BigRotatingDoorInteractable d) => ServiceGoals.Gap(d);

    internal static void Start()
    {
        End();
        if (!Round.Active || Room.Current != Course.Doors || GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
            return;
        _doors = ServiceGoals.FindDoors();
        if (!Ready)
        {
            End();
            return;
        }
        _rearm = _doors.Count(Gap) >= 2;
        foreach (var door in _doors)
            door.OpenAmountVar.OnValueChanged += Changed;
        _focus = _doors.Length - 1;
        Focus();
    }

    internal static void End()
    {
        if (_doors != null)
            foreach (var door in _doors)
                if (door)
                    door.OpenAmountVar.OnValueChanged -= Changed;
        _doors = null;
        _pair = 0;
        _until = 0;
        Done = _rearm = false;
    }

    // 原版最后写角度。厨师将小缝推到底时 IsOpenVar 仍为真。
    private static void Changed(float before, float after) => Observe();

    private static int Observe()
    {
        if (!Ready)
        {
            _pair = 0;
            _until = 0;
            return -1;
        }
        int count = ServiceGoals.ReadGaps(_doors, out int mask);
        if ((_pair & mask) != _pair)
        {
            _until = 0;
            _pair = 0;
        }
        if (count < 2)
        {
            _rearm = false;
            _until = 0;
        }
        else if (_until > 0 && Time.time >= _until)
            Done = true;
        else if (!_rearm && _until == 0 && count == 2)
        {
            _pair = mask;
            _until = Time.time + TaskProgress.DoorSeconds;
        }
        return count;
    }

    internal static void Focus()
    {
        if (!Ready)
            return;
        var rat = Exercises.Mice[0];
        if (!rat || !rat.IsControlled || rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.EnteredObject || rat.HeldObject)
        {
            Room.Toast("先空手离开容器，或按 R 重练");
            return;
        }
        _focus = (_focus + 1) % _doors.Length;
        var door = Target;
        // 以门轴和目标开角找门板中段，快速切回来时不追着动画中的门跑。
        float angle = door.OpenAmountVar.Value;
        var along = door.transform.parent.TransformDirection(Quaternion.Euler(0, 0, angle) * Vector3.up);
        var face = Vector3.Cross(Vector3.up, along).normalized;
        // 闭门从厨房一侧接近，已开的门站到合门扫过的扇形外。
        if (angle == 0 ? _focus == 2 : angle > 0)
            face = -face;
        var pos = door.transform.position + along * .6f - face * .25f;
        pos.y = .125f;
        rat.TeleportTo(pos, Quaternion.LookRotation(face));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static (string Goal, string Hint) Lesson
    {
        get
        {
            int count = Observe();
            if (count < 0)
                return ("厨房门暂不可用", "按 R 重试");
            if (Done)
                return ($"连续留缝 {TaskProgress.DoorSeconds} 秒，挑战完成！", "按 R 重练，门保持原样");
            if (_until > 0)
                return ("保持这两扇门的缝隙", $"保持住，还差 {Mathf.Ceil((_until - Time.time) * 10) / 10:0.0} 秒");
            string goal = _rearm ? "先关到只剩一条门缝" : $"两扇门连续留缝 {TaskProgress.DoorSeconds} 秒    {count}/2";
            var rat = Exercises.Mice[0];
            int i = System.Array.FindIndex(_doors, d => rat.PossibleInteractables.Contains(d));
            string action = i < 0 ? "靠近并对准厨房门板" :
                _rearm ? Gap(_doors[i]) ? $"{Names[i]}    {PracticeHud.UseKey} 关门" : "去关一扇留缝的门" :
                Gap(_doors[i]) ? $"{Names[i]}已留缝，去另一扇门" :
                _doors[i].IsOpenVar.Value ? $"{Names[i]}    {PracticeHud.UseKey} 先关上大开的门" :
                $"{Names[i]}    {PracticeHud.UseKey} 推开小缝";
            return (goal, action + "    T 换门");
        }
    }
}
