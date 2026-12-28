using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public class SessionTests : IDisposable
{
    private const string PreviousChannel = TestProtocol.PreviousChannel;
    private readonly NetworkManager _net = new() { IsHost = true };
    private CustomMessagingManager Bus => _net.CustomMessagingManager;
    private static Frame Match => new() { Actor = 33, Phase = Phase.Match, Job = Job.Magician, Tuning = Tuning.Defaults };
    private static MoleView Camera => new()
    {
        Actor = (1ul << 48) + 33,
        Yaw = 273.25f,
        Pitch = -18.5f,
        Distance = 4.125f,
        Fov = 72,
        Aspect = 1.75f
    };

    public SessionTests()
    {
        NetworkManager.Singleton = _net;
        GameManager.instance = new GameManager();
        _net.ConnectedClients.Add(0, new object());
        _net.ConnectedClients.Add(7, new object());
        Plugin.ActionRequests.Clear();
        Plugin.ChoiceRequests.Clear();
        Plugin.AimedRequests.Clear();
        Plugin.ReportRequests.Clear();
        Plugin.MealRequests.Clear();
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
            30, 2, 35, 22, 45, 4, 20, 18, 6,
            4, 12, 6, 16, 10, 3, 90, 20, 15,
            30, 26, 22, 10, 18, 15, 5, 20, 60,
            8, 5, 25, 30, 25, 45, 5, 10, 20,
            5, 35, 20, 25, 15
        };
        Assert.Equal(0ul, BitConverter.ToUInt64(sent.Bytes, 120));
        Assert.Equal(0d, BitConverter.ToDouble(sent.Bytes, 128));
        Assert.Equal((byte)CloakPhase.None, sent.Bytes[136]);
        Assert.Equal(0d, BitConverter.ToDouble(sent.Bytes, 141));
        Assert.Equal(defaults, sent.Bytes[149..190]);
        Assert.Equal(0, sent.Bytes[190]);
        Assert.Equal(new byte[45], sent.Bytes[191..]);
        Session.BeginMatch(true);
        Assert.NotEqual(first, Session.Epoch);
        Assert.NotEqual(0u, Session.Epoch);
        Bus.Inject(7, Command(first, 0));
        Bus.Inject(7, Direction(first, 42));
        Bus.Inject(7, Encode(first, Camera));
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.AimedRequests);
        Assert.Empty(Plugin.ReportRequests);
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
    public void MealIntentBindsBothBodiesAndOnlyTheActiveRound()
    {
        var meal = new MealIntent { Eater = (1ul << 50) + 3, Target = 0, Corpse = 1 };
        uint epoch = StartHostRound();
        Bus.Inject(7, Encode(epoch - 1, meal));
        Bus.Inject(8, Encode(epoch, meal));
        Bus.Inject(7, Encode(epoch, meal with { Eater = 0 }));
        Bus.Inject(7, Encode(epoch, meal with { Corpse = 2 }));
        Bus.Inject(7, Encode(epoch, meal)[..^1]);
        Assert.Empty(Plugin.MealRequests);
        Bus.Inject(7, Encode(epoch, meal));
        var live = meal with { Corpse = 0 };
        Session.RequestMeal(live);
        Assert.Equal(new[] { (7ul, meal), (0ul, live) }, Plugin.MealRequests);
        Assert.Empty(Plugin.ReportRequests);
        Assert.Empty(Plugin.AimedRequests);
        Assert.Empty(Plugin.ActionRequests);
        ReconnectAsClient();
        Bus.Inject(0, Encode(81, Match with { Actor = meal.Eater, Job = Job.Strongman }));
        Session.RequestMeal(meal);
        Session.RequestMeal(meal with { Target = meal.Eater });
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(21, sent.Bytes.Length);
        Assert.Equal(Encode(81, meal), sent.Bytes);
        Assert.Equal(NetworkManager.ServerClientId, sent.Id);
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
            TaskProgress = TaskProgress.Pack((int)OvenProgress.Storage, 0, 0)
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
        Bus.Inject(0, Encode(81, frame with { Job = (Job)(-1) }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)(-1) }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)7 }));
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
        Session.RequestAction();
        Session.RequestAimed(30);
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
        Bus.Inject(0, Encode(81, new Cast { Kind = EffectKind.Bowling, Yaw = 1 }));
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
        Session.RequestAimed(30);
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
            StrongTugs = 8,
            GlideDescentTenths = 12,
            Scout = 5,
            SpiritRecharge = 6,
            SwapCost = 20,
            ChefCd = 35,
            Scarecrow = 7,
            EchoTenths = 30,
            CageCd = 75,
            RecallWindupTenths = 12,
            PullCost = 15,
            WallCost = 30,
            RotationSeconds = 45,
            GlideSpeed = 0,
            GlideSprint = 100,
            PuppetCost = 30,
            PuppetDrainTenths = 1,
            PuppetCd = 120,
            StrongCd = 60,
            StrongCost = 10,
            HuntSeconds = 13,
            HuntSpeed = 5,
            HuntPressure = 0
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
            TaskProgress = TaskProgress.Pack((int)OvenProgress.Kitchen, TaskProgress.ToiletCode(2, 3), 90),
            PuppetActor = (1ul << 40) + 107,
            PuppetShell = (1ul << 48) + 108,
            GoalLockUntil = 141.125,
            MoleOwnerPlusOne = (1ul << 48) + 10,
            TrapMeters = 6.25f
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
        Assert.Equal(236, sent.Bytes.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(sent.Bytes));
        Assert.Equal(chef.Actor, BitConverter.ToUInt64(sent.Bytes, 120));
        Assert.Equal(chef.CloakAt, BitConverter.ToDouble(sent.Bytes, 128));
        Assert.Equal((byte)CloakPhase.Hidden, sent.Bytes[136]);
        Assert.Equal(frame.TaskProgress, BitConverter.ToInt32(sent.Bytes, 137));
        Assert.Equal(new byte[] { 2, 18, 90, 0 }, sent.Bytes[137..141]);
        Assert.Equal(frame.RotationAt, BitConverter.ToDouble(sent.Bytes, 141));
        Assert.Equal(tuning.TricksterCd, sent.Bytes[149]);
        Assert.Equal(tuning.Scarecrow, sent.Bytes[170]);
        Assert.Equal(tuning.CageCd, sent.Bytes[175]);
        Assert.Equal(tuning.RecallWindupTenths, sent.Bytes[176]);
        Assert.Equal(tuning.PullCost, sent.Bytes[177]);
        Assert.Equal(tuning.WallCost, sent.Bytes[178]);
        Assert.Equal(tuning.RotationSeconds, sent.Bytes[179]);
        Assert.Equal(tuning.GlideSpeed, sent.Bytes[180]);
        Assert.Equal(tuning.GlideSprint, sent.Bytes[181]);
        Assert.Equal(tuning.PuppetCost, sent.Bytes[182]);
        Assert.Equal(tuning.PuppetDrainTenths, sent.Bytes[183]);
        Assert.Equal(tuning.PuppetCd, sent.Bytes[184]);
        Assert.Equal(tuning.StrongCd, sent.Bytes[185]);
        Assert.Equal(tuning.StrongCost, sent.Bytes[186]);
        Assert.Equal(tuning.HuntSeconds, sent.Bytes[187]);
        Assert.Equal(tuning.HuntSpeed, sent.Bytes[188]);
        Assert.Equal(tuning.HuntPressure, sent.Bytes[189]);
        Assert.Equal(0, sent.Bytes[190]);
        Assert.Equal(frame.PuppetActor, BitConverter.ToUInt64(sent.Bytes, 191));
        Assert.Equal(frame.PuppetShell, BitConverter.ToUInt64(sent.Bytes, 199));
        Assert.Equal(frame.GoalLockUntil, BitConverter.ToDouble(sent.Bytes, 207));
        Assert.Equal(frame.MoleOwnerPlusOne, BitConverter.ToUInt64(sent.Bytes, 215));
        Assert.Equal(frame.TrapMeters, BitConverter.ToSingle(sent.Bytes, 232));

        // 切到新接收端，直接重放房主实际发出的包，避免测试自己编码掩盖发送错误。
        ReconnectAsClient();
        Bus.Inject(NetworkManager.ServerClientId, sent.Bytes);
        var received = Assert.Single(LocalView.Received);
        Assert.NotEqual(Tuning.Defaults, received.Tuning);
        Assert.Equal(frame, received);
    }

    [Fact]
    public void HunterAndStrongmanShareTheHuntButKeepPersonalEnergyAndSnareDistance()
    {
        StartHostRound();
        var tuning = Tuning.Defaults with { StrongCd = 1, StrongCost = 100, HuntSeconds = 2, HuntSpeed = 60, HuntPressure = 20 };
        var hunter = Match with
        {
            Job = Job.Chef,
            Style = ChefStyle.Hunter,
            Actor = 50,
            Layout = 3078,
            Tuning = tuning,
            HuntUntil = 182.125,
            HuntTier = 4,
            Wait = 26,
            Cooldown = 26
        };
        var strong = Match with
        {
            Job = Job.Strongman,
            Energy = 100,
            Layout = hunter.Layout,
            Tuning = tuning,
            HuntUntil = hunter.HuntUntil,
            HuntTier = hunter.HuntTier,
            TrapMeters = 12
        };
        Session.Send(0, hunter);
        Assert.Equal(hunter, Assert.Single(LocalView.Received));
        LocalView.Received.Clear();
        var afterRescue = strong with { HuntTier = 2, Energy = 0, TrapMeters = .125f };
        var over = afterRescue with { HuntUntil = 0, HuntTier = 0, TrapMeters = 0 };
        var states = new[] { strong, afterRescue, over, over with { TrapMeters = -1 } };
        foreach (var state in states)
            Session.Send(7, state);
        Assert.Equal(states.Length, Bus.Sent.Count);
        byte[] wire = Bus.Sent[0].Bytes;
        Assert.Equal(12, BitConverter.ToInt32(wire, 24));
        Assert.Equal(100f, BitConverter.ToSingle(wire, 96));
        Assert.Equal(3078, BitConverter.ToInt32(wire, 104));
        Assert.Equal(182.125, BitConverter.ToDouble(wire, 223));
        Assert.Equal(4, wire[231]);
        Assert.Equal(12f, BitConverter.ToSingle(wire, 232));
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(states, LocalView.Received);
        Assert.Empty(FieldEffects.Events);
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
            Assert.Equal(count, Bus.Sent[count].Bytes[231]);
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
    public void ThreeIndependentTaskStatesUseTheSameFourByteSlot()
    {
        StartHostRound();
        var states = new System.Collections.Generic.List<Frame>();
        foreach (int ovens in new[] { 0, 1, 2, 3, 4, 9 })
            for (int toilets = 0; toilets <= 25; toilets++)
                for (int doors = 0; doors <= 90; doors++)
                {
                    if (doors is >= 4 and <= 7)
                        continue;
                    int packed = TaskProgress.Pack(ovens, toilets, doors);
                    Assert.Equal(ovens | toilets << 8 | doors << 16, packed);
                    Assert.True(TaskProgress.Valid(packed));
                    Assert.Equal(ovens, TaskProgress.Ovens(packed));
                    Assert.Equal(toilets, TaskProgress.Toilets(packed));
                    Assert.Equal(doors, TaskProgress.Doors(packed));
                    var state = Match with { TaskProgress = packed, RotationAt = 11.25 };
                    states.Add(state);
                    Session.Send(7, state);
                }
        Assert.Equal(13572, Bus.Sent.Count);
        ReconnectAsClient();
        for (int i = 0; i < states.Count; i++)
        {
            byte[] wire = Bus.Sent[i].Bytes;
            Assert.Equal(236, wire.Length);
            Assert.Equal(states[i].TaskProgress, BitConverter.ToInt32(wire, 137));
            Bus.Inject(0, wire);
            Assert.Equal(states[i], LocalView.Received[i]);
        }
        Assert.Empty(FieldEffects.Events);
    }

    [Fact]
    public void BothListenStagesRoundTripThroughTheExistingCueAndDeadlineFields()
    {
        StartHostRound();
        var warning = Match with { Cue = Cue.FollowWindup, CueUntil = 22.5, Sequence = 2 };
        var rooted = warning with { Cue = Cue.Rooted, CueUntil = 23.125 };
        Session.Send(7, warning);
        Session.Send(7, rooted);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(6, BitConverter.ToInt32(Bus.Sent[0].Bytes, 44));
        Assert.Equal(7, BitConverter.ToInt32(Bus.Sent[1].Bytes, 44));
        Assert.Equal(23.125, BitConverter.ToDouble(Bus.Sent[1].Bytes, 64));
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { warning, rooted }, LocalView.Received);
    }

    [Fact]
    public void InvalidMatchFieldsAreRejectedBeforeLocalDeliveryOrRemoteAdoption()
    {
        uint epoch = StartHostRound();
        var strong = Match with { Job = Job.Strongman };
        var invalid = new[]
        {
            strong with { Energy = -.01f }, strong with { Energy = 100.01f }, strong with { Energy = float.NaN },
            strong with { Energy = float.PositiveInfinity }, strong with { TrapMeters = -2 },
            strong with { TrapMeters = -.5f }, strong with { TrapMeters = 12.01f },
            strong with { TrapMeters = float.NaN }, strong with { TrapMeters = float.PositiveInfinity },
            strong with { HuntTier = 32 }, strong with { HuntUntil = double.NaN },
            strong with { Cue = (Cue)11 }, strong with { Cue = (Cue)(-1) },
            strong with { Cue = Cue.MoleDown, MoleOwnerPlusOne = 3 },
            strong with { Job = Job.Chef, Style = ChefStyle.Shepherd, Cue = Cue.MoleDown },
            strong with { Job = Job.Chef, Style = ChefStyle.Listen, Cue = Cue.MoleDown, MoleOwnerPlusOne = 3 },
            strong with { BoostUntil = double.NaN }, strong with { BoostUntil = double.PositiveInfinity },
            strong with { BoostUntil = -1 }, strong with { Job = Job.Chef, Style = ChefStyle.Hunter, BoostUntil = 11 },
            strong with { Job = Job.Chef, Style = ChefStyle.Shepherd, BoostUntil = 11 },
            strong with { Job = Job.Chef, Style = ChefStyle.Shepherd, BoostUntil = 11, Cue = Cue.MoleDown, MoleOwnerPlusOne = 3 },
            strong with { Cue = Cue.Rooted, CueUntil = -1 }, strong with { Cue = Cue.Rooted, CueUntil = double.NaN },
            strong with { Cue = Cue.Rooted, CueUntil = double.NegativeInfinity },
            strong with { Cue = Cue.Rooted, CueUntil = double.PositiveInfinity },
            strong with { Layout = -1 }, strong with { Layout = 3079 }, strong with { Layout = 3080 },
            strong with { TaskProgress = 5 }, strong with { TaskProgress = 10 },
            strong with { TaskProgress = 26 << 8 }, strong with { TaskProgress = 255 << 8 },
            strong with { TaskProgress = 4 << 16 }, strong with { TaskProgress = 7 << 16 },
            strong with { TaskProgress = 91 << 16 }, strong with { TaskProgress = 255 << 16 },
            strong with { TaskProgress = 1 << 24 }, strong with { TaskProgress = int.MinValue },
            strong with { Style = (ChefStyle)7 },
            strong with { Tuning = Tuning.Defaults with { StrongCost = 9 } }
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
        Bus.Inject(0, Encode(epoch, strong));
        foreach (var state in invalid)
            Bus.Inject(0, Encode(epoch, state));
        Assert.Equal(strong, Assert.Single(LocalView.Received));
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
        var miss = new Cast { Kind = EffectKind.MoleMark, Actor = 33, Start = 54.125, Yaw = 1 };
        var invalid = new[]
        {
            point with { Start = 0 }, point with { Start = double.NaN }, point with { Start = double.PositiveInfinity },
            point with { X = float.PositiveInfinity }, point with { Y = float.NaN }, point with { Z = float.NegativeInfinity },
            point with { Yaw = -1 }, point with { Yaw = float.NaN }, point with { Yaw = 2 }, point with { Yaw = 1 },
            miss with { X = .01f }, miss with { Y = .01f }, miss with { Z = .01f }
        };
        Session.Emit(point);
        Session.Emit(miss);
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 7);
            Session.Emit(cast, 0);
        }
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Bus.Sent);
        Session.Emit(point, 7);
        Session.Emit(miss, 7);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(7ul, packet.Id);
            Assert.Equal(40, packet.Bytes.Length);
            Assert.Equal(18, BitConverter.ToInt32(packet.Bytes, 4));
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
        Assert.Equal(new[] { point, miss }, FieldEffects.Events);
    }

    [Fact]
    public void ShepherdSwapSharesThePrivateDeadlineAndLandingOnlyWithTheChef()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var chef = Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, MoleOwnerPlusOne = 1, BoostUntil = 17.25 };
        var landing = new Cast
        {
            Kind = EffectKind.ShepherdSwap,
            Actor = chef.Actor,
            Start = chef.BoostUntil,
            X = -2.5f,
            Y = .125f,
            Z = 6.75f
        };
        Session.Send(0, chef);
        Session.Send(7, chef with { MoleOwnerPlusOne = 8 });
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        Session.Send(7, chef);
        Session.Emit(landing, 7);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet => Assert.Equal(7ul, packet.Id));
        byte[] open = Bus.Sent[0].Bytes;
        byte[] cast = Bus.Sent[1].Bytes;
        Assert.Equal(236, open.Length);
        Assert.Equal(17.25, BitConverter.ToDouble(open, 12));
        Assert.Equal(40, cast.Length);
        Assert.Equal(17, BitConverter.ToInt32(cast, 4));
        Assert.Equal(chef.Actor, BitConverter.ToUInt64(cast, 8));
        Assert.Equal(chef.BoostUntil, BitConverter.ToDouble(cast, 16));
        ReconnectAsClient();
        Bus.Inject(0, cast);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, open);
        Bus.Inject(9, cast);
        Bus.Inject(0, Encode(epoch + 1, landing));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, cast);
        Assert.Equal(chef, Assert.Single(LocalView.Received));
        Assert.Equal(landing, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void OnlyTheShepherdCanReceiveTheCurrentMolesDeathCue()
    {
        uint epoch = StartHostRound();
        var down = Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, Cue = Cue.MoleDown, MoleOwnerPlusOne = 1 };
        Session.Send(0, down);
        Session.Send(7, down with { MoleOwnerPlusOne = 8 });
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        Session.Send(7, down);
        byte[] wire = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(236, wire.Length);
        Assert.Equal(9, BitConverter.ToInt32(wire, 44));
        Assert.Equal(1ul, BitConverter.ToUInt64(wire, 215));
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
            chef with { Style = ChefStyle.Bowler },
            chef with { Style = ChefStyle.None },
            Match with { Job = Job.Mole, MoleOwnerPlusOne = 8 },
            chef with { Style = ChefStyle.Hunter, HuntUntil = 82, HuntTier = 1 }
        };
        foreach (var state in states)
            Session.Send(7, state);
        Assert.Equal(states.Length, Bus.Sent.Count);
        Assert.Equal(3, BitConverter.ToInt32(Bus.Sent[0].Bytes, 100));
        Assert.Equal(1ul, BitConverter.ToUInt64(Bus.Sent[0].Bytes, 215));
        Assert.Equal(4, BitConverter.ToInt32(Bus.Sent[1].Bytes, 100));
        Assert.Equal(6, BitConverter.ToInt32(Bus.Sent[2].Bytes, 100));
        Assert.Equal(11, BitConverter.ToInt32(Bus.Sent[3].Bytes, 24));
        Assert.Equal(8ul, BitConverter.ToUInt64(Bus.Sent[3].Bytes, 215));
        Assert.Equal(5, BitConverter.ToInt32(Bus.Sent[4].Bytes, 100));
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
        Assert.Equal(35, Bus.Sent[0].Bytes[190]);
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
    [InlineData(177, 0)]
    [InlineData(177, 21)]
    [InlineData(180, 101)]
    [InlineData(181, 101)]
    [InlineData(182, 0)]
    [InlineData(182, 31)]
    [InlineData(183, 0)]
    [InlineData(183, 51)]
    [InlineData(184, 4)]
    [InlineData(184, 121)]
    [InlineData(185, 0)]
    [InlineData(185, 61)]
    [InlineData(186, 9)]
    [InlineData(186, 101)]
    [InlineData(187, 1)]
    [InlineData(187, 21)]
    [InlineData(188, 4)]
    [InlineData(188, 61)]
    [InlineData(189, 21)]
    [InlineData(231, 32)]
    [InlineData(231, 255)]
    public void InvalidCloakPhaseTuningOrHuntTierCannotStartOrReplaceAView(int offset, byte invalid)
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
    public void OlderSnapshotsCannotSetReplaceOrEndTheViewEvenOnTheCurrentChannel()
    {
        // v13 的最后五个字节是溜碗、跳板、两项滑翔参数与抱鼠加速。
        byte[] v13 = Encode(81, Match)[..185];
        new byte[] { 18, 25, 25, 45, 0 }.CopyTo(v13, 180);
        // v15 没有 5 项新增参数和追猎、拖夹状态。v14 还少了内鬼编号。
        byte[] live = Encode(81, Match);
        byte[] v15 = [.. live[..185], .. live[190..223]];
        Assert.Equal(218, v15.Length);
        byte[] v14 = v15[..210];
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Inject(0, v13, "ratlab.advanced.v13");
        Bus.Inject(0, v13);
        Bus.Inject(0, v14, "ratlab.advanced.v14");
        Bus.Inject(0, v14);
        Bus.Inject(0, v15, "ratlab.advanced.v15");
        Bus.Inject(0, v15);
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, v13);
        Bus.Inject(0, v14);
        Bus.Inject(0, v15);
        Bus.Inject(0, Encode(81, default(Frame))[..218]);
        Bus.Inject(0, Encode(81, default(Frame))[..210]);
        Assert.Equal(81u, Session.Epoch);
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
        for (int code = 5; code <= byte.MaxValue; code++)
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
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Plugin.AimedRequests);
        Bus.Inject(7, action);
        Session.RequestAction();
        Assert.Equal(new[] { 7ul, 0ul }, Plugin.ActionRequests);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Bus.Sent);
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
            Bus.Inject(7, packet[..^1]);
            Bus.Inject(7, [.. packet, 0]);
            Bus.Inject(7, Command(epoch - 1, action));
            Assert.Empty(Plugin.ChoiceRequests);
            Bus.Inject(7, packet);
            Session.RequestAction(action);
            Assert.Equal(new[] { (7ul, action), (0ul, action) }, Plugin.ChoiceRequests);
            Plugin.ChoiceRequests.Clear();
        }
        Session.RequestAction(5);
        Session.RequestAction(byte.MaxValue);
        _net.Disconnect(7);
        Bus.Inject(7, Command(epoch, 4));
        ChangeState(GameState.GameEnd);
        Session.RequestAction(1);
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.AimedRequests);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void ClientSendsOnlyFiveByteChefRequestsToTheCurrentServer()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestAction(4);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Chef, Style = ChefStyle.Listen }));
        byte[] actions = { 4, 1, 2, 3 };
        foreach (byte action in actions)
            Session.RequestAction(action);
        Session.RequestAction(5);
        Session.RequestAction(byte.MaxValue);
        ChangeState(GameState.InLobby);
        Session.RequestAction(2);
        Assert.Equal(actions.Length, Bus.Sent.Count);
        for (int i = 0; i < actions.Length; i++)
        {
            var packet = Bus.Sent[i];
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(Command(81, actions[i]), packet.Bytes);
        }
        Assert.Empty(Plugin.ChoiceRequests);
        Assert.Empty(Plugin.ActionRequests);
    }

    [Theory]
    [InlineData((int)ChefStyle.None)]
    [InlineData((int)ChefStyle.Cloak)]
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
        Assert.Equal(40, packet.Bytes.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(packet.Bytes, 0));
        Assert.Equal(16, BitConverter.ToInt32(packet.Bytes, 4));
        Assert.Equal(offer.Actor, BitConverter.ToUInt64(packet.Bytes, 8));
        Assert.Equal(48.125, BitConverter.ToDouble(packet.Bytes, 16));
        Assert.Equal(1f, BitConverter.ToSingle(packet.Bytes, 24));
        Assert.Equal(0f, BitConverter.ToSingle(packet.Bytes, 28));
        Assert.Equal((float)third, BitConverter.ToSingle(packet.Bytes, 32));
        Assert.Equal(0f, BitConverter.ToSingle(packet.Bytes, 36));
        Assert.Empty(FieldEffects.Events);

        ReconnectAsClient();
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Actor = offer.Actor, Job = Job.Chef, Style = ChefStyle.Scarecrow }));
        Bus.Inject(9, packet.Bytes);
        Bus.Inject(0, packet.Bytes, PreviousChannel);
        Bus.Inject(0, packet.Bytes[..^1]);
        Bus.Inject(0, [.. packet.Bytes, 0]);
        Bus.Inject(0, Encode(epoch - 1, offer));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, packet.Bytes);
        ChangeState(GameState.GameEnd);
        Bus.Inject(0, packet.Bytes);
        Assert.Equal(offer, Assert.Single(FieldEffects.Events));
    }

    [Theory]
    [InlineData((int)Job.Trickster)]
    [InlineData((int)Job.Strongman)]
    public void ClientSendsActionsAndCameraYawOnlyAfterTheFirstSnapshot(int job)
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestAction();
        Session.RequestAimed(80);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Chef, Style = ChefStyle.Hunter }));
        Session.RequestAction();
        Bus.Inject(0, Encode(81, Match with { Job = (Job)job }));
        Session.RequestAimed(float.NaN);
        Session.RequestAimed(-1);
        Session.RequestAimed(360);
        Session.RequestAimed(270.125f);
        ChangeState(GameState.GameEnd);
        Session.RequestAction();
        Session.RequestAimed(0);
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
    public void AimedRequestsCannotCrossWorldModeOrAuthorityBoundariesBetweenPolls()
    {
        uint epoch = StartHostRound();
        var game = GameManager.instance;
        _net.ConnectedClients.Add(19, new object());
        byte[] input = Direction(epoch, 42.25f);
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
        Assert.Empty(Plugin.AimedRequests);
        Bus.Inject(19, input);
        GameManager.instance = new GameManager();
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Bus.Inject(19, input);
        Session.Poll();
        Bus.Inject(19, input);
        Assert.Equal((19ul, 42.25f), Assert.Single(Plugin.AimedRequests));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void HostRoutesOnlyValidCameraYawFromTheConnectedRemoteSender()
    {
        uint epoch = StartHostRound();
        var valid = Direction(epoch, 359.99f);
        Session.RequestAimed(30);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, valid);
        Bus.Inject(9, valid);
        Bus.Inject(7, valid[..^1]);
        Bus.Inject(7, [.. valid, 0]);
        Bus.Inject(7, Direction(epoch - 1, 0));
        foreach (float yaw in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -0.01f, 360f })
            Bus.Inject(7, Direction(epoch, yaw));
        Assert.Empty(Plugin.AimedRequests);
        Bus.Inject(7, Direction(epoch, 0));
        Bus.Inject(7, valid);
        _net.Disconnect(7);
        Bus.Inject(7, valid);
        _net.ConnectedClients.Add(7, new object());
        ChangeState(GameState.GameEnd);
        Bus.Inject(7, valid);
        ChangeState(GameState.InGame);
        Bus.Inject(7, valid);
        Assert.Equal(new[] { (7ul, 0f), (7ul, 359.99f) }, Plugin.AimedRequests);
        Assert.Empty(Plugin.ActionRequests);
    }

    private static byte[] Direction(uint epoch, float yaw) => [.. BitConverter.GetBytes(epoch), .. BitConverter.GetBytes(yaw)];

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
        Assert.Equal(32, sent.Bytes.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(sent.Bytes, 0));
        Assert.Equal(view.Actor, BitConverter.ToUInt64(sent.Bytes, 4));
        Assert.Equal(view.Yaw, BitConverter.ToSingle(sent.Bytes, 12));
        Assert.Equal(view.Pitch, BitConverter.ToSingle(sent.Bytes, 16));
        Assert.Equal(view.Distance, BitConverter.ToSingle(sent.Bytes, 20));
        Assert.Equal(view.Fov, BitConverter.ToSingle(sent.Bytes, 24));
        Assert.Equal(view.Aspect, BitConverter.ToSingle(sent.Bytes, 28));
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
        Bus.Inject(7, packet[..^1]);
        Bus.Inject(7, [.. packet, 0]);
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
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.AimedRequests);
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

    [Fact]
    public void PreviousChannelCannotRepurposeTheOldRecoveryByteAsTugCost()
    {
        SetClient();
        ChangeState(GameState.InGame);
        byte[] old = Encode(81, Match);
        old[177] = 10;
        Assert.Equal(236, old.Length);
        Bus.Inject(0, old, PreviousChannel);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, old, PreviousChannel);
        Bus.Inject(0, Encode(81, default(Frame)), PreviousChannel);
        Assert.Equal(81u, Session.Epoch);
        Assert.Equal(5, Assert.Single(LocalView.Received).Tuning.PullCost);
    }

    [Fact]
    public void ScarecrowExposureIsPersonalWhileTheAlarmNamesTheDecoyAndTheTugNamesThePassenger()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var watched = Match with { Cue = Cue.Watched, CueUntil = 29.25 };
        var tug = new Cast { Kind = EffectKind.Rush, Actor = watched.Actor, Start = 25.125, X = -1, Yaw = 4 };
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
        Assert.Equal(8, BitConverter.ToInt32(rat[0].Bytes, 44));
        Assert.Equal(29.25, BitConverter.ToDouble(rat[0].Bytes, 64));
        Assert.Equal(Encode(epoch, tug), chef[0].Bytes);
        Assert.Equal(Encode(epoch, alert), rat[1].Bytes);
        Assert.Equal(rat[1].Bytes, chef[1].Bytes);
        ReconnectAsClient();
        Bus.Inject(0, rat[0].Bytes);
        Assert.Equal(watched, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void RushIsPrivateToTheMovingBodyWhileTrapNoticesReachEveryParticipant()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var rush = new Cast { Kind = EffectKind.Rush, Actor = 33, Start = 1.5, X = .6f, Z = .8f };
        var stop = rush with { Yaw = 3 };
        var trap = new Cast { Kind = EffectKind.Trap, Actor = 51, Start = 2.125, X = 4, Y = .25f, Z = -3, Yaw = 12 };
        Session.Emit(rush, 7);
        Session.Emit(stop, 7);
        Session.Emit(trap);
        Assert.Equal(trap, Assert.Single(FieldEffects.Events));
        Assert.Equal(4, Bus.Sent.Count);
        Assert.Equal(Encode(epoch, trap), Assert.Single(Bus.Sent, packet => packet.Id == 9).Bytes);
        var owner = Bus.Sent.FindAll(packet => packet.Id == 7);
        Assert.Equal(3, owner.Count);
        Assert.Equal(Encode(epoch, rush), owner[0].Bytes);
        Assert.Equal(Encode(epoch, stop), owner[1].Bytes);
        Assert.Equal(Encode(epoch, trap), owner[2].Bytes);
    }

    [Fact]
    public void BowlingLaunchAndStopOnlyReachTheThrownRatOwner()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var launch = new Cast { Kind = EffectKind.Bowling, Actor = 33, Yaw = 1, X = 6.25f, Y = 3, Z = -2.5f, Start = 14.5 };
        var stop = launch with { Yaw = 2 };
        Session.Emit(launch, 7);
        Session.Emit(stop, 7);
        Assert.Empty(FieldEffects.Events);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet => Assert.Equal(7ul, packet.Id));
        Assert.Equal(Encode(epoch, launch), Bus.Sent[0].Bytes);
        Assert.Equal(Encode(epoch, stop), Bus.Sent[1].Bytes);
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
    [InlineData((int)EffectKind.Bowling)]
    [InlineData((int)EffectKind.Rush)]
    [InlineData((int)EffectKind.Trap)]
    [InlineData((int)EffectKind.Alert)]
    public void OnlyCurrentHostCanSpawnAnEffectInGame(int kind)
    {
        StartClientRound();
        float yaw = (EffectKind)kind switch
        {
            EffectKind.Bowling => 1,
            EffectKind.Rush => 0,
            EffectKind.Trap => 12,
            _ => 25
        };
        var shot = new Cast { Kind = (EffectKind)kind, Actor = 9, X = 1, Yaw = yaw, Start = 34.1 };
        byte[] data = Encode(81, shot);
        Assert.Equal(40, data.Length);
        Bus.Inject(0, data, PreviousChannel);
        Bus.Inject(9, data);
        Bus.Inject(0, data[..^1]);
        Bus.Inject(0, Encode(80, shot));
        Bus.Inject(0, Encode(81, shot with { Kind = 0 }));
        Bus.Inject(0, Encode(81, shot with { Kind = (EffectKind)19 }));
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
