using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Tarot
{
    internal const float RevealSeconds = 4f;
    // 原版鼠身直径 0.20 米，两只鼠之间另留 0.05 米（待试玩）。
    private const float AllyReach = .25f;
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

    private static bool Nearby(RatController rat, RatController other) =>
        (other.CharacterController.bounds.center - rat.CharacterController.bounds.center).sqrMagnitude <=
            AllyReach * AllyReach;

    private static bool InReach(RatController rat, RatController other) =>
        Live(other) && other.NetworkManager == rat.NetworkManager && RatStatus.ClearPath(rat, other);

    // 只认准星下第一具鼠身。厨师抓鼠用的 GrabSize 比鼠身大，擦到它仍算自抽。
    internal static RatController Aim(RatController rat)
    {
        if (!Ready(rat) || !rat.FirstPersonCameraPosition || rat.GetCurrentInteractable())
            return null;
        // 做表情时没有准星，第三人称镜头转动也不会更新鼠眼的朝向。
        if (rat.IsEmoting)
            return rat;
        var eye = rat.FirstPersonCameraPosition;
        float range = Vector3.Distance(eye.position, rat.CharacterController.bounds.center) + AllyReach;
        int count = HitQuery.Cast(eye.position, eye.forward, ref _hits, range,
            PrefabManager.instance.GunPrefab.ShootMask | rat.VisibilityCheckMask, QueryTriggerInteraction.Collide);
        RatController nearest = null;
        float best = float.PositiveInfinity, wall = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            var collider = hit.collider;
            var other = collider.GetComponentInParent<RatController>();
            if (!other)
            {
                if (!collider.isTrigger && hit.distance < wall)
                    wall = hit.distance;
                continue;
            }
            if (other == rat || !collider.CompareTag("GunHitbox") || hit.distance > best ||
                (hit.distance == best && nearest && other.NetworkObjectId >= nearest.NetworkObjectId))
                continue;
            best = hit.distance;
            nearest = other;
        }
        // 远鼠的碰撞面可能在射程内。按键前看两鼠中心距离，近处被挡或失效的鼠不能改选。
        if (!nearest)
            return rat;
        if (!nearest.CharacterController)
            return null;
        if (!Nearby(rat, nearest))
            return rat;
        return best < wall && InReach(rat, nearest) ? nearest : null;
    }

    // 房主只复核按下时选中的身体。网络编号 0 有效，只有明确指定本人时才能自抽。
    private static RatController Recipient(RatController rat, ulong target)
    {
        if (target == rat.NetworkObjectId)
            return rat;
        foreach (var other in GameManager.instance.RatControllers)
            if (other && other.NetworkObjectId == target)
                return other.CharacterController && Nearby(rat, other) && InReach(rat, other) &&
                    RatStatus.CanDropForMove(other) ? other : null;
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

    private static bool Travel(RatController rat, TarotCard card, out ulong partner)
    {
        partner = 0;
        if (!CanMove(rat))
            return false;
        if (card == TarotCard.Devil)
            return TarotLanding.NearChef(rat);
        var friend = Partner(rat, card);
        if (!friend || !(card == TarotCard.Star ? TarotLanding.NearRat(rat, friend) : Swap.Exchange(rat, friend)))
            return false;
        partner = friend.NetworkObjectId;
        return true;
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
#if RATLAB_PRACTICE
        var odds = TarotOdds.Default;
        var card = RatLab.Practice.Exercises.SelectedTarot;
        if (card == TarotCard.None)
            card = TarotRules.Draw(Pick, odds);
#else
        var odds = Plugin.CardOdds;
        var card = TarotRules.Draw(Pick, odds);
#endif
        var result = new TarotResult { Caster = rat.NetworkObjectId, Target = recipient.NetworkObjectId };
        int excluded = 0;
        RatController revived;
        // 首抽才有机会翻成愚者。无效牌本次剔除，按剩余票数补抽，不预先扫描所有落点。
        while (true)
        {
            result.Card = card;
            if (Apply(recipient, ref result, out revived))
                break;
#if RATLAB_PRACTICE
            if (RatLab.Practice.Exercises.SelectedTarot != TarotCard.None)
                return false;
#endif
            if (!Plugin.Active || !Live(recipient) || !Live(rat))
                return false;
            excluded |= 1 << (int)card;
            card = odds.Redraw(Pick, excluded);
            if (card == TarotCard.None)
                return false;
        }
        if (!Plugin.Active || !game || !rat || !rat.IsSpawned)
            return true;
        result.Reveal = TarotRules.Reveal(card, Pick);
        Publish(revived, result);
        return true;
    }

    // 首次死亡后可立即翻第一张。翻到愚者等本局抽牌冷却后再翻，复活就结束。
    internal static bool LastDraw(GhostController ghost)
    {
        if (!Plugin.Active || !ghost || !ghost.IsServer || !ghost.IsSpawned || ghost == Projection.Spirit ||
            Round.ControlledPlayer(ghost.OwnerClientId) != ghost || TarotAngel.HasLivingRat(ghost.OwnerClientId))
            return false;

        ulong id = ghost.NetworkObjectId;
#if RATLAB_PRACTICE
        var odds = TarotOdds.Default;
#else
        var odds = Plugin.CardOdds;
#endif
        var card = TarotRules.LastDraw(Pick, odds);
        var revived = card == TarotCard.Angel ? TarotAngel.ReviveGhost(ghost) : null;
        Publish(revived, new TarotResult
        {
            Caster = id,
            Target = id,
            Card = revived ? TarotCard.Angel : TarotCard.Fool,
            Reveal = TarotCard.Angel,
            Partner = revived ? revived.NetworkObjectId : 0
        });
        return true;
    }

    // 牌面跟随当前鼠身或幽灵，厨师只接收原版事件。
    private static void Publish(RatController revived, TarotResult result)
    {
        var network = GameManager.instance.NetworkManager;
        result.Until = network.ServerTime.Time + RevealSeconds;
        var viewers = network.ConnectedClientsIds;
        for (int i = 0; i < viewers.Count; i++)
        {
            ulong id = viewers[i];
            // 同帧换身时，原版名单里的旧幽灵可能尚未移除。
            if (CanView(revived && revived.OwnerClientId == id ? revived : Round.ControlledPlayer(id)))
                Session.SendTarot(id, result);
        }
    }

    // 只有成功的牌才填写结果或触发对应的原版操作。愚者只展示假面。
    private static bool Apply(RatController recipient, ref TarotResult result, out RatController revived)
    {
        revived = null;
        var card = result.Card;
        switch (card)
        {
            case TarotCard.Sun:
            case TarotCard.Moon:
                recipient.HungerAmountVar.Value = TarotRules.Fullness(card, recipient.HungerAmountVar.Value);
                return true;
            case TarotCard.WheelUp:
            case TarotCard.WheelDown:
                foreach (var other in GameManager.instance.RatControllers)
                    if (Live(other))
                        other.HungerAmountVar.Value = TarotRules.Fullness(card, other.HungerAmountVar.Value);
                return true;
            case TarotCard.HangedMan:
                return TarotCage.Move(recipient);
            case TarotCard.Hierophant:
                return TarotCage.Open(recipient);
            case TarotCard.Magician:
            case TarotCard.Star:
            case TarotCard.Devil:
                return Travel(recipient, card, out result.Partner);
            case TarotCard.Death:
                return Kill(recipient);
            case TarotCard.Angel:
                revived = TarotAngel.Revive(recipient);
                if (!revived)
                    return false;
                result.Partner = revived.NetworkObjectId;
                return true;
            case TarotCard.World:
                return TarotGoal.Complete(recipient);
            case TarotCard.Tower:
                if (!RatStatus.DropForMove(recipient))
                    return false;
                GameManager.instance.ShowAlertClientRpc(recipient.CharacterController.transform.position);
                return true;
            case TarotCard.Lovers:
                var partner = Partner(recipient);
                if (!partner)
                    return false;
                result.Partner = partner.NetworkObjectId;
                float before = recipient.HungerAmountVar.Value;
                float shared = TarotRules.Fullness(card, before, partner.HungerAmountVar.Value);
                result.ShareDelta = TarotRules.ShareDelta(before, shared);
                recipient.HungerAmountVar.Value = partner.HungerAmountVar.Value = shared;
                return true;
            default:
                return card == TarotCard.Fool;
        }
    }

    internal static bool CanView(PlayerController actor) =>
        actor && actor.IsSpawned && actor is RatController or GhostController;

    // 换身时原版控制权和个人帧可能先后到达。
    internal static bool CanView(PlayerController actor, in Frame frame) =>
        CanView(actor) && frame.Job != Job.Chef;

    // 复活时旧幽灵已退场，但原版名单到帧末才移除它。只认这张天使牌确实复活的本人新鼠。
    internal static PlayerController Viewer(GameManager game, in TarotResult result)
    {
        var actor = game.GetControlledPlayerController();
        if (result.Card != TarotCard.Angel || actor is not GhostController ghost || !ghost || ghost.IsSpawned)
            return actor;
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsSpawned && rat.NetworkObjectId == result.Partner &&
                rat.IsOwner && rat.IsControlled && rat.OwnerClientId == ghost.OwnerClientId)
                return rat;
        return actor;
    }

    // 原版换身先于个人帧时，只允许刚复活的玩家看本次天使，沿用原来的牌面期限。
    internal static bool TryViewer(PlayerController actor, in TarotResult result, out Frame frame)
    {
        if (LocalView.TryGetActorFrame(actor, out frame))
            return CanView(actor, frame);
        bool afterDeath = frame.Job == Job.Ghost || (frame.Job is Job.Medium or Job.Tarot && frame.BoostUntil == 0);
        return LocalView.HasRoles && afterDeath && result.Card == TarotCard.Angel &&
            actor is RatController && actor && actor.IsSpawned && actor.IsControlled && actor.IsOwner &&
            actor.NetworkObjectId == result.Partner;
    }

    internal static void Receive(TarotResult result)
    {
        var game = GameManager.instance;
        if (!result.Valid || !game)
            return;
        var actor = Viewer(game, result);
        if (!TryViewer(actor, result, out _))
            return;
        double now = game.NetworkManager.ServerTime.Time;
        if (now < result.Until && result.Until <= now + RevealSeconds + .1d)
            TarotHud.Show(result);
    }
}
