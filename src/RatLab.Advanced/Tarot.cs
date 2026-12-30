using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Tarot
{
    internal const float RevealSeconds = 4f;
    private static RaycastHit[] _hits = new RaycastHit[16];
    private static readonly System.Func<int, int> Pick = count => Random.Range(0, count);

    // 内鬼照常受牌。团队效果也包括昏迷、被抱、笼内和离体中的活鼠，排除换身后的旧鼠。
    private static bool Live(RatController rat) =>
        rat && rat.IsSpawned && rat.RatStateVar.Value != RatController.RatState.Dead &&
        (rat.IsServer ? RatStatus.CurrentBody(rat, includeProjection: true) :
            rat.ControllingClientIdVar.Value == rat.OwnerClientId &&
            GameManager.instance.GetControlledPlayerControllerForClient(rat.OwnerClientId) == rat);

    // 笼内也能抽牌。是否可施法与侦察、报点使用的笼外定位条件分开。
    private static bool Ready(RatController rat) =>
        Live(rat) && rat.CharacterController && !rat.HeldObject && !rat.IsStunnedOrDead() &&
        !Puppet.IsShell(rat) && RatStatus.Free(rat);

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

    // 房主只复核按下时选中的身体。网络编号 0 有效，只有明确指定本人时才能自抽。
    private static RatController Recipient(RatController rat, ulong target)
    {
        if (target == rat.NetworkObjectId)
            return rat;
        foreach (var other in GameManager.instance.RatControllers)
            if (other && other.NetworkObjectId == target)
                return InReach(rat, other) && RatStatus.CanDropForMove(other) ? other : null;
        return null;
    }

    // 普通受牌仍包括笼内和昏迷的鼠。只有改变身体位置时才要求它能离开当前位置。
    internal static bool CanMove(RatController rat) =>
        Live(rat) && rat.CharacterController && rat.FirstPersonCameraPosition && Swap.Free(rat) &&
        !rat.IsHeldByChef && !Exile.Contains(rat) && !Puppet.IsActor(rat) && !Puppet.IsShell(rat) &&
        RatStatus.CanDropForMove(rat);

    // 先计数再按同一顺序取一只，所有牌只抽一次搭档。
    private static RatController Partner(RatController recipient, TarotCard card = TarotCard.Lovers)
    {
        bool Eligible(RatController other)
        {
            if (other == recipient)
                return false;
            if (card == TarotCard.Lovers)
                return Live(other);
            if (!CanMove(other))
                return false;
            if (card == TarotCard.Star)
                return !other.IsInCage();
            var distance = other.CharacterController.transform.position - recipient.CharacterController.transform.position;
            return SwapRules.CanTrade(recipient.IsInCage(), other.IsInCage(), distance.sqrMagnitude);
        }

        var rats = GameManager.instance.RatControllers;
        int count = 0;
        foreach (var other in rats)
            if (Eligible(other))
                count++;
        if (count == 0)
            return null;
        int index = Pick(count);
        foreach (var other in rats)
            if (Eligible(other) && index-- == 0)
                return other;
        return null;
    }

    private static bool Travel(RatController rat, TarotCard card)
    {
        if (!CanMove(rat))
            return false;
        if (card == TarotCard.Devil)
            return TarotLanding.NearChef(rat);
        var friend = Partner(rat, card);
        return friend && (card == TarotCard.Star ? TarotLanding.NearRat(rat, friend) : Swap.Exchange(rat, friend));
    }

    private static bool Kill(RatController rat)
    {
        int round = Round.Id;
        if (!CanMove(rat) || !RatStatus.DropForMove(rat) || !Plugin.Active || Round.Id != round || !CanMove(rat))
            return false;
        rat.KillMeServerRpc();
        return true;
    }

    internal static bool Draw(RatController rat, ulong target)
    {
        if (!Plugin.Active || !rat || !rat.IsServer || !Ready(rat) || RatStatus.Interacting(rat))
            return false;
        var recipient = Recipient(rat, target);
        if (!recipient)
            return false;

        var game = GameManager.instance;
        var card = TarotRules.Draw(Pick);
#if RATLAB_PRACTICE
        if (RatLab.Practice.Exercises.SelectedTarot is { } selected && selected != TarotCard.None)
            card = selected;
#endif
        bool applied = true;
        var result = new TarotResult
        {
            Caster = rat.NetworkObjectId,
            Target = recipient.NetworkObjectId,
            Card = card,
            Reveal = TarotRules.Reveal(card, Pick)
        };
        switch (card)
        {
            case TarotCard.Sun:
            case TarotCard.Moon:
                // 饱食由房主写。饥饿宽限仍由原版拥有端的计时器处理。
                recipient.HungerAmountVar.Value = TarotRules.Fullness(card, recipient.HungerAmountVar.Value);
                break;
            case TarotCard.WheelUp:
            case TarotCard.WheelDown:
                foreach (var other in game.RatControllers)
                    if (Live(other))
                        other.HungerAmountVar.Value = TarotRules.Fullness(card, other.HungerAmountVar.Value);
                break;
            case TarotCard.HangedMan:
                applied = TarotCage.Move(recipient);
                break;
            case TarotCard.Hierophant:
                applied = TarotCage.Open(recipient);
                break;
            case TarotCard.Magician:
            case TarotCard.Star:
            case TarotCard.Devil:
                applied = Travel(recipient, card);
                break;
            case TarotCard.Death:
                applied = Kill(recipient);
                break;
            case TarotCard.Angel:
                applied = TarotAngel.Revive(recipient);
                break;
            case TarotCard.World:
                applied = TarotGoal.Complete(recipient);
                break;
            case TarotCard.Tower:
                if (!RatStatus.DropForMove(recipient))
                    return false;
                game.ShowAlertClientRpc(recipient.CharacterController.transform.position);
                break;
            case TarotCard.Lovers:
                var partner = Partner(recipient);
                result.Partner = partner ? partner.NetworkObjectId : result.Target;
                if (!partner)
                    break;
                float before = recipient.HungerAmountVar.Value;
                float shared = TarotRules.Fullness(card, before, partner.HungerAmountVar.Value);
                result.ShareDelta = TarotRules.ShareDelta(before, shared);
                recipient.HungerAmountVar.Value = partner.HungerAmountVar.Value = shared;
                break;
        }

        // 没有可用目标时保留抽到的正面，再翻成愚者。不重抽，也不伪报成功。
        if (!applied)
            result.Card = TarotCard.Fool;
        if (!Plugin.Active || !game || !rat || !rat.IsSpawned)
            return true;

        // 牌面跟随当前鼠身或幽灵，厨师只接收原版事件。
        result.Until = rat.NetworkManager.ServerTime.Time + RevealSeconds;
        var viewers = rat.NetworkManager.ConnectedClientsIds;
        for (int i = 0; i < viewers.Count; i++)
        {
            ulong id = viewers[i];
            if (CanView(Round.ControlledPlayer(id)))
                Session.SendTarot(id, result);
        }
        return true;
    }

    internal static bool CanView(PlayerController actor) =>
        actor && actor.IsSpawned && actor is RatController or GhostController;

    // 换身时原版控制权和个人帧可能先后到达。
    internal static bool CanView(PlayerController actor, in Frame frame) =>
        CanView(actor) && frame.Job != Job.Chef;

    internal static void Receive(TarotResult result)
    {
        var game = GameManager.instance;
        if (!result.Valid || !game)
            return;
        var actor = game.GetControlledPlayerController();
        if (!LocalView.TryGetActorFrame(actor, out var frame) || !CanView(actor, frame))
            return;
        double now = game.NetworkManager.ServerTime.Time;
        if (now < result.Until && result.Until <= now + RevealSeconds + .1d)
            TarotHud.Show(result);
    }
}
