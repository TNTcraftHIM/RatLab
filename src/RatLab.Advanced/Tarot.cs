using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Tarot
{
    internal const float RevealSeconds = 4f;
    private static RaycastHit[] _hits = new RaycastHit[16];

    // 团队效果也包括昏迷、被抱、笼内和离体中的活鼠。房主核对真实控制关系，排除换身后的旧鼠。
    private static bool Live(RatController rat) =>
        rat && rat.IsSpawned && rat.RatStateVar.Value != RatController.RatState.Dead &&
        !Shepherd.IsMole(Plugin.Seat(rat)) && (rat.IsServer ? RatStatus.CurrentBody(rat, includeProjection: true) :
            rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
            GameManager.instance.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat);

    private static bool Ready(RatController rat) =>
        Live(rat) && rat.CharacterController && !rat.HeldObject && RatStatus.CanLocate(rat);

    private static bool InReach(RatController rat, RatController other) =>
        Live(other) && other.CharacterController && other.NetworkManager == rat.NetworkManager &&
        (other.CharacterController.transform.position - rat.CharacterController.transform.position).sqrMagnitude <=
            RatStatus.Reach * RatStatus.Reach && RatStatus.ClearPath(rat, other);

    // 沿用原版鼠眼和交互半径。先找准星下的第一具鼠身，再判断资格，不能穿过无效目标改给别人抽。
    internal static RatController Aim(RatController rat)
    {
        if (!Ready(rat) || !rat.FirstPersonCameraPosition || rat.GetCurrentInteractable())
            return null;
        var eye = rat.FirstPersonCameraPosition;
        int count = HitQuery.Cast(eye.position, eye.forward, ref _hits, RatStatus.Reach,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide, rat.InteractRadius);
        RatController nearest = null;
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            var other = hit.collider.GetComponentInParent<RatController>();
            if (!other || other == rat || hit.distance > best ||
                (hit.distance == best && nearest && other.NetworkObjectId >= nearest.NetworkObjectId))
                continue;
            best = hit.distance;
            nearest = other;
        }
        if (!nearest)
            return rat;
        return InReach(rat, nearest) ? nearest : null;
    }

    internal static void Request(RatController rat)
    {
        var target = Aim(rat);
        if (target)
            Session.RequestTarot(rat.NetworkObjectId, target.NetworkObjectId, rat.NetworkManager.ServerTime.Time);
    }

    private static int Pick(int count) => Random.Range(0, count);

    // 房主只复核按下时选中的身体。网络编号 0 有效，只有明确指定本人时才能自抽。
    internal static bool Draw(RatController rat, ulong target)
    {
        if (!Plugin.Active || !rat || !rat.IsServer || !Ready(rat) || RatStatus.Interacting(rat))
            return false;
        var game = GameManager.instance;
        RatController recipient = rat;
        if (target != rat.NetworkObjectId)
        {
            recipient = game.RatControllers.Find(other => other && other.NetworkObjectId == target);
            if (!InReach(rat, recipient) || !RatStatus.CanDropForMove(recipient))
                return false;
        }

        var card = TarotRules.Draw(Pick);
        var viewers = new HashSet<ulong> { rat.OwnerClientId, recipient.OwnerClientId };
        switch (card)
        {
            case TarotCard.Sun:
            case TarotCard.Moon:
                // 饱食由房主写。饥饿宽限仍由原版拥有端的计时器处理。
                recipient.HungerAmountVar.Value = TarotRules.Fullness(card, recipient.HungerAmountVar.Value);
                break;
            case TarotCard.WheelUp:
            case TarotCard.WheelDown:
            case TarotCard.Judgement:
                foreach (var other in game.RatControllers)
                {
                    if (!Live(other))
                        continue;
                    viewers.Add(other.OwnerClientId);
                    if (card != TarotCard.Judgement)
                        other.HungerAmountVar.Value = TarotRules.Fullness(card, other.HungerAmountVar.Value);
                    else if (other.RatStateVar.Value == RatController.RatState.Stunned)
                        // 原版只在拥有端仍昏迷时唤醒，不结算救援交互或治伤。
                        other.ReviveClientRpc();
                }
                break;
            case TarotCard.Tower:
                if (!RatStatus.DropForMove(recipient))
                    return false;
                game.ShowAlertClientRpc(recipient.CharacterController.transform.position);
                break;
            case TarotCard.Lovers:
                var partners = game.RatControllers.FindAll(other => other != recipient && Live(other));
                if (partners.Count == 0)
                    break;
                var partner = partners[Pick(partners.Count)];
                viewers.Add(partner.OwnerClientId);
                float shared = TarotRules.Fullness(card, recipient.HungerAmountVar.Value, partner.HungerAmountVar.Value);
                recipient.HungerAmountVar.Value = partner.HungerAmountVar.Value = shared;
                break;
        }

        var result = new TarotResult
        {
            Caster = rat.NetworkObjectId,
            Target = recipient.NetworkObjectId,
            Until = rat.NetworkManager.ServerTime.Time + RevealSeconds,
            Card = card,
            Reveal = TarotRules.Reveal(card, Pick)
        };
        foreach (ulong viewer in viewers)
            Session.SendTarot(viewer, result);
        return true;
    }

    internal static void Receive(TarotResult result)
    {
        if (!result.Valid || !LocalView.HasRoles)
            return;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        if (now < result.Until && result.Until <= now + RevealSeconds + .1d)
            TarotHud.Show(result);
    }
}
