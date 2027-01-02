using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

// 局次切换会重置全局 Tuning.Current，不能与直接改动本局参数的规则测试并行。
[CollectionDefinition("Network transport", DisableParallelization = true)]
public sealed class NetworkTransportCollection { }

[Collection("Network transport")]
public partial class SessionTests : IDisposable
{
    private const string PreviousChannel = TestProtocol.PreviousChannel;
    // 每条消息依次是局次编号、种类和正文。长度和偏移都从结构算，加减字段后这里不用再改数字。
    private const int Head = sizeof(uint) + sizeof(byte);
    // 个人状态的正文前面多一个职业散列。
    private static readonly int RoleAt = Head + (int)Marshal.OffsetOf<StateMessage>(nameof(StateMessage.Role));
    private static readonly int FrameAt = Head + (int)Marshal.OffsetOf<StateMessage>(nameof(StateMessage.Frame));
    private static readonly int FrameBytes = Head + Unsafe.SizeOf<StateMessage>();
    private static int Size<T>() where T : unmanaged => Head + Unsafe.SizeOf<T>();
    private static int At<T>(string field) =>
        (typeof(T) == typeof(Frame) ? FrameAt : Head) + (int)Marshal.OffsetOf<T>(field);
    private static int Wire(string field) => At<Frame>(field);
    private static int InDuel(string field) => Wire(nameof(Frame.Duel)) + (int)Marshal.OffsetOf<DuelState>(field);
    private static int InExile(string field) => Wire(nameof(Frame.Exile)) + (int)Marshal.OffsetOf<ExileState>(field);
    private const TaskFeatures TaskOnlyFeatures = TaskFeatures.Cables | TaskFeatures.Bottle | TaskFeatures.Notes |
        TaskFeatures.Phone | TaskFeatures.TaskKick | TaskFeatures.Paper;
    private static readonly TaskFeatures[] AllMasks = Enumerable.Range(0, (int)TaskFeatures.All + 1).Select(i => (TaskFeatures)i).ToArray();
    private static readonly TaskFeatures[] TaskMasks = AllMasks.Where(bits => (bits & ~TaskOnlyFeatures) == 0).ToArray();
    private readonly NetworkManager _net = new() { IsHost = true };
    private CustomMessagingManager Bus => _net.CustomMessagingManager;
    private static Frame Match => new() { Actor = 33, Phase = Phase.Match, Job = Job.Magician };
    private static Frame Tasks => new()
    {
        Phase = Phase.Tasks,
        Actor = 33,
        Job = Job.None,
        Style = ChefStyle.None,
        TrapMeters = -1,
        Layout = 3078,
        // 单独割开第 3 袋时第三字节是 4，正式局应接收，旧门缝试验会拒绝。
        TaskProgress = TaskProgress.PackMatch(2, 14, 4, 0, 19, 3),
        GoalLockUntil = 121.5
    };
    private static MoleView Camera => new()
    {
        Actor = (1ul << 48) + 33,
        Yaw = 273.25f,
        Pitch = -18.5f,
        Distance = 4.125f,
        Fov = 72,
        Aspect = 1.75f
    };
    private static DuelState Arena => new()
    {
        Phase = DuelPhase.Active,
        Chef = 0,
        Rat = 33,
        Gun = (1ul << 48) + 7,
        Until = 110.25,
        Ammo = 3,
        ChefX = -1.5f,
        ChefY = .25f,
        ChefZ = 3,
        ChefYaw = 177,
        RatX = 7,
        RatY = 1.125f,
        RatZ = -4,
        RatYaw = -45
    };
    private static DuelRequest Aim => new()
    {
        Target = Arena.Rat,
        X = -1.5f,
        Y = 1.75f,
        Z = 3,
        Dx = .6f,
        Dy = -.8f
    };

    public SessionTests()
    {
        Tuning.Current = Tuning.Defaults;
        FlourTask.Requests.Clear();
        NapkinTask.Requests.Clear();
        NetworkManager.Singleton = _net;
        GameManager.instance = new GameManager();
        _net.ConnectedClients.Add(0, new object());
        _net.ConnectedClients.Add(7, new object());
        TrapSnare.Requests.Clear();
        CaughtTrap.Answers.Clear();
        CageCheck.Reports.Clear();
        CageSlip.Requests.Clear();
        PaperTask.Pulls.Clear();
        PaperTask.Effects = 0;
        KickAction.Requests.Clear();
        TaskKick.Received.Clear();
        KickSound.Played.Clear();
        Plugin.ChoiceRequests.Clear();
        Plugin.ReportRequests.Clear();
        Plugin.ExileRequests.Clear();
        Plugin.GambleReadyRequests.Clear();
        GambleView.Received.Clear();
        Tarot.Received.Clear();
        Jobs.EndedStruggles.Clear();
        Jobs.ScoutRoute = null;
        ScoutAlert.Received.Clear();
        Plugin.Exits = 0;
        LocalView.PhoneReady = true;
        LocalView.Received.Clear();
        FieldEffects.Events.Clear();
        Bus.Injecting = NumbersFirst;
    }

    // 客机要凑齐开局数值和首份状态才进局。多数测试只关心状态，数值没有明写就先补一份默认的。
    private uint _numbered;
    private void NumbersFirst(ulong from, byte[] bytes, string channel)
    {
        if (from != 0 || channel != TestProtocol.Channel || _net.IsHost || Session.Epoch != 0 || bytes.Length < Head)
            return;
        uint epoch = BitConverter.ToUInt32(bytes);
        if (bytes[4] == (byte)Message.State && epoch != _numbered)
            Bus.Inject(0, Encode(epoch, Tuning.Defaults));
        else if (bytes[4] == (byte)Message.Numbers)
            _numbered = epoch;
    }

    public void Dispose()
    {
        ServiceTask.Experimental = false;
        Session.Inbox = null;
        LocalView.OnOff = null;
        Plugin.ExitFailure = null;
        Jobs.ScoutRoute = null;
        NetworkManager.Singleton = null;
        Session.Poll();
        Tuning.Current = Tuning.Defaults;
    }

    [Fact]
    public void HostStartsWithoutRepliesAndRefreshesTheEpochEveryRound()
    {
        var inbox = Listen();
        Session.Poll();
        Assert.Empty(Bus.Sent);
        Assert.Equal(0u, Session.Epoch);
        ChangeState(GameState.InGame);
        Bus.Inject(7, BitConverter.GetBytes(123u));
        Bus.Inject(7, Command(123, 1));
        Session.Send(7, Match);
        Session.RequestChoice(1);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Bus.Sent);
        Session.BeginMatch(true);
        uint first = Session.Epoch;
        Assert.NotEqual(0u, first);
        Session.Send(7, Match);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(Encode(first, Match), sent.Bytes);
        Assert.Equal(0ul, BitConverter.ToUInt64(sent.Bytes, At<Frame>(nameof(Frame.CloakActor))));
        Assert.Equal(0d, BitConverter.ToDouble(sent.Bytes, At<Frame>(nameof(Frame.CloakAt))));
        Assert.Equal((byte)CloakPhase.None, sent.Bytes[At<Frame>(nameof(Frame.Cloak))]);
        Assert.Equal(0d, BitConverter.ToDouble(sent.Bytes, At<Frame>(nameof(Frame.RotationAt))));
        Assert.Equal(0, sent.Bytes[Wire(nameof(Frame.CarryBoost))]);
        Assert.Equal(new byte[FrameBytes - Wire(nameof(Frame.PuppetActor))], sent.Bytes[Wire(nameof(Frame.PuppetActor))..]);
        Session.BeginMatch(true);
        Assert.NotEqual(first, Session.Epoch);
        Assert.NotEqual(0u, Session.Epoch);
        Bus.Inject(7, Command(first, 1));
        Bus.Inject(7, Direction(first, 42));
        Bus.Inject(7, Encode(first, Camera));
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(inbox.Heard);
        Assert.Empty(Plugin.ReportRequests);
    }

    [Fact]
    public void EndFrameCarriesOnlyTheHeadAndResetsTheAcceptedTuning()
    {
        uint epoch = StartHostRound();
        Session.Send(7, default(Frame));
        var off = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(FrameBytes, off.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(off, 0));
        Assert.Equal((byte)Message.State, off[4]);
        Assert.Equal(new byte[FrameBytes - Head], off[Head..]);
        ReconnectAsClient();
        var skills = Tuning.Defaults with { CageCd = 45 };
        Bus.Inject(0, Encode(epoch, skills));
        Bus.Inject(0, Encode(epoch, Match));
        Assert.Equal(skills, Tuning.Current);
        Bus.Inject(0, off);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(default(Frame), LocalView.Received[^1]);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
    }

    [Fact]
    public void AllFeatureSetsArePinnedForBothSessionsAndTheFirstValidSnapshot()
    {
        ChangeState(GameState.InGame);
        Assert.Equal(2, (int)Phase.Tasks);
        Assert.Equal(1, (ushort)TaskFeatures.Cables);
        Assert.Equal(2, (ushort)TaskFeatures.Bottle);
        Assert.Equal(4, (ushort)TaskFeatures.Notes);
        Assert.Equal(8, (ushort)TaskFeatures.Phone);
        Assert.Equal(16, (ushort)TaskFeatures.CageCheck);
        Assert.Equal(32, (ushort)TaskFeatures.FastPoison);
        Assert.Equal(64, (ushort)TaskFeatures.PoisonTraps);
        Assert.Equal(128, (ushort)TaskFeatures.TaskKick);
        Assert.Equal(256, (ushort)TaskFeatures.Paper);
        Assert.Equal(511, (ushort)TaskFeatures.All);
        Assert.Equal(64, TaskMasks.Length);
        Assert.Equal(310, FrameBytes);
        Assert.Equal(35, TaskFrameBytes);
        foreach (bool roles in new[] { false, true })
        {
            foreach (var features in roles ? AllMasks : TaskMasks)
            {
                Assert.True(Session.BeginMatch(true, roles, features));
                uint epoch = Session.Epoch;
                var state = roles ? Match : Tasks;
                var expected = state with { Features = features };
                SendToBothPlayers(!roles);
                Session.Send(0, Tasks);
                Session.Send(7, Tasks);
                Session.Send(0, new Frame { Features = TaskFeatures.FastPoison });
                Session.Send(7, new Frame { Features = TaskFeatures.FastPoison });
                Bus.Inject(7, Snapshot(epoch, expected));
                Assert.Empty(Bus.Sent);
                Assert.Empty(LocalView.Received);
                SendToBothPlayers(roles);
                Assert.Equal(roles, Session.Roles);
                Assert.Equal(features, Session.Features);
                Assert.Equal((roles, features), LocalView.SettingsAtDelivery);
                Assert.Equal(expected, Assert.Single(LocalView.Received));
                var packet = Assert.Single(Bus.Sent);
                Assert.Equal(roles ? FrameBytes : TaskFrameBytes, packet.Bytes.Length);
                int offset = roles ? Wire(nameof(Frame.Features)) : At<TaskFrame>(nameof(TaskFrame.Features));
                Assert.Equal((ushort)features, BitConverter.ToUInt16(packet.Bytes, offset));
                Assert.Equal(Snapshot(epoch, expected), packet.Bytes);
                LocalView.Received.Clear();
                Bus.Sent.Clear();
                Session.EndHostMatch();
                Assert.Equal(Phase.Off, Assert.Single(LocalView.Received).Phase);
                Assert.Equal((false, TaskFeatures.None), LocalView.SettingsAtDelivery);
                LocalView.Received.Clear();
                Assert.False(Session.Roles);
                Assert.Equal(TaskFeatures.None, Session.Features);
            }
        }

        SetClient();
        ChangeState(GameState.InGame);
        uint token = 100;
        foreach (bool roles in new[] { false, true })
        {
            foreach (var features in roles ? AllMasks : TaskMasks)
            {
                token++;
                var state = (roles ? Match : Tasks) with { Features = features };
                byte[] first = Snapshot(token, state);
                Bus.Inject(7, first);
                Bus.Inject(0, first, PreviousChannel);
                Assert.Equal(0u, Session.Epoch);
                Bus.Inject(0, first);
                Bus.Inject(0, Snapshot(token, (roles ? Tasks : Match) with { Features = state.Features }));
                Bus.Inject(0, Snapshot(token, state with { Features = state.Features ^ TaskFeatures.Bottle }));
                Bus.Inject(0, Snapshot(token, state with { Features = state.Features ^ TaskFeatures.Phone }));
                Bus.Inject(0, Snapshot(token, state with { Features = state.Features ^ TaskFeatures.CageCheck }));
                Bus.Inject(0, Snapshot(token, state with { Features = state.Features ^ TaskFeatures.FastPoison }));
                Bus.Inject(0, Snapshot(token, state with { Features = state.Features ^ TaskFeatures.TaskKick }));
                Bus.Inject(0, Snapshot(token, state with { Features = state.Features ^ TaskFeatures.Paper }));
                Bus.Inject(0, Encode(token, new Frame { Features = TaskFeatures.FastPoison }));
                Bus.Inject(0, Encode(token, new Frame { Features = TaskFeatures.Cables }));
                Assert.Equal(token, Session.Epoch);
                Assert.Equal(roles, Session.Roles);
                Assert.Equal(state.Features, Session.Features);
                Assert.Equal((roles, state.Features), LocalView.SettingsAtDelivery);
                Assert.Equal(state, Assert.Single(LocalView.Received));
                var update = state with { Actor = 34, Layout = 0, GoalLockUntil = 0, TaskProgress = 0 };
                Bus.Inject(0, Snapshot(token, update));
                Bus.Inject(0, Encode(token, default(Frame)));
                Assert.Equal(new[] { state, update, default(Frame) }, LocalView.Received);
                Assert.Equal((false, TaskFeatures.None), LocalView.SettingsAtDelivery);
                Assert.Equal(0u, Session.Epoch);
                Assert.False(Session.Roles);
                Assert.Equal(TaskFeatures.None, Session.Features);
                LocalView.Received.Clear();
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnknownFeatureBitsCannotOpenEitherSession(bool roles)
    {
        ChangeState(GameState.InGame);
        for (int bit = 9; bit < 16; bit++)
            Assert.False(Session.BeginMatch(true, roles, TaskFeatures.Paper | (TaskFeatures)(1 << bit)));
        Assert.Equal(0u, Session.Epoch);
        SetClient();
        ChangeState(GameState.InGame);
        var state = roles ? Match : Tasks;
        for (int bit = 9; bit < 16; bit++)
            Bus.Inject(0, Snapshot(81, state with { Features = TaskFeatures.Paper | (TaskFeatures)(1 << bit) }));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, Snapshot(81, state with { Features = TaskFeatures.Paper }));
        Assert.True(Session.PaperEnabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailedPhoneSetupClearsOnlyItsOwnBitBeforeTheFirstFrame(bool roles)
    {
        ChangeState(GameState.InGame);
        LocalView.PhoneReady = false;
        var enabled = roles ? TaskFeatures.All : TaskOnlyFeatures;
        Assert.True(Session.BeginMatch(true, roles, enabled));
        var state = roles ? Match : Tasks;
        var retained = enabled & ~TaskFeatures.Phone;
        Assert.Equal(retained, Session.Features);
        LocalView.PhoneReady = true;
        SendToBothPlayers(roles);
        var expected = state with { Features = retained };
        Assert.Equal(expected, Assert.Single(LocalView.Received));
        Assert.Equal(Snapshot(Session.Epoch, expected), Assert.Single(Bus.Sent).Bytes);
        Assert.True(Session.BeginMatch(true, roles, TaskFeatures.Phone));
        Assert.Equal(TaskFeatures.Phone, Session.Features);
    }

    [Fact]
    public void RoleFeaturesAndRoleDataCannotOpenOrReplaceATaskSession()
    {
        ChangeState(GameState.InGame);
        foreach (var features in AllMasks.Except(TaskMasks))
            Assert.False(Session.BeginMatch(true, false, features));
        Assert.Equal(0u, Session.Epoch);
        Assert.True(Session.BeginMatch(true, false));
        var invalidTaskFields = new[]
        {
            Tasks with { GoalLockUntil = double.NaN }, Tasks with { GoalLockUntil = -1 },
            Tasks with { GoalLockUntil = double.PositiveInfinity }, Tasks with { GoalLockUntil = double.NegativeInfinity },
            Tasks with { Layout = 3079 }, Tasks with { TaskProgress = 5 }, Tasks with { TaskProgress = 26 << 8 },
            Tasks with { TaskProgress = 7 << 20 }, Tasks with { TaskProgress = 128 << 16 },
            Tasks with { TaskProgress = 1 << 4 | 1 << 20 },
            Tasks with { TaskProgress = 21 << 24 }, Tasks with { TaskProgress = int.MinValue },
            Tasks with { Features = TaskFeatures.FastPoison }, Tasks with { Features = (TaskFeatures)255 }
        };
        foreach (var frame in invalidTaskFields)
        {
            Session.SendTasks(7, TaskInput(frame));
            Session.SendTasks(0, TaskInput(frame));
        }
        foreach (var phase in new[] { Phase.Off, Phase.Match, (Phase)258 })
        {
            var other = TaskInput(Tasks) with { Phase = phase };
            Session.SendTasks(7, other);
            Session.SendTasks(0, other);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        // 旧接口不再接受纯任务帧，即使所有职业字段都保持禁用值。
        var empty = Tasks with { Actor = 0, Layout = 0, TaskProgress = 0, GoalLockUntil = 0 };
        Frame[] invalid =
        [
            Tasks, empty,
            .. invalidTaskFields,
            Tasks with { Job = Job.Fighter }, Tasks with { Style = ChefStyle.Listen }, Tasks with { TrapMeters = 0 },
            Tasks with { Duel = Arena }, Tasks with { Duel = new DuelState { Rat = 33 } },
            Tasks with { Exile = Banishment }, Tasks with { Exile = new ExileState { Rat = 33 } },
            Tasks with { CageMultiplier = 2 }, Tasks with { CageMultiplier = 4 }, Tasks with { CageMultiplier = 6 },
            new Frame { CageMultiplier = 2 },
            Tasks with { BoostUntil = 1 }, Tasks with { EscapeLock = 1 },
            Tasks with { Wait = 1 }, Tasks with { GripLock = 1 }, Tasks with { Cooldown = 1 },
            Tasks with { Cue = Cue.Heard }, Tasks with { Sequence = 1 }, Tasks with { X = 1 },
            Tasks with { Y = 1 }, Tasks with { Z = 1 }, Tasks with { CueUntil = 1 },
            Tasks with { WispActorPlusOne = 7 },
            Tasks with { Energy = 1 }, Tasks with { Struggle = 1 }, Tasks with { MoveWait = 1 },
            Tasks with { CageSite = 1 }, Tasks with { CloakActor = 7 }, Tasks with { CloakAt = 1 },
            Tasks with { Cloak = CloakPhase.Hidden }, Tasks with { RotationAt = 1 }, Tasks with { CarryBoost = 10 },
            Tasks with { PuppetActor = 7 }, Tasks with { PuppetShell = 7 }, Tasks with { MoleOwnerPlusOne = 8 },
            Tasks with { HuntUntil = 1 }, Tasks with { HuntTier = 1 },
            Tasks with { GunRecallUntil = 300.125 }, Tasks with { GunRecallUntil = double.NaN }
        ];
        foreach (var frame in invalid)
        {
            Session.Send(7, frame);
            Session.Send(0, frame);
        }
        Session.Send(7, Match);
        Session.Send(7, new Frame { Features = TaskFeatures.All });
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        Session.SendTasks(0, new TaskFrame { Phase = Phase.Tasks });
        Session.SendTasks(7, new TaskFrame { Phase = Phase.Tasks });
        Assert.Equal(empty, Assert.Single(LocalView.Received));
        Assert.Equal(EncodeTasks(Session.Epoch, empty), Assert.Single(Bus.Sent).Bytes);
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var features in AllMasks.Except(TaskMasks))
            Bus.Inject(0, EncodeTasks(81, Tasks with { Features = features }));
        void InjectInvalid()
        {
            foreach (var frame in invalidTaskFields)
                Bus.Inject(0, EncodeTasks(81, frame));
            foreach (var frame in invalid)
                Bus.Inject(0, Encode(81, frame));
        }
        InjectInvalid();
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, EncodeTasks(81, Tasks));
        InjectInvalid();
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(Tasks, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void TasksRejectEveryRoleRequestAndEffectInBothDirectionsUntilANewRound()
    {
        var inbox = Listen();
        var cast = new Cast { Kind = EffectKind.Echo, Actor = 5, Start = 44 };
        void Press()
        {
            for (byte command = 0; command <= 5; command++)
                Session.RequestChoice(command);
            Session.Wire.Press(PepperPress);
            Session.RequestReport(Camera);
            Session.Wire.Press(Challenge(Aim));
            Shoot(Aim with { Shot = 1, Until = Arena.Until });
            Session.RequestExile(Entered);
        }
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, false, TaskOnlyFeatures));
        uint epoch = Session.Epoch;
        Press();
        for (byte command = 0; command <= 5; command++)
            Bus.Inject(7, Command(epoch, command));
        Bus.Inject(7, Direction(epoch, 90));
        Bus.Inject(7, Encode(epoch, Camera));
        Bus.Inject(7, Encode(epoch, Aim));
        Bus.Inject(7, Encode(epoch, Entered));
        Session.Emit(cast);
        Session.Emit(cast, 7);
        Session.Emit(cast with { Kind = EffectKind.ExileFailed }, 0);
        Session.Emit(cast with { Kind = EffectKind.ExileFailed }, 7);
        Session.Emit(new Cast { Kind = EffectKind.ExileReturned }, 0);
        Session.Emit(new Cast { Kind = EffectKind.ExileReturned }, 7);
        Session.Emit(cast with { Kind = EffectKind.ShepherdJump }, 0);
        Session.Emit(cast with { Kind = EffectKind.ShepherdJump }, 7);
        Session.Emit(cast with { Kind = EffectKind.DuelWarning }, 0);
        Session.Emit(cast with { Kind = EffectKind.DuelWarning }, 7);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(inbox.Heard);
        Assert.Empty(Plugin.ReportRequests);
        Assert.Empty(Plugin.ExileRequests);
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Bus.Sent);
        Assert.True(Session.BeginMatch(true));
        Bus.Inject(7, Command(epoch, 1));
        Bus.Inject(7, Command(epoch, 5));
        Assert.Empty(Plugin.ChoiceRequests);
        Bus.Inject(7, Command(Session.Epoch, 1));
        Assert.Equal((7ul, (byte)1), Assert.Single(Plugin.ChoiceRequests));
        LocalView.Received.Clear();
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Assert.Equal(Tasks, Assert.Single(LocalView.Received));
        Press();
        foreach (var kind in Enum.GetValues<EffectKind>())
            Bus.Inject(0, Encode(81, cast with { Kind = kind }));
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        ChangeState(GameState.InLobby);
        ChangeState(GameState.InGame);
        Bus.Inject(0, Encode(82, Match));
        Bus.Inject(0, Encode(82, cast));
        Assert.Equal(cast, Assert.Single(FieldEffects.Events));
        Press();
        Assert.Equal(9, Bus.Sent.Count);
        Assert.Equal(Encode(82, PepperPress), Bus.Sent[4].Bytes);
    }

    [Fact]
    public void ADisabledRestartRetiresTheSessionEvenWithoutALobbyPoll()
    {
        uint old = StartHostRound();
        Assert.False(Session.BeginMatch(false));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(7, Command(old, 1));
        Session.Send(7, Match);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Bus.Sent);
        Assert.True(Session.BeginMatch(true));
        Assert.NotEqual(old, Session.Epoch);
        Bus.Inject(7, Command(old, 1));
        Assert.Empty(Plugin.ChoiceRequests);
    }

    [Fact]
    public void HostCleanupRunsOnceWhenTheLocalViewFailsToReset()
    {
        uint first = StartHostRound();
        var failure = new InvalidOperationException("view reset");
        LocalView.OnOff = () => throw failure;
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(Session.EndHostMatch));
        LocalView.OnOff = null;

        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(1, Plugin.Exits);
        Session.EndHostMatch();
        Assert.Equal(1, Plugin.Exits);
        Assert.Equal(Phase.Off, Assert.Single(LocalView.Received).Phase);

        Assert.NotEqual(first, StartHostRound());
        Session.EndHostMatch();
        Assert.Equal(2, Plugin.Exits);
    }

    [Fact]
    public void EndMatchKeepsBothFailuresInOrderWithoutRepeatingCleanup()
    {
        StartHostRound();
        var view = new InvalidOperationException("view reset");
        var host = new InvalidOperationException("host exit");
        LocalView.OnOff = () => throw view;
        Plugin.ExitFailure = host;

        var errors = Assert.Throws<AggregateException>(Session.EndHostMatch);
        Assert.Collection(errors.InnerExceptions, e => Assert.Same(view, e), e => Assert.Same(host, e));
        Session.EndHostMatch();
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(Phase.Off, Assert.Single(LocalView.Received).Phase);
        Assert.Equal(1, Plugin.Exits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReopeningDuringOffProtectsTheNewHostRound(bool failAfterOpen)
    {
        uint first = StartHostRound(), next = 0;
        var failure = new InvalidOperationException("old view after restart");
        LocalView.OnOff = () =>
        {
            LocalView.OnOff = null;
            Assert.Equal(0u, Session.Epoch);
            next = StartHostRound();
            if (failAfterOpen)
                throw failure;
        };
        if (failAfterOpen)
            Assert.Same(failure, Assert.Throws<InvalidOperationException>(Session.EndHostMatch));
        else
            Session.EndHostMatch();

        Assert.NotEqual(first, next);
        Assert.Equal(next, Session.Epoch);
        Assert.True(Session.Roles);
        Assert.Equal(0, Plugin.Exits);
        Assert.Equal(1, GameManager.instance.CurrentGameState.Subscribers);
        Bus.Inject(7, Command(first, 1));
        Assert.Empty(Plugin.ChoiceRequests);
        Bus.Inject(7, Command(next, 1));
        Assert.Equal((7ul, (byte)1), Assert.Single(Plugin.ChoiceRequests));
        Session.EndHostMatch();
        Assert.Equal(1, Plugin.Exits);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
    }

    [Fact]
    public void EndAndUnloadReleaseExactlyOneHostRoundAndAllHandlers()
    {
        uint first = StartHostRound();
        Session.EndHostMatch();
        Session.EndHostMatch();
        Session.RequestChoice(1);
        Bus.Inject(7, Command(first, 1));
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(1, Plugin.Exits);
        Assert.Equal(Phase.Off, Assert.Single(LocalView.Received).Phase);

        uint second = StartHostRound();
        Assert.NotEqual(first, second);
        Session.Close();
        Session.Close();
        Bus.Inject(7, Command(second, 1));
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(2, Plugin.Exits);
        Assert.Null(Bus.Handler);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(0, _net.DisconnectSubscribers);
    }

    [Fact]
    public void SoloHostCanStartAndNewConnectionsNeedNoAcknowledgement()
    {
        _net.Disconnect(7);
        uint epoch = StartHostRound();
        Session.Send(0, Match);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
        Session.Send(7, Match);
        Assert.Empty(Bus.Sent);
        _net.ConnectedClients.Add(9, new object());
        Session.Send(9, Match);
        Assert.Equal(9ul, Assert.Single(Bus.Sent).Id);
        Bus.Inject(9, Command(epoch, 1));
        _net.Disconnect(9);
        Bus.Inject(9, Command(epoch, 1));
        Assert.Equal((9ul, (byte)1), Assert.Single(Plugin.ChoiceRequests));
        Assert.Equal(epoch, Session.Epoch);
    }

    [Fact]
    public void SessionKeepsAcceptingTheOpeningShepherdAfterARatLeaves()
    {
        _net.ConnectedClients.Add(9, new object());
        _net.ConnectedClients.Add(11, new object());
        uint epoch = StartHostRound();
        var chefs = new ulong[] { 0 };
        int Rats() => _net.ConnectedClients.Count - chefs.Length;
        static bool Enabled(ChefStyle style) => style is ChefStyle.Shepherd or ChefStyle.Hunter;
        var first = JobDraw.Chefs(chefs, Rats(), _ => 0, Enabled)[0];
        var offer = ChefOffer.Draw(first, Rats(), _ => 0, Enabled);
        Assert.Equal(ChefStyle.Shepherd, first);
        Assert.Equal(2, offer.Count);
        var opening = Match with { Job = Job.Chef, Style = offer.At(1) };
        Session.Send(0, opening);
        Assert.Equal(ChefStyle.Shepherd, Assert.Single(LocalView.Received).Style);

        _net.Disconnect(11);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(2, Rats());
        Session.Send(0, opening);
        Assert.Equal(new[] { opening, opening }, LocalView.Received);

        ChangeState(GameState.InLobby);
        Assert.NotEqual(epoch, StartHostRound());
        Assert.Equal(ChefStyle.Hunter, JobDraw.Chefs(chefs, Rats(), _ => 0, Enabled)[0]);
    }

    [Fact]
    public void OnlyTheHostEndsTheDepartingPlayersGripAndKeepsTheOtherControlsLive()
    {
        _net.ConnectedClients.Add(9, new object());
        uint epoch = StartHostRound();
        _net.Disconnect(7);
        Assert.Equal(7ul, Assert.Single(Jobs.EndedStruggles));
        Bus.Inject(7, Command(epoch, 1));
        Bus.Inject(9, Command(epoch, 1));
        Assert.Equal((9ul, (byte)1), Assert.Single(Plugin.ChoiceRequests));
        Assert.Equal(epoch, Session.Epoch);
        _net.ConnectedClients.Add(7, new object());
        ReconnectAsClient();
        Bus.Inject(0, Encode(81, Match));
        _net.Disconnect(9);
        Assert.Equal(7ul, Assert.Single(Jobs.EndedStruggles));
        Assert.Equal(81u, Session.Epoch);
    }

    [Theory]
    [InlineData(GameState.InLobby)]
    [InlineData(GameState.InitializingGame)]
    [InlineData(GameState.GameEnd)]
    public void LeavingTheMatchClearsTheEpochAndRejectsCommands(GameState state)
    {
        uint epoch = StartHostRound();
        ChangeState(state);
        Session.BeginMatch(true);
        Assert.Equal(0u, Session.Epoch);
        Session.RequestChoice(1);
        Bus.Inject(7, Command(epoch, 1));
        Session.Emit(new Cast { Kind = EffectKind.Rat });
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void OnlyAValidServerMatchSnapshotCanSetTheClientEpoch()
    {
        SetClient();
        var frame = Match with
        {
            EscapeLock = 2.5f,
            Cooldown = 35f,
            Cue = Cue.Detected,
            Sequence = 2,
            X = -4.5f,
            Y = .2f,
            Z = 6f,
            CueUntil = 41.25,
            Energy = .625f,
            MoveWait = 7.5f,
            TaskProgress = TaskProgress.PackMatch((int)OvenProgress.Storage, 0, 0, 0, 0)
        };
        byte[] valid = Encode(81, frame);
        Bus.Inject(0, valid);
        ChangeState(GameState.InGame);
        Session.BeginMatch(true);
        Bus.Inject(9, valid);
        Bus.Inject(0, valid, PreviousChannel);
        Bus.Inject(0, Encode(0, frame));
        Bus.Inject(0, Encode(81, default(Frame)));
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Echo }));
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.RecallStart }));
        Bus.Inject(0, Encode(81, frame with { Phase = (Phase)99 }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)(-1) }));
        Bus.Inject(0, Encode(81, frame with { Style = ChefStyle.Exile }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)9 }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)99 }));
        Bus.Inject(0, Encode(81, frame with { CarryBoost = 36 }));
        Bus.Inject(0, Encode(81, frame with { Cue = (Cue)99 }));
        Bus.Inject(0, Encode(81, frame with { Layout = 7 }));
        Bus.Inject(0, Encode(81, frame with { TaskProgress = -1 }));
        Bus.Inject(0, Encode(81, frame with { TaskProgress = 5 }));
        Assert.Empty(LocalView.Received);
        Assert.Empty(FieldEffects.Events);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, valid);
        Assert.Equal(81u, Session.Epoch);
        Bus.Inject(0, Encode(82, frame));
        Bus.Inject(0, Encode(82, default(Frame)));
        Assert.Equal(frame, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(81, default(Frame)));
        Assert.Equal(Phase.Off, LocalView.Received[^1].Phase);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, valid);
        Assert.Equal(0u, Session.Epoch);
    }

    [Fact]
    public void DelayedPacketsFromThePreviousMatchCannotStartTheNextOne()
    {
        StartClientRound();
        ChangeState(GameState.InLobby);
        Assert.Equal(0u, Session.Epoch);
        ChangeState(GameState.InGame);
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, Encode(82, new Cast { Kind = EffectKind.Rat }));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, Encode(82, Match));
        Bus.Inject(0, Encode(81, Match));
        Assert.Equal(82u, Session.Epoch);
        Assert.Equal(new[] { Match, default, Match }, LocalView.Received);
    }

    [Fact]
    public void AClientCanSwitchRoundsBetweenPollsWithoutAcceptingLateCommandsOrEffects()
    {
        StartClientRound();
        var state = GameManager.instance.CurrentGameState;
        var hidden = Match with { Cloak = CloakPhase.Hidden, CloakActor = 9, CloakAt = 22.75 };
        Bus.Inject(0, Encode(81, hidden));
        Assert.Equal(hidden, LocalView.Received[^1]);
        state.Value = GameState.InitializingGame;
        state.Value = GameState.InGame;
        Session.RequestChoice(1);
        Session.Wire.Press(PepperPress);
        Bus.Inject(0, Encode(81, hidden));
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Rat }));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, state.Subscribers);
        Assert.Equal(default(Frame), LocalView.Received[^1]);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, Encode(82, Match));
        Bus.Inject(0, Encode(81, hidden));
        Assert.Equal(Match, LocalView.Received[^1]);
        Assert.Equal(82u, Session.Epoch);
        Assert.Empty(Bus.Sent);
        Session.RequestChoice(1);
        Assert.Equal(Command(82, 1), Assert.Single(Bus.Sent).Bytes);
        Assert.Equal(0, Plugin.Exits);
    }

    [Fact]
    public void ChangingAuthorityCannotReuseThePreviousHostsEpoch()
    {
        uint epoch = StartHostRound();
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Assert.Equal(0u, Session.Epoch);
        Session.RequestChoice(1);
        Bus.Inject(0, Encode(epoch, Match));
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        Session.Poll();
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(1, Plugin.Exits);

        uint next = epoch == 81 ? 82u : 81u;
        Bus.Inject(0, Encode(next, Match));
        Session.EndHostMatch();
        Assert.Equal(next, Session.Epoch);
        _net.IsHost = true;
        _net.LocalClientId = 0;
        Bus.Inject(7, Command(next, 1));
        Session.RequestChoice(1);
        Session.Poll();
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(1, Plugin.Exits);
    }

    [Fact]
    public void AReplacementWorldCannotUseTheOldViewsOrStateCallbacks()
    {
        StartClientRound();
        var previous = GameManager.instance;
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Assert.Equal(0u, Session.Epoch);
        Session.RequestChoice(1);
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Echo }));
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Poll();
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, previous.CurrentGameState.Subscribers);
        Bus.Inject(0, Encode(81, Match));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(82, Match));
        previous.CurrentGameState.Value = GameState.InLobby;
        Assert.Equal(82u, Session.Epoch);
    }

    [Fact]
    public void ReplacingTheMessageBusInvalidatesItsRequestsBeforePolling()
    {
        StartClientRound();
        var old = Bus;
        _net.CustomMessagingManager = new CustomMessagingManager { Injecting = NumbersFirst };
        Assert.Equal(0u, Session.Epoch);
        Session.Wire.Press(PepperPress);
        old.Inject(0, Encode(81, new Cast { Kind = EffectKind.Scarecrow }));
        Assert.Empty(old.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Poll();
        Assert.Null(old.Handler);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(82, Match));
        Assert.Equal(82u, Session.Epoch);
    }

    [Fact]
    public void RebindingTheSameChannelTransfersOnlyTheConnection()
    {
        StartClientRound();
        var next = new NetworkManager { LocalClientId = 7, CustomMessagingManager = Bus };
        NetworkManager.Singleton = next;
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Assert.Equal(0u, Session.Epoch);
        Session.Poll();
        Assert.Equal(0, _net.DisconnectSubscribers);
        Assert.Equal(1, next.DisconnectSubscribers);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(82, Match));
        _net.Disconnect(7);
        Assert.Equal(82u, Session.Epoch);
        Session.Close();
        Assert.Equal(0, next.DisconnectSubscribers);
        Assert.Null(Bus.Handler);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(0, Plugin.Exits);
    }

    [Fact]
    public void DisconnectAndRebindingUnregisterTheOldReceiver()
    {
        StartClientRound();
        _net.Disconnect(_net.LocalClientId);
        Assert.Null(Bus.Handler);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, _net.DisconnectSubscribers);
        _net.IsConnectedClient = true;
        Session.Poll();
        Bus.Inject(0, Encode(92, Match));
        Assert.Equal(92u, Session.Epoch);
        var next = new NetworkManager();
        NetworkManager.Singleton = next;
        Session.Poll();
        Assert.Null(Bus.Handler);
        Assert.Equal(0, _net.DisconnectSubscribers);
        Assert.NotNull(next.CustomMessagingManager.Handler);
        Assert.Equal(0u, Session.Epoch);
        next.CustomMessagingManager.Inject(0, Encode(93, Match));
        Assert.Equal(0u, Session.Epoch);
        GameManager.instance = new GameManager();
        ChangeState(GameState.InGame);
        next.CustomMessagingManager.Inject(0, Encode(93, Tuning.Defaults));
        next.CustomMessagingManager.Inject(0, Encode(93, Match));
        Assert.Equal(93u, Session.Epoch);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OtherModesAndFinishedGamesCannotAcquireAnEpoch(bool roles)
    {
        SetClient();
        ChangeState(GameState.InGame);
        var game = GameManager.instance;
        byte[] packet = Snapshot(81, roles ? Match : Tasks);
        game.IsSpawned = false;
        Bus.Inject(0, packet);
        game.IsSpawned = true;
        game.GameModeVar.Value = GameMode.Coop;
        Bus.Inject(0, packet);
        game.GameModeVar.Value = GameMode.Versus;
        game.InTestModeVar.Value = true;
        Bus.Inject(0, packet);
        game.InTestModeVar.Value = false;
        game.CurrentGameResult.Value = GameResult.Over;
        Bus.Inject(0, packet);
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
    }

    [Fact]
    public void ConnectedClientReceivesTheHostsStateFieldByField()
    {
        uint epoch = StartHostRound();
        var frame = new Frame
        {
            Phase = Phase.Match,
            Job = Job.Puppeteer,
            Actor = (1ul << 40) + 107,
            RotationAt = 172.625,
            CloakActor = (1ul << 40) + 100,
            CloakAt = 128.375,
            Cloak = CloakPhase.Hidden,
            TaskProgress = TaskProgress.PackMatch((int)OvenProgress.Kitchen, TaskProgress.ToiletCode(2, 3), 10, 2, 7),
            PuppetActor = (1ul << 40) + 107,
            PuppetShell = (1ul << 48) + 108,
            GoalLockUntil = 141.125,
            MoleOwnerPlusOne = (1ul << 48) + 10,
            TrapMeters = 12
        };
        var chef = frame with { Actor = frame.CloakActor, Job = Job.Chef, Style = ChefStyle.Cloak, RotationAt = 0 };
        Session.Send(0, chef);
        Assert.Equal(chef, Assert.Single(LocalView.Received));
        LocalView.Received.Clear();
        Session.Send(9, frame);
        Session.Send(7, frame);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, sent.Id);
        Assert.Equal(Session.Channel, sent.Channel);
        Assert.Equal(FrameBytes, sent.Bytes.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(sent.Bytes));
        Assert.Equal(chef.Actor, BitConverter.ToUInt64(sent.Bytes, At<Frame>(nameof(Frame.CloakActor))));
        Assert.Equal(chef.CloakAt, BitConverter.ToDouble(sent.Bytes, At<Frame>(nameof(Frame.CloakAt))));
        Assert.Equal((byte)CloakPhase.Hidden, sent.Bytes[At<Frame>(nameof(Frame.Cloak))]);
        Assert.Equal(frame.TaskProgress, BitConverter.ToInt32(sent.Bytes, At<Frame>(nameof(Frame.TaskProgress))));
        Assert.Equal(new byte[] { 2, 18, 42, 7 }, sent.Bytes[At<Frame>(nameof(Frame.TaskProgress))..At<Frame>(nameof(Frame.RotationAt))]);
        Assert.Equal(frame.RotationAt, BitConverter.ToDouble(sent.Bytes, At<Frame>(nameof(Frame.RotationAt))));
        Assert.Equal(0, sent.Bytes[Wire(nameof(Frame.CarryBoost))]);
        Assert.Equal(frame.PuppetActor, BitConverter.ToUInt64(sent.Bytes, Wire(nameof(Frame.PuppetActor))));
        Assert.Equal(frame.PuppetShell, BitConverter.ToUInt64(sent.Bytes, Wire(nameof(Frame.PuppetShell))));
        Assert.Equal(frame.GoalLockUntil, BitConverter.ToDouble(sent.Bytes, Wire(nameof(Frame.GoalLockUntil))));
        Assert.Equal(frame.MoleOwnerPlusOne, BitConverter.ToUInt64(sent.Bytes, Wire(nameof(Frame.MoleOwnerPlusOne))));
        Assert.Equal(frame.TrapMeters, BitConverter.ToSingle(sent.Bytes, Wire(nameof(Frame.TrapMeters))));

        // 切到新接收端，直接重放房主实际发出的包，避免测试自己编码掩盖发送错误。
        ReconnectAsClient();
        Bus.Inject(NetworkManager.ServerClientId, sent.Bytes);
        var received = Assert.Single(LocalView.Received);
        Assert.Equal(frame, received);
    }

    [Fact]
    public void HunterAndScoutShareTheHuntButKeepPersonalEnergyAndSnareState()
    {
        StartHostRound();
        var hunter = Match with
        {
            Job = Job.Chef,
            Style = ChefStyle.Hunter,
            Actor = 50,
            Layout = 3078,
            HuntUntil = 182.125,
            HuntTier = 4,
            Wait = 26,
            Cooldown = 26
        };
        var scout = Match with
        {
            Job = Job.Scout,
            Energy = 3.625f,
            Struggle = 1,
            Layout = hunter.Layout,
            HuntUntil = hunter.HuntUntil,
            HuntTier = hunter.HuntTier,
            TrapMeters = 12
        };
        Session.Send(0, hunter);
        Assert.Equal(hunter, Assert.Single(LocalView.Received));
        LocalView.Received.Clear();
        var afterRescue = scout with { HuntTier = 2, Energy = 0, Struggle = 0, TrapMeters = 0 };
        var over = afterRescue with { HuntUntil = 0, HuntTier = 0, TrapMeters = 0 };
        var states = new[] { scout, afterRescue, over, over with { TrapMeters = -1 } };
        foreach (var state in states)
            Session.Send(7, state);
        Assert.Equal(states.Length, Bus.Sent.Count);
        byte[] wire = Bus.Sent[0].Bytes;
        Assert.Equal(RoleKeys.Of((Job)1), BitConverter.ToUInt64(wire, RoleAt));
        Assert.Equal(3.625f, BitConverter.ToSingle(wire, At<Frame>(nameof(Frame.Energy))));
        Assert.Equal(1, BitConverter.ToInt32(wire, At<Frame>(nameof(Frame.Struggle))));
        Assert.Equal(3078, BitConverter.ToInt32(wire, At<Frame>(nameof(Frame.Layout))));
        Assert.Equal(182.125, BitConverter.ToDouble(wire, Wire(nameof(Frame.HuntUntil))));
        Assert.Equal(4, wire[Wire(nameof(Frame.HuntTier))]);
        Assert.Equal(12f, BitConverter.ToSingle(wire, Wire(nameof(Frame.TrapMeters))));
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(states, LocalView.Received);
        Assert.Empty(FieldEffects.Events);
    }

    [Theory]
    [InlineData((int)Job.None, 1)]
    [InlineData((int)Job.Scout, 1)]
    [InlineData((int)Job.Trickster, 1)]
    [InlineData((int)Job.Fighter, 7)]
    [InlineData((int)Job.Chef, 0)]
    [InlineData((int)Job.Ghost, 0)]
    [InlineData((int)Job.Glider, 1)]
    [InlineData((int)Job.Shaman, 1)]
    [InlineData((int)Job.Medium, 1)]
    [InlineData((int)Job.Magician, 1)]
    [InlineData((int)Job.Puppeteer, 1)]
    [InlineData((int)Job.Mole, 1)]
    [InlineData((int)Job.Wisp, 1)]
    public void OnlyReadyFightersCanCarryStruggleAcrossPairs(int code, int maximum)
    {
        uint epoch = StartHostRound();
        var job = (Job)code;
        var frame = Match with { Job = job, MoleOwnerPlusOne = job == Job.Mole ? 8ul : 0 };
        var valid = frame with { Struggle = maximum };
        var invalid = new[] { frame with { Struggle = -1 }, frame with { Struggle = maximum + 1 } };
        foreach (var state in invalid)
            Session.Send(7, state);
        Session.Send(7, valid);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(maximum, BitConverter.ToInt32(packet.Bytes, At<Frame>(nameof(Frame.Struggle))));
        ReconnectAsClient();
        foreach (var state in invalid)
            Bus.Inject(0, Encode(epoch, state));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, packet.Bytes);
        foreach (var state in invalid)
            Bus.Inject(0, Encode(epoch, state));
        Assert.Equal(valid, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void RotatingFightersAndEmptyTurnsKeepOnlyProgressAllowedByTheCurrentSkillAndLocks()
    {
        uint epoch = StartHostRound();
        var fighter = Match with { Job = Job.Fighter, RotationAt = 31.5, Struggle = 1 };
        var limited = new[]
        {
            fighter with { Wait = .01f }, fighter with { EscapeLock = .01f },
            fighter with { Wait = 45, EscapeLock = 10 }, fighter with { Job = Job.None }
        };
        foreach (var state in limited)
        {
            Session.Send(0, state with { Struggle = 2 });
            Session.Send(7, state with { Struggle = 2 });
            Session.Send(0, state);
            Session.Send(7, state);
        }
        Assert.Equal(limited, LocalView.Received);
        Assert.Equal(limited.Length, Bus.Sent.Count);
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var state in limited)
            Bus.Inject(0, Encode(epoch, state with { Struggle = 2 }));
        Assert.Equal(0u, Session.Epoch);
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(limited, LocalView.Received);
        var ready = fighter with { Struggle = 7 };
        Bus.Inject(0, Encode(epoch, ready));
        Assert.Equal(ready, LocalView.Received[^1]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(30)]
    public void AFightersPressCountStaysBelowThisMatchsOwnGoalOnBothEnds(byte goal)
    {
        uint epoch = StartHostRound();
        ulong fighterKey = RoleKeys.Of(Job.Fighter);
        int liveGoal = goal;
        Session.StruggleLimit = incoming =>
        {
            if (incoming == null)
                return liveGoal;
            for (int i = 0; i < incoming.Count; i++)
                if (incoming[i].Role == fighterKey)
                    return incoming[i].Values[0];
            return 0;
        };
        try
        {
            var fighter = Match with { Job = Job.Fighter };
            var valid = Enumerable.Range(0, goal).Select(count => fighter with { Struggle = count }).ToArray();
            var done = fighter with { Struggle = goal };
            Session.Send(0, done);
            Session.Send(7, done);
            Assert.Empty(LocalView.Received);
            Assert.Empty(Bus.Sent);
            foreach (var state in valid)
                Session.Send(7, state);
            Assert.Equal(goal, Bus.Sent.Count);
            Session.Wire.Numbers([new RoleValues(fighterKey, [goal])]);
            byte[] numbers = Bus.Sent[^1].Bytes;
            var states = Bus.Sent[..^1].ToArray();
            ReconnectAsClient();
            Bus.Injecting = null;
            Bus.Inject(0, numbers);
            Bus.Inject(0, Encode(epoch, done));
            Assert.Equal(0u, Session.Epoch);
            foreach (var packet in states)
                Bus.Inject(0, packet.Bytes);
            Bus.Inject(0, Encode(epoch, done));
            Assert.Equal(valid, LocalView.Received);
        }
        finally
        {
            Session.StruggleLimit = null;
        }
    }

    [Fact]
    public void EveryLegalPrisonerCountSurvivesHostDeliveryAndTheWire()
    {
        StartHostRound();
        for (byte count = 0; count <= 31; count++)
        {
            var state = Match with { HuntUntil = 45, HuntTier = count };
            Session.Send(0, state);
            Session.Send(7, state);
            Assert.Equal(state, LocalView.Received[count]);
            Assert.Equal(count, Bus.Sent[count].Bytes[Wire(nameof(Frame.HuntTier))]);
        }
        Assert.Equal(32, Bus.Sent.Count);
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(32, LocalView.Received.Count);
        for (byte count = 0; count <= 31; count++)
            Assert.Equal(Match with { HuntUntil = 45, HuntTier = count }, LocalView.Received[count]);
    }

    [Fact]
    public void EveryoneReceivesTheWispBody()
    {
        StartHostRound();
        var chef = Match with { Job = Job.Chef, WispActorPlusOne = 1 };
        var wisp = Match with { Job = Job.Wisp, Actor = 0, WispActorPlusOne = 1 };
        var states = new[]
        {
            chef,
            chef with { WispActorPlusOne = 0 },
            chef with { WispActorPlusOne = (1ul << 48) + 7 },
            wisp,
            Match with { Job = Job.None, WispActorPlusOne = 1 },
            Match with { WispActorPlusOne = 1 },
            Match with { Job = Job.Ghost, WispActorPlusOne = 1 },
            wisp with { Actor = (1ul << 48) + 6, WispActorPlusOne = (1ul << 48) + 7 },
            wisp with { WispActorPlusOne = 0 }
        };
        foreach (var state in states)
        {
            Session.Send(0, state);
            Session.Send(7, state);
        }
        Assert.Equal(states, LocalView.Received);
        LocalView.Received.Clear();
        Assert.Equal(states.Length, Bus.Sent.Count);
        Assert.Equal(RoleKeys.Of((Job)13), BitConverter.ToUInt64(Bus.Sent[^1].Bytes, RoleAt));
        ReconnectAsClient();
        for (int i = 0; i < states.Length; i++)
        {
            byte[] wire = Bus.Sent[i].Bytes;
            Assert.Equal(FrameBytes, wire.Length);
            Assert.Equal(states[i].WispActorPlusOne, BitConverter.ToUInt64(wire, At<Frame>(nameof(Frame.WispActorPlusOne))));
            Bus.Inject(0, wire);
        }
        Assert.Equal(states, LocalView.Received);
        Assert.Equal(1ul, LocalView.Received[3].WispActorPlusOne);
        Assert.Equal(0ul, LocalView.Received[^1].WispActorPlusOne);
    }

    [Fact]
    public void TrialDoorsAndPourStillUseTheSameFourByteSlot()
    {
        ServiceTask.Experimental = true;
        StartHostRound();
        var states = new System.Collections.Generic.List<Frame>();
        foreach (int ovens in new[] { 0, 1, 2, 3, 4, 9 })
            for (int toilets = 0; toilets <= 25; toilets++)
                for (int doors = 0; doors <= 90; doors++)
                {
                    if (doors is >= 4 and <= 7)
                        continue;
                    // 遍历低三字节的所有组合时，轮换高字节，覆盖从空杯到交杯的全部有效值。
                    int pour = states.Count % 118;
                    int packed = TaskProgress.Pack(ovens, toilets, doors, pour);
                    Assert.Equal(ovens | toilets << 8 | doors << 16 | pour << 24, packed);
                    Assert.True(TaskProgress.Valid(packed));
                    Assert.Equal(ovens, TaskProgress.Ovens(packed));
                    Assert.Equal(toilets, TaskProgress.Toilets(packed));
                    Assert.Equal(doors, TaskProgress.Doors(packed));
                    Assert.Equal(pour, TaskProgress.Pour(packed));
                    var state = Match with { TaskProgress = packed, RotationAt = 11.25 };
                    states.Add(state);
                    Session.Send(7, state);
                }
        Assert.Equal(13572, Bus.Sent.Count);
        ReconnectAsClient();
        for (int i = 0; i < states.Count; i++)
        {
            byte[] wire = Bus.Sent[i].Bytes;
            Assert.Equal(FrameBytes, wire.Length);
            Assert.Equal(states[i].TaskProgress, BitConverter.ToInt32(wire, At<Frame>(nameof(Frame.TaskProgress))));
            Bus.Inject(0, wire);
            Assert.Equal(states[i], LocalView.Received[i]);
        }
        Assert.Empty(FieldEffects.Events);
    }

    [Fact]
    public void ListeningAndFollowUpRoundTripThroughTheExistingCueAndDeadlineFields()
    {
        StartHostRound();
        var listening = Match with { Cue = Cue.Listening, CueUntil = 21.5, Sequence = 1 };
        var warning = Match with { Cue = Cue.FollowWindup, CueUntil = 22.5, Sequence = 2 };
        var rooted = warning with { Cue = Cue.Rooted, CueUntil = 23.125 };
        Session.Send(7, listening);
        Session.Send(7, warning);
        Session.Send(7, rooted);
        Assert.Equal(3, Bus.Sent.Count);
        Assert.Equal(10, BitConverter.ToInt32(Bus.Sent[0].Bytes, At<Frame>(nameof(Frame.Cue))));
        Assert.Equal(21.5, BitConverter.ToDouble(Bus.Sent[0].Bytes, At<Frame>(nameof(Frame.CueUntil))));
        Assert.Equal(6, BitConverter.ToInt32(Bus.Sent[1].Bytes, At<Frame>(nameof(Frame.Cue))));
        Assert.Equal(7, BitConverter.ToInt32(Bus.Sent[2].Bytes, At<Frame>(nameof(Frame.Cue))));
        Assert.Equal(23.125, BitConverter.ToDouble(Bus.Sent[2].Bytes, At<Frame>(nameof(Frame.CueUntil))));
        ReconnectAsClient();
        Bus.Inject(0, Bus.Sent[0].Bytes, PreviousChannel);
        Assert.Empty(LocalView.Received);
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { listening, warning, rooted }, LocalView.Received);
    }

    [Fact]
    public void InvalidMatchFieldsAreRejectedBeforeLocalDeliveryOrRemoteAdoption()
    {
        uint epoch = StartHostRound();
        var gunner = Match with { Job = Job.Chef, Style = ChefStyle.Gunslinger };
        var invalid = new[]
        {
            gunner with { GunRecallUntil = -1 }, gunner with { GunRecallUntil = double.NaN },
            gunner with { GunRecallUntil = double.NegativeInfinity }, gunner with { GunRecallUntil = double.PositiveInfinity },
            gunner with { Style = ChefStyle.Listen, GunRecallUntil = 90.125 },
            gunner with { Style = ChefStyle.Exile, GunRecallUntil = 90.125 },
            gunner with { Style = ChefStyle.None, GunRecallUntil = 90.125 },
            gunner with { Job = Job.Scout, GunRecallUntil = 90.125 }, Match with { GunRecallUntil = 90.125 },
            Match with { Duel = Arena, GunRecallUntil = 90.125 },
            new Frame { GunRecallUntil = 90.125 }, new Frame { GunRecallUntil = double.NaN },
            Match with { Energy = -.01f }, Match with { Energy = float.NaN },
            Match with { Energy = float.PositiveInfinity }, Match with { TrapMeters = -2 },
            Match with { Wait = -.01f }, Match with { Wait = float.NaN },
            Match with { Cooldown = -.01f }, Match with { Cooldown = float.NaN },
            Match with { Job = Job.Scout, Cooldown = float.PositiveInfinity },
            Match with { Job = Job.Medium, Cooldown = float.NegativeInfinity },
            Match with { EscapeLock = -.01f }, Match with { EscapeLock = float.NaN }, Match with { EscapeLock = float.PositiveInfinity },
            Match with { WispActorPlusOne = Match.Actor + 1 }, Match with { Job = Job.Wisp, WispActorPlusOne = 1 },
            Match with { Job = Job.Chef, WispActorPlusOne = Match.Actor + 1 },
            Match with { Job = Job.Ghost, Actor = 0, WispActorPlusOne = 1 }, new Frame { WispActorPlusOne = 1 },
            Match with { TrapMeters = -.5f }, Match with { TrapMeters = 12.01f },
            Match with { TrapMeters = .125f }, Match with { TrapMeters = 6.25f },
            Match with { TrapMeters = float.NaN }, Match with { TrapMeters = float.PositiveInfinity },
            Match with { HuntTier = 32 }, Match with { HuntUntil = double.NaN },
            Match with { Cue = (Cue)11 }, Match with { Cue = (Cue)(-1) },
            Match with { Cue = Cue.MoleDown, MoleOwnerPlusOne = 3 },
            Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, Cue = Cue.MoleDown },
            Match with { Job = Job.Chef, Style = ChefStyle.Listen, Cue = Cue.MoleDown, MoleOwnerPlusOne = 3 },
            Match with { BoostUntil = double.NaN }, Match with { BoostUntil = -1 },
            Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, BoostUntil = 11 },
            Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, BoostUntil = 11, Cue = Cue.MoleDown, MoleOwnerPlusOne = 3 },
            Match with { Cue = Cue.Rooted, CueUntil = -1 }, Match with { Cue = Cue.Rooted, CueUntil = double.NaN },
            Match with { Cue = Cue.Rooted, CueUntil = double.NegativeInfinity },
            Match with { Cue = Cue.Rooted, CueUntil = double.PositiveInfinity },
            Match with { Layout = -1 }, Match with { Layout = 3079 }, Match with { Layout = 3080 },
            Match with { TaskProgress = 5 }, Match with { TaskProgress = 10 },
            Match with { TaskProgress = 26 << 8 }, Match with { TaskProgress = 255 << 8 },
            Match with { TaskProgress = 7 << 20 }, Match with { TaskProgress = 128 << 16 },
            Match with { TaskProgress = 15 << 16 | 7 << 20 }, Match with { TaskProgress = 255 << 16 },
            Match with { TaskProgress = 1 << 4 | 1 << 20 },
            Match with { TaskProgress = 21 << 24 }, Match with { TaskProgress = int.MinValue },
            Match with { Style = ChefStyle.Exile }
        };
        foreach (var state in invalid)
        {
            Session.Send(0, state);
            Session.Send(7, state);
        }
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        foreach (var state in invalid)
            Bus.Inject(0, Encode(epoch, state));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var state in invalid)
            Bus.Inject(0, Encode(epoch, state));
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void GunRecallKeepsItsOwnAbsoluteDeadlineAcrossDuelFrames()
    {
        uint epoch = StartHostRound();
        var ready = Match with
        {
            Actor = Arena.Chef,
            Job = Job.Chef,
            Style = ChefStyle.Gunslinger
        };
        var recalled = ready with { GunRecallUntil = 250.125 };
        var dueling = recalled with { Duel = Arena, Cooldown = 30, Wait = 29.5f };
        var frames = new[] { ready, recalled, dueling, recalled with { Wait = 21 }, ready };
        foreach (var frame in frames)
        {
            Session.Send(0, frame);
            Session.Send(7, frame);
        }
        Assert.Equal(frames, LocalView.Received);
        Assert.Equal(frames.Length, Bus.Sent.Count);
        for (int i = 0; i < frames.Length; i++)
        {
            byte[] wire = Bus.Sent[i].Bytes;
            Assert.Equal(FrameBytes, wire.Length);
            Assert.Equal(frames[i].GunRecallUntil, BitConverter.ToDouble(wire, Wire(nameof(Frame.GunRecallUntil))));
        }
        Assert.Equal(Arena.Until, BitConverter.ToDouble(Bus.Sent[2].Bytes, InDuel(nameof(DuelState.Until))));
        Assert.Equal(29.5f, BitConverter.ToSingle(Bus.Sent[2].Bytes, At<Frame>(nameof(Frame.Wait))));
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(frames, LocalView.Received);
        Bus.Inject(0, Encode(epoch, recalled));
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Assert.Equal(default(Frame), LocalView.Received[^1]);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, recalled));
        Assert.Equal(0u, Session.Epoch);
    }

    [Fact]
    public void PoisonAlarmCarriesOnlyThePickupPointToOneRecipient()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var alarm = new Cast { Kind = EffectKind.PoisonAlarm, Actor = 33, Start = 7.25, X = 9.125f, Y = 1, Z = -4 };
        var invalid = new[]
        {
            alarm with { Start = -.01 }, alarm with { Start = double.NaN }, alarm with { Start = double.PositiveInfinity },
            alarm with { X = float.NegativeInfinity }, alarm with { Y = float.NaN }, alarm with { Z = float.PositiveInfinity },
            alarm with { Yaw = 1 }, alarm with { Yaw = float.NaN }
        };
        Session.Emit(alarm);
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 7);
            Session.Emit(cast, 0);
        }
        Session.Emit(alarm, 7);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(Size<Cast>(), packet.Bytes.Length);
        Assert.Equal(18, BitConverter.ToInt32(packet.Bytes, At<Cast>(nameof(Cast.Kind))));
        Assert.Empty(FieldEffects.Events);
        Session.Emit(alarm, 0);
        Assert.Equal(alarm, Assert.Single(FieldEffects.Events));
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.Chef }));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Bus.Inject(9, packet.Bytes);
        Bus.Inject(0, packet.Bytes, PreviousChannel);
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(alarm, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void MoleResultsArePrivateAndUseTheExistingCastLayout()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var point = new Cast
        {
            Kind = EffectKind.MoleMark,
            Actor = (1ul << 47) + 6,
            Start = 24.125,
            X = -3.75f,
            Y = 2,
            Z = .25f
        };
        var self = point with { Actor = Match.Actor, Start = 54.125, X = 1.25f, Y = .5f, Z = -7 };
        var oldMiss = new Cast { Kind = EffectKind.MoleMark, Actor = Match.Actor, Start = 54.125, Yaw = 1 };
        var invalid = new[]
        {
            point with { Start = 0 }, point with { Start = double.NaN }, point with { Start = double.PositiveInfinity },
            point with { X = float.PositiveInfinity }, point with { Y = float.NaN }, point with { Z = float.NegativeInfinity },
            point with { Yaw = -1 }, point with { Yaw = float.NaN }, point with { Yaw = 2 }, point with { Yaw = 1 },
            oldMiss, oldMiss with { X = .01f }, oldMiss with { Y = .01f }, oldMiss with { Z = .01f }
        };
        Session.Emit(point);
        Session.Emit(self);
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 7);
            Session.Emit(cast, 0);
        }
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Bus.Sent);
        Session.Emit(point, 7);
        Session.Emit(self, 7);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(7ul, packet.Id);
            Assert.Equal(Size<Cast>(), packet.Bytes.Length);
            Assert.Equal(17, BitConverter.ToInt32(packet.Bytes, At<Cast>(nameof(Cast.Kind))));
        });
        Assert.Empty(FieldEffects.Events);
        ReconnectAsClient();
        Bus.Inject(0, Bus.Sent[0].Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.Mole, MoleOwnerPlusOne = 8 }));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Bus.Inject(9, Bus.Sent[0].Bytes);
        Bus.Inject(0, Encode(epoch + 1, point));
        Assert.Empty(FieldEffects.Events);
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { point, self }, FieldEffects.Events);
    }

    [Theory]
    [InlineData(33ul, 0f)]
    [InlineData(0ul, 359.999f)]
    [InlineData((1ul << 48) + 7, 182.25f)]
    [InlineData(0ul, -1f)]
    public void ShepherdJumpSendsThePrivateDeadlineAndLandingOrBlockOnlyToTheChef(ulong actor, float yaw)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var chef = Match with
        {
            Actor = actor,
            Job = Job.Chef,
            Style = ChefStyle.Shepherd,
            MoleOwnerPlusOne = 1,
            BoostUntil = 17.25
        };
        var landing = new Cast
        {
            Kind = EffectKind.ShepherdJump,
            Actor = chef.Actor,
            Start = chef.BoostUntil,
            X = yaw == -1 ? 0 : -2.5f,
            Y = yaw == -1 ? 0 : .125f,
            Z = yaw == -1 ? 0 : 6.75f,
            Yaw = yaw
        };
        Session.Send(0, chef);
        Session.Send(7, chef with { MoleOwnerPlusOne = 8 });
        Session.Emit(landing);
        Session.Emit(landing, 99);
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Send(7, chef);
        Session.Emit(landing, 7);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(7ul, packet.Id);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        });
        Assert.Empty(FieldEffects.Events);
        byte[] open = Bus.Sent[0].Bytes;
        byte[] cast = Bus.Sent[1].Bytes;
        Assert.Equal(FrameBytes, open.Length);
        Assert.Equal(17.25, BitConverter.ToDouble(open, At<Frame>(nameof(Frame.BoostUntil))));
        Assert.Equal(Size<Cast>(), cast.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(cast, 0));
        Assert.Equal(16, BitConverter.ToInt32(cast, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(chef.Actor, BitConverter.ToUInt64(cast, At<Cast>(nameof(Cast.Actor))));
        Assert.Equal(chef.BoostUntil, BitConverter.ToDouble(cast, At<Cast>(nameof(Cast.Start))));
        Assert.Equal(landing.X, BitConverter.ToSingle(cast, At<Cast>(nameof(Cast.X))));
        Assert.Equal(landing.Y, BitConverter.ToSingle(cast, At<Cast>(nameof(Cast.Y))));
        Assert.Equal(landing.Z, BitConverter.ToSingle(cast, At<Cast>(nameof(Cast.Z))));
        Assert.Equal(yaw, BitConverter.ToSingle(cast, At<Cast>(nameof(Cast.Yaw))));
        ReconnectAsClient();
        Bus.Inject(0, cast);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, open);
        Bus.Inject(9, cast);
        Bus.Inject(0, cast, PreviousChannel);
        Bus.Inject(0, Encode(epoch + 1, landing));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, cast);
        Assert.Equal(chef, Assert.Single(LocalView.Received));
        Assert.Equal(landing, Assert.Single(FieldEffects.Events));
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Bus.Inject(0, cast);
        Assert.Single(FieldEffects.Events);
    }

    [Fact]
    public void ShepherdJumpRejectsInvalidWindowsPositionsHeadingsAndContradictoryBlocks()
    {
        uint epoch = StartHostRound();
        var jump = new Cast { Kind = EffectKind.ShepherdJump, Actor = 0, Start = 4.75, X = 2, Y = .5f, Z = -1, Yaw = 30 };
        var blocked = jump with { X = 0, Y = 0, Z = 0, Yaw = -1 };
        var origin = blocked with { Yaw = 0 };
        Cast[] invalid =
        [
            jump with { Start = 0 }, jump with { Start = -.01 }, jump with { Start = double.NaN },
            jump with { Start = double.PositiveInfinity }, jump with { Start = double.NegativeInfinity },
            jump with { X = float.NaN }, jump with { Y = float.NegativeInfinity }, jump with { Z = float.PositiveInfinity },
            jump with { Yaw = -.001f }, jump with { Yaw = -2 }, jump with { Yaw = 360 }, jump with { Yaw = 720 },
            jump with { Yaw = float.NaN }, jump with { Yaw = float.PositiveInfinity }, jump with { Yaw = float.NegativeInfinity },
            blocked with { X = .001f }, blocked with { Y = -.001f }, blocked with { Z = .001f },
            blocked with { X = float.NaN }, blocked with { Start = 0 }, blocked with { Start = double.PositiveInfinity }
        ];
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 0);
            Session.Emit(cast, 7);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(jump, 0);
        Session.Emit(blocked, 0);
        Session.Emit(origin, 0);
        Assert.Empty(Bus.Sent);
        Assert.Equal(new[] { jump, blocked, origin }, FieldEffects.Events);
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        var chef = Match with
        {
            Actor = jump.Actor,
            Job = Job.Chef,
            Style = ChefStyle.Shepherd,
            MoleOwnerPlusOne = 1,
            BoostUntil = jump.Start
        };
        Bus.Inject(0, Encode(epoch, chef));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, Encode(epoch, jump));
        Bus.Inject(0, Encode(epoch, blocked));
        Bus.Inject(0, Encode(epoch, origin));
        Assert.Equal(new[] { jump, blocked, origin }, FieldEffects.Events);
    }

    [Fact]
    public void OnlyTheShepherdCanReceiveTheMoleReplacementCue()
    {
        uint epoch = StartHostRound();
        var down = Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, Cue = Cue.MoleDown, MoleOwnerPlusOne = 1 };
        Session.Send(0, down);
        Session.Send(7, down with { MoleOwnerPlusOne = 8 });
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        Session.Send(7, down);
        byte[] wire = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(FrameBytes, wire.Length);
        Assert.Equal(9, BitConverter.ToInt32(wire, At<Frame>(nameof(Frame.Cue))));
        Assert.Equal(1ul, BitConverter.ToUInt64(wire, Wire(nameof(Frame.MoleOwnerPlusOne))));
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, down with { MoleOwnerPlusOne = 8 }));
        Bus.Inject(0, Encode(epoch, down with { Job = Job.None }));
        Bus.Inject(0, Encode(epoch, down with { Style = ChefStyle.None }));
        Bus.Inject(9, wire);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, wire);
        Assert.Equal(down, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void ChefAndMoleCodesReachTheIntendedClient()
    {
        StartHostRound();
        var chef = Match with { Job = Job.Chef };
        var states = new[]
        {
            chef with { Style = ChefStyle.Shepherd, MoleOwnerPlusOne = 1 },
            chef with { Style = ChefStyle.Hunter, HuntUntil = 82, HuntTier = 1 },
            chef with { Style = ChefStyle.None },
            Match with { Job = Job.Mole, MoleOwnerPlusOne = 8 },
            chef with { Style = ChefStyle.Gunslinger }, chef with { Style = ChefStyle.Exile }
        };
        foreach (var state in states)
            Session.Send(7, state);
        Assert.Equal(states.Length, Bus.Sent.Count);
        Assert.Equal(RoleKeys.Of((ChefStyle)3), BitConverter.ToUInt64(Bus.Sent[0].Bytes, RoleAt));
        Assert.Equal(1ul, BitConverter.ToUInt64(Bus.Sent[0].Bytes, Wire(nameof(Frame.MoleOwnerPlusOne))));
        Assert.Equal(RoleKeys.Of((ChefStyle)4), BitConverter.ToUInt64(Bus.Sent[1].Bytes, RoleAt));
        Assert.Equal(RoleKeys.Of((ChefStyle)5), BitConverter.ToUInt64(Bus.Sent[2].Bytes, RoleAt));
        Assert.Equal(RoleKeys.Of((Job)11), BitConverter.ToUInt64(Bus.Sent[3].Bytes, RoleAt));
        Assert.Equal(8ul, BitConverter.ToUInt64(Bus.Sent[3].Bytes, Wire(nameof(Frame.MoleOwnerPlusOne))));
        Assert.Equal(RoleKeys.Of((ChefStyle)6), BitConverter.ToUInt64(Bus.Sent[4].Bytes, RoleAt));
        Assert.Equal(RoleKeys.Of((ChefStyle)7), BitConverter.ToUInt64(Bus.Sent[5].Bytes, RoleAt));
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(states, LocalView.Received);
    }

    [Fact]
    public void OnlyTheNamedRecipientCanReceiveTheMoleAbilityEvenWhenTheHostIsTheMole()
    {
        uint epoch = StartHostRound();
        var missing = Match with { Job = Job.Mole };
        var host = missing with { MoleOwnerPlusOne = 1 };
        var guest = missing with { MoleOwnerPlusOne = 8 };
        Session.Send(0, missing);
        Session.Send(7, missing);
        Session.Send(0, guest);
        Session.Send(7, host);
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        Session.Send(0, host);
        Assert.Equal(host, Assert.Single(LocalView.Received));
        LocalView.Received.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, missing));
        Bus.Inject(0, Encode(epoch, host));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, guest));
        Bus.Inject(0, Encode(epoch, host));
        Assert.Equal(guest, Assert.Single(LocalView.Received));
        var ghost = guest with { Job = Job.Ghost };
        Bus.Inject(0, Encode(epoch, ghost));
        Assert.Equal(ghost, LocalView.Received[^1]);
    }

    [Theory]
    [InlineData(0, 9)]
    [InlineData(9, 0)]
    public void ObserversReceiveBothPuppetBodiesAndTheirReleaseInSnapshots(ulong actor, ulong shell)
    {
        StartHostRound();
        var idle = Match;
        var active = idle with { PuppetActor = actor, PuppetShell = shell };
        Session.Send(7, active);
        Session.Send(7, idle);
        Assert.Equal(2, Bus.Sent.Count);
        ReconnectAsClient();
        Bus.Inject(0, Bus.Sent[0].Bytes);
        Bus.Inject(9, Bus.Sent[1].Bytes);
        Assert.Equal(active, Assert.Single(LocalView.Received));
        Bus.Inject(0, Bus.Sent[1].Bytes);
        Assert.Equal(new[] { active, idle }, LocalView.Received);
        Assert.Empty(FieldEffects.Events);
    }

    [Fact]
    public void ABodyCannotBeItsOwnPuppetShellOnEitherEnd()
    {
        uint epoch = StartHostRound();
        var invalid = Match with { PuppetActor = 9, PuppetShell = 9 };
        Session.Send(0, invalid);
        Session.Send(7, invalid);
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match));
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void OnlyServerSnapshotsCanChangeCloakPhaseIncludingAtZeroTimeAndActorId()
    {
        StartHostRound();
        var entering = Match with
        {
            Actor = 0,
            Job = Job.Chef,
            Style = ChefStyle.Cloak,
            CarryBoost = 35,
            CloakActor = 0,
            CloakAt = 0,
            Cloak = CloakPhase.Entering
        };
        var states = new[]
        {
            entering,
            entering with { Cloak = CloakPhase.Hidden },
            entering with { Cloak = CloakPhase.Leaving, CloakAt = 37.125 },
            entering with { Cloak = CloakPhase.None, Wait = 30 }
        };
        foreach (var state in states)
            Session.Send(7, state);
        Assert.Equal(states.Length, Bus.Sent.Count);
        Assert.Equal(35, Bus.Sent[0].Bytes[Wire(nameof(Frame.CarryBoost))]);
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
        {
            Bus.Inject(7, packet.Bytes);
            Bus.Inject(0, packet.Bytes);
        }
        Assert.Equal(states, LocalView.Received);
        Assert.Empty(FieldEffects.Events);
    }

    [Theory]
    [InlineData(nameof(Frame.Cloak), 4)]
    [InlineData(nameof(Frame.Cloak), 255)]
    [InlineData(nameof(Frame.HuntTier), 32)]
    [InlineData(nameof(Frame.HuntTier), 255)]
    public void InvalidCloakPhaseOrHuntTierCannotStartOrReplaceAView(string field, byte invalid)
    {
        SetClient();
        ChangeState(GameState.InGame);
        var chef = Match with { Job = Job.Chef, Style = ChefStyle.Cloak };
        byte[] bad = Encode(81, chef);
        bad[Wire(field)] = invalid;
        Bus.Inject(0, bad);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(81, chef));
        Bus.Inject(0, bad);
        Assert.Equal(chef, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void RotationCarriesTheCurrentSkillOrNoneButNeverTheDrawCode()
    {
        uint epoch = StartHostRound();
        var invalid = Match with { Job = Job.Wildcard, RotationAt = 60 };
        Session.Send(0, invalid);
        Session.Send(7, invalid);
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        var waiting = Match with { Job = Job.None, RotationAt = 60 };
        Session.Send(7, waiting);
        var sent = Assert.Single(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, sent.Bytes);
        Assert.Equal(waiting, Assert.Single(LocalView.Received));
        var next = Match with { Job = Job.Scout, RotationAt = 90 };
        Bus.Inject(0, Encode(epoch, next));
        Assert.Equal(next, LocalView.Received[^1]);
    }

    [Theory]
    [InlineData(-1d)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    public void InvalidRotationCloakGoalLockOrHuntTimesCannotSetOrReplaceTheSnapshot(double time)
    {
        SetClient();
        ChangeState(GameState.InGame);
        var rotation = Encode(81, Match with { RotationAt = time });
        var cloak = Encode(81, Match with { Cloak = CloakPhase.Hidden, CloakActor = 12, CloakAt = time });
        var goalLock = Encode(81, Match with { GoalLockUntil = time });
        var hunt = Encode(81, Match with { HuntUntil = time });
        Bus.Inject(0, rotation);
        Bus.Inject(0, cloak);
        Bus.Inject(0, goalLock);
        Bus.Inject(0, hunt);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, rotation);
        Bus.Inject(0, cloak);
        Bus.Inject(0, goalLock);
        Bus.Inject(0, hunt);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void HostRoutesOnlyConnectedSendersAndTheCurrentCommand()
    {
        var inbox = Listen();
        uint epoch = StartHostRound();
        byte[] action = Command(epoch, 1);
        for (int code = 5; code <= byte.MaxValue; code++)
        {
            Bus.Inject(7, Command(epoch, (byte)code));
            Session.RequestChoice((byte)code);
        }
        Bus.Inject(7, Command(epoch - 1, 1));
        foreach (string channel in OtherChannels())
        {
            Bus.Inject(7, action, channel);
            Bus.Inject(7, Direction(epoch, 44), channel);
        }
        Bus.Inject(7, Encode(epoch, Match));
        Bus.Inject(0, action);
        Bus.Inject(9, action);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(inbox.Heard);
        Bus.Inject(7, action);
        Session.RequestChoice(1);
        Assert.Equal(new[] { (7ul, (byte)1), (0ul, (byte)1) }, Plugin.ChoiceRequests);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void MediumPressPacketsRouteBySenderEpochAndRejectLegacyAfterlifeByte()
    {
        var inbox = Listen();
        uint epoch = StartHostRound();
        var press = new RolePress(RoleKeys.Of(Job.Medium), NetworkManager.Singleton.ServerTime.Time, new(1, 2, 3), new(0, 0, 1), 42);
        byte[] packet = Encode(epoch, press);
        byte[] legacy = Command(epoch, 5);
        byte[] normal = Command(epoch, 1);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
        Bus.Inject(7, packet, PreviousChannel);
        Bus.Inject(7, Encode(0, press));
        Bus.Inject(7, legacy);
        Session.RequestChoice(5);
        Assert.Empty(inbox.Heard);
        Assert.Empty(Plugin.ChoiceRequests);
        // 三选一另走一条，通灵师的离体、归位与借尸都走 RolePress。
        Bus.Inject(7, normal);
        Session.RequestChoice(1);
        Assert.Equal(new[] { (7ul, (byte)1), (0ul, (byte)1) }, Plugin.ChoiceRequests);
        Session.Wire.Press(press);
        Bus.Inject(7, packet);
        Bus.Inject(7, packet);
        Assert.Equal(new object[] { ("press", 0ul, press), ("press", 7ul, press), ("press", 7ul, press) }, inbox.Heard);
        Assert.Empty(Bus.Sent);
        _net.Disconnect(7);
        Bus.Inject(7, packet);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, normal);
        Bus.Inject(7, packet);
        ChangeState(GameState.GameEnd);
        Session.Wire.Press(press);
        Assert.Equal(3, inbox.Heard.Count);
        Assert.Equal(2, Plugin.ChoiceRequests.Count);
    }

    [Fact]
    public void ClientSendsRolePressAcrossMediumBodyChangesAndDropsLegacyActionByte()
    {
        SetClient();
        ChangeState(GameState.InGame);
        var leave = new RolePress(RoleKeys.Of(Job.Medium), 10, new(0, 1, 0), new(0, 0, 1), 0);
        var revive = new RolePress(RoleKeys.Of(Job.Medium), 20, new(2, 1, 0), new(0, 0, 1), 19);
        var again = new RolePress(RoleKeys.Of(Job.Medium), 30, new(3, 1, 0), new(0, 0, 1), 0);
        Session.Wire.Press(leave);
        var living = Match with { Actor = 0, Job = Job.Medium };
        // 首死可借尸时，受控幽灵仍收到通灵师身份，且无主动离体截止时刻。
        var dead = living with { Actor = (1ul << 48) + 17 };
        var revived = living with { Actor = 18 };
        Bus.Inject(0, Encode(81, living));
        Session.Wire.Press(leave);
        Bus.Inject(0, Encode(81, dead));
        for (int action = 5; action <= byte.MaxValue; action++)
            Session.RequestChoice((byte)action);
        Session.Wire.Press(revive);
        Bus.Inject(0, Encode(81, revived));
        Session.Wire.Press(again);
        Bus.Inject(0, Encode(81, default(Frame)));
        Session.Wire.Press(again);
        RolePress[] expected = [leave, revive, again];
        Assert.Equal(expected.Length, Bus.Sent.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            var packet = Bus.Sent[i];
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(Encode(81, expected[i]), packet.Bytes);
        }
        Assert.Equal(new[] { living, dead, revived, default(Frame) }, LocalView.Received);
        Assert.Empty(Plugin.ChoiceRequests);
    }

    [Fact]
    public void ChefRequestsAreSeparateFromCastingAndBoundToTheirSenderAndEpoch()
    {
        uint epoch = StartHostRound();
        foreach (byte action in new byte[] { 4, 1, 2, 3 })
        {
            byte[] packet = Command(epoch, action);
            Bus.Inject(0, packet);
            Bus.Inject(9, packet);
            Bus.Inject(7, packet, PreviousChannel);
            Bus.Inject(7, Command(epoch - 1, action));
            Assert.Empty(Plugin.ChoiceRequests);
            Bus.Inject(7, packet);
            Session.RequestChoice(action);
            Assert.Equal(new[] { (7ul, action), (0ul, action) }, Plugin.ChoiceRequests);
            Plugin.ChoiceRequests.Clear();
        }
        Session.RequestChoice(5);
        Session.RequestChoice(byte.MaxValue);
        _net.Disconnect(7);
        Bus.Inject(7, Command(epoch, 4));
        ChangeState(GameState.GameEnd);
        Session.RequestChoice(1);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void ClientSendsChefRequestsOnlyToTheCurrentServer()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestChoice(4);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Chef, Style = ChefStyle.Listen }));
        byte[] actions = { 4, 1, 2, 3 };
        foreach (byte action in actions)
            Session.RequestChoice(action);
        Session.RequestChoice(5);
        Session.RequestChoice(byte.MaxValue);
        ChangeState(GameState.InLobby);
        Session.RequestChoice(2);
        Assert.Equal(actions.Length, Bus.Sent.Count);
        for (int i = 0; i < actions.Length; i++)
        {
            var packet = Bus.Sent[i];
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(Command(81, actions[i]), packet.Bytes);
        }
        Assert.Empty(Plugin.ChoiceRequests);
    }

    [Theory]
    [InlineData((int)ChefStyle.None)]
    [InlineData((int)ChefStyle.Cloak)]
    [InlineData((int)ChefStyle.Exile)]
    [InlineData((int)ChefStyle.Gambler)]
    public void ChefOfferUsesOnePrivateCastAndCannotOpenOrCrossSessions(int third)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var offer = new Cast
        {
            Kind = EffectKind.ChefChoice,
            Actor = (1ul << 48) + 33,
            Start = 48.125,
            X = (int)ChefStyle.Scarecrow,
            Y = (int)ChefStyle.Listen,
            Z = third
        };
        Session.Emit(offer, 7);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(Size<Cast>(), packet.Bytes.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(packet.Bytes, 0));
        Assert.Equal(15, BitConverter.ToInt32(packet.Bytes, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(offer.Actor, BitConverter.ToUInt64(packet.Bytes, At<Cast>(nameof(Cast.Actor))));
        Assert.Equal(48.125, BitConverter.ToDouble(packet.Bytes, At<Cast>(nameof(Cast.Start))));
        Assert.Equal(1f, BitConverter.ToSingle(packet.Bytes, At<Cast>(nameof(Cast.X))));
        Assert.Equal(0f, BitConverter.ToSingle(packet.Bytes, At<Cast>(nameof(Cast.Y))));
        Assert.Equal((float)third, BitConverter.ToSingle(packet.Bytes, At<Cast>(nameof(Cast.Z))));
        Assert.Equal(0f, BitConverter.ToSingle(packet.Bytes, At<Cast>(nameof(Cast.Yaw))));
        Assert.Empty(FieldEffects.Events);

        ReconnectAsClient();
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Actor = offer.Actor, Job = Job.Chef, Style = ChefStyle.Scarecrow }));
        Bus.Inject(9, packet.Bytes);
        Bus.Inject(0, packet.Bytes, PreviousChannel);
        Bus.Inject(0, Encode(epoch - 1, offer));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, packet.Bytes);
        ChangeState(GameState.GameEnd);
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(offer, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void ClientSendsActionsAndPressesOnlyAfterTheFirstSnapshot()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestChoice(1);
        Session.Wire.Press(PepperPress);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Chef, Style = ChefStyle.Hunter }));
        Session.RequestChoice(1);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Trickster }));
        Session.Wire.Press(PepperPress);
        ChangeState(GameState.GameEnd);
        Session.RequestChoice(1);
        Session.Wire.Press(PepperPress);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(Session.Channel, packet.Channel);
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        });
        Assert.Equal(Command(81, 1), Bus.Sent[0].Bytes);
        Assert.Equal(Encode(81, PepperPress), Bus.Sent[1].Bytes);
    }

    [Fact]
    public void PressesCannotCrossWorldModeOrAuthorityBoundariesBetweenPolls()
    {
        var inbox = Listen();
        uint epoch = StartHostRound();
        var game = GameManager.instance;
        _net.ConnectedClients.Add(19, new object());
        var press = Heading(42.25f);
        byte[] input = Encode(epoch, press);
        game.GameModeVar.Value = GameMode.Coop;
        Bus.Inject(19, input);
        game.GameModeVar.Value = GameMode.Versus;
        game.InTestModeVar.Value = true;
        Bus.Inject(19, input);
        game.InTestModeVar.Value = false;
        game.IsSpawned = false;
        Bus.Inject(19, input);
        game.IsSpawned = true;
        _net.IsHost = false;
        Bus.Inject(19, input);
        _net.IsHost = true;
        Assert.Empty(inbox.Heard);
        Bus.Inject(19, input);
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Bus.Inject(19, input);
        Session.Poll();
        Bus.Inject(19, input);
        Assert.Equal(("press", 19ul, press), Assert.Single(inbox.Heard));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void HostRoutesPressesOnlyFromAConnectedSenderDuringTheMatch()
    {
        var inbox = Listen();
        uint epoch = StartHostRound();
        var valid = Direction(epoch, 359.99f);
        Bus.Inject(0, valid);
        Bus.Inject(9, valid);
        Bus.Inject(7, Direction(epoch - 1, 0));
        foreach (float yaw in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            Bus.Inject(7, Direction(epoch, yaw));
        Assert.Empty(inbox.Heard);
        Bus.Inject(7, valid);
        _net.Disconnect(7);
        Bus.Inject(7, valid);
        _net.ConnectedClients.Add(7, new object());
        ChangeState(GameState.GameEnd);
        Bus.Inject(7, valid);
        ChangeState(GameState.InGame);
        Bus.Inject(7, valid);
        Assert.Equal(("press", 7ul, Heading(359.99f)), Assert.Single(inbox.Heard));
        Assert.Empty(Bus.Sent);
        Assert.Empty(Plugin.ChoiceRequests);
    }

    // 分身只用按键里的水平朝向。
    private static RolePress Heading(float yaw)
    {
        double angle = yaw * Math.PI / 180;
        return new RolePress(RoleKeys.Of(Job.Trickster), NetworkManager.Singleton.ServerTime.Time, default,
            new UnityEngine.Vector3((float)Math.Sin(angle), 0, (float)Math.Cos(angle)), 0);
    }

    private static byte[] Direction(uint epoch, float yaw) => Encode(epoch, Heading(yaw));

    private static byte[] Encode(uint epoch, in RolePress press) => Encode(epoch, new PressMessage(press));

    [Fact]
    public void ClientReportCarriesOnlyTheCurrentEpochBodyAndCameraToTheServer()
    {
        SetClient();
        ChangeState(GameState.InGame);
        var view = Camera;
        Session.RequestReport(view);
        Bus.Inject(0, Encode(81, view));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Mole, Actor = view.Actor, MoleOwnerPlusOne = 8 }));
        Session.RequestReport(view);
        Bus.Inject(0, Encode(81, view));
        ChangeState(GameState.GameEnd);
        Session.RequestReport(view);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(TestProtocol.Channel, sent.Channel);
        Assert.Equal(NetworkManager.ServerClientId, sent.Id);
        Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
        Assert.Equal(Size<MoleView>(), sent.Bytes.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(sent.Bytes, 0));
        Assert.Equal(view.Actor, BitConverter.ToUInt64(sent.Bytes, At<MoleView>(nameof(MoleView.Actor))));
        Assert.Equal(view.Yaw, BitConverter.ToSingle(sent.Bytes, At<MoleView>(nameof(MoleView.Yaw))));
        Assert.Equal(view.Pitch, BitConverter.ToSingle(sent.Bytes, At<MoleView>(nameof(MoleView.Pitch))));
        Assert.Equal(view.Distance, BitConverter.ToSingle(sent.Bytes, At<MoleView>(nameof(MoleView.Distance))));
        Assert.Equal(view.Fov, BitConverter.ToSingle(sent.Bytes, At<MoleView>(nameof(MoleView.Fov))));
        Assert.Equal(view.Aspect, BitConverter.ToSingle(sent.Bytes, At<MoleView>(nameof(MoleView.Aspect))));
        Assert.Empty(Plugin.ReportRequests);
        Assert.Empty(FieldEffects.Events);
    }

    [Fact]
    public void HostRoutesReportsFromTheCurrentConnectionOrLocalPlayerWithoutBroadcastingThem()
    {
        uint epoch = StartHostRound();
        var view = Camera;
        var packet = Encode(epoch, view);
        Bus.Inject(0, packet);
        Bus.Inject(9, packet);
        Bus.Inject(7, packet, PreviousChannel);
        Bus.Inject(7, Encode(0, view));
        Bus.Inject(7, Encode(epoch - 1, view));
        Assert.Empty(Plugin.ReportRequests);
        Bus.Inject(7, packet);
        _net.Disconnect(7);
        Bus.Inject(7, packet);
        var local = view with { Actor = 0, Distance = 0 };
        Session.RequestReport(local);
        ChangeState(GameState.GameEnd);
        Session.RequestReport(local);
        Assert.Equal(new[] { (7ul, view), (0ul, local) }, Plugin.ReportRequests);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void InvalidReportParametersAreDroppedOnSendReceiveAndLocalDispatch()
    {
        uint epoch = StartHostRound();
        var invalid = new[]
        {
            Camera with { Yaw = float.NaN }, Camera with { Yaw = 360 }, Camera with { Yaw = -.01f },
            Camera with { Pitch = float.PositiveInfinity }, Camera with { Pitch = -90.01f },
            Camera with { Distance = float.NaN }, Camera with { Distance = -.01f }, Camera with { Distance = 64.01f },
            Camera with { Fov = 0 }, Camera with { Fov = 120.01f }, Camera with { Fov = float.NegativeInfinity },
            Camera with { Aspect = .19f }, Camera with { Aspect = 5.01f }, Camera with { Aspect = float.NaN }
        };
        foreach (var view in invalid)
        {
            Bus.Inject(7, Encode(epoch, view));
            Session.RequestReport(view);
        }
        Assert.Empty(Plugin.ReportRequests);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, Encode(81, Match with { Job = Job.Mole, Actor = Camera.Actor, MoleOwnerPlusOne = 8 }));
        Assert.Equal(81u, Session.Epoch);
        foreach (var view in invalid)
            Session.RequestReport(view);
        Assert.Empty(Bus.Sent);
        Assert.Empty(Plugin.ReportRequests);
    }

    [Fact]
    public void ChallengesAndShotsKeepTheirSenderAndRoundOnTheWayToTheGunslinger()
    {
        var inbox = Listen();
        Session.Wire.Press(Challenge(Aim));
        Assert.Empty(inbox.Heard);
        uint epoch = StartHostRound();
        var shot = Aim with { Target = Arena.Gun, Shot = 1, Until = Arena.Until, X = 30, Dx = 0, Dy = 0, Dz = 1 };
        byte[] wire = Encode(epoch, shot);
        Bus.Inject(7, wire, PreviousChannel);
        Bus.Inject(0, wire);
        Bus.Inject(9, wire);
        Bus.Inject(7, Encode(epoch ^ 1, shot));
        Assert.Empty(inbox.Heard);
        Session.Wire.Press(Challenge(Aim));
        Shoot(shot);
        Bus.Inject(7, Encode(epoch, Aim));
        Bus.Inject(7, wire);
        object Fired(ulong sender) => ("send", sender, RoleKeys.Of(ChefStyle.Gunslinger), Shot, Convert.ToHexString(RoleData.Pack(shot)));
        Assert.Equal(new[] { ("press", 0ul, Challenge(Aim)), Fired(0), ("press", 7ul, Challenge(Aim)), Fired(7) }, inbox.Heard);
        Assert.Empty(Bus.Sent);
        _net.Disconnect(7);
        Bus.Inject(7, wire);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, wire);
        GameManager.instance.CurrentGameResult.Value = GameResult.Over;
        Session.Wire.Press(Challenge(Aim));
        Bus.Inject(7, Encode(epoch, Aim));
        Assert.Equal(4, inbox.Heard.Count);
    }

    [Fact]
    public void ClientBindsTheRayTargetAndRemainingAmmoToTheCurrentRoundAndDuel()
    {
        SetClient();
        ChangeState(GameState.InGame);
        var inbox = Listen();
        Session.Wire.Press(Challenge(Aim));
        Bus.Inject(0, Encode(81, Aim));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(Bus.Sent);
        var chef = Match with { Actor = Arena.Chef, Job = Job.Chef, Style = ChefStyle.Gunslinger };
        Bus.Inject(0, Encode(81, chef));
        Session.Wire.Press(Challenge(Aim));
        Bus.Inject(0, Encode(81, chef with { Duel = Arena }));
        var shot = Aim with { Target = Arena.Gun, Shot = 3, Until = Arena.Until, X = 35 };
        Shoot(shot);
        _net.Disconnect(0);
        Shoot(shot);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(Encode(81, Aim), Bus.Sent[0].Bytes);
        Assert.Equal(Encode(81, shot), Bus.Sent[1].Bytes);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
        });
        Assert.DoesNotContain(inbox.Heard, item => item is ValueTuple<string, ulong, RolePress>);
        Assert.Equal(Phase.Off, LocalView.Received[^1].Phase);
    }

    [Fact]
    public void MalformedDuelRaysCannotReachTheHostOrCountAsAShot()
    {
        uint epoch = StartHostRound();
        var inbox = Listen();
        DuelRequest[] invalid =
        [
            default, Aim with { Shot = DuelState.MaxShots + 1, Until = Arena.Until }, Aim with { Shot = 255, Until = Arena.Until },
            Aim with { Until = Arena.Until }, Aim with { Shot = 1 }, Aim with { Shot = 1, Until = -1 },
            Aim with { Shot = 2, Until = double.NaN }, Aim with { Shot = 3, Until = double.PositiveInfinity },
            Aim with { X = float.NaN },
            Aim with { Y = float.NegativeInfinity }, Aim with { Z = float.PositiveInfinity },
            Aim with { Dx = float.NaN }, Aim with { Dy = float.PositiveInfinity },
            Aim with { Dz = float.MaxValue }, Aim with { Dx = .5f }, Aim with { Dy = 1.2f }
        ];
        foreach (var request in invalid)
        {
            // 枪手收到一枪先查 Valid。挑战是一次按键，本来就不带开枪的截止时刻，镜头在收包时查。
            Assert.False(request.Valid);
            if (request.Shot == 0 && request.Until == 0)
                Bus.Inject(7, Encode(epoch, request));
        }
        Assert.Empty(inbox.Heard);
        Assert.Empty(Bus.Sent);
    }

    [Theory]
    [InlineData(0, 2, 0)] // 厨师收到末发命中
    [InlineData(33, 3, 0)] // 鼠收到空膛
    [InlineData(77, 3, 1)] // 餐厅旁观者收到超时
    [InlineData(33, 4, 1)] // 中断
    public void DuelSnapshotsPreserveTheSameBodiesHomesAndServerClockThroughReturn(ulong actor, int result, byte left)
    {
        uint epoch = StartHostRound();
        var frame = actor == Arena.Chef
            ? Match with { Actor = actor, Job = Job.Chef, Style = ChefStyle.Gunslinger }
            : Match with { Actor = actor };
        var final = Arena with { Phase = (DuelPhase)result, Until = 111.5, Ammo = left };
        Frame[] frames = [frame with { Duel = Arena }, frame with { Duel = Arena with { Ammo = 1 } },
            frame with { Duel = final }, frame];
        foreach (var state in frames)
        {
            Session.Send(0, state);
            Session.Send(7, state);
        }
        Assert.Equal(frames, LocalView.Received);
        Assert.Equal(frames.Length, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet => Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery));
        var wire = Bus.Sent[0].Bytes;
        Assert.Equal(FrameBytes, wire.Length);
        Assert.Equal(1, wire[InDuel(nameof(DuelState.Phase))]);
        Assert.Equal(Arena.Chef, BitConverter.ToUInt64(wire, InDuel(nameof(DuelState.Chef))));
        Assert.Equal(Arena.Rat, BitConverter.ToUInt64(wire, InDuel(nameof(DuelState.Rat))));
        Assert.Equal(Arena.Gun, BitConverter.ToUInt64(wire, InDuel(nameof(DuelState.Gun))));
        Assert.Equal(Arena.Until, BitConverter.ToDouble(wire, InDuel(nameof(DuelState.Until))));
        Assert.Equal(Arena.ChefX, BitConverter.ToSingle(wire, InDuel(nameof(DuelState.ChefX))));
        Assert.Equal(Arena.RatYaw, BitConverter.ToSingle(wire, InDuel(nameof(DuelState.RatYaw))));
        Assert.Equal(3, wire[InDuel(nameof(DuelState.Ammo))]);
        Assert.Equal(new byte[Unsafe.SizeOf<DuelState>()], Bus.Sent[^1].Bytes[Wire(nameof(Frame.Duel))..Wire(nameof(Frame.Exile))]);
        Assert.All(Bus.Sent, packet => Assert.Equal(new byte[FrameBytes - Wire(nameof(Frame.Exile))], packet.Bytes[Wire(nameof(Frame.Exile))..]));
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(frames, LocalView.Received);
        ChangeState(GameState.InLobby);
        ChangeState(GameState.InGame);
        Bus.Inject(0, wire);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Phase.Off, LocalView.Received[^1].Phase);
    }

    [Theory]
    [InlineData((int)DuelPhase.Active)]
    [InlineData((int)DuelPhase.Hit)]
    public void InvalidDuelSnapshotsCannotReplaceAPairStillInTheRoom(int phase)
    {
        uint epoch = StartHostRound();
        var pair = Arena with { Phase = (DuelPhase)phase };
        DuelState[] broken =
        [
            Arena with { Phase = DuelPhase.None }, Arena with { Phase = (DuelPhase)6 }, Arena with { Ammo = 0 },
            Arena with { Phase = DuelPhase.Hit, Ammo = DuelState.MaxShots },
            pair with { Ammo = DuelState.MaxShots + 1 }, Arena with { Phase = DuelPhase.Won, Ammo = DuelState.MaxShots + 1 },
            pair with { Chef = Arena.Rat }, pair with { Gun = Arena.Chef }, pair with { Rat = Arena.Gun },
            pair with { Until = 0 }, pair with { Until = double.NaN }, pair with { Until = double.PositiveInfinity },
            pair with { ChefX = float.NaN }, pair with { RatY = float.NegativeInfinity },
            pair with { ChefYaw = 361 }, pair with { RatYaw = float.NaN }
        ];
        var live = Match with { Duel = pair };
        Frame[] invalid =
        [
            live with { Job = Job.Ghost }, live with { Actor = Arena.Chef }, live with { Actor = Arena.Gun },
            live with { Job = Job.Chef, Actor = Arena.Chef, Style = ChefStyle.Hunter },
            live with { Job = Job.Chef, Style = ChefStyle.Gunslinger }, live with { Style = ChefStyle.Gunslinger },
            new Frame { Duel = pair }
        ];
        void TryInvalid(Action<Frame> send)
        {
            foreach (var state in broken)
                send(live with { Duel = state });
            foreach (var frame in invalid)
                send(frame);
        }
        TryInvalid(frame => { Session.Send(0, frame); Session.Send(7, frame); });
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        ReconnectAsClient();
        TryInvalid(frame => Bus.Inject(0, Encode(epoch, frame)));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, live));
        TryInvalid(frame => Bus.Inject(0, Encode(epoch, frame)));
        Assert.Equal(live, Assert.Single(LocalView.Received));
        _net.Disconnect(0);
        Assert.Equal(default(Frame), LocalView.Received[^1]);
    }

    [Theory]
    [InlineData((int)EffectKind.Swapped)]
    [InlineData((int)EffectKind.Swapping)]
    [InlineData((int)EffectKind.NoSwap)]
    [InlineData((int)EffectKind.ThunderDrop)]
    [InlineData((int)EffectKind.Echo)]
    [InlineData((int)EffectKind.ChefChoice)]
    public void HostSendsPrivateEffectsOnlyToTheConnectedRecipient(int kind)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var shot = new Cast { Kind = (EffectKind)kind, Actor = 9 };
        if (shot.Kind == EffectKind.Echo)
            shot = shot with { Start = 40, X = 1, Y = 2, Z = 3 };
        if (shot.Kind == EffectKind.ChefChoice)
            shot = shot with { Start = 40, X = 1, Y = 2, Z = 5 };

        Session.Emit(shot);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(shot, 7);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(Session.Channel, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        Assert.Equal(Encode(epoch, shot), packet.Bytes);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(shot, 0);
        Assert.Equal(shot, Assert.Single(FieldEffects.Events));

        _net.Disconnect(9);
        Session.Emit(shot, 9);
        Assert.Single(Bus.Sent);
        Assert.Single(FieldEffects.Events);
    }

    [Fact]
    public void TrapCanBroadcastAnInjuryAndSendProgressOnlyToTheTwoParticipants()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var injury = new Cast { Kind = EffectKind.Trap, Actor = 33, Start = 7, Yaw = TrapSignal.Injury };
        var progress = injury with { X = .25f };
        Session.Emit(injury);
        Session.Emit(progress, 0);
        Session.Emit(progress, 7);

        Assert.Equal(new[] { injury, progress }, FieldEffects.Events);
        Assert.Equal(3, Bus.Sent.Count);
        var participant = Bus.Sent.FindAll(p => p.Id == 7);
        Assert.Equal(2, participant.Count);
        Assert.Equal(Encode(epoch, injury), participant[0].Bytes);
        Assert.Equal(Encode(epoch, progress), participant[1].Bytes);
        Assert.Equal(participant[0].Bytes, Assert.Single(Bus.Sent, p => p.Id == 9).Bytes);
    }

    [Fact]
    public void TrapPoisonCountdownReusesTheTrapCastAndRejectsValuesOutsideTheHostRange()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var poison = new Cast { Kind = EffectKind.Trap, Actor = 33, Start = 7, X = 31.5f, Z = 45, Yaw = TrapSignal.Poison };
        var paused = poison with { Y = 1 };
        var invalid = new[]
        {
            poison with { X = -.1f }, poison with { X = 90.1f }, poison with { X = 46 }, poison with { X = float.NaN },
            poison with { Y = 2 }, poison with { Y = .5f }, poison with { Z = 19 }, poison with { Z = 91 },
            poison with { Z = float.NaN }, poison with { Start = -1 }, poison with { Yaw = -4 }
        };
        Session.Emit(poison);
        Session.Emit(paused);
        foreach (var cast in invalid)
            Session.Emit(cast);

        Assert.Equal(new[] { poison, paused }, FieldEffects.Events);
        Assert.Equal(4, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet => Assert.Equal(Size<Cast>(), packet.Bytes.Length));
        Assert.Equal(Encode(epoch, poison), Bus.Sent.FindAll(p => p.Id == 9)[0].Bytes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IdenticalPayloadsFromAnotherBuildCannotOpenUpdateOrEndTheSession(bool roles)
    {
        SetClient();
        ChangeState(GameState.InGame);
        const uint epoch = 81;
        var initial = roles ? Match : Tasks;
        var update = initial with { Actor = 99 };
        var first = Snapshot(epoch, initial);
        var next = Snapshot(epoch, update);
        var off = Encode(epoch, default(Frame));
        var others = OtherChannels();
        foreach (string channel in others)
        {
            Assert.False(Bus.Registered(channel));
            Bus.Inject(0, first, channel);
        }
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);

        Bus.Inject(0, first);
        foreach (string channel in others)
        {
            Bus.Inject(0, next, channel);
            Bus.Inject(0, off, channel);
        }
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(initial, Assert.Single(LocalView.Received));
        Bus.Inject(0, next);
        Assert.Equal(new[] { initial, update }, LocalView.Received);
        Bus.Inject(0, off);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Phase.Off, LocalView.Received[^1].Phase);
    }

    [Fact]
    public void ScarecrowExposureIsPersonalWhileTheAlarmNamesTheDecoyAndTheTugNamesThePassenger()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var watched = Match with { Cue = Cue.Watched, CueUntil = 29.25 };
        var tug = new Cast { Kind = EffectKind.Tug, Actor = watched.Actor, Start = 25.125, X = -1 };
        var alert = new Cast { Kind = EffectKind.Alert, Actor = 81, Start = 24.5 };
        Session.Send(7, watched);
        Session.Emit(tug, 9);
        Session.Emit(alert);
        Assert.Equal(alert, Assert.Single(FieldEffects.Events));
        Assert.Equal(4, Bus.Sent.Count);
        var rat = Bus.Sent.FindAll(packet => packet.Id == 7);
        var chef = Bus.Sent.FindAll(packet => packet.Id == 9);
        Assert.Equal(2, rat.Count);
        Assert.Equal(2, chef.Count);
        Assert.Equal(8, BitConverter.ToInt32(rat[0].Bytes, At<Frame>(nameof(Frame.Cue))));
        Assert.Equal(29.25, BitConverter.ToDouble(rat[0].Bytes, At<Frame>(nameof(Frame.CueUntil))));
        Assert.Equal(Encode(epoch, tug), chef[0].Bytes);
        Assert.Equal(Encode(epoch, alert), rat[1].Bytes);
        Assert.Equal(rat[1].Bytes, chef[1].Bytes);
        ReconnectAsClient();
        Bus.Inject(0, rat[0].Bytes);
        Assert.Equal(watched, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void PatrolFollowsPlacementAndPrecedesTheFrozenReturnOnlyOnGuests()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var placed = new Cast { Kind = EffectKind.Scarecrow, Actor = (1ul << 48) + 7, Start = 5.25, X = 3 };
        var pose = placed with { Kind = EffectKind.Patrol, X = 6, Y = .125f, Z = -2, Yaw = 235 };
        var stop = pose with { Kind = EffectKind.RecallStart, Start = 9.125 };
        Session.Emit(placed);
        Session.Emit(pose, 0);
        Session.Emit(pose);
        Session.Emit(stop);
        Assert.Equal(new[] { placed, stop }, FieldEffects.Events);
        Assert.Equal(6, Bus.Sent.Count);
        foreach (ulong recipient in new[] { 7ul, 9ul })
        {
            var packets = Bus.Sent.FindAll(p => p.Id == recipient);
            Assert.All(packets, packet =>
            {
                Assert.Equal(TestProtocol.Channel, packet.Channel);
                Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            });
            Assert.Equal(Encode(epoch, placed), packets[0].Bytes);
            Assert.Equal(Encode(epoch, pose), packets[1].Bytes);
            Assert.Equal(Encode(epoch, stop), packets[2].Bytes);
        }
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in Bus.Sent.FindAll(p => p.Id == 7))
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { placed, pose, stop }, FieldEffects.Events);
    }

    [Theory]
    [InlineData((int)EffectKind.Scarecrow)]
    [InlineData((int)EffectKind.Patrol)]
    [InlineData((int)EffectKind.RecallStart)]
    [InlineData((int)EffectKind.RecallLand)]
    [InlineData((int)EffectKind.RecallBlocked)]
    public void InvalidWardenPosesNeverReachTheScene(int kind)
    {
        uint epoch = StartHostRound();
        var pose = new Cast { Kind = (EffectKind)kind, Actor = 0, Start = 5.25, Yaw = 359 };
        var invalid = new[]
        {
            pose with { Start = -.01 }, pose with { Start = double.NaN }, pose with { Start = double.PositiveInfinity },
            pose with { X = float.NegativeInfinity }, pose with { Y = float.NaN }, pose with { Z = float.PositiveInfinity },
            pose with { Yaw = -361 }, pose with { Yaw = 361 }, pose with { Yaw = float.NaN }
        };
        foreach (var cast in invalid)
            Session.Emit(cast);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, Encode(epoch, pose));
        Assert.Equal(pose, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void TugsArePrivateToTheHolderWhileTrapNoticesReachEveryParticipant()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var left = new Cast { Kind = EffectKind.Tug, Actor = (1ul << 48) + 33, Start = 0, X = -1 };
        var right = left with { Start = .2, X = 1 };
        var trap = new Cast { Kind = EffectKind.Trap, Actor = 51, Start = 2.125, X = 4, Y = .25f, Z = -3, Yaw = -1 };
        Session.Emit(left);
        Session.Emit(left, 8);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(left, 7);
        Session.Emit(right, 7);
        Session.Emit(trap);
        Assert.Equal(trap, Assert.Single(FieldEffects.Events));
        Assert.Equal(4, Bus.Sent.Count);
        Assert.Equal(Encode(epoch, trap), Assert.Single(Bus.Sent, packet => packet.Id == 9).Bytes);
        var owner = Bus.Sent.FindAll(packet => packet.Id == 7);
        Assert.Equal(3, owner.Count);
        Assert.Equal(Encode(epoch, left), owner[0].Bytes);
        Assert.Equal(Encode(epoch, right), owner[1].Bytes);
        Assert.Equal(Encode(epoch, trap), owner[2].Bytes);
        Assert.Equal(12, BitConverter.ToInt32(owner[0].Bytes, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(left.Actor, BitConverter.ToUInt64(owner[0].Bytes, At<Cast>(nameof(Cast.Actor))));
        Assert.Equal(.2, BitConverter.ToDouble(owner[1].Bytes, At<Cast>(nameof(Cast.Start))));
        Assert.Equal(-1f, BitConverter.ToSingle(owner[0].Bytes, At<Cast>(nameof(Cast.X))));
        Assert.Equal(new byte[12], owner[0].Bytes[At<Cast>(nameof(Cast.Y))..]);
        FieldEffects.Events.Clear();
        Session.Emit(right, 0);
        Assert.Equal(right, Assert.Single(FieldEffects.Events));
        Assert.Equal(4, Bus.Sent.Count);
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, owner[0].Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.Chef }));
        foreach (var packet in owner)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { left, right, trap }, FieldEffects.Events);
    }

    [Fact]
    public void RetiredMovementPhasesAndMalformedTugsNeverReachEitherEffectHandler()
    {
        uint epoch = StartHostRound();
        var tug = new Cast { Kind = EffectKind.Tug, Actor = 33, Start = 4, X = 1 };
        foreach (var kind in Enum.GetValues<EffectKind>())
            Assert.Equal(kind == EffectKind.Tug, (tug with { Kind = kind }).ValidTug);
        var invalid = new[]
        {
            tug with { X = .6f, Z = .8f }, tug with { Yaw = 1, Y = 3.5f },
            tug with { Yaw = 2 }, tug with { Yaw = 3 }, tug with { Yaw = 4 },
            tug with { Yaw = 5, Y = 3.5f }, tug with { Yaw = 6, X = 0 },
            tug with { X = 0 }, tug with { X = .5f }, tug with { X = -2 },
            tug with { Y = 1 }, tug with { Z = -1 }, tug with { Yaw = -1 },
            tug with { X = float.NaN }, tug with { Y = float.NaN }, tug with { Z = float.PositiveInfinity },
            tug with { Yaw = float.NaN }, tug with { Start = -.01 }, tug with { Start = double.NaN },
            tug with { Start = double.NegativeInfinity }, tug with { Start = double.PositiveInfinity }
        };
        foreach (var cast in invalid)
        {
            Assert.False(cast.ValidTug);
            Session.Emit(cast, 0);
            Session.Emit(cast, 7);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.Chef }));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        // 旧版纯横向冲锋与单次拉扯的字段可能重合，仍须核对频道和局次。
        Bus.Inject(0, Encode(epoch, tug), PreviousChannel);
        Bus.Inject(0, Encode(epoch - 1, tug));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, Encode(epoch, tug));
        Assert.Equal(tug, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void NoCageSiteIsPrivateAndCarriesNoLocation()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var notice = new Cast { Kind = EffectKind.NoCageSite, Actor = 0, Start = 54.25 };
        Cast[] invalid =
        [
            notice with { Start = -1 }, notice with { Start = double.NaN }, notice with { Start = double.PositiveInfinity },
            notice with { X = 1 }, notice with { Y = -.5f }, notice with { Z = 3 }, notice with { Yaw = 1 }
        ];
        Session.Emit(notice);
        Session.Emit(notice, 99);
        foreach (var cast in invalid)
            Session.Emit(cast, 7);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(notice, 0);
        Assert.Equal(notice, Assert.Single(FieldEffects.Events));
        FieldEffects.Events.Clear();
        Session.Emit(notice, 7);
        Assert.Empty(FieldEffects.Events);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        Assert.Equal(Size<Cast>(), packet.Bytes.Length);
        Assert.Equal(Encode(epoch, notice), packet.Bytes);

        ReconnectAsClient();
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.Chef, Actor = notice.Actor }));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Bus.Inject(9, packet.Bytes);
        Bus.Inject(0, Encode(epoch ^ 1, notice));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(notice, Assert.Single(FieldEffects.Events));
    }

    [Theory]
    [InlineData((int)EffectKind.Rat)]
    [InlineData((int)EffectKind.Scarecrow)]
    [InlineData((int)EffectKind.Swapped)]
    [InlineData((int)EffectKind.Swapping)]
    [InlineData((int)EffectKind.NoSwap)]
    [InlineData((int)EffectKind.ThunderDrop)]
    [InlineData((int)EffectKind.Echo)]
    [InlineData((int)EffectKind.RecallStart)]
    [InlineData((int)EffectKind.RecallLand)]
    [InlineData((int)EffectKind.RecallBlocked)]
    [InlineData((int)EffectKind.Tug)]
    [InlineData((int)EffectKind.Trap)]
    [InlineData((int)EffectKind.Alert)]
    [InlineData((int)EffectKind.Patrol)]
    public void OnlyCurrentHostCanSpawnAnEffectInGame(int kind)
    {
        StartClientRound();
        float yaw = (EffectKind)kind switch
        {
            EffectKind.Tug => 0,
            EffectKind.Trap => 12,
            _ => 25
        };
        var shot = new Cast { Kind = (EffectKind)kind, Actor = 9, X = 1, Yaw = yaw, Start = 34.1 };
        byte[] data = Encode(81, shot);
        Assert.Equal(Size<Cast>(), data.Length);
        Bus.Inject(0, data, PreviousChannel);
        Bus.Inject(9, data);
        Bus.Inject(0, Encode(80, shot));
        Bus.Inject(0, Encode(81, shot with { Kind = 0 }));
        Bus.Inject(0, Encode(81, shot with { Kind = (EffectKind)7 }));
        Bus.Inject(0, Encode(81, shot with { Kind = Enum.GetValues<EffectKind>().Max() + 1, X = 0, Yaw = 0 }));
        Bus.Inject(0, Encode(81, shot with { Kind = (EffectKind)55 }));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, data);
        Assert.Equal(shot, Assert.Single(FieldEffects.Events));
    }

    private void ReconnectAsClient()
    {
        _net.ShutdownInProgress = true;
        Session.Poll();
        Assert.Equal(Phase.Off, Assert.Single(LocalView.Received).Phase);
        LocalView.Received.Clear();
        _net.ShutdownInProgress = false;
        SetClient();
        ChangeState(GameState.InGame);
    }

    private void SetClient()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        ChangeState(GameState.InLobby);
    }

    private void StartClientRound()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Inject(0, Encode(81, Match));
        Assert.Equal(81u, Session.Epoch);
    }

    private static uint StartHostRound()
    {
        ChangeState(GameState.InGame);
        Session.BeginMatch(true);
        Assert.NotEqual(0u, Session.Epoch);
        return Session.Epoch;
    }

    private static void ChangeState(GameState state)
    {
        GameManager.instance.CurrentGameState.Value = state;
        Session.Poll();
    }

    private static string[] OtherChannels()
    {
        var version = Version.Parse(BuildInfo.Version);
        string prefix = $"ratlab.advanced.{version.Major}.{version.Minor}.";
        return [PreviousChannel, prefix + (version.Build + 1), TestProtocol.Channel + ".0"];
    }

    private static byte[] Command(uint epoch, byte command) => [.. BitConverter.GetBytes(epoch), (byte)Message.Choice, command];

    private static byte[] Encode(uint epoch, Frame frame) => Encode(epoch, new StateMessage(frame));

    // 决斗的挑战是一次按键，每一枪是另外的操作。
    // 同 Gunslinger.Shot。
    private const byte Shot = 1;

    private static RolePress Challenge(DuelRequest aim) => new(RoleKeys.Of(ChefStyle.Gunslinger), NetworkManager.Singleton.ServerTime.Time,
        new(aim.X, aim.Y, aim.Z), new(aim.Dx, aim.Dy, aim.Dz), aim.Target + 1);

    private static void Shoot(DuelRequest shot) => Session.Wire.Send(RoleKeys.Of(ChefStyle.Gunslinger), Shot, RoleData.Pack(shot));

    private static byte[] Encode(uint epoch, DuelRequest request) => request.Shot == 0
        ? Encode(epoch, Challenge(request))
        : [.. BitConverter.GetBytes(epoch), (byte)Message.Send, .. BitConverter.GetBytes(RoleKeys.Of(ChefStyle.Gunslinger)), Shot, .. RoleData.Pack(request)];

    private static readonly System.Collections.Generic.Dictionary<Type, Message> Kinds = new()
    {
        [typeof(StateMessage)] = Message.State,
        [typeof(TaskFrame)] = Message.Tasks,
        [typeof(KitchenRequest)] = Message.Kitchen,
        [typeof(Tuning)] = Message.Numbers,
        [typeof(Cast)] = Message.Effect,
        [typeof(GambleNotice)] = Message.Gamble,
        [typeof(TarotResult)] = Message.Card,
        [typeof(PressMessage)] = Message.Press,
        [typeof(MoleView)] = Message.Report,
        [typeof(ExileReport)] = Message.Exile,
        [typeof(GambleReady)] = Message.Ready,
        [typeof(CareRequest)] = Message.Care,
        [typeof(SnareRequest)] = Message.Snare,
        [typeof(CageReport)] = Message.Cage,
        [typeof(PaperRequest)] = Message.Paper,
        [typeof(KickRequest)] = Message.Kick,
        [typeof(KickCounts)] = Message.KickCounts,
        [typeof(ScoutSignal)] = Message.Sight
    };

    private static byte[] Encode<T>(uint epoch, T value) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = new FastBufferWriter(Size<T>(), Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(epoch);
        packet.WriteByteSafe((byte)Kinds[typeof(T)]);
        packet.WriteValueSafe(in value);
        return packet.Data;
    }
}
