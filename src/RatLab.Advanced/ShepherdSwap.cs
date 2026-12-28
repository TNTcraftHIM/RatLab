using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>本次报点只允许当时的两具身体交换一次。落点取房主收到请求时的位置。</summary>
internal static class ShepherdSwap
{
    internal const int Seconds = 3;
    private static ChefController _chef;
    private static RatController _rat;
    private static ulong _chefId, _chefOwner, _ratId;
    private static double _until, _closedUntil;

    internal static void Reset()
    {
        Close();
        _closedUntil = 0;
    }

    internal static void Close()
    {
        _chef = null;
        _rat = null;
        _until = 0;
    }

    internal static void Open(ChefController chef, RatController rat, double now)
    {
        _chef = chef;
        _rat = rat;
        _chefId = chef.NetworkObjectId;
        _chefOwner = Plugin.Seat(chef);
        _ratId = rat.NetworkObjectId;
        _until = now + Seconds;
    }

    private static bool Current => _chef && _rat && _chef.IsSpawned && _rat.IsSpawned &&
        _chef.NetworkObjectId == _chefId && _rat.NetworkObjectId == _ratId &&
        Shepherd.IsMole(Plugin.Seat(_rat)) && _rat.RatStateVar.Value != RatController.RatState.Dead &&
        Round.ControlledPlayer(_chefOwner) == _chef && Round.ControlledPlayer(Plugin.Seat(_rat)) == _rat &&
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

    // 客机只按自己的个人帧决定是否能发请求；双方实时状态与几何由房主裁决。
    internal static bool Ready(ChefController chef)
    {
        if (!chef || !chef.IsSpawned || chef.IsHoldingItem)
            return false;
        if (chef.IsServer)
            return Until(chef) > 0 && RatStatus.CanLocate(_rat) && !_rat.GetCurrentDeathZone() &&
                _rat != Projection.Body && !Puppet.IsActor(_rat);
        return chef.IsOwner && chef.IsControlled && LocalView.TryGetState(chef, out var frame) &&
            frame.Style == ChefStyle.Shepherd && Revealing(chef, frame.BoostUntil);
    }

    internal static bool Try(ChefController chef)
    {
        if (!chef.IsServer || !Ready(chef))
            return false;
        var actions = Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
        if (RatStatus.Interacting(chef, actions) || RatStatus.Interacting(_rat, actions) ||
            !ShepherdLanding.Try(chef, _rat, out var chefPoint, out var ratPoint))
            return false;

        var rat = _rat;
        double deadline = _until;
        Close();
        Bowling.InterruptSwap(rat, null);
        StrongRush.InterruptSwap(rat, null);
        rat.MoveToCageClientRpc(ratPoint, rat.FirstPersonCameraPosition.rotation);
        if (chef.IsOwner)
            chef.TeleportTo(chefPoint, chef.CharacterController.transform.rotation);
        else
            Session.Emit(new Cast
            {
                Kind = EffectKind.ShepherdSwap,
                Actor = chef.NetworkObjectId,
                Start = deadline,
                X = chefPoint.x,
                Y = chefPoint.y,
                Z = chefPoint.z
            }, chef.OwnerClientId);
        return true;
    }

    // 房主先下发落点，再下发关闭窗口的状态。按同一次报点的截止时间核对并去重，
    // 不能因回程延迟跨过最后一帧而只移动鼠。
    internal static void Observe(in Frame frame)
    {
        // 死亡、换人或到期后，旧的个人帧与落点都不能重开这次机会。
        if (_until > 0 && (_chefId != frame.Actor || _until != frame.BoostUntil || frame.Job != Job.Chef))
            _closedUntil = _until;
        _chefId = frame.Actor;
        _until = frame.Job == Job.Chef && frame.Style == ChefStyle.Shepherd &&
            frame.MoleOwnerPlusOne != 0 && frame.Cue != Cue.MoleDown && frame.BoostUntil > _closedUntil
            ? frame.BoostUntil : 0;
    }

    internal static void Apply(Cast cast)
    {
        if (_until <= 0 || cast.Start != _until || cast.Actor != _chefId || cast.Yaw != 0 ||
            GameManager.instance.GetControlledPlayerController() is not ChefController chef ||
            chef.IsServer || !chef.IsOwner || !chef.IsControlled || !chef.IsSpawned || chef.NetworkObjectId != cast.Actor)
            return;
        var point = new Vector3(cast.X, cast.Y, cast.Z);
        if (!(point.sqrMagnitude < float.PositiveInfinity))
            return;
        _closedUntil = _until;
        Close();
        chef.TeleportTo(point, chef.CharacterController.transform.rotation);
    }
}
