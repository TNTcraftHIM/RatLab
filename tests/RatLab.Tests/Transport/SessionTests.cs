using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public class SessionTests : IDisposable
{
    private const string PreviousChannel = "ratlab.advanced.v13";
    private readonly NetworkManager _net = new() { IsHost = true };
    private CustomMessagingManager Bus => _net.CustomMessagingManager;
    private static Frame Match => new() { Actor = 33, Phase = Phase.Match, Job = Job.Magician, Tuning = Tuning.Defaults };

    public SessionTests()
    {
        NetworkManager.Singleton = _net;
        GameManager.instance = new GameManager();
        _net.ConnectedClients.Add(0, new object());
        _net.ConnectedClients.Add(7, new object());
        Plugin.ActionRequests.Clear();
        Plugin.DecoyRequests.Clear();
        Plugin.Exits = 0;
        LocalView.Received.Clear();
        FieldEffects.Events.Clear();
    }

    public void Dispose()
    {
        NetworkManager.Singleton = null;
        Session.Poll();
    }

    [Fact]
    public void HostStartsWithoutRepliesAndRefreshesTheEpochEveryRound()
    {
        Session.Poll();
        Assert.Empty(Bus.Sent);
        Assert.Equal(0u, Session.Epoch);
        ChangeState(GameState.InGame);
        Bus.Inject(7, BitConverter.GetBytes(123u));
        Bus.Inject(7, Command(123, 0));
        Session.Send(7, Match);
        Session.RequestAction();
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Bus.Sent);
        Session.BeginMatch(true);
        uint first = Session.Epoch;
        Assert.NotEqual(0u, first);
        Session.Send(7, Match);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(Encode(first, Match), sent.Bytes);
        byte[] defaults =
        {
            30, 2, 35, 22, 45, 4, 10, 18, 6,
            4, 12, 6, 16, 10, 3, 90, 20, 15,
            30, 26, 22, 6, 18, 15, 5, 20, 60,
            8, 10, 25, 30, 25, 45, 5, 10, 20
        };
        Assert.Equal(0ul, BitConverter.ToUInt64(sent.Bytes, 120));
        Assert.Equal(0d, BitConverter.ToDouble(sent.Bytes, 128));
        Assert.Equal((byte)CloakPhase.None, sent.Bytes[136]);
        Assert.Equal(0d, BitConverter.ToDouble(sent.Bytes, 141));
        Assert.Equal(defaults, sent.Bytes[149..185]);
        Assert.Equal(0, sent.Bytes[185]);
        Assert.Equal(new byte[24], sent.Bytes[186..]);
        Session.BeginMatch(true);
        Assert.NotEqual(first, Session.Epoch);
        Assert.NotEqual(0u, Session.Epoch);
        Bus.Inject(7, Command(first, 0));
        Bus.Inject(7, Direction(first, 42));
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.DecoyRequests);
    }

    [Fact]
    public void ADisabledRestartRetiresTheSessionEvenWithoutALobbyPoll()
    {
        uint old = StartHostRound();
        Assert.False(Session.BeginMatch(false));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(7, Command(old, 0));
        Session.Send(7, Match);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Bus.Sent);
        Assert.True(Session.BeginMatch(true));
        Assert.NotEqual(old, Session.Epoch);
        Bus.Inject(7, Command(old, 0));
        Assert.Empty(Plugin.ActionRequests);
    }

    [Fact]
    public void EndAndUnloadReleaseExactlyOneHostRoundAndAllHandlers()
    {
        uint first = StartHostRound();
        Session.EndHostMatch();
        Session.EndHostMatch();
        Session.RequestAction();
        Bus.Inject(7, Command(first, 0));
        Assert.Empty(Plugin.ActionRequests);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(0, GameManager.instance.CurrentGameState.Subscribers);
        Assert.Equal(1, Plugin.Exits);
        Assert.Equal(Phase.Off, Assert.Single(LocalView.Received).Phase);

        uint second = StartHostRound();
        Assert.NotEqual(first, second);
        Session.Close();
        Session.Close();
        Bus.Inject(7, Command(second, 0));
        Assert.Empty(Plugin.ActionRequests);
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
        Bus.Inject(9, Command(epoch, 0));
        _net.Disconnect(9);
        Bus.Inject(9, Command(epoch, 0));
        Assert.Equal(9ul, Assert.Single(Plugin.ActionRequests));
        Assert.Equal(epoch, Session.Epoch);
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
        Session.RequestAction();
        Bus.Inject(7, Command(epoch, 0));
        Session.Emit(new Cast { Kind = EffectKind.Rat });
        Assert.Empty(Plugin.ActionRequests);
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
            HiddenActor = 63,
            HiddenUntil = 43.75,
            BreathWait = 12.5f,
            BreathCharge = .75f,
            Energy = .625f,
            MoveWait = 7.5f,
            Ovens = OvenProgress.Storage
        };
        byte[] valid = Encode(81, frame);
        Bus.Inject(0, valid);
        ChangeState(GameState.InGame);
        Session.BeginMatch(true);
        Bus.Inject(9, valid);
        Bus.Inject(0, valid, PreviousChannel);
        Bus.Inject(0, valid[..^1]);
        Bus.Inject(0, [.. valid, 0]);
        Bus.Inject(0, Encode(0, frame));
        Bus.Inject(0, Encode(81, default(Frame)));
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Echo }));
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.RecallStart }));
        Bus.Inject(0, Encode(81, frame with { Phase = (Phase)99 }));
        Bus.Inject(0, Encode(81, frame with { Job = (Job)99 }));
        Bus.Inject(0, Encode(81, frame with { Job = Job.Wildcard, RotationAt = 120 }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)99 }));
        Bus.Inject(0, Encode(81, frame with { CarryBoost = 36 }));
        Bus.Inject(0, Encode(81, frame with { Cue = (Cue)99 }));
        Bus.Inject(0, Encode(81, frame with { Layout = 7 }));
        Bus.Inject(0, Encode(81, frame with { Ovens = (OvenProgress)(-1) }));
        Bus.Inject(0, Encode(81, frame with { Ovens = (OvenProgress)5 }));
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
        Session.RequestAction();
        Session.RequestDecoy(30);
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
        Session.RequestAction();
        Assert.Equal(Command(82, 0), Assert.Single(Bus.Sent).Bytes);
        Assert.Equal(0, Plugin.Exits);
    }

    [Fact]
    public void ChangingAuthorityCannotReuseThePreviousHostsEpoch()
    {
        uint epoch = StartHostRound();
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Assert.Equal(0u, Session.Epoch);
        Session.RequestAction();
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
        Bus.Inject(7, Command(next, 0));
        Session.RequestAction();
        Session.Poll();
        Assert.Empty(Plugin.ActionRequests);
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
        Session.RequestAction();
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Dash }));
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
        _net.CustomMessagingManager = new CustomMessagingManager();
        Assert.Equal(0u, Session.Epoch);
        Session.RequestDecoy(30);
        old.Inject(0, Encode(81, new Cast { Kind = EffectKind.Ticket }));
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
        next.CustomMessagingManager.Inject(0, Encode(93, Match));
        Assert.Equal(93u, Session.Epoch);
    }

    [Fact]
    public void OtherModesAndFinishedGamesCannotAcquireAnEpoch()
    {
        SetClient();
        ChangeState(GameState.InGame);
        var game = GameManager.instance;
        game.IsSpawned = false;
        Bus.Inject(0, Encode(81, Match));
        game.IsSpawned = true;
        game.GameModeVar.Value = GameMode.Coop;
        Bus.Inject(0, Encode(81, Match));
        game.GameModeVar.Value = GameMode.Versus;
        game.InTestModeVar.Value = true;
        Bus.Inject(0, Encode(81, Match));
        game.InTestModeVar.Value = false;
        game.CurrentGameResult.Value = GameResult.Over;
        Bus.Inject(0, Encode(81, Match));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
    }

    [Fact]
    public void ConnectedClientReceivesCustomSettingsWithoutSendingAnything()
    {
        uint epoch = StartHostRound();
        var tuning = Tuning.Defaults with
        {
            TricksterCd = 35,
            FighterCd = 50,
            EscapePresses = 8,
            GlideDescentTenths = 12,
            Scout = 5,
            SpiritRecharge = 6,
            SwapCost = 20,
            ChefCd = 35,
            Scarecrow = 7,
            EchoTenths = 30,
            CageCd = 75,
            RecallWindupTenths = 12,
            RecallRecoveryTenths = 15,
            WallCost = 30,
            RotationSeconds = 45,
            GlideSpeed = 0,
            GlideSprint = 100,
            PuppetCost = 30,
            PuppetDrainTenths = 1,
            PuppetCd = 120
        };
        var frame = new Frame
        {
            Phase = Phase.Match,
            Job = Job.Puppeteer,
            Actor = (1ul << 40) + 107,
            RotationAt = 172.625,
            Tuning = tuning,
            CloakActor = (1ul << 40) + 100,
            CloakAt = 128.375,
            Cloak = CloakPhase.Hidden,
            Ovens = OvenProgress.Kitchen,
            PuppetActor = (1ul << 40) + 107,
            PuppetShell = (1ul << 48) + 108,
            GoalLockUntil = 141.125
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
        Assert.Equal(210, sent.Bytes.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(sent.Bytes));
        Assert.Equal(chef.Actor, BitConverter.ToUInt64(sent.Bytes, 120));
        Assert.Equal(chef.CloakAt, BitConverter.ToDouble(sent.Bytes, 128));
        Assert.Equal((byte)CloakPhase.Hidden, sent.Bytes[136]);
        Assert.Equal((int)frame.Ovens, BitConverter.ToInt32(sent.Bytes, 137));
        Assert.Equal(frame.RotationAt, BitConverter.ToDouble(sent.Bytes, 141));
        Assert.Equal(tuning.TricksterCd, sent.Bytes[149]);
        Assert.Equal(tuning.Scarecrow, sent.Bytes[170]);
        Assert.Equal(tuning.CageCd, sent.Bytes[175]);
        Assert.Equal(tuning.RecallWindupTenths, sent.Bytes[176]);
        Assert.Equal(tuning.RecallRecoveryTenths, sent.Bytes[177]);
        Assert.Equal(tuning.WallCost, sent.Bytes[178]);
        Assert.Equal(tuning.RotationSeconds, sent.Bytes[179]);
        Assert.Equal(tuning.GlideSpeed, sent.Bytes[180]);
        Assert.Equal(tuning.GlideSprint, sent.Bytes[181]);
        Assert.Equal(tuning.PuppetCost, sent.Bytes[182]);
        Assert.Equal(tuning.PuppetDrainTenths, sent.Bytes[183]);
        Assert.Equal(tuning.PuppetCd, sent.Bytes[184]);
        Assert.Equal(0, sent.Bytes[185]);
        Assert.Equal(frame.PuppetActor, BitConverter.ToUInt64(sent.Bytes, 186));
        Assert.Equal(frame.PuppetShell, BitConverter.ToUInt64(sent.Bytes, 194));
        Assert.Equal(frame.GoalLockUntil, BitConverter.ToDouble(sent.Bytes, 202));

        // 切到新接收端，直接重放房主实际发出的包，避免测试自己编码掩盖发送错误。
        ReconnectAsClient();
        Bus.Inject(NetworkManager.ServerClientId, sent.Bytes);
        var received = Assert.Single(LocalView.Received);
        Assert.NotEqual(Tuning.Defaults, received.Tuning);
        Assert.Equal(frame, received);
    }

    [Theory]
    [InlineData(0, 9)]
    [InlineData(9, 0)]
    public void ObserversReceiveBothPuppetBodiesAndTheirReleaseInSnapshots(ulong actor, ulong shell)
    {
        StartHostRound();
        var idle = Match with { Tuning = Tuning.Defaults with { PuppetCost = 1, PuppetDrainTenths = 50, PuppetCd = 5 } };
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
        Assert.Equal(35, Bus.Sent[0].Bytes[185]);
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
    [InlineData(136, 4)]
    [InlineData(136, 255)]
    [InlineData(180, 101)]
    [InlineData(181, 101)]
    [InlineData(182, 0)]
    [InlineData(182, 31)]
    [InlineData(183, 0)]
    [InlineData(183, 51)]
    [InlineData(184, 4)]
    [InlineData(184, 121)]
    public void InvalidCloakPhaseOrTuningCannotStartOrReplaceAView(int offset, byte invalid)
    {
        SetClient();
        ChangeState(GameState.InGame);
        var chef = Match with { Job = Job.Chef, Style = ChefStyle.Cloak };
        byte[] bad = Encode(81, chef);
        bad[offset] = invalid;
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
        Bus.Inject(0, Encode(epoch, invalid));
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
    public void InvalidRotationCloakOrGoalLockTimesCannotSetOrReplaceTheSnapshot(double time)
    {
        SetClient();
        ChangeState(GameState.InGame);
        var rotation = Encode(81, Match with { RotationAt = time });
        var cloak = Encode(81, Match with { Cloak = CloakPhase.Hidden, CloakActor = 12, CloakAt = time });
        var goalLock = Encode(81, Match with { GoalLockUntil = time });
        Bus.Inject(0, rotation);
        Bus.Inject(0, cloak);
        Bus.Inject(0, goalLock);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, rotation);
        Bus.Inject(0, cloak);
        Bus.Inject(0, goalLock);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void V13SnapshotCannotSetOrReplaceTheViewEvenOnTheCurrentChannel()
    {
        // v13 的最后五个字节是溜碗、跳板、两项滑翔参数与抱鼠加速。
        byte[] old = Encode(81, Match)[..185];
        new byte[] { 18, 25, 25, 45, 0 }.CopyTo(old, 180);
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Inject(0, old, PreviousChannel);
        Bus.Inject(0, old);
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, old);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void TruncatedAndPaddedFramesCannotStartOrReplaceAMatch()
    {
        SetClient();
        ChangeState(GameState.InGame);
        var live = Encode(81, Match);
        void InjectWrongSizes()
        {
            for (int length = 0; length < live.Length; length++)
                if (length != 40) // Cast 是同频道的另一种合法长度。
                    Bus.Inject(0, live[..length]);
            Bus.Inject(0, [.. live, 0]);
        }
        InjectWrongSizes();
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, live);
        InjectWrongSizes();
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void HostRoutesOnlyConnectedSendersAndTheCurrentCommand()
    {
        uint epoch = StartHostRound();
        byte[] action = Command(epoch, 0);
        for (int code = 1; code <= byte.MaxValue; code++)
            Bus.Inject(7, Command(epoch, (byte)code));
        Bus.Inject(7, Command(epoch - 1, 0));
        Bus.Inject(7, action[..^1]);
        Bus.Inject(7, [.. action, 0]);
        Bus.Inject(7, action, PreviousChannel);
        Bus.Inject(7, Direction(epoch, 44), PreviousChannel);
        Bus.Inject(7, Encode(epoch, Match));
        Bus.Inject(0, action);
        Bus.Inject(9, action);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.DecoyRequests);
        Bus.Inject(7, action);
        Session.RequestAction();
        Assert.Equal(new[] { 7ul, 0ul }, Plugin.ActionRequests);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void ClientSendsOnlyActionsAndCameraYawAfterTheFirstSnapshot()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestAction();
        Session.RequestDecoy(80);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, Encode(81, Match));
        Session.RequestAction();
        Session.RequestDecoy(float.NaN);
        Session.RequestDecoy(-1);
        Session.RequestDecoy(360);
        Session.RequestDecoy(270.125f);
        ChangeState(GameState.GameEnd);
        Session.RequestAction();
        Session.RequestDecoy(0);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(Session.Channel, packet.Channel);
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        });
        Assert.Equal(Command(81, 0), Bus.Sent[0].Bytes);
        Assert.Equal(Direction(81, 270.125f), Bus.Sent[1].Bytes);
    }

    [Fact]
    public void HostRoutesOnlyValidCameraYawFromTheConnectedRemoteSender()
    {
        uint epoch = StartHostRound();
        var valid = Direction(epoch, 359.99f);
        Bus.Inject(0, valid);
        Bus.Inject(9, valid);
        Bus.Inject(7, valid[..^1]);
        Bus.Inject(7, [.. valid, 0]);
        Bus.Inject(7, Direction(epoch - 1, 0));
        foreach (float yaw in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -0.01f, 360f })
            Bus.Inject(7, Direction(epoch, yaw));
        Assert.Empty(Plugin.DecoyRequests);
        Bus.Inject(7, Direction(epoch, 0));
        Bus.Inject(7, valid);
        ChangeState(GameState.GameEnd);
        Bus.Inject(7, valid);
        ChangeState(GameState.InGame);
        _net.Disconnect(7);
        Bus.Inject(7, valid);
        Assert.Equal(new[] { (7ul, 0f), (7ul, 359.99f) }, Plugin.DecoyRequests);
        Assert.Empty(Plugin.ActionRequests);
    }

    private static byte[] Direction(uint epoch, float yaw) => [.. BitConverter.GetBytes(epoch), .. BitConverter.GetBytes(yaw)];

    [Fact]
    public void HostSendsPrivateEffectsOnlyToTheConnectedRecipient()
    {
        uint epoch = StartHostRound();
        Bus.Sent.Clear();
        var shot = new Cast { Kind = EffectKind.Swapped, Actor = 9 };
        Session.Emit(shot, 7);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(Session.Channel, packet.Channel);
        Assert.Equal(Encode(epoch, shot), packet.Bytes);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(shot, 0);
        Assert.Equal(shot, Assert.Single(FieldEffects.Events));

        Session.Emit(shot, 9);
        Assert.Single(Bus.Sent);
    }

    [Theory]
    [InlineData((int)EffectKind.Rat)]
    [InlineData((int)EffectKind.Scarecrow)]
    [InlineData((int)EffectKind.Swapped)]
    [InlineData((int)EffectKind.Swapping)]
    [InlineData((int)EffectKind.NoSwap)]
    [InlineData((int)EffectKind.ThunderDrop)]
    [InlineData((int)EffectKind.Breath)]
    [InlineData((int)EffectKind.Echo)]
    [InlineData((int)EffectKind.RecallStart)]
    [InlineData((int)EffectKind.RecallLand)]
    [InlineData((int)EffectKind.RecallBlocked)]
    [InlineData((int)EffectKind.Dash)]
    [InlineData((int)EffectKind.Ticket)]
    [InlineData((int)EffectKind.Torn)]
    public void OnlyCurrentHostCanSpawnAnEffectInGame(int kind)
    {
        StartClientRound();
        var shot = new Cast { Kind = (EffectKind)kind, Actor = 9, X = .3f, Yaw = 25, Start = 34.1 };
        byte[] data = Encode(81, shot);
        Assert.Equal(40, data.Length);
        Bus.Inject(0, data, PreviousChannel);
        Bus.Inject(9, data);
        Bus.Inject(0, data[..^1]);
        Bus.Inject(0, Encode(80, shot));
        Bus.Inject(0, Encode(81, shot with { Kind = 0 }));
        Bus.Inject(0, Encode(81, shot with { Kind = (EffectKind)15 }));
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

    private static byte[] Command(uint epoch, byte command) => [.. BitConverter.GetBytes(epoch), command];

    private static byte[] Encode<T>(uint epoch, T value) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = new FastBufferWriter(sizeof(uint) + FastBufferWriter.GetWriteSize<T>(), Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(epoch);
        packet.WriteValueSafe(in value);
        return packet.Data;
    }
}
