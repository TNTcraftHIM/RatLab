using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>
/// 登记过的职业从这里接进对局。房主这边按抽签结果开规则，本人这边开画面，两边都不认识具体是哪个职业。
/// 顺序见 docs/role-api.md「先后顺序」。
/// </summary>
internal static partial class RoleRuntime
{
    private static BaseUnityPlugin _plugin;
    // 注销过的也留着，对局中注销的职业用到本局结束。编号只增不减，不会认错。
    private static readonly Dictionary<Job, Role> Rats = new();
    private static readonly Dictionary<ChefStyle, Role> Chefs = new();
    private static readonly Dictionary<ulong, Role> Keys = new();

    // 以下只有房主用，一局一清。
    private static readonly List<(ulong Id, RoleSide Side)> Seats = new();
    private static readonly List<RoleSheet> Sheets = new();
    private static readonly Dictionary<(ulong Id, RoleSide Side), RoleRun> Runs = new();
    private static readonly Dictionary<(ulong Id, Role Role), RoleClock> Clocks = new();
    private static readonly Dictionary<ulong, RoleLife> Lives = new();
    private static readonly HashSet<(ulong Id, Role Role)> Failed = new();
    private static readonly Dictionary<ulong, (ulong Holder, int Count)> Grips = new();
    private static bool _launched;
    // 作者的代码可能让本局当场结束，甚至同步重开。
    private static int _match;

    // 本机的画面。开局三选一要按房主发来的名单传流派，两台电脑上的编号不一样。
    private static readonly RoleStage Stage = new(Session.Wire, () => Now, () => Me, Body,
        text => NativeHud.Say(text), input => HudArt.Binding(input), NativeHud.Refused);
    private static readonly List<Role> Listed = new();

    private static double Now => GameManager.instance.NetworkManager.ServerTime.Time;
    private static PlayerController Me => GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
    private static PlayerController Body(ulong id) => GameManager.instance.NetworkManager.IsHost
        ? Round.ControlledPlayer(id) : GameManager.instance.GetControlledPlayerControllerForClient(id);

    internal static void Open(BaseUnityPlugin plugin)
    {
        _plugin = plugin;
        Session.Inbox = new Inbox();
        Session.StruggleLimit = Fighter.EscapeLimit;
        Round.MoreSituations = RatStatus.Situations;
        Round.AwayChanged += SendAway;
        Roles.Changed += Refresh;
        Refresh();
    }

    internal static void Close()
    {
        Roles.Changed -= Refresh;
        Round.AwayChanged -= SendAway;
        Round.MoreSituations = null;
        Session.StruggleLimit = null;
        Session.Inbox = null;
        End();
        Stage.End();
    }

    private static void SendAway(PlayerController player, bool away) => Session.Wire.Away(player.NetworkObjectId, away);

    private static void Refresh()
    {
        foreach (var role in Roles.All)
        {
            Keys[role.Key] = role;
            if (role.Side == RoleSide.Chef)
            {
                var style = Number<ChefStyle>(role);
                Chefs[style] = role;
                RoleKeys.Add(role.Key, style);
            }
            else
            {
                var job = Number<Job>(role);
                Rats[job] = role;
                RoleKeys.Add(role.Key, job);
            }
        }
        JobDraw.Register(
            Roles.All.Where(role => role.Side == RoleSide.Rats && !role.Recruited).Select(role =>
                new RoleCard(Number<Job>(role), role.Duty, role.MinRats, role.Repeatable)),
            Roles.All.Where(role => role.Side == RoleSide.Chef && !role.Recruited).Select(role => (Number<ChefStyle>(role), role.MinRats)));
    }

    // 自带职业搬过来以后，旧编号还在枚举里就接着用。枚举成员删掉以后，这里自然用登记时排的号。
    private static T Number<T>(Role role) where T : struct, Enum =>
        role.Plugin == _plugin && Enum.TryParse(role.Name, ignoreCase: true, out T old) ? old : (T)Enum.ToObject(typeof(T), role.Index);

    // 没登记过的编号返回 null，仍走原来的代码。
    internal static Role Of(Job job) => Rats.TryGetValue(job, out var role) ? role : null;
    internal static Role Of(ChefStyle style) => Chefs.TryGetValue(style, out var role) ? role : null;
    internal static Role Of(in Frame frame) => frame.Job == Job.Chef ? Of(frame.Style) : Of(frame.Job);

    // 抽签时问：房主开着，而且同房的人都装了同一版。中途策反的职业没有独立开关，直接随开局下发。
    internal static bool Offers(Role role) => (role.Recruited || role.Enabled.Value) && (role.Plugin == _plugin ||
        Panel.MatchVersionIssue(role.Guid, role.Plugin.Info.Metadata.Version.ToString()) == null);

    // ---- 房主 ----

    // 抽签定下来就锁数值，之后房主再调设置不影响本局。练习房或定向开局指派的职业也自带一份数值。
    internal static void Begin(IDictionary<ulong, Job> rats, IDictionary<ulong, ChefStyle> chefs, bool allRats = false)
    {
        End();
        Seats.AddRange(rats.Keys.Select(id => (id, RoleSide.Rats)));
        Seats.AddRange(chefs.Keys.Select(id => (id, RoleSide.Chef)));
        foreach (var id in rats.Keys)
        {
            var client = Client(id, Body(id, RoleSide.Rats));
            var life = new RoleLife(client);
            if (client == null)
                life.Spend();
            Lives[id] = life;
        }
        int cooldown = (int)new ChefCooldown(rats.Count).Duration;
        var assigned = new HashSet<Role>();
        foreach (var job in rats.Values)
            if (Of(job) is { } role)
                assigned.Add(role);
        foreach (var style in chefs.Values)
            if (Of(style) is { } role)
                assigned.Add(role);
        foreach (var role in Roles.All)
            if (Offers(role) || assigned.Contains(role) || (allRats && role.Side == RoleSide.Rats))
                Sheets.Add(RoleSheet.FromSettings(role, cooldown));
    }

    // 每人的首份状态都发出以后调一次。数值排在所有通知前面，所以 OnStart 里就能发通知。
    internal static void Launch()
    {
        int match = _match;
        Session.Wire.Numbers(Sheets.ConvertAll(sheet => sheet.Pack()));
        if (match != _match)
            return;
        _launched = true;
        Assign();
    }

    internal static void End()
    {
        _match++;
        _launched = false;
        var runs = Runs.Values.ToArray();
        Runs.Clear();
        Seats.Clear();
        Clocks.Clear();
        Lives.Clear();
        Failed.Clear();
        Grips.Clear();
        Sheets.Clear();
        foreach (var run in runs)
            run.End();
    }

    // 策反和换人当帧立刻切完鼠方职业，广播前就能拿到新的冷却与状态。
    internal static void SyncRat(ulong id)
    {
        if (_launched)
            Assign(id, RoleSide.Rats);
    }

    // 对照抽签结果，该开的开，该收的收。百变鼠换招、策反、改选流派和断线都从这里看出来。
    private static bool Assign()
    {
        int match = _match;
        bool changed = false;
        for (int i = 0; match == _match && i < Seats.Count; i++)
            changed |= Assign(Seats[i].Id, Seats[i].Side);
        return changed;
    }

    private static bool Assign(ulong id, RoleSide side)
    {
        // 开局三选一还能改的时候，厨师的规则先不开。
        var role = !Plugin.Online(id) || (side == RoleSide.Chef && ChefChoice.Choosing(id)) ? null : Assigned(id, side);
        bool ended = false;
        if (Runs.TryGetValue((id, side), out var run))
        {
            if (run.Role == role && !run.Ended)
                return false;
            Runs.Remove((id, side));
            // 自己停掉的是出了错，本局不再给他这个职业。
            if (run.Ended)
            {
                Failed.Add((id, run.Role));
                role = Assigned(id, side);
            }
            run.End();
            ended = true;
        }
        return Open(id, side, role) || ended;
    }

    private static bool Open(ulong id, RoleSide side, Role role)
    {
        if (role == null || Clock(id, role) is not { } clock)
            return false;
        var run = new RoleRun(id, SheetOf(role), clock, Life(id), Session.Wire, () => Body(id, side));
        Runs.Add((id, side), run);
        run.Start();
        return true;
    }

    // 首死资格归死时的职业，百变鼠这时换到别的招也先留着它。
    private static Role Assigned(ulong id, RoleSide side) =>
        side == RoleSide.Chef ? Of(ChefSkills.Assigned(id)) :
        Runs.TryGetValue((id, side), out var run) && run.LastChance ? run.Role : Of(Jobs.Assigned(id));

    private static PlayerController Body(ulong id, RoleSide side)
    {
        var player = Round.ControlledPlayer(id);
#if RATLAB_PRACTICE
        // 「静步躲开循声者」和「隐行者观摩」由玩家当鼠，陪练厨师没人操作，仍要能放技能。
        if (side == RoleSide.Chef && player is RatController && Practice.Exercises.Chef is { } cook && cook.OwnerClientId == id)
            return cook;
#endif
        return player && player is ChefController == (side == RoleSide.Chef) ? player : null;
    }

    // 房主锁定的本局数值。首帧发出前，自己的画面还没收到这些表。
    internal static RoleSheet SheetOf(Role role) => Sheets.Find(sheet => sheet.Role == role);

    // 百变鼠换走再换回时，冷却接着走。
    private static RoleClock Clock(ulong id, Role role)
    {
        if (!Clocks.TryGetValue((id, role), out var clock) && SheetOf(role) is { } sheet)
            Clocks.Add((id, role), clock = new RoleClock(sheet, () => Now));
        return clock;
    }

    private static RoleLife Life(ulong id)
    {
        if (!Lives.TryGetValue(id, out var life))
            Lives.Add(id, life = new RoleLife());
        return life;
    }

    private static object Client(ulong id, PlayerController body)
    {
        var net = GameManager.instance.NetworkManager;
        if (!net || (body && !ReferenceEquals(body.NetworkManager, net)))
            return null;
        if (net.ConnectedClients.TryGetValue(body ? body.OwnerClientId : id, out var client))
            return client;
#if RATLAB_PRACTICE
        if (Plugin.Online(id) && net.ConnectedClients.TryGetValue(net.LocalClientId, out client))
            return client;
#endif
        return null;
    }

    private static bool SeeDeath(ulong id, PlayerController body)
    {
        var before = body is GhostController ? AsGhost(id) : null;
        var client = Client(id, body);
        var life = Life(id);
        if (body)
        {
            bool replaced = false;
            bool waiting = body is GhostController ghost && Projection.WaitingDeath(ghost, out replaced);
            if (replaced)
                life.Spend();
            bool dead = !waiting && RatStatus.Dead(body);
            var role = Shepherd.IsMole(id) ? null : Runs.TryGetValue((id, RoleSide.Rats), out var run) ? run.Role : null;
            life.See(dead, role, dead ? body as GhostController : null, client);
        }
        else
            life.SeeClient(client);
        return before != (body is GhostController ? AsGhost(id) : null);
    }

    // 排在换职业之前，记下的才是死时那个职业。
    private static bool SeeDeaths()
    {
        bool changed = false;
        foreach (var (id, side) in Seats)
            if (side == RoleSide.Rats)
                changed |= SeeDeath(id, Body(id, side));
        return changed;
    }

    // 职业出过错的人，本局当作没有职业。
    internal static bool Off(ulong id, Role role) => role != null && (Failed.Contains((id, role)) ||
        (Runs.TryGetValue((id, role.Side), out var run) && run.Role == role && run.Ended));

    internal static bool Tick()
    {
        if (!_launched)
            return false;
        int match = _match;
        bool changed = SeeDeaths();
        changed |= Assign();
        for (int i = 0; match == _match && i < Seats.Count; i++)
        {
            // 死亡动画和换身体之间有几帧没有身体，等新身体到了再接着算。
            if (!Runs.TryGetValue(Seats[i], out var run) || run.Player is not { } body)
                continue;
            // 只有收招才看身体情形。未生效的职业也要每帧调用 OnTick。
            changed |= run.Active
                ? run.Tick(Round.SituationOf(body), RatStatus.Stunned(body) || Round.OccupiedByOther(body, run))
                : run.Tick(Situation.None, false);
        }
        if (changed && match == _match)
            changed |= SeeDeaths();
        return changed;
    }

    private static void Press(ulong sender, in RolePress press)
    {
        var player = Round.ControlledPlayer(sender);
        var side = player is ChefController ? RoleSide.Chef : RoleSide.Rats;
        if (_launched && side == RoleSide.Rats && Lives.ContainsKey(sender))
            SeeDeath(sender, player);
        // 百变鼠到点换招，迟到的按键不能发动上一招。已经在生效的和首死技能不受影响。
        if (!_launched || !player || Assigned(sender, side) is not { } role || role.Key != press.Role || role.Passive ||
            RatStatus.Stunned(player) || (Jobs.RotationDue(sender) &&
            !(Runs.TryGetValue((sender, side), out var kept) && (kept.Active || kept.LastChance))))
            return;
        int match = _match;
        var now = Round.SituationOf(player);
        // 还在挑的时候按下技能键，先拿眼前这一个试放，放成了才算选定。
        bool choosing = side == RoleSide.Chef && ChefChoice.Choosing(sender);
        if (choosing)
        {
            if ((now & RoleGate.Blocks(role)) != 0)
                return;
            Open(sender, side, role);
        }
        // 三选一刚确认或刚超时时，还没等到下一次 Tick，按键就先把规则开出来。
        else if (side == RoleSide.Chef)
            Assign(sender, side);
        if (!Runs.TryGetValue((sender, side), out var run))
            return;
        var rat = player as RatController;
        var holder = rat ? rat.HeldByVar.Value : default;
        bool active = run.Active;
        int presses = RoleGate.TakesTug(role) ? CountPress(sender, rat) : 0;
        bool used = run.Press(new RoleUse(press.Eye, press.Aim, Find(player, press.TargetPlusOne), presses), press.At, now);
        if (match != _match)
            return;
        if (choosing && used)
            ChefChoice.Lock();
        else if (choosing)
            // 还没选定，这里会收掉刚才试放的那一份。
            Assign(sender, side);
        // 被抱着时按一下只算一件事。技能没放成，才当作普通的拉扯。
        bool tug = !used && presses > 0;
        if (tug)
            used = Jobs.Pull(rat);
        if (used && match == _match)
        {
            // 收招恰逢百变鼠换招时，还要把新职业的影响同步给全员。
            if (side == RoleSide.Rats && active && !run.Active && Jobs.RotationDue(sender) && Jobs.RotateNow())
            {
                Assign(sender, side);
                Plugin.Refresh();
            }
            else if (tug)
                Plugin.RefreshHeld(rat, holder);
            else
                Plugin.RefreshAfterPress(role, rat);
        }
    }

    // 被抱着时这是第几下。放下再抱起重新数。
    private static int CountPress(ulong id, RatController rat)
    {
        if (!rat || !rat.IsHeldByChef || !Tug.TryHolder(rat, out var chef))
        {
            Grips.Remove(id);
            return 0;
        }
        int count = Grips.TryGetValue(id, out var grip) && grip.Holder == chef.NetworkObjectId ? grip.Count + 1 : 1;
        Grips[id] = (chef.NetworkObjectId, count);
        return count;
    }

    private static Unity.Netcode.NetworkObject Find(PlayerController player, ulong targetPlusOne) => targetPlusOne != 0 &&
        player.NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetPlusOne - 1, out var target) ? target : null;

    // 放开 Ghost 的职业，首次死亡后保留技能条，直到资格结束。
    internal static Job? AsGhost(ulong id) => Runs.TryGetValue((id, RoleSide.Rats), out var run) && (run.LastChance ||
        (run.Active && (run.Role.AllowWhile & Situation.Ghost) != 0)) ? Number<Job>(run.Role) : null;

    internal static Job? LastChance(ulong id) => Runs.TryGetValue((id, RoleSide.Rats), out var run) &&
        run.LastChance ? Number<Job>(run.Role) : null;

    internal static void ConsumeLife(ulong id)
    {
        if (Lives.TryGetValue(id, out var life))
            life.Spend();
    }

    // 三个字段的意思和还没搬的职业一样，见 Frame。
    internal static void Write(ulong id, ref Frame frame)
    {
        if (Of(frame) is not { } role || Clock(id, role) is not { } clock)
            return;
        // 首死技能有独立冷却时按它倒数，其余幽灵不等活鼠的冷却或储备。
        var timer = AsGhost(id) != null && Round.ControlledPlayer(id) is GhostController
            ? Runs[(id, RoleSide.Rats)].GhostClock : clock;
        frame.Wait = timer?.Wait ?? 0f;
        frame.Energy = clock.Energy;
        frame.Cooldown = role.Reserve != null ? clock.Rest : (timer ?? clock).Span;
        frame.BoostUntil = clock.Until;
    }

    // ---- 本人 ----

    // 数值到齐以后才有。技能条和教学都等它，数字不会先显示默认值。
    internal static RoleSheet Sheet => Stage.Sheet;
    internal static RoleSheet SheetFor(Role role) => Stage.Of(role);
    internal static RoleSheet LiveSheet(Role role) => Stage.Of(role) ?? SheetOf(role);
    // 房主在首帧广播前也要读取已经锁定的本局数值。客机继续从 RoleStage 读取同一份快照。
    internal static float HostNumber(Job job, RoleNumber number) => SheetOf(Of(job)).Of(number);
    // 自带职业的数值，每台电脑都读得到，不管自己抽到什么。开局数值到齐以后才能用。
    internal static float Number(Job job, RoleNumber number) => SheetFor(Of(job)).Of(number);
    internal static float Number(ChefStyle style, RoleNumber number) => SheetFor(Of(style)).Of(number);
    internal static RoleStage View => Stage;

    // 换职业和收尾时画面已经摘掉，这里自然是 0。
    internal static float Boost => LocalView.HasRoles ? Stage.Boost : 0f;

    internal static void Observe(in Frame frame)
    {
        if (frame.Phase == Phase.Off)
        {
            Round.ClearReceivedAway();
            Stage.End();
            Listed.Clear();
        }
        // 死后没有职业，复活后还是原来那个，画面留着不重开。
        else if (frame.Job == Job.Ghost)
            Stage.Idle();
        else
            Stage.Observe(Of(frame), frame.BoostUntil, frame.Wait);
    }

    internal static void TickView()
    {
        if (LocalView.HasRoles)
            Stage.Tick();
    }

    internal static Situation Blocked(Role role, PlayerController me) => Round.SituationOf(me) & RoleGate.Blocks(role);

    internal static void Press(Role role)
    {
        if (RoleAim.TryView(out var eye, out var aim))
            Stage.Press(role, eye, aim);
    }

    // 还在枚举里的流派两边编号一样，后登记的按本局数值名单里的位置传。
    internal static int Share(ChefStyle style) => (int)style < Roles.FirstIndex ? (int)style :
        Roles.FirstIndex + Listed.IndexOf(Of(style));

    internal static ChefStyle Shared(int number)
    {
        int index = number - Roles.FirstIndex;
        return index < 0 ? (ChefStyle)number : index < Listed.Count && Listed[index] is { } role ? Number<ChefStyle>(role) : ChefStyle.None;
    }

    private sealed class Inbox : IRoleInbox
    {
        public void OnPress(ulong sender, in RolePress press) => Press(sender, press);

        public void OnSend(ulong sender, ulong role, byte code, byte[] data)
        {
            foreach (var side in new[] { RoleSide.Rats, RoleSide.Chef })
                if (Runs.TryGetValue((sender, side), out var run) && run.Role.Key == role)
                    run.Receive(code, data);
        }

        public void OnSignal(ulong role, ulong owner, byte code, byte[] data)
        {
            var me = Me;
            Stage.Signal(role, owner, code, data, me ? Plugin.Seat(me) : GameManager.instance.NetworkManager.LocalClientId);
        }

        public void OnSay(ulong role, string key) => Stage.Say(role, key);
        public void OnRefuse(ulong role, string key) => Stage.Refuse(role, key);

        public void OnNumbers(IReadOnlyList<RoleValues> roles)
        {
            Listed.Clear();
            foreach (var item in roles)
                Listed.Add(Keys.TryGetValue(item.Role, out var role) ? role : null);
            Stage.Numbers(roles, key => Keys.TryGetValue(key, out var role) ? role : null);
        }

        // 房主自己有完整的名单，再记一份就还不回去了。
        public void OnAway(ulong body, bool away)
        {
            if (!GameManager.instance.NetworkManager.IsHost)
                Round.ReceiveAway(body, away);
        }
    }
}
