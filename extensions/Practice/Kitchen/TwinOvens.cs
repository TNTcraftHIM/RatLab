using RatLab.API;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 只在单人练习房读两台原版微波炉。开门、停机、计时和音效仍由各自的机关处理。
internal static class TwinOvens
{
    private static MicrowaveTimerInteractable[] _ovens;
    private static int _station, _round;
    private static float _nextHint;

    internal static bool Ready => _ovens is { Length: 2 } && Available(_ovens[0]) && Available(_ovens[1]);
    internal static bool Won { get; private set; }
    internal static int Running => Ready ? (On(0) ? 1 : 0) + (On(1) ? 1 : 0) : 0;
    private static string _status, _progressLanguage, _progress = "";
    internal static string Text => _status == null ? _progress : Room.Lessons[_status];

    private static bool Available(MicrowaveTimerInteractable oven) =>
        oven && oven.IsSpawned && oven.MicrowaveDoor && oven.MicrowaveDoor.IsSpawned;

    private static bool On(int index) =>
        _ovens[index].IsOnVar.Value && !_ovens[index].MicrowaveDoor.IsOpenVar.Value;

    internal static void Bind()
    {
        _ovens = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None);
        // 餐厅场景里厨房在北、储藏室在南。不能依赖 Unity 枚举顺序。
        if (_ovens.Length == 2 && _ovens[0].transform.position.z < _ovens[1].transform.position.z)
            (_ovens[0], _ovens[1]) = (_ovens[1], _ovens[0]);
    }

    internal static void Begin()
    {
        _round = Round.Id;
        Won = false;
        _status = "ovens.missing";
        if (!Round.Active || !Ready)
            return;

        // R 只清理上次仍在运行的炉和敞开的门。走原版交互，绝不替玩家开机。
        var rat = Exercises.Mice[0];
        foreach (var oven in _ovens)
        {
            if (oven.IsOnVar.Value && oven.CanBeInteractedBy(rat))
                oven.StartInteract(rat);
            var door = oven.MicrowaveDoor;
            if (door.IsOpenVar.Value && door.CanBeInteractedBy(rat))
                door.StartInteract(rat);
        }
        Focus(0);
    }

    internal static void FocusNext() => Focus(1 - _station);

    internal static void Focus(int index)
    {
        if (index is < 0 or > 1 || _round != Round.Id || !Round.Active || !Ready || Won)
            return;
        var rat = Exercises.Mice[0];
        if (!rat.IsControlled || rat.IsHeldByChef || rat.IsStunnedOrDead() || rat.EnteredObject)
            return;

        // 厨房有操作台，储藏室只能踩在箱沿斜看下旋钮。落点始终在炉门外。
        var target = _ovens[index].transform.position;
        var side = index == 0 ? new Vector3(-.21f, 0, -.06f) : new Vector3(.037f, 0, .22f);
        if (!Physics.Raycast(target + side, Vector3.down, out var hit, .3f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            _status = "ovens.blocked";
            _nextHint = Time.time + 2f;
            return;
        }
        var point = hit.point + Vector3.up * (rat.CharacterController.bounds.extents.y + .005f);
        rat.TeleportTo(point, Quaternion.LookRotation(-side));
        var eye = rat.FirstPersonCameraPosition;
        eye.rotation = Quaternion.LookRotation(target - eye.position);
        GameCamera.instance.HardsetPosition();
        _station = index;
        _nextHint = 0;
        Tick();
    }

    internal static void Tick()
    {
        if (Won || _round != Round.Id || !Round.Active || !Ready)
            return;
        int running = Running;
        if (running == 2)
        {
            Won = true;
            _status = "ovens.done";
            Room.Toast(Room.Lessons["ovens.ready"]);
            return;
        }
        // 换语言只让进度提前刷新。落脚失败的提示按键取词，仍显示满原定的两秒。
        if (Time.time < _nextHint && (_status != null || _progressLanguage == TextTable.Language))
            return;
        _nextHint = Time.time + .1f;
        int next = running == 0 ? _station : On(0) ? 1 : 0;
        var oven = _ovens[next];
        string room = next == 0 ? Room.Lessons["ovens.kitchen"] : Room.Lessons["ovens.storage"];
        var rat = Exercises.Mice[0];
        float distance = Vector3.Distance(rat.FirstPersonCameraPosition.position, oven.transform.position);
        string action = oven.MicrowaveDoor.IsOpenVar.Value ? Room.Lessons["ovens.close"] :
            rat.PossibleInteractables.Contains(oven) ? Room.Lessons.Prompt("ovens.start", HudArt.Binding("Interact_Use")) : Room.Lessons["ovens.aim"];
        _status = null;
        _progressLanguage = TextTable.Language;
        _progress = Room.Lessons.Format("ovens.progress", running, room, distance, action);
    }
}
