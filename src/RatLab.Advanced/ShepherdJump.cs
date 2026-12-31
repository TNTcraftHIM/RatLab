using System;
using System.Collections.Generic;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>同一次报点只移动牧羊人一次。鼠的位置只在报点时记录，按键时由房主选最近的安全落点。</summary>
internal static class ShepherdJump
{
    internal static float Seconds => ShepherdRole.SwapSeconds;
    // 循声者本局没开时没有它的数值表，只取 3 秒和传送时限中的较大者。
    internal static float MarkerSeconds => Math.Max(3f, Math.Max(Seconds,
        RoleRuntime.SheetFor(RoleRuntime.Of(ChefStyle.Listen)) is { } echo ? echo.Of(EchoChef.Marker) : 0f));
    private static readonly List<(ulong Actor, Vector3 Point)> Marks = new();
    private static ChefController _chef;
    private static RatController _mole;
    private static ulong _chefId, _chefOwner, _moleId;
    private static double _until, _closedUntil;

    internal static void Reset()
    {
        Close();
        _closedUntil = 0;
    }

    internal static void Close()
    {
        Marks.Clear();
        _chef = null;
        _mole = null;
        _until = 0;
        Shepherd.CloseJump();
    }

    internal static void Mark(ulong actor, Vector3 point) => Marks.Add((actor, point));

    internal static bool Open(ChefController chef, RatController mole, double now)
    {
        if (Marks.Count == 0)
            return false;
        _chef = chef;
        _mole = mole;
        _chefId = chef.NetworkObjectId;
        _chefOwner = Plugin.Seat(chef);
        _moleId = mole.NetworkObjectId;
        _until = now + Seconds;
        return true;
    }

    // 失去报点者或厨师的原身体就撤回资格。内鬼仍可走动、叼物和进食。
    private static bool Current => _chef && _mole && _chef.IsSpawned && _mole.IsSpawned &&
        _chef.NetworkObjectId == _chefId && _mole.NetworkObjectId == _moleId &&
        Shepherd.IsMole(Plugin.Seat(_mole)) && _mole.RatStateVar.Value != RatController.RatState.Dead &&
        Round.ControlledPlayer(_chefOwner) == _chef && Round.ControlledPlayer(Plugin.Seat(_mole)) == _mole &&
        _chef.NetworkManager.ServerTime.Time < _until;

    internal static bool Tick()
    {
        if (_until == 0 || Current)
            return false;
        Close();
        return true;
    }

    internal static double Until(ChefController chef) => _chef == chef && Current ? _until : 0;

    internal static bool Revealing(ChefController chef, double deadline) =>
        chef && deadline > 0 && deadline == _until && chef.NetworkObjectId == _chefId &&
        chef.NetworkManager.ServerTime.Time < deadline && (!chef.IsServer || (_chef == chef && Current));

    private static bool CanCarry(ChefController chef)
    {
        var item = chef.HeldObject;
        return !chef.HeldRat && (!item || PropPickup.Held(chef, item));
    }

    internal static bool Ready(ChefController chef)
    {
        if (!chef || !chef.IsSpawned || !CanCarry(chef))
            return false;
        if (chef.IsServer)
            return Until(chef) > 0;
        return chef.IsOwner && chef.IsControlled && LocalView.TryGetState(chef, out var frame) &&
            frame.Style == ChefStyle.Shepherd && Revealing(chef, frame.BoostUntil);
    }

    internal static bool Try(ChefController chef)
    {
        if (!chef.IsServer || !Ready(chef) || !chef.CharacterController || RatStatus.Interacting(chef))
            return false;

        // 每次重试都从厨师此刻的身体位置排序。等距按报点时的对象编号，之后不再查询目标鼠。
        var origin = chef.CharacterController.transform.position;
        Marks.Sort((a, b) =>
        {
            int order = (a.Point - origin).sqrMagnitude.CompareTo((b.Point - origin).sqrMagnitude);
            return order != 0 ? order : a.Actor.CompareTo(b.Actor);
        });
        var cast = new Cast { Kind = EffectKind.ShepherdJump, Actor = _chefId, Start = _until, Yaw = -1 };
        foreach (var mark in Marks)
        {
            if (!ShepherdLanding.Try(chef, mark.Point, out var point))
                continue;
            var direction = mark.Point - point;
            cast.X = point.x;
            cast.Y = point.y;
            cast.Z = point.z;
            cast.Yaw = ((float)(Math.Atan2(direction.x, direction.z) * 180 / Math.PI) + 360f) % 360f;
            break;
        }
        if (cast.Yaw >= 0)
            Close();
        if (chef.IsOwner)
            Land(chef, cast);
        else
            Session.Emit(cast, chef.OwnerClientId);
        return cast.Yaw >= 0;
    }

    // 房主先下发落点，再下发关闭窗口的个人帧。已撤回的旧帧或同一次成功消息不能重开机会。
    internal static void Observe(in Frame frame)
    {
        if (_until > 0 && (_chefId != frame.Actor || _until != frame.BoostUntil || frame.Job != Job.Chef))
            _closedUntil = _until;
        _chefId = frame.Actor;
        _until = frame.Job == Job.Chef && frame.Style == ChefStyle.Shepherd &&
            frame.MoleOwnerPlusOne != 0 && frame.Cue != Cue.MoleDown && frame.BoostUntil > _closedUntil
            ? frame.BoostUntil : 0;
    }

    internal static void Apply(Cast cast)
    {
        if (_until <= 0 || cast.Start != _until || cast.Actor != _chefId ||
            GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            chef.IsServer || !chef.IsOwner || !chef.IsControlled || !chef.IsSpawned || chef.NetworkObjectId != cast.Actor)
            return;
        if (cast.Yaw >= 0)
        {
            _closedUntil = _until;
            Close();
            // 回包前可能刚好抓到鼠，或原物已脱手。按本机此刻的持有关系复核。
            if (!CanCarry(chef) || RatStatus.Interacting(chef))
                return;
        }
        else if (!Revealing(chef, cast.Start))
            return;
        Land(chef, cast);
    }

    private static void Land(ChefController chef, in Cast cast)
    {
        if (cast.Yaw >= 0)
        {
            var item = chef.HeldObject;
            DuelView.MoveChef(chef, new Vector3(cast.X, cast.Y, cast.Z), cast.Yaw, chef.CameraPositionTransform.localRotation);
            // 原版传送先对齐物品，再由 MoveChef 移动右手。只把仍在手里的原物贴到新握点。
            if (item && PropPickup.Held(chef, item))
                item.HardSetPosition();
        }
        NativeHud.ShepherdJumped(cast.Yaw >= 0);
    }
}
