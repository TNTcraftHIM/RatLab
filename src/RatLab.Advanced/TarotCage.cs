using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

internal static class TarotCage
{
    private static TrapRatInteractable CurrentCage(RatController rat)
    {
        if (!Plugin.Active || !rat || !rat.IsServer || !rat.IsSpawned ||
            rat.RatStateVar.Value == RatController.RatState.Dead || !RatStatus.CurrentBody(rat, includeProjection: true))
            return null;
        var cage = GameManager.instance.RatCage;
        return cage && cage.IsSpawned && cage.isActiveAndEnabled && cage.NetworkManager == rat.NetworkManager ? cage : null;
    }

    internal static bool Move(RatController rat)
    {
        var cage = CurrentCage(rat);
        if (!cage || !cage.RatTargetTransform || !Tarot.CanMove(rat))
            return false;
        // 入笼只用原版落点，不走厨师交付。先找到可站的位置，再由共用传送流程松口。
        if (!rat.IsInCage())
            return TarotLanding.MoveTo(rat, cage.RatTargetTransform.position);
        return MoveOutside(rat, cage);
    }

    internal static bool MoveOutside(RatController rat, TrapRatInteractable cage)
    {
        // 原笼的门在局部 -X，门心距原点约 0.84 米。沿门外地面先找正前，再试两侧。
        var frame = cage.transform;
        var outside = frame.position - frame.right;
        for (int i = 0; i < 5; i++)
        {
            float side = (i + 1) / 2 * (i % 2 == 0 ? -.22f : .22f);
            var point = outside - frame.right * .3f + frame.forward * side;
            if (FieldEffects.Path(outside, point, out var floor) && TarotLanding.TryStand(rat, floor, out var landing))
                return TarotLanding.MoveTo(rat, landing);
        }
        return false;
    }

    internal static bool Open(RatController rat)
    {
        var cage = CurrentCage(rat);
        var door = cage ? cage.CageDoorInteractable : null;
        if (!door || !door.IsSpawned || !door.IsOwner || !door.isActiveAndEnabled ||
            door.IsOpenVar.Value || cage.GetRatReport().CaughtCount == 0)
            return false;

        // 和数独开笼一样结束旧读条，沿用原门的自动关闭计时，不记手动救援分和成就。
        door.IsTimingVar.Value = false;
        door.FillAmountVar.Value = 0f;
        AccessTools.FieldRefAccess<CageDoorInteractable, float>(door, "openTimer") = 5f;
        door.IsOpenVar.Value = true;
        door.PlayCageOpenSoundClientRpc();
        return true;
    }
}
