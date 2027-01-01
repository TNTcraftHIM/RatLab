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
    private static Pair _pair;
    private static ulong _localChefId;
    private static double _until, _closedUntil;

    // 报点和已经批准的传送各自记住双方当时的身体，换身体后旧回执不能扣新内鬼的饱食度。
    private readonly struct Pair
    {
        internal readonly ChefController Chef;
        internal readonly RatController Mole;
        internal readonly ulong ChefId, ChefOwner;
        private readonly ulong _moleId;

        internal Pair(ChefController chef, RatController mole)
        {
            Chef = chef;
            Mole = mole;
            ChefId = chef.NetworkObjectId;
            ChefOwner = Plugin.Seat(chef);
            _moleId = mole.NetworkObjectId;
        }

        internal bool Valid => Chef && Mole && Chef.IsSpawned && Mole.IsSpawned &&
            Chef.NetworkObjectId == ChefId && Mole.NetworkObjectId == _moleId &&
            Shepherd.IsMole(Plugin.Seat(Mole)) && Mole.RatStateVar.Value != RatController.RatState.Dead &&
            Round.ControlledPlayer(ChefOwner) == Chef && Round.ControlledPlayer(Plugin.Seat(Mole)) == Mole;
    }

    // 上行只带获批的报点截止时间。两处烟的位置永远来自房主，没有位移指令。
    private const byte Arrived = 1;
    internal const byte Smoke = 2;
    internal struct Route
    {
        internal Vector3 From, To;
    }
    private static (Pair Pair, double Window, Route Route) _pending;

    internal static void Reset()
    {
        Close();
        _closedUntil = 0;
    }

    internal static void Close()
    {
        _pending = default;
        CloseWindow();
    }

    // 新报点和到期只关闭申请窗口，已经批准的传送仍可回执。
    internal static void CloseWindow()
    {
        Marks.Clear();
        _pair = default;
        _until = 0;
        Shepherd.CloseJump();
    }

    internal static void Mark(ulong actor, Vector3 point) => Marks.Add((actor, point));

    internal static bool Open(ChefController chef, RatController mole, double now)
    {
        if (Marks.Count == 0)
            return false;
        _pair = new Pair(chef, mole);
        _until = now + Seconds;
        return true;
    }

    private static bool Current => _pair.Valid && _pair.Chef.NetworkManager.ServerTime.Time < _until;

    internal static bool Tick()
    {
        if (_pending.Pair.Chef is not null && !_pending.Pair.Valid)
            _pending = default;
        if (_until == 0 || Current)
            return false;
        CloseWindow();
        return true;
    }

    internal static double Until(ChefController chef) => _pair.Chef == chef && Current ? _until : 0;

    internal static bool Revealing(ChefController chef, double deadline) =>
        chef && deadline > 0 && deadline == _until && chef.NetworkManager.ServerTime.Time < deadline &&
        (chef.IsServer ? _pair.Chef == chef && Current : chef.NetworkObjectId == _localChefId);

    private static bool CanCarry(ChefController chef)
    {
        var item = chef.HeldObject;
        return !chef.HeldRat && (!item || PropPickup.Held(chef, item));
    }

    internal static bool Ready(ChefController chef)
    {
        if (!chef || !chef.IsSpawned || ChefStun.Active(chef) || !CanCarry(chef))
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
        if (!Shepherd.CanFundJump(_pair.Mole))
            return false;

        // 每次重试都从厨师此刻的身体位置排序。等距按报点时的对象编号，之后不再查询目标鼠。
        var origin = chef.CharacterController.transform.position;
        Marks.Sort((a, b) =>
        {
            int order = (a.Point - origin).sqrMagnitude.CompareTo((b.Point - origin).sqrMagnitude);
            return order != 0 ? order : a.Actor.CompareTo(b.Actor);
        });
        var cast = new Cast { Kind = EffectKind.ShepherdJump, Actor = _pair.ChefId, Start = _until, Yaw = -1 };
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
        {
            // 厨师落地就发回执，与下一次按键同走可靠有序通道。只保留最近一次成功授权。
            _pending = (_pair, cast.Start, new Route { From = origin, To = new Vector3(cast.X, cast.Y, cast.Z) });
            CloseWindow();
        }
        if (chef.IsOwner)
            Land(chef, cast);
        else
            Session.Emit(cast, chef.OwnerClientId);
        return cast.Yaw >= 0;
    }

    // 房主先下发落点，再下发关闭窗口的个人帧。已撤回的旧帧或同一次成功消息不能重开机会。
    internal static void Observe(in Frame frame)
    {
        if (_until > 0 && (_localChefId != frame.Actor || _until != frame.BoostUntil || frame.Job != Job.Chef))
            _closedUntil = _until;
        _localChefId = frame.Actor;
        _until = frame.Job == Job.Chef && frame.Style == ChefStyle.Shepherd &&
            frame.MoleOwnerPlusOne != 0 && frame.Cue != Cue.MoleDown && frame.BoostUntil > _closedUntil
            ? frame.BoostUntil : 0;
    }

    internal static void Apply(Cast cast)
    {
        if (_until <= 0 || cast.Start != _until || cast.Actor != _localChefId ||
            GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            chef.IsServer || !chef.IsOwner || !chef.IsControlled || !chef.IsSpawned || chef.NetworkObjectId != cast.Actor)
            return;
        if (cast.Yaw >= 0)
        {
            _closedUntil = _until;
            Close();
            // 回包前可能被打晕、抓到鼠或开始读条。按本机此刻的状态复核。
            if (ChefStun.Active(chef) || !CanCarry(chef) || RatStatus.Interacting(chef))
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
            var epoch = Session.Epoch;
            var point = new Vector3(cast.X, cast.Y, cast.Z);
            if (epoch == 0 || !chef.CharacterController || chef.CharacterController.transform.position == point)
                return;
            var item = chef.HeldObject;
            DuelView.MoveChef(chef, point, cast.Yaw, chef.CameraPositionTransform.localRotation);
            // MoveChef 已在拥有端播放 WarpFx.Arrived。碰撞体确实落地后才回执，房主本人也走同一入口。
            if (Session.Epoch != epoch || !chef || !chef.IsSpawned || !chef.IsOwner || chef.NetworkObjectId != cast.Actor ||
                !chef.CharacterController || chef.CharacterController.transform.position != point)
                return;
            Session.Wire.Send(RoleKeys.Of(ChefStyle.Shepherd), Arrived, RoleData.Pack(cast.Start));
            // 原版传送先对齐物品，再由 MoveChef 移动右手。只把仍在手里的原物贴到新握点。
            if (item && PropPickup.Held(chef, item))
                item.HardSetPosition();
        }
        NativeHud.ShepherdJumped(cast.Yaw >= 0);
    }

    internal static bool Confirm(in RoleSignal signal, out Route route)
    {
        route = default;
        if (signal.Code != Arrived || !_pending.Pair.Valid ||
            signal.OwnerId != _pending.Pair.ChefOwner || signal.Player != _pending.Pair.Chef)
            return false;
        try
        {
            if (signal.Read<double>() != _pending.Window)
                return false;
        }
        catch (InvalidOperationException)
        {
            // 编号正确但负载不是一个窗口，保留真正到达的机会。
            return false;
        }

        // 先消费回执，防止修改饱食度引发同步回调。新内鬼不能替原报点者付费。
        var pending = _pending;
        _pending = default;
        route = pending.Route;
        int round = Round.Id;
        return Shepherd.PayJump(pending.Pair.Mole) && round == Round.Id && Round.Active;
    }

    internal static void Play(RoleSignal signal)
    {
        if (signal.Code != Smoke || signal.OwnerId == GameManager.instance.NetworkManager.LocalClientId)
            return;
        var route = signal.Read<Route>();
        WarpFx.Between(route.From, route.To);
    }
}
