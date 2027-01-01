using System;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice
{
    internal static class PracticeTools
    {
        internal static readonly TextTable Copy = new(typeof(PracticeTools), "tools");
        internal static int Count => Current(-1).Count;
        internal static string Label(int index) => Current(index).Id switch
        {
#if RATLAB_TEST_ROOM
            "sabotage.next" => SabotageDrill.NextLabel,
            string id when id.StartsWith("tour.", StringComparison.Ordinal) => MapTour.Label(id),
            string id when id.StartsWith("tool.", StringComparison.Ordinal) => TestHub.Copy[id],
#endif
            "retry" when Room.RandomExile => PracticeCatalog.Copy["mix.retry"],
            string id => Copy[id],
            _ => ""
        };
        internal static void Run(int index) => Current(index).Press?.Invoke();
        internal static bool IsTarotPicker(int index) => Current(index).Id == "tarot.pick";

        // 只取当前课的一项，不缓存旧身体或上一课的委托。菜单和课内按键共用动作。
        private struct Row
        {
            private readonly int _index;
            internal int Count;
            internal string Id;
            internal Action Press;

            internal Row(int index) : this() => _index = index;
            internal void Add(string id, Action press)
            {
                if (Count++ == _index)
                    (Id, Press) = (id, press);
            }

            internal void G(string id) => Add(id, static () => Room.Assist(Key.G));
            internal void T(string id) => Add(id, static () => Room.Assist(Key.T));
            internal void Y(string id) => Add(id, static () => Room.Assist(Key.Y));
            internal void V(string id) => Add(id, static () => Room.Assist(Key.V));
        }

        private static Row Current(int index)
        {
            var row = new Row(index);
            if (Room.LegacyChecks || !Round.Active || GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
                return row;
#if RATLAB_TEST_ROOM
            if (MapTour.Active)
#else
            if (ReorderLab.Requested)
#endif
            {
                row.Add("restart", static () => Room.Retry());
                row.V(Side);
#if RATLAB_TEST_ROOM
                row.T("tour.hall");
                if (MapTour.EffectKey is string effect)
                    row.G(effect);
#endif
                return row;
            }
            row.Add("retry", static () => Room.Retry());
            var player = GameManager.instance.GetControlledPlayerController();
            if (player && player.IsSpawned && player.IsControlled && Exercises.Mice[0] && Exercises.Chef)
            {
                if (Room.Trial != ChefTrial.None)
                    TrialButtons(ref row);
                else
                    CourseButtons(ref row, player);
            }
            row.Add(PracticeHud.Hidden ? "tips.show" : "tips.hide", static () => PracticeHud.Hidden = !PracticeHud.Hidden);
            return row;
        }

        private static void TrialButtons(ref Row row)
        {
            switch (Room.Trial)
            {
                case ChefTrial.Exile:
#if !RATLAB_TEST_ROOM
                    row.T("pace");
                    if (ExileLab.CanSwitch)
                        row.Y(ExileLab.Game.Gap ? "rope" : "gap");
#endif
                    if (ExileLab.Running && !ExileLab.Game.Fell && ExileLab.Game.Resolved < RopeRound.Count)
                        row.G("forfeit");
                    break;
                case ChefTrial.Orders when OrdersLab.Game != null:
                    row.G(OrdersLab.Game.Memory ? "tempo" : "memory");
                    break;
            }
        }

        private static string Side => Exercises.Chef.IsControlled ? "play.rat" : "play.chef";

        private static void CourseButtons(ref Row row, PlayerController player)
        {
#if RATLAB_TEST_ROOM
            // 任务和放逐现场都借用现有角色。只显示 Room.Assist 此时允许的操作。
            if (SabotageDrill.Active)
                row.G("sabotage.next");
            if (TestTasks.Active || ExileDrill.Participant)
                return;
#else
            if (ContentTrial.Active)
            {
                if (ContentTrial.NightShift)
                    row.G(Side);
                else if (RamTrial.CanSwitch)
                    row.T(Exercises.Mice[0].IsControlled ? "helper" : "play.rat");
                return;
            }
#endif
            var chef = Exercises.Chef;
            var rat = Exercises.Mice[0];
            bool mobile = rat.IsControlled && !rat.IsHeldByChef && !rat.IsStunnedOrDead() &&
                !rat.EnteredObject && !rat.IsInCage();
            bool empty = mobile && !rat.HeldObject;
            // 专课和限时挑战保留本课动作。只在职业演练中提供个人补给。
            if (Room.ShowSkills && player == rat && !rat.IsStunnedOrDead() &&
                Room.Current is not (Course.RescueRelay or Course.Struggle or Course.Listening or Course.Traps))
                row.Add("refill", static () => Refill());
            if (Room.ShowSkills && Room.Current != Course.RescueRelay && RestoreSkill(player, false))
                row.Add(Jobs.PracticeJob(player) is Job.Scout or Job.Medium ? "recharge" : "cooldown",
                    static () => RestoreSkill(GameManager.instance.GetControlledPlayerController(), true));

            switch (Room.Current)
            {
                case Course.Sprint:
#if !RATLAB_TEST_ROOM
                    row.G("decoy");
#endif
                    if (Exercises.CanCoverTrickster)
                        row.Y("trick.bowl");
                    break;
                case Course.Escape:
#if RATLAB_TEST_ROOM
                    row.G(chef.HeldRat == rat ? "release" : "burst");
#else
                    row.G("burst");
#endif
                    break;
                case Course.Rescue:
                    if (mobile)
                    {
                        row.G("shelf");
                        row.T("cage");
                    }
                    break;
                case Course.Capture:
#if RATLAB_TEST_ROOM
                    if (RescueDrill.CanSwitch)
                        row.V(chef.IsControlled ? "helper" : "play.chef");
#else
                    row.T("cage");
                    if (chef.HeldRat || Exercises.CageCount < Exercises.Mice.Length && !(Plugin.FastPoison && chef.HeldObject))
                        row.G(chef.HeldRat ? "deliver" : "catch");
#endif
                    break;
                case Course.Sudoku when Exercises.Board && !Exercises.Board.IsCompletedVar.Value:
                    row.G("sudoku");
                    break;
                case Course.Listening:
                    ChefButtons(ref row, chef.IsControlled);
                    break;
                case Course.Tarot:
                    if (Exercises.CanStageTarot)
                        row.G(Exercises.TarotPartnerNear ? "tarot.away" : "tarot.near");
                    row.T("tarot.pick");
                    if (Exercises.CanStageTarotCage && row.Count < 5)
                        row.Y(Exercises.TarotCaged ? "tarot.out" : "tarot.in");
                    break;
                case Course.Flight when empty:
                    row.G("air");
                    row.T(Room.Dive ? "flight.kitchen" : "wall");
                    break;
                case Course.Spirit or Course.Wildcard when Projection.Active:
                    row.G(Room.Current == Course.Wildcard && chef.HeldObject ? "prop.drop" :
                        chef.HeldRat == rat ? "body.drop" : "body.hold");
                    row.T("body.swap");
                    row.Y("body.find");
                    break;
                case Course.Spirit or Course.Wildcard when Exercises.AfterlifeGhost:
                    row.Y("body.find");
                    break;
                case Course.Spirit when Exercises.CanPracticeDeath:
                    row.G("body.die");
                    break;
                case Course.Wildcard when rat.IsControlled && rat.RatStateVar.Value != RatController.RatState.Dead:
                    WildcardButtons(ref row, Jobs.PracticeJob(player), mobile);
                    break;
                case Course.Thunder:
                    row.G(Exercises.HoldCheese ? "chef.rat" : "chef.cheese");
                    break;
                case Course.Layout when !PhoneRelay.Active:
                    row.G("layout");
                    if (mobile)
                    {
                        row.T("station");
                        row.Y("bottle");
                    }
                    break;
                case Course.Swap:
                    row.G("swap");
                    break;
                case Course.RescueRelay:
                    row.G("route");
                    break;
                case Course.PrepCounter:
                    row.T(Side);
                    row.G("counter");
                    break;
                case Course.TwinOvens:
                    row.T("oven");
                    row.G("counter");
                    break;
                case Course.PuppetAlly or Course.PuppetCorpse or Course.PuppetProp:
                    if (!Room.PropLesson && !Exercises.UsingPuppetItem)
                        row.T(PuppetPracticeView.ThirdPerson ? "first" : "third");
                    row.G(chef.HeldObject ? "prop.drop" : chef.HeldRat ? "release" : PuppetGrab(rat));
                    if (Room.PropLesson)
                        row.Y("prop.next");
                    else if (Exercises.CanStunAlly && row.Count < 5)
                        row.Y("puppet.stun");
                    break;
                case Course.Cloak:
                    var view = Jobs.State(chef);
                    if (view.Cloak == CloakPhase.Hidden)
                        row.G("reveal");
                    else if (view.Cloak == CloakPhase.None && view.Wait <= 0 && !chef.IsHoldingItem)
                        row.G("cloak");
                    break;
                case Course.Struggle:
                    row.Y(chef.HeldRat ? "release" : "catch");
                    row.G(Exercises.StruggleJob == Job.Fighter ? "ordinary" : "fighter");
                    row.V("escort");
                    break;
                case Course.Traps when Exercises.PracticeTrap:
                    row.T(chef.IsControlled ? "play.rat" : rat.IsControlled ? "helper" : "play.chef");
                    if (chef.IsControlled && !chef.IsHoldingItem && !Exercises.PracticeTrap.Pickup.HeldBy &&
                        !Exercises.PracticeTrap.HasTriggeredVar.Value && !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !rat.EnteredObject)
                        row.G("trap");
                    break;
                case Course.LockTrap:
                    row.T(Side);
                    break;
                case Course.Computer when Exercises.PracticeComputer && mobile:
                    row.T("keyboard");
                    break;
#if !RATLAB_TEST_ROOM
                case Course.Ring:
                    row.G("ring.start");
                    break;
                case Course.Toilets when BonusOvens.CanDrop && mobile:
                    row.T("toilet");
                    if (!rat.HeldObject || rat.HeldObject.ItemId == "paper")
                        row.G(rat.HeldObject ? "paper.drop" : "paper.take");
                    break;
                case Course.Branch:
                    row.V(Side);
                    if (chef.IsControlled || mobile)
                        row.T("station");
                    row.Y(BranchLab.ShowMap ? "map.hide" : "map.show");
                    row.G("layout");
                    break;
                case Course.Tubes when empty:
                    row.T("tube");
                    row.G("exits");
                    break;
#endif
                case Course.Escort:
                    if (chef.HeldRat == rat && rat.IsHeldByChef)
                    {
                        row.G("tug");
                        row.T(Exercises.AutoPulls ? "tug.stop" : "tug.start");
                    }
                    row.V("struggle");
                    break;
#if !RATLAB_TEST_ROOM
                case Course.Remix:
#endif
                case Course.Annex:
                    row.V(Side);
#if RATLAB_TEST_ROOM
                    bool divider = AnnexTour.Screen != 0;
                    if (chef.IsControlled || mobile)
                        row.T(divider ? "tool.other-side" : "door");
                    row.G(divider ? "tool.divider" : "next.room");
#else
                    if (chef.IsControlled || mobile)
                        row.T("door");
                    if (mobile && (Room.Current == Course.Remix || AnnexLab.Index < 2))
                        row.Y("bell");
                    row.G(Room.Current == Course.Remix && RemixLab.Index == Rooms.NativeRemix.NorthSouth ?
                        "bell.move" : "next.room");
#endif
                    break;
                case Course.Wisp:
                    if (WispLesson.Rescuing)
                        row.T("open.cage");
                    else
                        row.G("revive");
                    row.V(WispLesson.Preview ? "first" : "fade");
                    break;
            }
        }

        private static void ChefButtons(ref Row row, bool chef)
        {
            if (Room.MoleLesson)
            {
#if RATLAB_TEST_ROOM
                if (ChefDrills.CanSwitchMole)
                    row.G(chef ? "mole" : "play.chef");
                if (ChefDrills.CanFeedMole)
                    row.Y("cheese");
#else
                if (Exercises.Mole && Exercises.Mole.IsSpawned)
                {
                    if (!Exercises.MoleDown)
                        row.G(chef ? "mole" : "play.chef");
                    if (chef ? !Exercises.Chef.IsHoldingItem : !Exercises.Mole.HeldObject && !Exercises.Mole.IsHeldByChef &&
                        !Exercises.Mole.IsStunnedOrDead() && !Exercises.Mole.EnteredObject)
                        row.Y(chef ? "mole.pick" : "cheese");
                }
#endif
                row.T("targets");
            }
            else if (Session.Style == ChefStyle.Hunter)
            {
                row.G("tier");
                row.T("targets");
            }
            else if (Room.GamblerLesson)
            {
                if (Exercises.CanStageGamble)
                    row.G(Exercises.Chef.HeldRat ? "release" : Exercises.Chef.HeldObject ? "prop.drop" : "targets");
                if (Exercises.CanSwitchGambleView)
                    row.T(Side);
            }
            else
            {
                if (Session.Style == ChefStyle.Scarecrow && (!chef || !Sentry.Holding || Sentry.Held(Exercises.Mice[0])))
                    row.Y(chef ? Sentry.Holding ? "play.rat" : "warden" : "play.chef");
                if (chef)
                {
                    row.G(Exercises.Moving ? "stop" : "run");
                    row.T("cage");
                }
            }
            if (row.Count < 5)
                row.V("style");
        }

        private static string PuppetGrab(RatController rat) =>
            rat.EnteredObject ? "prop.lift" : Puppet.IsPropActor(rat) ? "prop.grab" : "catch";

        private static void WildcardButtons(ref Row row, Job job, bool mobile)
        {
            string assist = Exercises.Chef.HeldObject ? "prop.drop" : Exercises.Chef.HeldRat ? "release" : job switch
            {
                Job.Glider => "air",
                Job.Puppeteer => Puppet.Active || Exercises.UsingPuppetItem ? PuppetGrab(Exercises.Mice[0]) : "ally",
                Job.Scout => "shelf",
                Job.Fighter => "catch",
                Job.Magician or Job.Shaman => "chef.rat",
                Job.Trickster or Job.Medium => "start",
                _ => null
            };
            if (assist != null)
                row.G(assist);
            if (mobile)
                row.T(job == Job.Glider ? "wall" : "cage");
        }

        private static void Refill()
        {
            var rat = Exercises.Mice[0];
            rat.HungerAmountVar.Value = rat.SprintAmountVar.Value = 1f;
            Room.Toast(Copy["refilled"]);
        }

        private static bool RestoreSkill(PlayerController player, bool apply)
        {
            bool changed = player switch
            {
                RatController rat when Room.Current != Course.Listening && !rat.IsStunnedOrDead() => Jobs.RestorePracticeSkill(rat, apply),
                ChefController chef when Room.Current == Course.Listening => ChefSkills.RestorePracticeSkill(chef, apply),
                _ => false
            };
            if (apply && changed)
            {
                Room.Refresh();
                Room.Toast(Copy[Jobs.PracticeJob(player) is Job.Scout or Job.Medium ? "charged" : "restored"]);
            }
            return changed;
        }
    }

    internal static partial class Exercises
    {
        internal static bool AutoPulls => _nextPull > 0;
    }
}

// 只有单机练习程序集编译这些入口。只恢复本人的当前技能，不重抽百变牌组，不解除抓取保护或挣脱免疫。
namespace RatLab.Advanced
{
    internal static partial class Jobs
    {
        internal static Job PracticeJob(PlayerController player) =>
            player is RatController ? Assigned(Plugin.Seat(player)) : Job.None;

        internal static bool RestorePracticeSkill(RatController rat, bool apply)
        {
            var job = PracticeJob(rat);
            ulong id = Plugin.Seat(rat);
            double now = rat.NetworkManager.ServerTime.Time;
            if (job is Job.None or Job.Mole ||
                (_deck != null && _wildcard == id && now >= _rotationAt) ||
                Puppet.IsActor(rat) || Puppet.IsPropActor(rat))
                return false;
            if (RoleRuntime.Of(job) is not { } role)
                return false;
            bool changed = RoleRuntime.RestorePracticeSkill(id, role, apply);
            if (job == Job.Fighter)
                changed |= _cooldowns.RestorePracticeEscape(id, now, apply);
            return changed;
        }
    }

    internal static partial class RoleRuntime
    {
        internal static bool RestorePracticeSkill(ulong id, Role role, bool apply) =>
            Clock(id, role) is { } clock && clock.RestorePracticeSkill(apply);

        internal static bool TryPracticeChefPress(ChefController chef, Role role)
        {
            if (!chef || !chef.IsSpawned || role == null || role.Passive)
                return false;
            ulong seat = Plugin.Seat(chef);
            if (!Runs.TryGetValue((seat, RoleSide.Chef), out var run) || run.Role != role)
                return false;
            var before = Jobs.State(chef);
            bool used = run.Press(new RoleUse(default, Vector3.forward, null, 0), chef.NetworkManager.ServerTime.Time,
                Round.SituationOf(chef));
            if (!used)
                return false;
            var after = Jobs.State(chef);
            // 赌徒先亮圈，收圈时才按是否抽中鼠决定冷却。
            if (after.Style == ChefStyle.Gambler)
                return AimFx.GambleLit(chef);
            return after.Cloak != before.Cloak || after.CloakAt != before.CloakAt ||
                after.BoostUntil != before.BoostUntil || after.Wait != before.Wait ||
                after.MoleOwnerPlusOne != before.MoleOwnerPlusOne;
        }
    }

    internal sealed partial class RoleClock
    {
        // 补满储备或清掉冷却。生效中和没有可补的都返回 false。
        internal bool RestorePracticeSkill(bool apply)
        {
            if (Active || (_reserve?.Full((float)_now()) ?? Wait <= 0f))
                return false;
            if (apply)
            {
                _readyAt = 0;
                _reserve?.Refill();
            }
            return true;
        }
    }

    internal sealed partial class Reservoir
    {
        internal bool Full(float now) => Left(now) >= _capacity;

        internal void Refill()
        {
            _stored = _capacity;
            _rechargeAt = 0;
        }
    }

    internal sealed partial class Cooldowns
    {
        internal bool RestorePracticeEscape(ulong id, double now, bool apply) =>
            EscapeWait(id, now) > 0 && (!apply || _escapeReady.Remove(id));
    }

    // 菜单暂停时服务器时钟仍在走。即使预警在此期间过期，也要等下一次 Resolve 推进到监听。
    internal static partial class Listening
    {
        // 这一局没有回声厨师时没有这只表。
        internal static bool PracticePending => _clock is { Pending: true };
    }

    internal static partial class ChefSkills
    {
        internal static bool RestorePracticeSkill(ChefController chef, bool apply)
        {
            var style = Style(chef.OwnerClientId);
            if (_cooldown == null || Gamble.Contains(chef) || Practice.BowlRound.Active ||
                style is ChefStyle.Shepherd or ChefStyle.None)
                return false;
            // 回声厨师的预警和监听还没出结果时不清冷却，清了就能在同一次监听里再敲一声。
            if (RoleRuntime.Of(style) is { } role)
                return !Listening.PracticePending && RoleRuntime.RestorePracticeSkill(chef.OwnerClientId, role, apply);
            var state = new Frame { Actor = chef.NetworkObjectId };
            Write(chef, ref state);
            double now = chef.NetworkManager.ServerTime.Time;
            if (state.Wait <= 0 || state.CueUntil > now || Listening.PracticePending ||
                Hunt.Until > 0 || FieldEffects.DecoyFor(state.Actor))
                return false;
            if (!apply)
                return true;
            return _cooldown.Reduce(now, float.MaxValue);
        }
    }
}
