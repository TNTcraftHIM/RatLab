using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 房主只管理这一对原身体。双方各自移动自己，揭碗与抓鼠都要经过原版交互。
internal static class Gamble
{
    internal const float WallHeight = .6f;
    private static Match _active;
    private static TeleportTube[] _tubes;
    private static uint _epoch, _lastTurn;

    private static bool Host => GameManager.instance && GameManager.instance.IsHost;
    internal static bool Idle => _active == null && !GambleView.Active;
    internal static GambleResult Phase => Host ? _active?.Rules.Phase ?? GambleResult.Cancelled :
        GambleView.Active ? GambleView.State.Result : GambleResult.Cancelled;

    internal static bool Contains(PlayerController actor) => !Idle && actor && actor.IsSpawned && (Host
        ? _active != null && (actor == _active.Chef || actor == _active.Rat)
        : GambleView.Active && GambleView.State.Actor == actor.NetworkObjectId);
    internal static bool Contains(ulong actor) => !Idle && (Host
        ? _active != null && (actor == _active.ChefId || actor == _active.RatId)
        : GambleView.Active && GambleView.State.Actor == actor);

    // 本机只预判厨师自己的条件，不能用技能栏隔墙探测附近有几只鼠。
    internal static bool CanUse(ChefController chef) => Idle && chef && chef.IsSpawned && !chef.IsBotVar.Value &&
        chef.CharacterController && chef.CharacterController.enabled && !chef.IsHoldingItem && !ChefStun.Active(chef) &&
        !chef.GetCurrentInteractable() && Duel.State.Phase == DuelPhase.None && Exile.State.Kind == ExileKind.None;

    internal static bool Start(Gambler role, Bounds origin, int range, int seconds, out Vector3 taken)
    {
        taken = default;
        var chef = role.Chef;
        if (!chef)
            return false;
        double now = chef.NetworkManager.ServerTime.Time;
        uint epoch = Session.Epoch;
        if (!Plugin.Active || epoch == 0 || !(now is >= 0 and < double.PositiveInfinity) ||
            !CanUse(chef) || !chef.IsServer || Round.ControlledPlayer(Plugin.Seat(chef)) != chef)
            return false;

        Physics.SyncTransforms();
        var rat = Draw(chef, origin, range);
        if (!rat)
        {
            role.Nobody();
            return false;
        }
        // 发送准备通知可能当场传送本机的鼠。先记下它在餐厅里消失的位置。
        taken = rat.CharacterController.transform.position;
        var match = new Match(role, chef, rat, epoch, epoch == _epoch ? _lastTurn + 1 : 1, now, seconds);
        bool started = false;
        try
        {
            // 桌和三只真碗都准备好后才放物。原生松口会同步回调，返回时再核对双方。
            if (!match.Rules.Valid || !BowlStage.Ensure() || !BowlProps.Build(chef, rat) ||
                !DuelGuard.Release(rat) || !match.Current || chef.IsHoldingItem || !Available(rat) || _active != null)
                return false;
            _epoch = epoch;
            _lastTurn = match.Rules.Turn;
            _active = match;
            role.Pull(chef);
            role.Pull(rat);
            match.Send(GambleResult.Preparing, match.Rules.Until);
            started = _active == match && match.SameBodies;
            return started;
        }
        finally
        {
            if (!started)
            {
                if (_active == match)
                    Finish(GambleResult.Cancelled, now);
                else if (_active == null)
                    ClearStage();
            }
        }
    }

    private static RatController Draw(ChefController chef, Bounds origin, int range)
    {
        Interactable[] actions = null;
        int count = 0;
        RatController selected = null;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!CanDraw(rat, origin, range) || Plugin.Seat(rat) == Plugin.Seat(chef) ||
                Round.ControlledPlayer(Plugin.Seat(rat)) != rat || rat.NetworkObjectId == chef.NetworkObjectId)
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

    // 这只鼠此刻抽不抽得到。房主抽人和鼠自己看到的「快躲」都问这里。
    internal static bool CanDraw(RatController rat, Bounds origin, int range) =>
        rat && rat.IsSpawned && rat.CharacterController && rat.CharacterController.enabled &&
        InReach(origin, rat.CharacterController.bounds.center, range) && Available(rat) && RatStatus.CanDropForMove(rat, preview: true);

    private static bool InReach(Bounds body, Vector3 point, int range)
    {
        var start = body.center;
        if (!GambleRules.InRange(point.x - start.x, point.z - start.z, (byte)range) ||
            Physics.Linecast(start, point, FieldEffects.Walls, QueryTriggerInteraction.Ignore))
            return false;
        // 与牧羊人的落点一样，从鼠洞上沿再查一遍，不能透过贴地开口抽走墙后的鼠。
        start.y = point.y = body.min.y + Mathf.Clamp(point.y - body.min.y + .11f, WallHeight, 1.45f);
        return !Physics.Linecast(start, point, FieldEffects.Walls, QueryTriggerInteraction.Ignore);
    }

    // 扣留与眩晕独立，醒来还没脱夹的鼠也不能入局。仅有伤势不影响抽取。
    private static bool Available(RatController rat) =>
        !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !RatStatus.Restrained(rat) && !rat.IsInCage() && !rat.EnteredObject &&
        !InTube(rat) && !rat.GetCurrentDeathZone() && !Duel.Contains(rat) &&
        !Shepherd.IsMole(Plugin.Seat(rat)) && !Puppet.IsActor(rat) && !Puppet.IsShell(rat) &&
        !Puppet.IsPropActor(rat) && rat != Projection.Body;

    // 原版在厨师端隐藏 Visuals，连管口的触发器也一起停用。只在这种情况下补查鼠身与
    // 本管起止点之间的短轴，不沿轴向外延伸，也不把两端传送口之间的空间算进去。
    private static bool InTube(RatController rat)
    {
        if (rat.GetCurrentTeleport())
            return true;
        if (!Host || GameManager.instance.GetControlledPlayerController() is not ChefController)
            return false;

        _tubes ??= Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None);
        var body = rat.CharacterController.bounds;
        foreach (var tube in _tubes)
        {
            if (!tube || !tube.IsSpawned || !tube.Visuals || tube.Visuals.gameObject.activeInHierarchy ||
                !tube.StartPoint || !tube.EndPoint)
                continue;
            var link = tube.LinkedTeleporter;
            if (!link || !link.IsSpawned || link.LinkedTeleporter != tube)
                continue;
            var start = tube.StartPoint.position;
            var axis = tube.EndPoint.position - start;
            float lengthSquared = axis.sqrMagnitude;
            if (lengthSquared <= 0)
                continue;
            // 鼠心还没进洞时，身体也可能已压住管口。用线段最近点检查两端。
            float along = Vector3.Dot(body.center - start, axis) / lengthSquared;
            var point = start + axis * Mathf.Clamp(along, 0f, 1f);
            if (body.ClosestPoint(point) == point)
                return true;
        }
        return false;
    }

    // Ready 可能在本机发出准备通知的调用栈内同步返回，只登记，不在消息处理中切阶段。
    internal static bool Ready(ulong sender, uint turn, ulong actor)
    {
        var match = _active;
        if (match == null || !Host || !match.SameBodies || !match.Covered)
            return false;
        double now = match.Now;
        if (actor == match.ChefId && sender == match.Cook)
            return match.Rules.Ready(GambleSide.Chef, turn, now);
        return actor == match.RatId && sender == match.Mouse &&
            match.Rules.Ready(GambleSide.Rat, turn, now);
    }

    internal static bool CanLift(ChefController chef, PickUpInteractable item)
    {
        if (!Contains(chef) || chef.IsHoldingItem || !BowlProps.Contains(item))
            return false;
        if (!Host)
            return Phase == GambleResult.Pending && chef.NetworkManager.ServerTime.Time < GambleView.State.Until;
        return _active.Rules.CanLift(_active.Now) && _active.Current && _active.InRoom && _active.Covered;
    }

    internal static bool CanCatch(ChefController chef, RatController rat)
    {
        if (!Contains(chef) || chef.IsHoldingItem || !rat || !rat.IsSpawned || rat.IsHeldByChef || rat.EnteredObject)
            return false;
        if (!Host)
            return Phase == GambleResult.Chasing && chef.NetworkManager.ServerTime.Time < GambleView.State.Until &&
                rat.CharacterController && BowlStage.Contains(rat.CharacterController.transform.position);
        return rat == _active.Rat && _active.Rules.CanCatch(_active.Now) && _active.Current && _active.InRoom;
    }

    // 返回值只表示是否需要立即刷新全员状态。选碗、揭碗和追抓只通知当事双方。
    internal static bool Tick(double now)
    {
        var match = _active;
        if (match == null)
            return false;
        if (!match.Current)
            return Finish(GambleResult.Cancelled, now);
        var rules = match.Rules;
        if (rules.Phase == GambleResult.Preparing)
            return Prepare(match, now);

        // 原生抓取入口已按服务器截止时间放行。跨帧才看到的真实持有也要先结算。
        if (rules.Phase == GambleResult.Chasing && match.Chef.HeldRat == match.Rat &&
            match.Rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == match.Chef)
            return Finish(GambleResult.Hit, now);
        if (!match.InRoom || match.Rat.IsHeldByChef || match.Chef.HeldRat)
            return Finish(GambleResult.Cancelled, now);
        if (rules.Phase == GambleResult.Chasing)
        {
            if (match.Chef.HeldObject || match.Rat.EnteredObject)
                return Finish(GambleResult.Cancelled, now);
            return rules.Expired(now) && Finish(GambleResult.Escaped, now);
        }

        int slot = BowlProps.HeldBy(match.Chef);
        if (rules.Phase == GambleResult.Pending && slot == 0)
        {
            if (!match.Covered || match.Chef.HeldObject)
                return Finish(GambleResult.Cancelled, now);
            return rules.Expired(now) && Finish(GambleResult.Timeout, now);
        }
        if (rules.Phase == GambleResult.Pending)
        {
            // 以房主拾取回调的时刻判定，不能让下一帧的检查把最后一刻揭碗算作超时。
            if (!rules.Lift(slot, BowlProps.LiftedAt) ||
                (slot == rules.Answer ? !BowlProps.Revealed(match.Chef, match.Rat, slot) : !match.Covered))
                return Finish(GambleResult.Cancelled, now);
            match.Send(rules.Phase, rules.Until);
            return false;
        }
        if (slot != rules.Choice)
            return Finish(GambleResult.Cancelled, now);
        if (!rules.Expired(now))
            return false;
        if (!BowlProps.Drop(match.Chef))
            return Finish(GambleResult.Cancelled, now);
        if (rules.FinishLift(now) == GambleResult.Miss)
            return Finish(GambleResult.Miss, now);
        match.Send(rules.Phase, rules.Until);
        return false;
    }

    private static bool Prepare(Match match, double now)
    {
        if (match.Rules.Expired(now) || match.Chef.IsHoldingItem || match.Rat.IsHeldByChef)
            return Finish(GambleResult.Cancelled, now);
        var rat = match.Rat;
        if (!match.Covered)
        {
            if (match.Entered || rat.EnteredObject)
                return Finish(GambleResult.Cancelled, now);
            // 鼠先由拥有端送到指定碗位。房主看到原身体落在半米宽的碗下才入碗，鼠端随后回执。
            int slot = match.Rules.Answer;
            if (!BowlStage.Contains(rat.CharacterController.transform.position) ||
                Vector3.Distance(rat.CharacterController.transform.position, BowlProps.RatFoot(rat, slot)) > .25f)
                return false;
            if (!BowlProps.Enter(rat, slot) || !match.Covered)
                return Finish(GambleResult.Cancelled, now);
            match.Entered = true;
        }
        if (match.InRoom && match.Rules.Open(now, (byte)match.Seconds))
            match.Send(match.Rules.Phase, match.Rules.Until);
        return false;
    }

    private static bool Finish(GambleResult result, double now)
    {
        var match = _active;
        if (match == null)
            return false;
        _active = null;
        // 先解除本局入碗与持碗，再通知各端回场。抓住的鼠始终由厨师带回，不能替它放手。
        try
        {
            BowlProps.Clear();
        }
        finally
        {
            try
            {
                match.Send(result, now + DuelState.ResultSeconds);
            }
            finally
            {
                try
                {
                    BowlStage.Clear();
                }
                finally
                {
                    match.Release();
                }
            }
        }
        return true;
    }

    private static void ClearStage()
    {
        try
        {
            BowlProps.Clear();
        }
        finally
        {
            BowlStage.Clear();
        }
    }

    internal static void Reset()
    {
        _tubes = null;
        var match = _active;
        if (match == null)
            return;
        // 对局还在继续时（如厨师中途断线），通知仍在房内的鼠回场并撤掉暂离牌。
        if (Session.Roles && Plugin.Active && GameManager.instance && GameManager.instance.NetworkManager)
        {
            Finish(GambleResult.Cancelled, GameManager.instance.NetworkManager.ServerTime.Time);
            return;
        }
        _active = null;
        try
        {
            ClearStage();
        }
        finally
        {
            match.Release();
        }
    }

    private sealed class Match
    {
        internal readonly Gambler Role;
        internal readonly ChefController Chef;
        internal readonly RatController Rat;
        internal readonly ulong ChefId, RatId, Cook, Mouse;
        internal readonly GambleRules Rules;
        internal readonly int Seconds;
        internal bool Entered;
        private readonly uint _round;
        private readonly Cast _chefHome, _ratHome;

        internal Match(Gambler role, ChefController chef, RatController rat, uint epoch, uint turn, double now, int seconds)
        {
            Role = role;
            Chef = chef;
            Rat = rat;
            ChefId = chef.NetworkObjectId;
            RatId = rat.NetworkObjectId;
            Cook = Plugin.Seat(chef);
            Mouse = Plugin.Seat(rat);
            Seconds = seconds;
            _round = epoch;
            Rules = new GambleRules(turn, (byte)Random.Range(1, 4), now);
            _chefHome = Home(chef);
            _ratHome = Home(rat);
        }

        internal void Release()
        {
            try
            {
                Role.Return(Chef);
            }
            finally
            {
                Role.Return(Rat);
            }
        }

        private static Cast Home(PlayerController actor)
        {
            var body = actor.CharacterController.transform;
            return new Cast
            {
                Kind = EffectKind.Away,
                Actor = actor.NetworkObjectId,
                X = body.position.x,
                Y = body.position.y,
                Z = body.position.z,
                // Unity 偶尔把 0° 读成 360°，收信那边只认 0 到 360 以内。
                Yaw = Mathf.Repeat((actor is RatController rat ? rat.AllVisuals : body).eulerAngles.y, 360)
            };
        }

        private bool Owns(PlayerController actor, ulong seat, ulong id) =>
            _round == Session.Epoch && Plugin.Active && actor && actor.IsSpawned && actor.NetworkObjectId == id &&
            Plugin.Seat(actor) == seat && Round.ControlledPlayer(seat) == actor;

        internal double Now => Chef.NetworkManager.ServerTime.Time;
        internal bool SameBodies => Owns(Chef, Cook, ChefId) && Owns(Rat, Mouse, RatId);
        internal bool Current => SameBodies && Chef.CharacterController && Chef.CharacterController.enabled &&
            Rat.CharacterController && !Chef.IsBotVar.Value && !Rat.IsStunnedOrDead() && !Rat.HeldObject;
        internal bool InRoom => Rat.CharacterController.enabled && BowlStage.Contains(Chef.CharacterController.transform.position) &&
            BowlStage.Contains(Rat.CharacterController.transform.position);

        internal bool Covered
        {
            get
            {
                var bowl = BowlProps.At(Rules.Answer);
                return bowl && bowl.IsSpawned && Rat.EnteredObject == bowl && bowl.EnteredBy == Rat;
            }
        }

        internal void Send(GambleResult result, double until)
        {
            Announce(result, until);
            if (Owns(Chef, Cook, ChefId))
                Notify(Cook, ChefId, GambleSide.Chef);
            if (Owns(Rat, Mouse, RatId))
                Notify(Mouse, RatId, GambleSide.Rat);

            void Notify(ulong to, ulong id, GambleSide side)
            {
                var notice = new GambleNotice
                {
                    Actor = id,
                    Side = side,
                    Turn = Rules.Turn,
                    Until = until,
                    Result = result
                };
                if (result == GambleResult.Preparing)
                {
                    notice.Bowl = Rules.Secret(side);
                    notice.Left = BowlProps.Item(1).NetworkObjectId;
                    notice.Middle = BowlProps.Item(2).NetworkObjectId;
                    notice.Right = BowlProps.Item(3).NetworkObjectId;
                }
                Session.SendGamble(to, notice);
            }
        }

        // 旁人只需知道两人原先在哪、最晚几时回来。揭碗只有一瞬，猜错当场散局，不单报。
        private void Announce(GambleResult result, double until)
        {
            if (result == GambleResult.Lifting)
                return;
            double back = result switch
            {
                GambleResult.Preparing => until + Seconds,
                GambleResult.Pending or GambleResult.Chasing => until,
                _ => 0
            };
            Session.Emit(_chefHome with { Start = back });
            Session.Emit(_ratHome with { Start = back });
        }
    }
}
