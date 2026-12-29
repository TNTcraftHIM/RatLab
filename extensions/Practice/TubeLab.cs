using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

/// <summary>只移动原版已经双向连通的两支外管。未选管保持注销状态，作为只读槽位样本。</summary>
internal static class TubeLab
{
    private static readonly System.Random Draw = new();
    private static TeleportTube[] _nests, _exits;
    private static (Pose Pose, Location Room)[] _slots;
    private static (int Room, float X, float Z)[] _points;
    private static (int A, int B) _home, _current;
    private static int _focus;
    internal static (string Goal, string Hint) Lesson => _exits == null || !_exits[0] || !_exits[1]
        ? (Room.Lessons["tube.missing"], Room.Lessons["retry"])
        : (Room.Lessons["tube.return"], Room.Lessons.Format("tube.exits",
            _exits[_focus].MyLocation.TranslateEnum(), _exits[1 - _focus].MyLocation.TranslateEnum()));

    private static bool Local()
    {
        var game = GameManager.instance;
        var net = game ? game.NetworkManagerReal : null;
        return Room.Enabled && Room.Current == Course.Tubes && net && net.IsHost && !net.ShutdownInProgress &&
            net.NetworkConfig.NetworkTransport is LocalOnly && net.ConnectedClientsIds.Count == 1 &&
            game.CurrentGameState?.Value == GameState.InGame && game.CurrentLevel.Id == LevelId.Restaurant;
    }

    private static bool Ready(TeleportTube t) => t && t.StartPoint && t.EndPoint && t.TargetTransform &&
        t.Visuals && t.StartPoint.IsChildOf(t.transform) && t.EndPoint.IsChildOf(t.transform) &&
        t.TargetTransform.IsChildOf(t.transform) && t.Visuals.IsChildOf(t.transform);

    private static bool Linked(TeleportTube a, TeleportTube b) => a && b && a.isActiveAndEnabled &&
        b.isActiveAndEnabled && a.IsSpawned && b.IsSpawned && a.LinkedTeleporter == b && b.LinkedTeleporter == a;

    internal static void Start()
    {
        End();
        if (!Local())
            return;
        var all = Object.FindObjectsByType<TeleportTube>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var nests = all.Where(t => t.IsNestTeleporter && t.isActiveAndEnabled && t.IsSpawned)
            .OrderBy(t => t.transform.position.x).ToArray();
        if (nests.Length != 2 || nests.Any(t => !Ready(t)))
            return;
        var outer = all.Where(t => !t.IsNestTeleporter && t.gameObject.scene == nests[0].gameObject.scene)
            .OrderBy(t => t.transform.position.x).ThenBy(t => t.transform.position.z).ToArray();
        if (outer.Length != 16 || outer.Count(t => t.IsSpawned) != 2 ||
            outer.Any(t => !Ready(t) || t.IsSpawned != t.gameObject.activeInHierarchy ||
                t.transform.lossyScale != Vector3.one || t.MyLocation == Location.None ||
                t.StartPoint.localPosition != outer[0].StartPoint.localPosition ||
                t.EndPoint.localPosition != outer[0].EndPoint.localPosition ||
                t.TargetTransform.localPosition != outer[0].TargetTransform.localPosition ||
                Quaternion.Angle(t.TargetTransform.localRotation, outer[0].TargetTransform.localRotation) > .1f))
            return;
        var exits = nests.Select(t => t.LinkedTeleporter).ToArray();
        int a = Array.IndexOf(outer, exits[0]), b = Array.IndexOf(outer, exits[1]);
        if (a < 0 || b < 0 || !Linked(nests[0], exits[0]) || !Linked(nests[1], exits[1]))
            return;
        var points = outer.Select(t => ((int)t.MyLocation, t.transform.position.x, t.transform.position.z)).ToArray();
        if (!TubeRules.Legal(points[a], points[b]) || TubeRules.Options(points, -1, -1).Count != 96)
            return;
        _nests = nests;
        _exits = exits;
        _slots = outer.Select(t => (new Pose(t.transform.position, t.transform.rotation), t.MyLocation)).ToArray();
        _points = points;
        _current = _home = (a, b);
        Aim(0);
    }

    private static void Place(int side, int slot)
    {
        var tube = _exits[side];
        if (!tube)
            return;
        var target = _slots[slot];
        var circle = tube.GetComponentInChildren<MapCircle>(true);
        var north = circle ? circle.transform.rotation : Quaternion.identity;
        tube.transform.SetPositionAndRotation(target.Pose.position, target.Pose.rotation);
        tube.MyLocation = target.Room;
        if (circle)
            circle.transform.rotation = north;
        var note = _nests[side] ? _nests[side].MyPostit : null;
        if (note)
        {
            note.Location = target.Room;
            note.UpdateText();
        }
    }

    private static void Apply((int A, int B) pair)
    {
        Place(0, pair.A);
        Place(1, pair.B);
        _current = pair;
        Physics.SyncTransforms();
        if (MinimapCamera.instance)
            MinimapCamera.instance.ScheduleMinimapUpdate();
    }

    private static bool CanTrain()
    {
        if (_nests == null || !Local() || !Linked(_nests[0], _exits[0]) || !Linked(_nests[1], _exits[1]))
            return false;
        var rat = Exercises.Mice[0];
        if (rat && rat.IsControlled && !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !rat.IsInCage() &&
            !rat.EnteredObject && !rat.HeldObject)
            return true;
        Room.Toast(Room.Lessons["hands.container"]);
        return false;
    }

    internal static void Next()
    {
        if (!CanTrain())
            return;
        var pairs = TubeRules.Options(_points, _current.A, _current.B);
        if (pairs.Count == 0)
            return;
        Apply(TubeRules.Draw(pairs, Draw.Next));
        Aim(0);
        Room.Trace($"鼠道轮换 · 槽位 {_current.A} / {_current.B} · {_exits[0].MyLocation} / {_exits[1].MyLocation}");
    }

    internal static void Focus()
    {
        if (CanTrain())
            Aim(1 - _focus);
    }

    // 只负责把练习鼠摆在窝内管口，向前走后由原版碰撞、朝向和进度判断是否通过。
    private static void Aim(int side)
    {
        _focus = side;
        var nest = _nests[side];
        var forward = Vector3.ProjectOnPlane(nest.EndPoint.position - nest.StartPoint.position, Vector3.up);
        Exercises.Mice[0].TeleportTo(nest.StartPoint.position, Quaternion.LookRotation(forward));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void End()
    {
        if (_nests == null)
            return;
        if (_current != _home)
            Apply(_home);
        _nests = _exits = null;
        _slots = null;
        _points = null;
    }
}
