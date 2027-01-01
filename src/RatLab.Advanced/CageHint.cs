using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 原版固定写 Hold。只替换搬笼这一行的键帽，保留当前设备和玩家改键。
[HarmonyPatch(typeof(GameScreen), "GetTextForInteractionKey")]
internal static class CageHint
{
    private static readonly TextTable Text = new(typeof(CageHint), "cage");
    private static (ChefController Chef, int Frame, string Reason) _aim;
    private static (string Language, string Binding, string Label) _hold;
    private static (uint Epoch, ulong Actor, double At, bool Visible) _noSite;
    private const double NoticeSeconds = 2;

    // 厨师选目标和 HUD 绘制都在 LateUpdate。只读提示可以用上一帧，不能借此补交互。
    internal static void Observe(ChefController chef, string reason) => _aim = (chef, Time.frameCount, reason);

    // 客机可能先收到失败，再收到原版读条结束。只在本人重新起手时撤下，迟到的旧结果也不再显示。
    internal static void BeginHold(ChefController chef)
    {
        uint epoch = Session.Epoch;
        double now = chef.NetworkManager.ServerTime.Time;
        if (_noSite.Epoch == epoch && _noSite.Actor == chef.NetworkObjectId)
            now = System.Math.Max(now, _noSite.At);
        _noSite = (epoch, chef.NetworkObjectId, now, false);
    }

    internal static void NoSite(in Cast cast)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController chef || !chef.IsOwner ||
            !LocalView.TryGetState(chef, out var state) || state.Actor != cast.Actor || state.MoveWait != 0 ||
            chef.NetworkManager.ServerTime.Time - cast.Start is < -.5 or >= NoticeSeconds)
            return;
        uint epoch = Session.Epoch;
        if (_noSite.Epoch == epoch && _noSite.Actor == cast.Actor && _noSite.At >= cast.Start)
            return;
        _noSite = (epoch, cast.Actor, cast.Start, true);
    }

    internal static string Reason(ChefController chef)
    {
        if (!chef || _aim.Chef != chef || Time.frameCount - _aim.Frame is not (0 or 1) ||
            !LocalView.TryGetState(chef, out var state) || state.MoveWait < 0 || !chef.CanControlCharacter() ||
            Duel.Contains(chef) || Duel.Stunned(chef) || LocalView.Cloaked(chef))
            return null;
        if (state.MoveWait > 0)
            return null;
        if (_aim.Reason != null)
            return _aim.Reason;
        return _noSite.Visible && _noSite.Epoch == Session.Epoch && _noSite.Actor == state.Actor &&
            chef.NetworkManager.ServerTime.Time - _noSite.At < NoticeSeconds ? "cage.no-site" : null;
    }

    [HarmonyPostfix]
    private static void Hold(InteractionKey key, InteractionType interactionType, ref string __result)
    {
        if (key == InteractionKey.Use && interactionType == InteractionType.Status_RequireInteraction &&
            GameManager.instance.GetControlledPlayerController() is ChefController chef &&
            chef.PossibleInteractables.Exists(action => action is CageDoorInteractable) && LocalView.CanMoveCage(chef))
            __result = HoldKey(InputController.instance.GetActionDisplayString(key));
    }

    internal static string HoldKey(string binding)
    {
        if (_hold.Language != TextTable.Language || _hold.Binding != binding)
            _hold = (TextTable.Language, binding, Text.Format("cage.hold", binding));
        return _hold.Label;
    }
}
