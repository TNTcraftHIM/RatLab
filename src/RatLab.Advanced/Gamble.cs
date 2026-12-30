using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 房主只保留一对原身体。餐厅照常运行，不生成可交互的碗，也不改变角色、位置或语音归属。
internal static class Gamble
{
    private static Match _active;
    private static uint _epoch, _lastTurn;

    // 房主先解锁再调用原版抓取。此时本机可能还没收到结算，不能回读尚未收起的个人画面。
    private static bool Host => GameManager.instance && GameManager.instance.IsHost;
    internal static bool Idle => Host ? _active == null : !GambleView.Active;
    internal static bool Contains(PlayerController actor) => actor && actor.IsSpawned && (Host
        ? _active != null && (actor == _active.Chef || actor == _active.Rat)
        : GambleView.Active && GambleView.State.Actor == actor.NetworkObjectId);
    internal static bool Contains(ulong actor) => Host
        ? _active != null && (actor == _active.ChefId || actor == _active.RatId)
        : GambleView.Active && GambleView.State.Actor == actor;

    // 本机只预判厨师自己的条件，不能用技能栏隔墙探测附近有几只鼠。
    internal static bool CanUse(ChefController chef) => Idle && chef && chef.IsSpawned && !chef.IsBotVar.Value &&
        chef.CharacterController && chef.CharacterController.enabled && !chef.IsHoldingItem &&
        !chef.GetCurrentInteractable() && Duel.State.Phase == DuelPhase.None && Exile.State.Kind == ExileKind.None;

    internal static bool Start(ChefController chef, double now)
    {
        uint epoch = Session.Epoch;
        if (!Plugin.Active || epoch == 0 || !(now is >= 0 and < double.PositiveInfinity) ||
            !CanUse(chef) || !chef.IsServer ||
            Round.ControlledPlayer(Plugin.Seat(chef)) != chef)
            return false;

        Physics.SyncTransforms();
        var rat = Draw(chef);
        if (!rat)
            return false;
        var match = new Match(chef, rat, epoch, epoch == _epoch ? _lastTurn + 1 : 1, now);
        // 松口会同步触发持物回调。只在选定目标后放一次，期间换局、换身均不再发牌。
        if (!match.Rules.Valid || !DuelGuard.Release(rat) || !match.Current || _active != null)
            return false;
        _epoch = epoch;
        _lastTurn = match.Rules.Turn;
        _active = match;
        match.Send(GambleResult.Pending, 0, match.Rules.Until);
        return true;
    }

    private static RatController Draw(ChefController chef)
    {
        var body = chef.CharacterController.bounds;
        Interactable[] actions = null;
        int count = 0;
        RatController selected = null;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || !rat.CharacterController || !rat.CharacterController.enabled ||
                !InReach(body, rat.CharacterController.bounds.center) || Plugin.Seat(rat) == Plugin.Seat(chef) ||
                Round.ControlledPlayer(Plugin.Seat(rat)) != rat || !Available(rat) ||
                !RatStatus.CanDropForMove(rat) || rat.NetworkObjectId == chef.NetworkObjectId)
                continue;
            // 远端候选列表不在房主上。与决斗同样复核实际读条，一次抽取只查一次机关列表。
            if (actions == null)
            {
                actions = Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
                if (RatStatus.Interacting(chef, actions))
                    return null;
            }
            if (RatStatus.Interacting(rat, actions))
                continue;
            // 第 n 只以 1/n 的概率接替上一只，所有合格的鼠等概率。
            if (++count == 1 || Random.Range(0, count) == 0)
                selected = rat;
        }
        return selected;
    }

    private static bool InReach(Bounds body, Vector3 point)
    {
        var start = body.center;
        if (!GambleRules.InRange(point.x - start.x, point.z - start.z, Tuning.Current.GambleRange) ||
            Physics.Linecast(start, point, FieldEffects.Walls, QueryTriggerInteraction.Ignore))
            return false;
        // 与牧羊人的落点一样，从鼠洞上沿再查一遍，不能透过贴地开口抽走墙后的鼠。
        start.y = point.y = body.min.y + Mathf.Clamp(point.y - body.min.y + .11f, .6f, 1.45f);
        return !Physics.Linecast(start, point, FieldEffects.Walls, QueryTriggerInteraction.Ignore);
    }

    // 进行中不能用 RatStatus.Free，它会把本场当事人也判为正在挑战。
    private static bool Available(RatController rat) =>
        !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !rat.IsInCage() && !rat.EnteredObject &&
        !rat.GetCurrentTeleport() && !rat.GetCurrentDeathZone() && !Duel.Contains(rat) &&
        !Shepherd.IsMole(Plugin.Seat(rat)) && !Puppet.IsActor(rat) && !Puppet.IsShell(rat) &&
        !Puppet.IsPropActor(rat) && rat != Projection.Body;

    internal static bool Choose(ulong sender, uint turn, byte bowl)
    {
        if (_active == null || !Host)
            return false;
        double now = GameManager.instance.NetworkManager.ServerTime.Time;
        if (!_active.Rules.CanChoose(sender, turn, bowl, now))
            return false;
        Finish(_active.Current ? _active.Rules.Resolve(bowl, now) : GambleResult.Cancelled, bowl, now);
        return true;
    }

    internal static bool Tick(double now)
    {
        if (_active == null)
            return false;
        if (!_active.Current)
            Finish(GambleResult.Cancelled, 0, now);
        else if (_active.Rules.Expired(now))
            Finish(GambleResult.Timeout, 0, now);
        else
            return false;
        return true;
    }

    private static void Finish(GambleResult result, byte choice, double now)
    {
        var match = _active;
        _active = null;
        if (result == GambleResult.Hit && !Catch(match))
            result = GambleResult.Cancelled;
        match.Send(result, result == GambleResult.Cancelled ? (byte)0 : choice, now + DuelState.ResultSeconds);
    }

    private static bool Catch(Match match)
    {
        var rat = match.Rat;
        var chef = match.Chef;
        var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!pickup || !pickup.IsSpawned || !pickup.isActiveAndEnabled || pickup.Rat != rat ||
            !pickup.CanBeInteractedBy(chef))
            return false;
        // 保留原版禁放手计时和已有禁抓保护。只有同局双方都确认原身体才算真正命中。
        pickup.PickUpRatServerRpc(new(rat), new(chef));
        return match.SameBodies && chef.HeldRat == rat && rat.HeldByVar.Value.TryGet(out ChefController holder) &&
            holder == chef;
    }

    internal static void Reset() => _active = null;

    private sealed class Match
    {
        internal readonly ChefController Chef;
        internal readonly RatController Rat;
        internal readonly ulong ChefId, RatId;
        internal readonly GambleRules Rules;
        private readonly ulong _cook, _mouse;
        private readonly uint _round;

        internal Match(ChefController chef, RatController rat, uint epoch, uint turn, double now)
        {
            Chef = chef;
            Rat = rat;
            ChefId = chef.NetworkObjectId;
            RatId = rat.NetworkObjectId;
            _cook = Plugin.Seat(chef);
            _mouse = Plugin.Seat(rat);
            _round = epoch;
            Rules = new GambleRules(_cook, turn, (byte)Random.Range(1, 4), now + Tuning.Current.GambleSeconds);
        }

        private bool Owns(PlayerController actor, ulong seat, ulong id) =>
            _round == Session.Epoch && Plugin.Active && actor && actor.IsSpawned && actor.NetworkObjectId == id &&
            Plugin.Seat(actor) == seat && Round.ControlledPlayer(seat) == actor;

        internal bool SameBodies => Owns(Chef, _cook, ChefId) && Owns(Rat, _mouse, RatId);
        internal bool Current => SameBodies && Chef.CharacterController && Chef.CharacterController.enabled &&
            Rat.CharacterController && Rat.CharacterController.enabled && !Chef.IsBotVar.Value &&
            !Chef.IsHoldingItem && !Rat.HeldObject && Available(Rat);

        internal void Send(GambleResult result, byte choice, double until)
        {
            if (Owns(Chef, _cook, ChefId))
                Notify(_cook, ChefId, GambleSide.Chef);
            if (Owns(Rat, _mouse, RatId))
                Notify(_mouse, RatId, GambleSide.Rat);

            void Notify(ulong to, ulong id, GambleSide side) => Session.SendGamble(to, new GambleNotice
            {
                Actor = id,
                Side = side,
                Turn = Rules.Turn,
                Until = until,
                Result = result,
                Bowl = Rules.Secret(side, result),
                Choice = choice
            });
        }
    }
}
