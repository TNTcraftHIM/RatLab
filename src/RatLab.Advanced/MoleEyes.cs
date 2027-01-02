using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>报点后只换活鼠眼睛的材质。眨眼、倒地和第一人称显隐仍由原版控制。</summary>
internal static class MoleEyes
{
    internal const byte Report = 1;
    private static RatController _rat;
    private static SkinnedMeshRenderer _eyes;
    private static Material _original, _red;
    private static double _until;

    private static bool Alive(RatController rat) => rat && rat.IsSpawned && Shepherd.IsMole(Plugin.Seat(rat)) &&
        rat.RatStateVar.Value != RatController.RatState.Dead;

    internal static void Receive(RoleSignal signal)
    {
        if (signal.Code != Report || signal.Player is not RatController rat || !Alive(rat))
            return;
        double until;
        try
        {
            until = signal.Read<double>();
        }
        catch (System.InvalidOperationException)
        {
            // 截止时间的字节数不对。只忽略这次红眼，避免整局停用内鬼的报点输入。
            return;
        }
        if (!(until > rat.NetworkManager.ServerTime.Time && until < double.PositiveInfinity))
            return;

        var chef = Stealth.CurrentChef(GameManager.instance);
        if (!chef || !chef.Visuals || !rat.RatAnimation || !rat.RatAnimation.EyeTransform ||
            !rat.RatAnimation.EyeTransform.TryGetComponent(out SkinnedMeshRenderer eyes))
            return;
        var source = chef.Visuals.GetComponentInChildren<ChefEyeUpdater>(true);
        if (!source || !source.RobotEyeChasing)
            return;

        // EyeTransform 有独立的单槽网格。连续报点先还原，避免把上次的红眼记成原材质。
        Reset();
        _rat = rat;
        _until = until;
        _eyes = eyes;
        _original = eyes.sharedMaterial;
        _red = source.RobotEyeChasing;
        eyes.sharedMaterial = _red;
    }

    internal static void Tick()
    {
        if (_until != 0 && (!LocalView.CurrentRound || !_eyes || !Alive(_rat) ||
            _rat.NetworkManager.ServerTime.Time >= _until))
            Reset();
    }

    internal static void Reset()
    {
        if (_eyes && _eyes.sharedMaterial == _red)
            _eyes.sharedMaterial = _original;
        _rat = null;
        _eyes = null;
        _original = _red = null;
        _until = 0;
    }
}
