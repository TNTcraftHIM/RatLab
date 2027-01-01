using System.Collections.Generic;
using RatLab.Practice;
using UnityEngine;

// This assembly is compiled separately. The four normal plugins do not reference these adapters.
namespace RatLab.API
{
    public static partial class Round
    {
        internal static int Id { get; set; }

        // 练习房没有对局收尾，换课时各职业自己还回去。
        static partial void ClearOccupied();

        public static PlayerController ControlledPlayer(ulong clientId)
        {
            if (!Active)
                return null;
#if RATLAB_TEST_ROOM
            if (clientId == ExileDrill.ChefSeat && ExileDrill.Active)
                return Exercises.Chef;
#endif
            if (Room.SeparateSeats)
            {
                // 塔罗专项在牧羊人课临时接管另一只鼠。此时真实连接发出 F，职业和冷却仍按各自的练习席位查。
                if (Room.LegacyChecks && Room.MoleLesson && Room.HasArg("-ratlab-tarot-check") &&
                    GameManager.instance.GetControlledPlayerController() is RatController reader && reader.IsSpawned &&
                    reader.OwnerClientId == clientId && Advanced.Jobs.Assigned(Advanced.Plugin.Seat(reader)) == Advanced.Job.Tarot)
                    return reader;
                var chef = Exercises.Chef;
                if (chef && chef.IsSpawned && chef.OwnerClientId == clientId)
                    return chef;
                foreach (var rat in Exercises.Mice)
                    if (rat && rat.IsSpawned && Advanced.Plugin.Seat(rat) == clientId &&
                        (rat.IsControlled || rat.ControllingClientIdVar.Value == Exercises.VesselSeat))
                        return rat;
                return null;
            }
            var player = GameManager.instance.GetControlledPlayerController();
            return player && player.IsSpawned && player.OwnerClientId == clientId ? player : null;
        }

        public static bool Active
        {
            get
            {
                var game = GameManager.instance;
                if (!Room.Enabled || !game || !game.NetworkManagerReal || !game.NetworkManagerReal.IsHost)
                    return false;
                var net = game.NetworkManagerReal;
                // 正式任务和部分练习会暂时关闭原生测试标志，仍须通过全部本地隔离检查。
                return TrainingRules.Ready(net.IsHost, net.NetworkConfig.NetworkTransport is LocalOnly,
                    game.InTestModeVar.Value ||
#if RATLAB_TEST_ROOM
                    TestTasks.Active,
#else
                    ReorderLab.CircuitActive || RoomChecks.TestingGoalLock || RoomChecks.TestingHunger ||
                    RoomChecks.TestingLayouts || RoomChecks.TestingBonus,
#endif
                    net.ConnectedClientsIds.Count, game.CurrentGameState.Value == GameState.InGame);
            }
        }
    }
    internal static class Panel
    {
        public static void Notify(string message) => Room.Toast(message);
        // 只有本机一个人，不用核对别人装了什么。
        public static string MatchVersionIssue(string id, string version) => null;
        internal static bool TaskSetMatches(string id, string version) => true;
    }
}

namespace RatLab.Advanced
{
    internal static class Plugin
    {
        public static bool Active => API.Round.Active;
        public static bool MovingCage => Room.Current == Course.Listening;
#if RATLAB_TEST_ROOM
        internal static bool TaskKickEnabled => SabotageDrill.Active;
#else
        internal static bool TaskKickEnabled => false;
#endif
        internal static bool FastPoison => Room.Ready && Room.Current == Course.Capture && PoisonDrill.Requested;
        // 药夹先在「布夹与治伤」这一课里试。毒发秒数可用启动参数改，方便试不同长短。
        internal static bool PoisonTraps => Room.Ready && Room.Current == Course.Traps && TrapsEnabled;
        internal static int PoisonSeconds => Exercises.PoisonSeconds;
        public static bool TrapsEnabled { get; set; } = true;
        public static bool PuzzleVariants { get; set; }
        internal static TaskFeatures Features { get; set; }
        internal static bool TaskEnabled(TaskFeatures feature) =>
            Room.LegacyChecks && feature != TaskFeatures.None && (Features & feature) == feature;
        public static int GoalLockSeconds { get; set; }

        // 陪练各用一个席位，仍由本机拥有全部网络对象。
        public static ulong Seat(PlayerController player)
        {
            bool separate = Room.SeparateSeats;
#if RATLAB_TEST_ROOM
            separate |= ExileDrill.Active;
#endif
            if (separate && player is RatController rat)
            {
                int index = System.Array.IndexOf(Exercises.Mice, rat);
                if (index >= 0)
                    return 1300UL + (ulong)index;
            }
            return player.OwnerClientId;
        }

        // 陪练的席位没有对应的连接。
        internal static bool Online(ulong seat) => true;
        internal static void Refresh() => Room.Refresh();
        internal static void RefreshAfterPress(API.Role role, RatController rat) => Room.Refresh();
        internal static void RefreshHeld(RatController rat, Unity.Netcode.NetworkBehaviourReference holder) => Room.Refresh();
    }
    internal static class Session
    {
        public static uint Epoch { get; set; }
        // 练习房没有联机职业会话，自动发枪只在真人对抗启用。
        public static bool Roles => false;
        internal static readonly IRoleWire Wire = new LocalWire();
        internal static IRoleInbox Inbox { get; set; }
        internal static System.Func<IReadOnlyList<RoleValues>, int> StruggleLimit { get; set; }

        // 房主和本人是同一台电脑，每条都当场送到。
        private sealed class LocalWire : IRoleWire
        {
            private static ulong Me => Plugin.Seat(GameManager.instance.GetControlledPlayerController());
            public void Press(in RolePress press)
            {
                if (Room.Ready && !PracticeHub.Open && !PracticeFocus.Blocked)
                    Inbox.OnPress(Me, press);
            }
            public void Send(ulong role, byte code, byte[] data) => Inbox.OnSend(Me, role, code, data);
            public void SignalAll(ulong role, ulong owner, byte code, byte[] data) => Inbox.OnSignal(role, owner, code, data);
            public void Numbers(IReadOnlyList<RoleValues> roles) => Inbox.OnNumbers(roles);
            public void Away(ulong body, bool away) { }

            // 陪练没有自己的屏幕，只给当前操作的这一个。
            public void Signal(ulong to, ulong role, ulong owner, byte code, byte[] data)
            {
                if (to == Me)
                    Inbox.OnSignal(role, owner, code, data);
            }

            public void Say(ulong to, ulong role, string key)
            {
                if (to == Me)
                    Inbox.OnSay(role, key);
            }

            public void Refuse(ulong to, ulong role, string key)
            {
                if (to == Me)
                    Inbox.OnRefuse(role, key);
            }
        }
        public static ChefStyle Style { get; set; }
        private static readonly List<Cast> Reports = new();
        internal static IReadOnlyList<Cast> LastReport => Reports;
        internal static void ResetReport() => Reports.Clear();
        // 陪练没有远端玩家。当前操作者仍由练习房每帧更新个人状态。
        public static void Send(ulong id, Frame frame)
        {
            var player = GameManager.instance.GetControlledPlayerController();
            if (player && player.NetworkObjectId == frame.Actor)
                LocalView.Receive(frame);
        }

        public static void Emit(Cast cast, ulong? recipient = null)
        {
#if RATLAB_TEST_ROOM
            if (recipient == ExileDrill.ChefSeat && ExileDrill.Active &&
                cast.Kind is EffectKind.ExileReturned or EffectKind.ExileFailed)
            {
                ExileDrill.ReturnToChef();
                FieldEffects.Play(cast);
                return;
            }
#endif
            // 练习鼠用虚拟席位。只在操控报点者时交付本人的结果，切回厨师后重画独立的 Echo。
            if (cast.Kind == EffectKind.MoleMark)
            {
                var mole = Exercises.Mole;
                if (Room.MoleLesson && mole && mole.IsControlled && recipient == Plugin.Seat(mole))
                    FieldEffects.Play(cast);
                return;
            }
            if (Room.MoleLesson && cast.Kind == EffectKind.Echo)
            {
                if (recipient == Plugin.Seat(Exercises.Chef))
                    Reports.Add(cast);
                return;
            }
            if (!recipient.HasValue || recipient == GameManager.instance.NetworkManagerReal.LocalClientId)
                FieldEffects.Play(cast);
        }

        public static void RequestReport(MoleView view)
        {
            var rat = Exercises.Mole;
            if (!Room.MoleLesson || !API.Round.Active || !view.Valid || !rat || !rat.IsControlled ||
                API.Round.ControlledPlayer(Plugin.Seat(rat)) != rat)
                return;
            Reports.Clear();
            if (!Shepherd.Report(rat, view))
                return;
            Room.HunterG();
            foreach (var mark in Reports)
                FieldEffects.Play(mark);
            Room.Toast(Reports.Count == 0 ? Room.Lessons["mole.missed"] : Room.Lessons.Format("mole.found", Reports.Count));
        }

        // 多只陪练共用房主连接，只有当前操作的鼠可以上报自己的输入。
        private static RatController TrapOperator(ulong actor) =>
            Room.Ready && Room.Current == Course.Traps && Plugin.TrapsEnabled &&
            GameManager.instance.GetControlledPlayerController() is RatController rat && rat &&
            rat.IsSpawned && rat.IsControlled && rat.NetworkObjectId == actor ? rat : null;

        public static void RequestCare(ulong actor, ulong target, double start, byte action, byte detail)
        {
            var rat = TrapOperator(actor);
            // 开菜单的第一帧要允许松手，防止暂停后再结算一段自疗。
            if (!rat || (action != CareRequest.Stop && (PracticeHub.Open || PracticeFocus.Blocked)))
                return;
            var request = new CareRequest
            {
                Actor = actor,
                Target = target,
                Start = start,
                Action = action,
                Detail = detail
            };
            if (request.Valid && TrapSnare.Receive(Plugin.Seat(rat), request))
                Room.Refresh();
        }

        public static void RequestSnare(ulong actor, uint turn, byte direction)
        {
            var rat = TrapOperator(actor);
            var request = new SnareRequest { Actor = actor, Turn = turn, Direction = direction };
            if (rat && request.Valid && !PracticeHub.Open && !PracticeFocus.Blocked)
                CaughtTrap.Answer(Plugin.Seat(rat), actor, turn, direction);
        }

        // 专项检查跳过准星直接发请求，核对重复的、够不着的和第二次死亡后的。
        public static void RequestTarot(ulong target, double at) => Wire.Press(
            new RolePress(RoleRuntime.Of(Job.Tarot).Key, at, default, Vector3.forward, target + 1));

        public static void SendTarot(ulong to, TarotResult result)
        {
            // 陪练共用一个真实连接，按当前身体交牌。内鬼仍是鼠，切到厨师后不接收迟到的牌。
            var game = GameManager.instance;
            if (!Room.Ready || !result.Valid || !game || !game.NetworkManagerReal || to != game.NetworkManagerReal.LocalClientId)
                return;
            var viewer = Tarot.Viewer(game, result);
            if (!Tarot.CanView(viewer))
                return;
            // 复活与收牌可能发生在同一帧。读牌面名字前，把本人的练习名交给新身体。
            if (viewer is GhostController || result.Card == TarotCard.Angel && viewer.NetworkObjectId == result.Partner)
                Exercises.InheritRatName(viewer);
            Tarot.Receive(result);
        }

        // 两具身体共用真实连接，通知和就绪回执仍按对应的练习席位派发。
        public static void SendGamble(ulong to, GambleNotice notice)
        {
            if (!Room.GamblerLesson || !Room.Ready || !notice.Valid)
                return;
            var actor = API.Round.ControlledPlayer(to);
            if (!actor || actor.NetworkObjectId != notice.Actor)
                return;
            if (notice.Side == GambleSide.Chef ? actor is ChefController : actor is RatController)
                BowlRound.Receive(actor, notice);
        }

        public static void ReadyGamble(uint turn, ulong actor)
        {
            if (!Room.GamblerLesson || !Room.Ready || !BowlRound.Active)
                return;
            PlayerController player = Exercises.Chef.NetworkObjectId == actor ? Exercises.Chef : BowlRound.Rat;
            if (player && player.IsSpawned && player.NetworkObjectId == actor)
                Gamble.Ready(Plugin.Seat(player), turn, actor);
        }

        // 单人房只在抽纸课提供纸架，原生物件和纸片都在本机。
        internal static bool PaperEnabled => PaperTask.Open;
        internal static void PaperPulled() { }
        public static void RequestPaper(ulong actor) =>
            PaperTask.Receive(GameManager.instance.NetworkManagerReal.LocalClientId, actor);

        public static void RequestKitchen(byte action, ulong actor, ulong target, ulong held)
        {
            ulong sender = GameManager.instance.NetworkManagerReal.LocalClientId;
            if (action == 1 && target < 4)
                FlourTask.Receive(sender, actor, (int)target, held);
            else if (action == 2)
                NapkinTask.Receive(sender, actor, target, held);
        }

#if RATLAB_TEST_ROOM
        public static void RequestExile(ExileReport report) => ExileDrill.Report(report);
        public static void RequestKick(byte previous, ulong target, Vector3 direction) =>
            KickAction.Receive(GameManager.instance.NetworkManagerReal.LocalClientId, previous, target, direction);
        public static void SabotageSound(ulong target) => KickSound.Play(target);
#else
        public static void RequestExile(ExileReport report) => throw new System.InvalidOperationException("Solo room has no opposing player.");
#endif
    }
}

namespace RatLab.QoL
{
    internal static class Plugin
    {
        internal static readonly API.TextTable Copy = new(typeof(Plugin), "qol");
        public static bool FasterRescue => API.Round.Active && Room.Quick;
        public static bool Sudoku => API.Round.Active;
    }
}
